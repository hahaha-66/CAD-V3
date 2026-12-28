# -*- coding: utf-8 -*-
"""Compile OverlapCore*.cs with .NET 2.0 csc.exe (/warn:4 /warnaserror+) and run V2 parity tests."""
import json
import math
import os
import random
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
V2_ROOT = os.path.join(os.path.dirname(PURECS_ROOT), "CAD\u63d2\u4ef6_V1.7.16_T3\u4ea4\u63a5\u72ec\u7acb\u7248")
CSC_EXE = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"

sys.path.insert(0, os.path.join(V2_ROOT, "src"))
import acut_geometry as v2_geo
import overlap_cleanup_core as v2_oc


def _line(h, pts, layer="0", color=7, eff=None, tc=None):
    d = {
        "h": h, "type": "LINE", "layer": layer, "color": color,
        "closed": False, "n": len(pts), "pts": [list(p) for p in pts],
        "bul": [0.0] * len(pts),
    }
    if eff is not None:
        d["eff"] = eff
    if tc is not None:
        d["tc"] = tc
    return d


def _circle(h, center, radius, layer="0", color=7, eff=None, tc=None):
    cx, cy = center
    d = {
        "h": h, "type": "CIRCLE", "layer": layer, "color": color,
        "closed": True, "n": 2,
        "pts": [[cx - radius, cy], [cx + radius, cy]],
        "bul": [1.0, 1.0],
    }
    if eff is not None:
        d["eff"] = eff
    if tc is not None:
        d["tc"] = tc
    return d


def _arc(h, p0, p1, bulge, layer="0", color=7, eff=None, tc=None):
    d = {
        "h": h, "type": "ARC", "layer": layer, "color": color,
        "closed": False, "n": 2, "pts": [list(p0), list(p1)],
        "bul": [bulge, 0.0],
    }
    if eff is not None:
        d["eff"] = eff
    if tc is not None:
        d["tc"] = tc
    return d


def _poly(h, pts, closed=True, buls=None, layer="0", color=7, eff=None, tc=None):
    if buls is None:
        buls = [0.0] * len(pts)
    d = {
        "h": h, "type": "LWPOLYLINE", "layer": layer, "color": color,
        "closed": bool(closed), "n": len(pts),
        "pts": [list(p) for p in pts], "bul": list(buls),
    }
    if eff is not None:
        d["eff"] = eff
    if tc is not None:
        d["tc"] = tc
    return d


def _make_plan_cases():
    cases = []

    def add(name, ents, clean_layer=None, remove_subsumed=False, use_default=False):
        cases.append({
            "name": name,
            "entities": ents,
            "clean_layer": clean_layer,
            "remove_subsumed": remove_subsumed,
            "use_default_remove_subsumed": use_default,
        })

    # --- 1. All fixtures from V2 tests/new_overlap_offline_test.py ---
    add("new_dup_line_circle_poly_default", [
        _line("10", [(0.0, 0.0), (10.0, 0.0)], eff=7),
        _line("11", [(10.0, 0.0), (0.0, 0.0)], eff=7),
        _circle("20", (5.0, 5.0), 3.0, eff=7),
        _circle("21", (5.0, 5.0), 3.0, eff=7),
        _poly("30", [(0.0, 0.0), (20.0, 0.0), (20.0, 10.0), (0.0, 10.0)], eff=7),
        _poly("31", [(20.0, 10.0), (20.0, 0.0), (0.0, 0.0), (0.0, 10.0)], eff=7),
        _poly("32", [(20.0, 0.0), (20.0, 10.0), (0.0, 10.0), (0.0, 0.0)], eff=7),
    ], use_default=True)

    add("new_diff_layer_or_color_kept", [
        _line("10", [(0.0, 0.0), (10.0, 0.0)], layer="0", color=7, eff=7),
        _line("11", [(0.0, 0.0), (10.0, 0.0)], layer="\u5207\u5272", color=7, eff=7),
        _line("12", [(0.0, 0.0), (10.0, 0.0)], layer="0", color=1, eff=1),
    ], use_default=True)

    blk1 = _line("BLK_1", [(0.0, 0.0), (10.0, 0.0)], eff=7)
    blk2 = _line("B2", [(0.0, 0.0), (10.0, 0.0)], eff=7)
    blk2["in_block"] = True
    add("new_block_handles_ignored", [
        _line("10", [(0.0, 0.0), (10.0, 0.0)], eff=7),
        blk1, blk2,
    ])
    add("new_real_hex_b_handles", [
        _line("B1", [(0.0, 0.0), (10.0, 0.0)], eff=7),
        _line("B2", [(0.0, 0.0), (10.0, 0.0)], eff=7),
    ])
    add("new_closed_vs_open_poly", [
        _poly("10", [(0.0, 0.0), (10.0, 0.0), (10.0, 10.0)], closed=True, eff=7),
        _poly("11", [(0.0, 0.0), (10.0, 0.0), (10.0, 10.0)], closed=False, eff=7),
    ])
    add("new_bulge_signature", [
        _poly("10", [(0.0, 0.0), (10.0, 0.0)], closed=False, buls=[0.0, 0.0], eff=7),
        _poly("11", [(0.0, 0.0), (10.0, 0.0)], closed=False, buls=[1.0, 0.0], eff=7),
        _poly("12", [(10.0, 0.0), (0.0, 0.0)], closed=False, buls=[-1.0, 0.0], eff=7),
    ])

    # --- 2. V2 tests/test_cad_cut_dim_overlap.py Batch2Task7Tests & b3 ---
    r_big = 5000.0
    d_gap = 4.0 / r_big
    def _big_arc(h, a0, a1):
        p0 = (r_big * math.cos(a0), r_big * math.sin(a0))
        p1 = (r_big * math.cos(a1), r_big * math.sin(a1))
        b = math.tan((a1 - a0) * 0.25)
        return _arc(h, p0, p1, b, color=1, eff=1)
    add("large_radius_arc_not_subsumed_true", [
        _big_arc("10", 0.0, 0.1),
        _big_arc("11", 0.1 + d_gap, 0.2),
        _big_arc("20", 0.09, 0.11 + d_gap),
    ], remove_subsumed=True)
    add("large_radius_arc_not_subsumed_false", [
        _big_arc("10", 0.0, 0.1),
        _big_arc("11", 0.1 + d_gap, 0.2),
        _big_arc("20", 0.09, 0.11 + d_gap),
    ], remove_subsumed=False)

    far_ents = [
        _line("1", [(0.0, 0.0), (10.0, 0.0)], color=1, eff=1),
        _line("2", [(50000.0, 0.0), (50100.0, 0.0)], color=1, eff=1),
        _line("3", [(50020.0, 0.0), (50030.0, 0.0001)], color=1, eff=1),
    ]
    add("linear_subsumption_far_origin_default_false", far_ents, use_default=True)
    add("linear_subsumption_far_origin_true", far_ents, remove_subsumed=True)

    n_dense = 250
    ang_max = 0.02
    dense_pts = [(r_big * math.cos(ang_max * i / float(n_dense - 1)),
                  r_big * math.sin(ang_max * i / float(n_dense - 1))) for i in range(n_dense)]
    add("dense_curve_not_collapsed_true", [
        _poly("10", dense_pts, closed=False, eff=7),
        _line("11", [dense_pts[0], dense_pts[-1]], eff=7),
    ], remove_subsumed=True)

    add("dup_zero_len_stale_bulge_matches_circle", [
        _circle("1", (0.0, 0.0), 10.0, eff=7),
        _poly("2", [(10.0, 0.0), (-10.0, 0.0), (10.0, 0.0)], closed=True, buls=[1.0, 1.0, 1.0], eff=7),
    ])

    p4 = _poly("10", [(0, 0), (10, 0), (10, 10), (0, 10)], closed=True, eff=7)
    p5 = _poly("11", [(0, 0), (5, 0), (10, 0), (10, 10), (0, 10)], closed=True, eff=7)
    l1 = _line("20", [(0, 0), (10, 0)], eff=7)
    lp = _poly("21", [(10, 0), (0, 0)], closed=False, eff=7)
    c1 = _circle("30", (0, 0), 5.0, eff=7)
    cp = _poly("31", [(0, -5), (0, 5)], closed=True, buls=[-1.0, -1.0], eff=7)
    sub_l = _line("40", [(2, 0), (8, 0)], eff=7)
    diff_c = _line("41", [(2, 0), (8, 0)], eff=1)
    sub_a = _arc("42", (5, 0), (0, 5), math.tan(math.pi / 8.0), eff=7)
    add("b3_normalize_crosstype_dup", [p4, p5, l1, lp, c1, cp])
    add("b3_subsumption_default_false", [p4, c1, sub_l, diff_c, sub_a], use_default=True)
    add("b3_subsumption_true", [p4, c1, sub_l, diff_c, sub_a], remove_subsumed=True)

    # --- 3. V2 tests/test_geometry_and_algo.py ---
    add("closed_poly_reverse_bulge_no_false_delete", [
        _poly("A1", [(0.0, 0.0), (100.0, 0.0), (50.0, 80.0)], closed=True, buls=[0.5, 0.0, 0.0], eff=7),
        _poly("A2", [(50.0, 80.0), (100.0, 0.0), (0.0, 0.0)], closed=True, buls=[0.0, -0.5, 0.0], eff=7),
        _poly("A3", [(0.0, 0.0), (100.0, 0.0), (50.0, 80.0)], closed=True, buls=[0.0, 0.0, 0.5], eff=7),
    ])
    blk_q = _line("BLK_1", [(10.00000050, 0.0), (50.0, 0.0)], eff=2, tc=0)
    blk_q["in_block"] = True
    add("quantization_cliff_truecolor_arc_hex_b", [
        _line("B10", [(10.00000049, 0.0), (50.0, 0.0)], eff=2, tc=0),
        _line("B11", [(10.00000051, 0.0), (50.0, 0.0)], eff=2, tc=0),
        _line("B12", [(10.00000050, 0.0), (50.0, 0.0)], eff=2, tc=0xFF8800),
        blk_q,
        _arc("C1", (0.0, 0.0), (20.0, 0.0), 0.4, eff=1, tc=0),
        _arc("C2", (20.0, 0.0), (0.0, 0.0), -0.4, eff=1, tc=0),
        _poly("D1", [(0.0, 10.0), (30.0, 10.0)], closed=False, buls=[0.25, 0.99], eff=3, tc=0),
        _poly("D2", [(30.0, 10.0), (0.0, 10.0)], closed=False, buls=[-0.25, 0.0], eff=3, tc=0),
    ])

    # --- 4. V2 tests/test_cad_tasks_core.py large coord & multi-arc circle ---
    ox = 1000000.0
    p3 = [
        (500.0 + 50.0 * math.cos(0.0), 500.0 + 50.0 * math.sin(0.0)),
        (500.0 + 50.0 * math.cos(2.0 * math.pi / 3.0), 500.0 + 50.0 * math.sin(2.0 * math.pi / 3.0)),
        (500.0 + 50.0 * math.cos(4.0 * math.pi / 3.0), 500.0 + 50.0 * math.sin(4.0 * math.pi / 3.0)),
    ]
    large_ents = [
        _line("A1", [(ox, 10.0), (ox + 100.0, 10.0005)], eff=7),
        _line("A2", [(ox + 60.0, 10.0003), (ox + 20.0, 10.0001)], eff=7),
        _circle("B1", (500.0, 500.0), 50.0, eff=7),
        _poly("B2", p3, closed=True, buls=[math.tan(math.pi / 6.0)] * 3, eff=7),
    ]
    add("large_coord_seam_multi_arc_default_false", large_ents, use_default=True)
    add("large_coord_seam_multi_arc_true", large_ents, remove_subsumed=True)

    # --- 5. Extra boundary cases ---
    # 5a. Circleization (2-arc 240/120, 4-arc, 6-arc, non-circle near-miss)
    def _circ_poly(h, cx, cy, r, angles, sign=1.0):
        pts = [(cx + r * math.cos(a), cy + r * math.sin(a)) for a in angles]
        buls = []
        m = len(angles)
        for i in range(m):
            a0 = angles[i]
            a1 = angles[(i + 1) % m]
            sw = (a1 - a0) % (2.0 * math.pi)
            if sign < 0:
                sw = -((a0 - a1) % (2.0 * math.pi))
            buls.append(math.tan(sw * 0.25))
        return _poly(h, pts, closed=True, buls=buls, eff=7)

    add("circleization_variants", [
        _circle("100", (10.0, 20.0), 15.0, eff=7),
        _circ_poly("101", 10.0, 20.0, 15.0, [0.0, 2.0 * math.pi / 3.0 * 2.0], sign=1.0),
        _circ_poly("102", 10.0, 20.0, 15.0, [0.2, 0.2 + math.pi * 0.5, 0.2 + math.pi, 0.2 + math.pi * 1.5], sign=-1.0),
        _circ_poly("103", 10.0, 20.0, 15.0, [k * math.pi / 3.0 for k in range(6)], sign=1.0),
        # Non-circle: mixed sign bulge
        _poly("104", [(25.0, 20.0), (-5.0, 20.0)], closed=True, buls=[1.0, -1.0], eff=7),
        # Non-circle: wrong radius on one arc
        _poly("105", [(25.0, 20.0), (-5.0, 20.0)], closed=True, buls=[1.0, 0.8], eff=7),
    ])

    # 5b. Shallow arc to straight (sagitta <= 1e-5 vs > 1e-5)
    add("shallow_arc_to_straight", [
        _line("1", [(0.0, 0.0), (10.0, 0.0)], eff=7),
        _arc("2", (0.0, 0.0), (10.0, 0.0), 1.5e-6, eff=7),   # sagitta = 0.5*10*1.5e-6 = 7.5e-6 <= 1e-5 -> SEG match
        _poly("3", [(10.0, 0.0), (0.0, 0.0)], closed=False, buls=[-1.5e-6, 0.0], eff=7),  # SEG match
        _arc("4", (0.0, 0.0), (10.0, 0.0), 3.0e-6, eff=7),   # sagitta = 1.5e-5 > 1e-5 -> stays ARC
        _arc("5", (10.0, 0.0), (0.0, 0.0), -3.0e-6, eff=7),  # matches ARC "4"
        _arc("6", (0.0, 0.0), (10.0, 0.0), -3.0e-6, eff=7),  # opposite curve -> distinct ARC
    ])

    # 5c. clean_layer skipping + case-insensitive layer + unsupported + degenerate + invalid points
    add("clean_layer_and_skipped", [
        _line("1", [(0, 0), (10, 0)], layer="  CleanLayer  ", eff=7),
        _line("2", [(0, 0), (10, 0)], layer="cleanlayer", eff=7),
        _line("3", [(0, 0), (10, 0)], layer="Cut", eff=7),
        _line("4", [(0, 0), (10, 0)], layer="CUT", eff=7),
        {"h": "5", "type": "TEXT", "layer": "0", "pts": [[0, 0]]},
        {"h": "6", "type": "SPLINE", "layer": "0", "pts": [[0, 0], [1, 1]]},
        _line("7", [(0, 0), (0, 0)], eff=7),  # zero-length
        _circle("8", (0, 0), 1e-8, eff=7),   # tiny circle
        _poly("9", [(0, 0)], closed=False, eff=7),  # 1-pt poly
        {"h": "A", "type": "LINE", "layer": "0", "pts": [["NaN", 0], [10, 0]]},
        {"h": "B", "type": "LINE", "layer": "0", "pts": [["Inf", 0], [10, 0]]},
        {"h": "", "type": "LINE", "layer": "0", "pts": [[0, 0], [10, 0]]},
        {"h": "XYZ", "type": "LINE", "layer": "0", "pts": [[0, 0], [10, 0]]},
    ], clean_layer="  cleanlayer ")

    # 5d. eff/color/tc/true_color edge cases
    add("color_and_truecolor_fallbacks", [
        {"h": "1", "type": "LINE", "layer": "0", "pts": [[0, 0], [10, 0]], "color": 0},          # color=7
        {"h": "2", "type": "LINE", "layer": "0", "pts": [[0, 0], [10, 0]], "eff": 7},            # matches 1
        {"h": "3", "type": "LINE", "layer": "0", "pts": [[0, 0], [10, 0]], "eff": None, "color": 1},  # eff=None -> 7, matches 1
        {"h": "4", "type": "LINE", "layer": "0", "pts": [[0, 0], [10, 0]], "color": 2, "tc": None, "true_color": 0x00FF00},
        {"h": "5", "type": "LINE", "layer": "0", "pts": [[0, 0], [10, 0]], "color": 2, "tc": 0x00FF00},  # matches 4
        {"h": "6", "type": "LINE", "layer": "0", "pts": [[0, 0], [10, 0]], "color": 2, "tc": -5},        # tc=0
        {"h": "7", "type": "LINE", "layer": "0", "pts": [[0, 0], [10, 0]], "color": 2, "true_color": 0}, # matches 6
    ])

    # 5e. Multi-segment & vertical & diagonal & wraparound arc subsumption
    multi_sub = [
        # Vertical line (tests use_x=False branch) covered by 2 segments of a poly & another line
        _line("10", [(50.0, 0.0), (50.0, 100.0)], eff=7),
        _line("11", [(50.0, 10.0), (50.0, 40.0)], eff=7),
        _line("12", [(50.0, 50.0), (50.0, 80.0)], eff=7),
        # Diagonal line covered by 2 overlapping polylines
        _poly("20", [(0.0, 0.0), (10.0, 10.0), (10.0, 0.0)], closed=True, eff=7),
        _poly("21", [(10.0, 10.0), (20.0, 20.0), (20.0, 10.0)], closed=True, eff=7),
        _line("22", [(5.0, 5.0), (15.0, 15.0)], eff=7),
        # Arc across 0/2pi seam covered by two poly arcs
        _circ_poly("30", 200.0, 200.0, 30.0, [-0.3, 0.0, 0.3], sign=1.0),
        _arc("31", (200.0 + 30.0 * math.cos(-0.2), 200.0 + 30.0 * math.sin(-0.2)),
             (200.0 + 30.0 * math.cos(0.2), 200.0 + 30.0 * math.sin(0.2)),
             math.tan(0.1), eff=7),
        # Standalone arc covered by two longer standalone arcs
        _arc("40", (300.0 + 20.0 * math.cos(0.1), 300.0 + 20.0 * math.sin(0.1)),
             (300.0 + 20.0 * math.cos(1.1), 300.0 + 20.0 * math.sin(1.1)),
             math.tan(0.25), eff=7),
        _arc("41", (300.0 + 20.0 * math.cos(0.9), 300.0 + 20.0 * math.sin(0.9)),
             (300.0 + 20.0 * math.cos(1.9), 300.0 + 20.0 * math.sin(1.9)),
             math.tan(0.25), eff=7),
        _arc("42", (300.0 + 20.0 * math.cos(0.4), 300.0 + 20.0 * math.sin(0.4)),
             (300.0 + 20.0 * math.cos(1.3), 300.0 + 20.0 * math.sin(1.3)),
             math.tan(0.9 * 0.25), eff=7),
        # Handle ordering across lengths
        _line("9", [(0, 50), (10, 50)], eff=7),
        _line("A", [(0, 50), (10, 50)], eff=7),
        _line("0F", [(0, 50), (10, 50)], eff=7),
        _line("100", [(0, 50), (10, 50)], eff=7),
        _line("FFFF", [(0, 50), (10, 50)], eff=7),
    ]
    add("multi_subsumption_and_handles_false", multi_sub, remove_subsumed=False)
    add("multi_subsumption_and_handles_true", multi_sub, remove_subsumed=True)

    # 5f. Mixed-type group keep_type (LWPOLYLINE inserted before LINE with smaller handle)
    add("crosstype_keep_handle_type", [
        _poly("200", [(0.0, 0.0), (10.0, 0.0)], closed=False, eff=7),
        _line("100", [(10.0, 0.0), (0.0, 0.0)], eff=7),
        _arc("150", (0.0, 0.0), (10.0, 0.0), 1e-7, eff=7),
        _poly("300", [(0.0, 50.0), (10.0, 50.0)], closed=False, buls=[0.5, 0.0], eff=7),
        _arc("250", (10.0, 50.0), (0.0, 50.0), -0.5, eff=7),
    ])

    # 5g. Co-circular arc vertex merge & seam wraparound
    a_pts = [(10.0 * math.cos(k * math.pi / 4.0), 10.0 * math.sin(k * math.pi / 4.0)) for k in range(5)]
    a_pts_short = [a_pts[0], a_pts[2], a_pts[4]]
    add("cocircular_arc_merge_open", [
        _poly("1", a_pts, closed=False, buls=[math.tan(math.pi / 16.0)] * 4 + [0.0], eff=7),
        _poly("2", a_pts_short, closed=False, buls=[math.tan(math.pi / 8.0), math.tan(math.pi / 8.0), 0.0], eff=7),
    ])
    # Closed rectangle with seam collinear vertex on wrap-around
    add("closed_poly_seam_merge", [
        _poly("1", [(5, 0), (10, 0), (10, 10), (0, 10), (0, 0)], closed=True, eff=7),
        _poly("2", [(0, 0), (10, 0), (10, 10), (0, 10)], closed=True, eff=7),
    ])

    # 5h. Randomized fuzz batches (both remove_subsumed=False and True)
    rng = random.Random(20261228)
    for fi in range(20):
        ents = []
        hid = 1
        layers = ["0", "CUT", "cut"]
        colors = [1, 7]
        base_pts = [(rng.choice([0.0, 10.0, 20.0, 50.0]), rng.choice([0.0, 10.0, 20.0, 50.0])) for _ in range(6)]
        for _ in range(22):
            h = "%X" % hid
            hid += rng.randint(1, 5)
            lay = rng.choice(layers)
            col = rng.choice(colors)
            kind = rng.choice(["LINE", "CIRCLE", "ARC", "POLY_OPEN", "POLY_CLOSED"])
            if kind == "LINE":
                p0 = rng.choice(base_pts)
                p1 = rng.choice(base_pts)
                jitter = rng.choice([0.0, 5e-7, 2e-5])
                if rng.random() < 0.5:
                    p0, p1 = p1, p0
                ents.append(_line(h, [(p0[0] + jitter, p0[1]), p1], layer=lay, eff=col))
            elif kind == "CIRCLE":
                c = rng.choice([(0.0, 0.0), (20.0, 20.0)])
                r = rng.choice([5.0, 10.0])
                ents.append(_circle(h, c, r, layer=lay, eff=col))
            elif kind == "ARC":
                p0 = rng.choice(base_pts)
                p1 = rng.choice(base_pts)
                b = rng.choice([0.0, 1e-7, 0.25, -0.25, 0.5, 1.0])
                ents.append(_arc(h, p0, p1, b, layer=lay, eff=col))
            elif kind == "POLY_OPEN":
                p0 = rng.choice(base_pts)
                p1 = rng.choice(base_pts)
                b = rng.choice([0.0, 1e-7, 0.25, -0.25])
                ents.append(_poly(h, [p0, p1], closed=False, buls=[b, 0.0], layer=lay, eff=col))
            else:
                pts = [(0.0, 0.0), (20.0, 0.0), (20.0, 20.0), (0.0, 20.0)]
                rot = rng.randint(0, 3)
                pts = pts[rot:] + pts[:rot]
                if rng.random() < 0.5:
                    pts = list(reversed(pts))
                buls = [0.0, 0.0, 0.0, 0.0]
                if rng.random() < 0.3:
                    pts.insert(1, ((pts[0][0] + pts[1][0]) * 0.5, (pts[0][1] + pts[1][1]) * 0.5))
                    buls.append(0.0)
                ents.append(_poly(h, pts, closed=True, buls=buls, layer=lay, eff=col))
        add("fuzz_%02d_false" % fi, ents, remove_subsumed=False)
        add("fuzz_%02d_true" % fi, ents, remove_subsumed=True)

    return cases


def _make_validate_cases():
    return [
        {
            "name": "val_dup_delete_handle",
            "delete_handles": ["11", "11"],
            "items": [{"keep": "10", "delete": ["11"]}],
        },
        {
            "name": "val_illegal_handle",
            "delete_handles": ["BLK_1"],
            "items": [],
        },
        {
            "name": "val_keep_in_delete",
            "delete_handles": ["10"],
            "items": [{"keep": "10", "delete": ["10", "11"]}],
        },
        {
            "name": "val_clean",
            "delete_handles": ["11", "12"],
            "items": [{"keep": "10", "delete": ["11", "12"]}],
        },
    ]


def _make_geom_cases():
    p3 = [
        [500.0 + 50.0 * math.cos(0.0), 500.0 + 50.0 * math.sin(0.0)],
        [500.0 + 50.0 * math.cos(2.0 * math.pi / 3.0), 500.0 + 50.0 * math.sin(2.0 * math.pi / 3.0)],
        [500.0 + 50.0 * math.cos(4.0 * math.pi / 3.0), 500.0 + 50.0 * math.sin(4.0 * math.pi / 3.0)],
    ]
    return [
        {"name": "arc_pt_tiny_bulge", "op": "arc_point_at", "p0": [0.0, 0.0], "p1": [1000.0, 0.0], "bulge": 1e-7, "t": 0.5},
        {"name": "arc_pt_major", "op": "arc_point_at", "p0": [0.0, 0.0], "p1": [10.0, 0.0], "bulge": 1.5, "t": 0.37},
        {"name": "arc_pt_neg", "op": "arc_point_at", "p0": [2.0, -3.0], "p1": [12.0, 7.0], "bulge": -0.4, "t": 0.65},
        {"name": "arc_params_pos", "op": "arc_circle_params", "p0": [0.0, 0.0], "p1": [20.0, 0.0], "bulge": 0.4},
        {"name": "arc_params_zero", "op": "arc_circle_params", "p0": [0.0, 0.0], "p1": [20.0, 0.0], "bulge": 0.0},
        {"name": "circle_3arc", "op": "closed_poly_as_circle", "pts": p3, "buls": [math.tan(math.pi / 6.0)] * 3},
        {"name": "circle_2arc_neg", "op": "closed_poly_as_circle", "pts": [[0.0, -5.0], [0.0, 5.0]], "buls": [-1.0, -1.0]},
        {"name": "circle_bad_mixed", "op": "closed_poly_as_circle", "pts": [[0.0, -5.0], [0.0, 5.0]], "buls": [1.0, -1.0]},
        {"name": "norm_collinear_closed", "op": "normalize_poly", "pts": [[5, 0], [10, 0], [10, 10], [0, 10], [0, 0]], "buls": [0, 0, 0, 0, 0], "closed": True},
        {"name": "norm_cocirc_open", "op": "normalize_poly",
         "pts": [[10.0 * math.cos(k * math.pi / 4.0), 10.0 * math.sin(k * math.pi / 4.0)] for k in range(5)],
         "buls": [math.tan(math.pi / 16.0)] * 4 + [0.0], "closed": False},
        {"name": "straight_true", "op": "is_straight_bulge", "p0": [0.0, 0.0], "p1": [10.0, 0.0], "bulge": 1.5e-6},
        {"name": "straight_false", "op": "is_straight_bulge", "p0": [0.0, 0.0], "p1": [10.0, 0.0], "bulge": 3.0e-6},
        {"name": "rev_closed", "op": "reverse_pairs", "pts": [[0, 0], [100, 0], [50, 80]], "buls": [0.5, 0.0, 0.0], "closed": True},
        {"name": "rev_open", "op": "reverse_pairs", "pts": [[0, 0], [10, 0], [20, 5]], "buls": [0.25, -0.5, 0.9], "closed": False},
    ]


def _float_list_close(a, b, tol=1e-6):
    if len(a) != len(b):
        return False
    for x, y in zip(a, b):
        if abs(float(x) - float(y)) > tol:
            return False
    return True


def _pts_close(a, b, tol=1e-6):
    if len(a) != len(b):
        return False
    for pa, pb in zip(a, b):
        if not _float_list_close(pa, pb, tol):
            return False
    return True


def _run_v2_plan(tc):
    clean = tc.get("clean_layer")
    if tc.get("use_default_remove_subsumed"):
        plan = v2_oc.build_plan(tc["entities"], clean_layer=clean)
    else:
        plan = v2_oc.build_plan(tc["entities"], clean_layer=clean, remove_subsumed=bool(tc["remove_subsumed"]))
    probs = v2_oc.validate_plan(plan)
    items = []
    for it in plan["items"]:
        items.append({
            "signature": list(it["signature"]),
            "type": it["type"],
            "layer": it["layer"],
            "color": int(it["color"]),
            "true_color": int(it["true_color"]),
            "keep": it["keep"],
            "delete": list(it["delete"]),
            "count": int(it["count"]),
            "subsumed": bool(it.get("subsumed", False)),
            "reason": it.get("reason", ""),
        })
    return {
        "name": tc["name"],
        "group_count": int(plan["group_count"]),
        "delete_count": int(plan["delete_count"]),
        "subsumed_count": int(plan["subsumed_count"]),
        "scanned_count": int(plan["scanned_count"]),
        "delete_handles": list(plan["delete_handles"]),
        "problems": list(probs),
        "items": items,
        "skipped": list(plan["skipped"]),
    }


def _run_v2_geom(gc):
    op = gc["op"]
    if op == "arc_point_at":
        pt = v2_geo.arc_point_at(tuple(gc["p0"]), tuple(gc["p1"]), float(gc["bulge"]), float(gc["t"]))
        return {"pt": [pt[0], pt[1]]}
    if op == "arc_circle_params":
        ap = v2_oc._arc_circle_params(tuple(gc["p0"]), tuple(gc["p1"]), float(gc["bulge"]))
        if ap is None:
            return {"ok": False}
        return {"ok": True, "params": list(ap)}
    if op == "closed_poly_as_circle":
        pts = [tuple(p) for p in gc["pts"]]
        c = v2_oc._closed_poly_as_circle(pts, gc["buls"])
        if c is None:
            return {"ok": False}
        return {"ok": True, "circle": list(c)}
    if op == "normalize_poly":
        pts = [tuple(p) for p in gc["pts"]]
        np, nb = v2_oc._normalize_poly_pairs(pts, gc["buls"], bool(gc["closed"]))
        return {"pts": [list(p) for p in np], "buls": list(nb)}
    if op == "is_straight_bulge":
        return {"straight": bool(v2_oc._is_straight_bulge(tuple(gc["p0"]), tuple(gc["p1"]), float(gc["bulge"])))}
    if op == "reverse_pairs":
        pairs = [(tuple(gc["pts"][i]), float(gc["buls"][i])) for i in range(len(gc["pts"]))]
        rev = v2_oc._reverse(pairs, bool(gc["closed"]))
        return {"pts": [list(p[0]) for p in rev], "buls": [float(p[1]) for p in rev]}
    raise ValueError("Unknown op: " + op)


def main():
    exe_path = os.path.join(HERE, "_tmp_overlap_compare.exe")
    in_path = None
    out_path = None
    try:
        sources = [
            os.path.join(PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs"),
            os.path.join(PURECS_ROOT, "src", "Core", "Overlap", "OverlapCore.cs"),
            os.path.join(PURECS_ROOT, "src", "Core", "Overlap", "OverlapCore.Part2.cs"),
            os.path.join(PURECS_ROOT, "src", "Core", "Overlap", "OverlapCore.Part3.cs"),
            os.path.join(HERE, "OverlapCompareRunner.cs"),
        ]
        cmd = [
            CSC_EXE,
            "/nologo",
            "/target:exe",
            "/platform:x86",
            "/warn:4",
            "/warnaserror+",
            "/codepage:65001",
            "/out:" + exe_path,
        ] + sources
        proc = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        stdout, stderr = proc.communicate()
        out_txt = stdout.decode("gbk", "replace").strip()
        err_txt = stderr.decode("gbk", "replace").strip()
        print("CSC exit=%d" % proc.returncode)
        if out_txt:
            print("CSC stdout:\n" + out_txt)
        if err_txt:
            print("CSC stderr:\n" + err_txt)
        if proc.returncode != 0:
            return 1

        plan_cases = _make_plan_cases()
        val_cases = _make_validate_cases()
        geom_cases = _make_geom_cases()

        fd, in_path = tempfile.mkstemp(prefix="ov_in_", suffix=".json")
        os.close(fd)
        fd, out_path = tempfile.mkstemp(prefix="ov_out_", suffix=".json")
        os.close(fd)
        with open(in_path, "w") as f:
            json.dump({
                "plan_cases": plan_cases,
                "validate_cases": val_cases,
                "geom_cases": geom_cases,
            }, f, ensure_ascii=True)

        rproc = subprocess.Popen([exe_path, in_path, out_path], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        r_out, r_err = rproc.communicate()
        if rproc.returncode != 0:
            print("RUNNER FAILED exit=%d" % rproc.returncode)
            print(r_out.decode("utf-8", "replace"))
            print(r_err.decode("utf-8", "replace"))
            return 2

        with open(out_path, "r") as f:
            cs_data = json.load(f)

        failed = 0
        passed = 0

        def _norm_items(items):
            return sorted(
                items,
                key=lambda it: (
                    it["type"],
                    it["layer"],
                    v2_oc._handle_order(it["keep"]) if v2_oc._handle(it["keep"]) else 0,
                    tuple(v2_oc._handle_order(h) for h in it["delete"]),
                ),
            )

        # Compare plan cases
        for tc, cs_res in zip(plan_cases, cs_data["plan_results"]):
            v2_res = _run_v2_plan(tc)
            # Check strict equality first; if items differ only in tie-order among
            # subsumed items sharing identical (type, layer, keep="(被覆盖)"), compare canonically.
            same = (v2_res == cs_res)
            if not same:
                v2_cmp = dict(v2_res)
                cs_cmp = dict(cs_res)
                v2_cmp["items"] = _norm_items(v2_res["items"])
                cs_cmp["items"] = _norm_items(cs_res["items"])
                if v2_cmp == cs_cmp:
                    same = True
                    print("NOTE plan[%s]: identical sets/fields (tie-order only on subsumed items with keep='(被覆盖)')" % tc["name"])
            if not same:
                failed += 1
                print("FAIL plan[%s]:" % tc["name"])
                for k in v2_res:
                    if v2_res[k] != cs_res.get(k):
                        print("  field %s:\n    V2: %r\n    CS: %r" % (k, v2_res[k], cs_res.get(k)))
            else:
                passed += 1

        # Compare validate cases
        for vc, cs_res in zip(val_cases, cs_data["validate_results"]):
            plan = {
                "delete_handles": list(vc["delete_handles"]),
                "items": [dict(it) for it in vc["items"]],
                "problems": [],
            }
            v2_probs = v2_oc.validate_plan(plan)
            if v2_probs != cs_res["problems"]:
                failed += 1
                print("FAIL validate[%s]:\n  V2: %r\n  CS: %r" % (vc["name"], v2_probs, cs_res["problems"]))
            else:
                passed += 1

        # Compare geom cases (tolerance <= 1e-6)
        for gc, cs_res in zip(geom_cases, cs_data["geom_results"]):
            v2_res = _run_v2_geom(gc)
            ok = True
            op = gc["op"]
            if op == "arc_point_at":
                ok = _float_list_close(v2_res["pt"], cs_res["pt"])
            elif op == "arc_circle_params":
                ok = (v2_res["ok"] == cs_res["ok"]) and (
                    not v2_res["ok"] or _float_list_close(v2_res["params"], cs_res["params"]))
            elif op == "closed_poly_as_circle":
                ok = (v2_res["ok"] == cs_res["ok"]) and (
                    not v2_res["ok"] or _float_list_close(v2_res["circle"], cs_res["circle"]))
            elif op in ("normalize_poly", "reverse_pairs"):
                ok = _pts_close(v2_res["pts"], cs_res["pts"]) and _float_list_close(v2_res["buls"], cs_res["buls"])
            elif op == "is_straight_bulge":
                ok = (v2_res["straight"] == cs_res["straight"])
            if not ok:
                failed += 1
                print("FAIL geom[%s]:\n  V2: %r\n  CS: %r" % (gc["name"], v2_res, cs_res))
            else:
                passed += 1

        print("SUMMARY plan=%d validate=%d geom=%d total=%d passed=%d failed=%d" % (
            len(plan_cases), len(val_cases), len(geom_cases),
            passed + failed, passed, failed))
        return 0 if failed == 0 else 3
    finally:
        for p in (exe_path, in_path, out_path):
            if p and os.path.exists(p):
                os.remove(p)


if __name__ == "__main__":
    sys.exit(main())
