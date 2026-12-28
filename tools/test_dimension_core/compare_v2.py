# -*- coding: utf-8 -*-
"""Compile DimensionCore*.cs with .NET 2.0 csc.exe (/warn:4 /warnaserror+) and run V2 parity tests."""
import base64
import math
import os
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
V2_ROOT = os.path.join(
    os.path.dirname(PURECS_ROOT),
    "CAD\u63d2\u4ef6_V1.7.16_T3\u4ea4\u63a5\u72ec\u7acb\u7248",
)
CSC_EXE = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
CONTOURS_TSV = os.path.join(
    PURECS_ROOT, "tools", "test_align_part1", "fixtures", "contours.tsv"
)

sys.path.insert(0, os.path.join(V2_ROOT, "src"))
import dimension_core as v2_dc


def enc_str(val):
    if val is None:
        return ""
    text = u"%s" % val
    if not text:
        return ""
    return base64.b64encode(text.encode("utf-8")).decode("ascii")


def dec_str(b64):
    if not b64:
        return u""
    return base64.b64decode(b64.encode("ascii")).decode("utf-8")


def enc_obj(val):
    if val is None:
        return "N:"
    if isinstance(val, bool):
        return "B:1" if val else "B:0"
    if isinstance(val, int):
        return "I:%d" % val
    if isinstance(val, float):
        return "D:%r" % val
    return "S:%s" % enc_str(val)


def enc_opts(opts):
    opts = opts or {}
    return [
        enc_obj(opts.get("offset")),
        enc_obj(opts.get("decimals")),
        enc_obj(opts.get("row_tolerance")),
        enc_obj(opts.get("color")),
        enc_obj(opts.get("text_height")),
        enc_obj(opts.get("arrow_size")),
        enc_obj(opts.get("extension_offset")),
        enc_obj(opts.get("extension_length")),
        enc_obj(opts.get("text_gap")),
        enc_str(opts.get("dimension_layer") or ""),
    ]


def contour(handle, etype, box, color, closed=True, layer="0",
            radius=None, center=None, effective_color=None):
    row = {
        "handle": handle,
        "etype": etype,
        "layer": layer,
        "color": color,
        "effective_color": color if effective_color is None else effective_color,
        "closed": closed,
        "ll": (box[0], box[1]) if box is not None else None,
        "ur": (box[2], box[3]) if box is not None else None,
    }
    if radius is not None:
        row["radius"] = radius
    if center is not None:
        row["p10"] = center
    return row


def load_real_contours():
    rows = []
    if not os.path.isfile(CONTOURS_TSV):
        return rows
    f = open(CONTOURS_TSV, "r", encoding="utf-8")
    try:
        for line in f:
            line = line.rstrip("\r\n")
            if not line:
                continue
            p = line.split("\t")
            handle = dec_str(p[1][1:] if p[1].startswith("B") else p[1])
            etype = dec_str(p[2][1:] if p[2].startswith("B") else p[2])
            layer = dec_str(p[3][1:] if p[3].startswith("B") else p[3])
            closed = p[4] == "1"
            color = int(p[5])
            eff = int(p[6])
            # Format differs slightly between Circle (has radius at p[10]) and Polyline (has perim at p[9], N at p[10])
            if etype == "AcDbCircle":
                radius = float(p[10])
                center = tuple(float(v) for v in p[11].split(","))
                ll = tuple(float(v) for v in p[12].split(","))
                ur = tuple(float(v) for v in p[13].split(","))
                rows.append(contour(
                    handle, etype, (ll[0], ll[1], ur[0], ur[1]), color,
                    closed=closed, layer=layer, radius=radius, center=center,
                    effective_color=eff))
            else:
                ll = tuple(float(v) for v in p[12].split(","))
                ur = tuple(float(v) for v in p[13].split(","))
                rows.append(contour(
                    handle, etype, (ll[0], ll[1], ur[0], ur[1]), color,
                    closed=closed, layer=layer, effective_color=eff))
    finally:
        f.close()
    return rows


def build_cases():
    round_cases = [
        ("r_30_4_d0", 30.4, 0),
        ("r_30_5_d0", 30.5, 0),
        ("r_19_6_d0", 19.6, 0),
        ("r_neg_0_4_d0", -0.4, 0),
        ("r_neg_0_5_d0", -0.5, 0),
        ("r_bad_val", "bad", 0),
        ("r_bad_dec", 12.3, "bad"),
        ("r_dec_neg", 12.3, -1),
        ("r_dec_4", 12.3, 4),
        ("r_1_005_d2", 1.005, 2),
        ("r_2_675_d2", 2.675, 2),
        ("r_neg_0_001_d2", -0.001, 2),
        ("r_30_4_d1", 30.4, 1),
        ("r_30_4_d2", 30.4, 2),
        ("r_30_4_d3", 30.4, 3),
        ("r_tiny_d2", 1.0e-10, 2),
        ("r_inf", float("inf"), 2),
        ("r_nan", float("nan"), 2),
        ("r_zero_d3", 0.0, 3),
    ]

    style_cases = [
        ("st_default", {}),
        ("st_custom", {
            "color": 5, "decimals": 2, "text_height": 12.5,
            "arrow_size": 4.0, "extension_offset": 2.0,
            "extension_length": 6.0, "text_gap": 3.0,
        }),
        ("st_invalid", {
            "color": "bad", "text_height": "bad", "arrow_size": None,
            "extension_offset": -1, "extension_length": 0, "text_gap": float("nan"),
            "decimals": 2.5,
        }),
        ("st_oob", {
            "color": 256, "decimals": 9, "text_height": 1.0e-9,
        }),
        ("st_color_zero", {"color": 0, "decimals": -1}),
        ("st_color_255", {"color": 255, "decimals": 3}),
    ]

    plain_cases = []
    cutline_cases = []

    # --- V2 tests/t_dimension_offline.py cases ---
    plain_cases.append(("t_same_colour_closed", [
        contour("A1", "AcDbPolyline", (0.0, 0.0, 100.0, 50.0), 2),
        contour("A2", "AcDbCircle", (200.0, 0.0, 240.0, 40.0), 2,
                radius=20.0, center=(220.0, 20.0)),
        contour("B1", "AcDbPolyline", (400.0, 0.0, 500.0, 50.0), 1),
        contour("OPEN", "AcDbPolyline", (600.0, 0.0, 700.0, 50.0), 2, closed=False),
        contour("DIM", "AcDbPolyline", (800.0, 0.0, 900.0, 50.0), 2,
                layer=v2_dc.DIMENSION_LAYER),
        contour("LINE", "AcDbLine", (1000.0, 0.0, 1100.0, 50.0), 2),
    ], ["A1"], [2], {}))

    plain_cases.append(("t_plain_whole_numbers", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 30.4, 19.6), 2),
        contour("R2", "AcDbPolyline", (100.0, 0.0, 129.5, 20.4), 2),
    ], [], [2], {}))

    for d in (0, 1, 2, 3):
        plain_cases.append(("t_decimals_%d" % d, [
            contour("D1", "AcDbPolyline", (0.0, 0.0, 30.4, 19.6), 2),
        ], [], [2], {"decimals": d}))

    plain_cases.append(("t_offset_10", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
    ], [], [2], {"offset": 10}))
    plain_cases.append(("t_offset_20", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
    ], [], [2], {"offset": 20}))
    plain_cases.append(("t_offset_cap_and_bad", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
        contour("R2", "AcDbPolyline", (80.0, 0.0, 120.0, 10.0), 2),
    ], [], [2], {"offset": 5000.0}))
    plain_cases.append(("t_offset_neg", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
    ], [], [2], {"offset": -5.0}))

    plain_cases.append(("t_invalid_and_unselected", [
        contour("GOOD", "AcDbPolyline", (0.0, 0.0, 10.0, 20.0), 7),
        contour("OTHER", "AcDbPolyline", (20.0, 0.0, 30.0, 20.0), 8),
        contour("BADBOX", "AcDbPolyline", (40.0, 0.0, 40.0, 20.0), 7),
        contour("NOBOX", "AcDbPolyline", None, 7),
        contour("   ", "AcDbPolyline", (0.0, 0.0, 10.0, 10.0), 7),
    ], ["GOOD"], [], {}))

    plain_cases.append(("t_no_color_match_selected", [
        contour("X1", "AcDbPolyline", (0.0, 0.0, 10.0, 20.0), 7),
    ], ["MISSING"], [], {}))

    plain_cases.append(("t_no_matching_closed", [
        contour("X1", "AcDbPolyline", (0.0, 0.0, 10.0, 20.0), 7),
    ], [], [3], {}))

    plain_cases.append(("t_invalid_style_fallback", [
        contour("F1", "AcDbPolyline", (0.0, 0.0, 40.0, 20.0), 2),
    ], [], [2], {"color": "bad", "text_height": "bad", "arrow_size": None}))

    plain_cases.append(("t_custom_layer_and_style", [
        contour("F1", "AcDbPolyline", (0.0, 0.0, 40.0, 20.0), 2, layer="CUSTOM_DIM"),
        contour("F2", "AcDbPolyline", (60.0, 0.0, 100.0, 20.0), 2, layer="0"),
    ], [], [2], {
        "dimension_layer": "CUSTOM_DIM",
        "color": 4,
        "text_height": 8.0,
        "arrow_size": 1.5,
        "extension_offset": 0.5,
        "extension_length": 1.2,
        "text_gap": 0.8,
        "offset": 15.0,
        "decimals": 2,
    }))

    plain_cases.append(("t_mirrored_circle_ocs_p10", [
        contour("C_MIRR", "AcDbCircle", (100.0, 50.0, 140.0, 90.0), 2,
                radius=20.0, center=(-120.0, 70.0)),
        contour("C_OK", "AcDbCircle", (200.0, 50.0, 240.0, 90.0), 2,
                radius=20.0, center=(220.2, 70.1)),
        contour("C_NORAD", "AcDbCircle", (300.0, 50.0, 340.0, 90.0), 2,
                radius=-5.0, center=None),
    ], [], [2], {"decimals": 1}))

    # --- Multi-row alignment + corridor blocking + circles don't skew baselines ---
    plain_cases.append(("t_row_baseline_basic", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 40.0, 20.0), 2),
        contour("R2", "AcDbPolyline", (60.0, 0.0, 108.4, 20.0), 2),
        contour("R3", "AcDbPolyline", (0.0, 80.0, 50.0, 100.0), 2),
    ], [], [2], {}))

    plain_cases.append(("t_row_baseline_corridor_blocked", [
        contour("A", "AcDbPolyline", (0.0, 0.0, 40.0, 20.0), 2),
        contour("B", "AcDbPolyline", (60.0, 0.0, 100.0, 20.3), 2),
        # Blocker sits right above A inside [20, 25] corridor
        contour("BLK", "AcDbPolyline", (10.0, 21.0, 30.0, 24.0), 2),
        # Circle near row should not skew baseline
        contour("CIR", "AcDbCircle", (120.0, 0.0, 160.0, 40.0), 2,
                radius=20.0, center=(140.0, 20.0)),
        # Tall item sharing bottom edge
        contour("TALL", "AcDbPolyline", (180.0, 0.0, 220.0, 20.4), 2),
        # Another item sharing top edge with minor difference
        contour("R4", "AcDbPolyline", (240.0, 0.0, 280.0, 20.1), 2),
    ], [], [2], {"offset": 10.0, "row_tolerance": 0.03}))

    plain_cases.append(("t_row_baseline_prev_blocked", [
        contour("P1", "AcDbPolyline", (0.0, 0.0, 50.0, 20.0), 2),
        contour("P2", "AcDbPolyline", (80.0, 0.0, 130.0, 20.35), 2),
        # Blocker right above P1 at y in [30.1, 32] so P2 trying to raise baseline to 30.35 blocks P1
        contour("BLK2", "AcDbPolyline", (10.0, 30.1, 40.0, 32.0), 2),
    ], [], [2], {"offset": 10.0, "row_tolerance": 0.03}))

    plain_cases.append(("t_row_baseline_bottom_align", [
        contour("B1", "AcDbPolyline", (0.0, 0.0, 50.0, 100.0), 2),
        contour("B2", "AcDbPolyline", (70.0, 0.5, 120.0, 102.0), 2),
        contour("B3", "AcDbPolyline", (140.0, 0.0, 190.0, 99.0), 2),
        contour("B4", "AcDbPolyline", (0.0, 200.0, 50.0, 250.0), 2),
    ], [], [2], {"offset": 15.0, "row_tolerance": 0.02}))

    # --- Real drawing contours from PureCS fixture ---
    real_rows = load_real_contours()
    if real_rows:
        plain_cases.append(("real_dwg_color1", real_rows, [], [1], {"decimals": 1, "offset": 25.0}))
        plain_cases.append(("real_dwg_all_closed", real_rows, [], [], {"decimals": 2, "offset": 30.0}))

    # --- Cutline cases ---
    cutline_cases.append(("cl_segments_decimals_1", [
        contour("A1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
        contour("A2", "AcDbPolyline", (100.0, 0.0, 130.5, 10.25), 2),
    ], [
        {"h": "C1", "type": "LINE", "eff": 1, "closed": False,
         "pts": [(30.0, 0.0), (30.0, 10.0)], "bul": [0.0, 0.0]},
    ], [], [2], {"decimals": 1}, {"handle": "C1", "eff": 1}))

    cutline_cases.append(("cl_vertical_color_filter", [
        contour("A1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
    ], [
        {"h": "C1", "type": "LINE", "eff": 1, "closed": False,
         "pts": [(30.0, 0.0), (30.0, 10.0)], "bul": [0.0, 0.0]},
        {"h": "C2", "type": "LINE", "eff": 3, "closed": False,
         "pts": [(45.0, 0.0), (45.0, 10.0)], "bul": [0.0, 0.0]},
    ], [], [2], {}, {"handle": "C1", "eff": 1}))

    cutline_cases.append(("cl_zero_area_closed_poly", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
    ], [
        {"h": "C1", "type": "LWPOLYLINE", "eff": 1, "closed": True,
         "pts": [(30.0, 0.0), (30.0, 5.0), (30.0, 5.0), (30.0, 10.0)],
         "bul": [0.0, 0.0, 0.0, 0.0]},
    ], [], [2], {}, {"handle": "C1", "eff": 1}))

    cutline_cases.append(("cl_fallback_shapes_and_circle", [
        contour("A1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
        contour("A2", "AcDbPolyline", (100.0, 0.0, 160.0, 10.0), 2),
        contour("C1", "AcDbCircle", (200.0, 0.0, 240.0, 40.0), 2,
                radius=20.0, center=(220.0, 20.0)),
    ], [
        {"h": "CUT", "type": "LINE", "eff": 1, "closed": False,
         "pts": [(30.0, 0.0), (30.0, 10.0)], "bul": [0.0, 0.0]},
    ], [], [2], {}, {"handle": "CUT", "eff": 1}))

    cutline_cases.append(("cl_circle_hit_by_cut_skipped", [
        contour("C1", "AcDbCircle", (0.0, 0.0, 40.0, 40.0), 2,
                radius=20.0, center=(20.0, 20.0)),
    ], [
        {"h": "CUT", "type": "LINE", "eff": 1, "closed": False,
         "pts": [(20.0, 0.0), (20.0, 40.0)], "bul": [0.0, 0.0]},
    ], [], [2], {}, {"handle": "CUT", "eff": 1}))

    cutline_cases.append(("cl_missing_ref", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
    ], [
        {"h": "C1", "type": "LINE", "eff": 1, "closed": False,
         "pts": [(30.0, 0.0), (30.0, 10.0)], "bul": [0.0, 0.0]},
    ], [], [2], {}, {"handle": "ZZ"}))

    cutline_cases.append(("cl_diagonal_ref_rejected", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
    ], [
        {"h": "C1", "type": "LINE", "eff": 1, "closed": False,
         "pts": [(0.0, 0.0), (30.0, 30.0)], "bul": [0.0, 0.0]},
    ], [], [2], {}, {"handle": "C1", "eff": 1}))

    cutline_cases.append(("cl_invalid_ref_color", [
        contour("R1", "AcDbPolyline", (0.0, 0.0, 60.0, 10.0), 2),
    ], [
        {"h": "C1", "type": "LINE", "eff": 0, "closed": False,
         "pts": [(30.0, 0.0), (30.0, 10.0)], "bul": [0.0, 0.0]},
    ], [], [2], {}, {"handle": "C1", "eff": 0}))

    cutline_cases.append(("cl_horizontal_stagger_lwing_merge", [
        contour("H1", "AcDbPolyline", (0.0, 0.0, 100.0, 120.0), 2),
        contour("H2", "AcDbPolyline", (200.0, 0.0, 300.0, 120.0), 2),
    ], [
        # Split collinear horizontal cut across H1 (should merge into one cut at y=20.05)
        {"h": "HC1", "type": "LINE", "eff": 4, "closed": False,
         "pts": [(0.0, 20.0), (50.0, 20.0)], "bul": [0.0, 0.0]},
        {"h": "HC2", "type": "LINE", "eff": 4, "closed": False,
         "pts": [(50.5, 20.1), (100.0, 20.1)], "bul": [0.0, 0.0]},
        # Disjoint cut at same y on H2 (should NOT drift H1's coord!)
        {"h": "HC3", "type": "LINE", "eff": 4, "closed": False,
         "pts": [(200.0, 20.4), (300.0, 20.4)], "bul": [0.0, 0.0]},
        # Closely spaced cuts to trigger multi-tier text staggering
        {"h": "HC4", "type": "LINE", "eff": 4, "closed": False,
         "pts": [(0.0, 24.0), (100.0, 24.0)], "bul": [0.0, 0.0]},
        {"h": "HC5", "type": "LINE", "eff": 4, "closed": False,
         "pts": [(0.0, 28.0), (100.0, 28.0)], "bul": [0.0, 0.0]},
        {"h": "HC6", "type": "LINE", "eff": 4, "closed": False,
         "pts": [(0.0, 32.0), (100.0, 32.0)], "bul": [0.0, 0.0]},
        # L-wing partial cut entering from left edge
        {"h": "HC7", "type": "LINE", "eff": 4, "closed": False,
         "pts": [(-2.0, 80.0), (30.0, 80.0)], "bul": [0.0, 0.0]},
        # Tilted (~0.3 deg) horizontal line within 0.009 tolerance
        {"h": "HC8", "type": "LINE", "eff": 4, "closed": False,
         "pts": [(0.0, 100.0), (100.0, 100.5)], "bul": [0.0, 0.0]},
        # Bulged arc line (must be ignored)
        {"h": "HC9", "type": "LWPOLYLINE", "eff": 4, "closed": False,
         "pts": [(0.0, 60.0), (100.0, 60.0)], "bul": [0.25, 0.0]},
        # Folded multi-point open line (backtracking -> rejected)
        {"h": "HC10", "type": "LWPOLYLINE", "eff": 4, "closed": False,
         "pts": [(0.0, 50.0), (80.0, 50.0), (40.0, 50.0), (100.0, 50.0)],
         "bul": [0.0, 0.0, 0.0, 0.0]},
    ], [], [2], {"text_height": 10.0, "offset": 15.0, "decimals": 2},
       {"handle": "HC1", "eff": 4}))

    cutline_cases.append(("cl_vertical_stagger_lwing_bul_empty", [
        contour("V1", "AcDbPolyline", (0.0, 0.0, 100.0, 80.0), 2),
    ], [
        {"h": "VC1", "type": "LINE", "eff": 6, "closed": False,
         "pts": [(10.0, 0.0), (10.0, 80.0)], "bul": ["", ""]},
        {"h": "VC2", "type": "LINE", "eff": 6, "closed": False,
         "pts": [(15.0, 0.0), (15.0, 80.0)], "bul": [0.0, 0.0]},
        {"h": "VC3", "type": "LINE", "eff": 6, "closed": False,
         "pts": [(20.0, 0.0), (20.0, 80.0)], "bul": [0.0, 0.0]},
        # L-wing cut entering from top edge
        {"h": "VC4", "type": "LINE", "eff": 6, "closed": False,
         "pts": [(60.0, 82.0), (60.0, 50.0)], "bul": [0.0, 0.0]},
        # Non-zero-area closed polyline (must be rejected)
        {"h": "VC5", "type": "LWPOLYLINE", "eff": 6, "closed": True,
         "pts": [(40.0, 0.0), (40.5, 40.0), (40.0, 80.0), (39.5, 40.0)],
         "bul": [0.0, 0.0, 0.0, 0.0]},
    ], [], [2], {"text_height": 12.0, "offset": 20.0, "decimals": 1},
       {"handle": "VC1", "eff": 6}))

    cutline_cases.append(("cl_selected_handles_auto_color", [
        contour("S1", "AcDbPolyline", (0.0, 0.0, 60.0, 20.0), 5),
        contour("S2", "AcDbPolyline", (80.0, 0.0, 140.0, 20.0), 5),
        contour("S3", "AcDbPolyline", (160.0, 0.0, 220.0, 20.0), 1),
    ], [
        {"h": "CUT", "type": "LINE", "eff": 1, "closed": False,
         "pts": [(25.0, 0.0), (25.0, 20.0)], "bul": [0.0, 0.0]},
    ], ["s1"], [], {"decimals": 0}, {"handle": "CUT", "eff": 1}))

    cutline_cases.append(("cl_selected_no_match", [
        contour("S1", "AcDbPolyline", (0.0, 0.0, 60.0, 20.0), 5),
    ], [
        {"h": "CUT", "type": "LINE", "eff": 1, "closed": False,
         "pts": [(25.0, 0.0), (25.0, 20.0)], "bul": [0.0, 0.0]},
    ], ["MISSING"], [], {}, {"handle": "CUT", "eff": 1}))

    return round_cases, style_cases, plain_cases, cutline_cases


def write_input(path, round_cases, style_cases, plain_cases, cutline_cases):
    lines = []
    for name, val, dec in round_cases:
        lines.append("ROUND\t%s\t%s\t%s" % (name, enc_obj(val), enc_obj(dec)))
    for name, opts in style_cases:
        lines.append("STYLE\t%s\t%s" % (name, "\t".join(enc_opts(opts))))

    def dump_plan(tag, name, contours, cut_lines, selected, colors, opts, ref):
        sel_tok = "|".join(enc_str(s) for s in (selected or []))
        col_tok = "|".join(str(int(c)) for c in (colors or []))
        has_ref = "1" if ref is not None else "0"
        ref_h = enc_str(ref.get("handle") if ref else "")
        ref_e = enc_obj(ref.get("eff") if ref else None)
        head = [
            tag, name, str(len(contours)), str(len(cut_lines)),
            sel_tok, col_tok, has_ref, ref_h, ref_e,
        ] + enc_opts(opts)
        lines.append("\t".join(head))
        for r in contours:
            ll = r.get("ll")
            ur = r.get("ur")
            p10 = r.get("p10")
            lines.append("\t".join([
                "C",
                enc_str(r.get("handle")),
                enc_str(r.get("etype")),
                enc_str(r.get("layer")),
                enc_obj(r.get("color")),
                enc_obj(r.get("effective_color")),
                "1" if r.get("closed") else "0",
                "1" if ll else "0",
                enc_obj(ll[0]) if ll else "N:",
                enc_obj(ll[1]) if ll else "N:",
                "1" if ur else "0",
                enc_obj(ur[0]) if ur else "N:",
                enc_obj(ur[1]) if ur else "N:",
                enc_obj(r.get("radius")),
                "1" if p10 else "0",
                enc_obj(p10[0]) if p10 else "N:",
                enc_obj(p10[1]) if p10 else "N:",
            ]))
        for cl in cut_lines:
            pts = cl.get("pts") or []
            pt_toks = []
            for pt in pts:
                if pt is None:
                    pt_toks.append("N")
                else:
                    pt_toks.append(",".join(enc_obj(x) for x in pt))
            bul = cl.get("bul") or []
            bul_toks = [enc_obj(b) for b in bul]
            lines.append("\t".join([
                "L",
                enc_str(cl.get("h")),
                enc_str(cl.get("type")),
                enc_obj(cl.get("eff")),
                "1" if cl.get("closed") else "0",
                str(len(pts)),
                "|".join(pt_toks),
                "|".join(bul_toks),
            ]))

    for name, contours, selected, colors, opts in plain_cases:
        dump_plan("PLAIN", name, contours, [], selected, colors, opts, None)
    for name, contours, cut_lines, selected, colors, opts, ref in cutline_cases:
        dump_plan("CUTLINE", name, contours, cut_lines, selected, colors, opts, ref)

    f = open(path, "wb")
    try:
        f.write(("\n".join(lines) + "\n").encode("utf-8"))
    finally:
        f.close()


def parse_output(path):
    rounds = {}
    styles = {}
    plans = {}
    f = open(path, "r", encoding="utf-8")
    try:
        raw_lines = [l.rstrip("\r\n") for l in f if l.strip()]
    finally:
        f.close()
    idx = 0
    while idx < len(raw_lines):
        p = raw_lines[idx].split("\t")
        idx += 1
        tag = p[0]
        if tag == "ROUND":
            rounds[p[1]] = dec_str(p[2])
        elif tag == "STYLE":
            styles[p[1]] = {
                "color": int(p[2]),
                "decimals": int(p[3]),
                "text_height": float(p[4]),
                "arrow_size": float(p[5]),
                "extension_offset": float(p[6]),
                "extension_length": float(p[7]),
                "text_gap": float(p[8]),
            }
        elif tag == "PLAN":
            ptag = p[1]
            name = p[2]
            n_items = int(p[19])
            n_skip = int(p[20])
            n_prob = int(p[21])
            plan = {
                "mode": dec_str(p[3]),
                "layer": dec_str(p[4]),
                "matched_count": int(p[5]),
                "segmented_count": None if p[6] == "N" else int(p[6]),
                "fallback_count": None if p[7] == "N" else int(p[7]),
                "cut_reference": None if p[8] == "N" else dec_str(p[8]),
                "cut_axis": None if p[9] == "N" else dec_str(p[9]),
                "selected_handles": [dec_str(s) for s in p[10].split("|")] if p[10] else [],
                "baseline_colors": [int(c) for c in p[11].split("|")] if p[11] else [],
                "style": {
                    "color": int(p[12]),
                    "decimals": int(p[13]),
                    "text_height": float(p[14]),
                    "arrow_size": float(p[15]),
                    "extension_offset": float(p[16]),
                    "extension_length": float(p[17]),
                    "text_gap": float(p[18]),
                },
                "items": [],
                "skipped": [],
                "problems": [],
            }
            for _ in range(n_items):
                ip = raw_lines[idx].split("\t")
                idx += 1
                n_dims = int(ip[15])
                it = {
                    "handle": dec_str(ip[1]),
                    "kind": dec_str(ip[2]),
                    "center": tuple(float(v) for v in ip[3].split(",")),
                    "radius": None if ip[4] == "N" else float(ip[4]),
                    "diameter": None if ip[5] == "N" else float(ip[5]),
                    "bbox": (float(ip[6]), float(ip[7]), float(ip[8]), float(ip[9])),
                    "offset": float(ip[10]),
                    "width": float(ip[11]),
                    "height": float(ip[12]),
                    "cut_count": None if ip[13] == "N" else int(ip[13]),
                    "dimension_mode": None if ip[14] == "N" else dec_str(ip[14]),
                    "dimensions": [],
                }
                for _ in range(n_dims):
                    dp = raw_lines[idx].split("\t")
                    idx += 1
                    dim = {
                        "kind": dec_str(dp[1]),
                        "text": dec_str(dp[2]),
                        "display_text": dec_str(dp[3]),
                        "p1": tuple(float(v) for v in dp[4].split(",")),
                        "p2": tuple(float(v) for v in dp[5].split(",")),
                        "leader": None if dp[6] == "N" else float(dp[6]),
                        "location": None if dp[7] == "N" else tuple(float(v) for v in dp[7].split(",")),
                        "text_location": None if dp[8] == "N" else tuple(float(v) for v in dp[8].split(",")),
                        "text_clearance": None if dp[9] == "N" else float(dp[9]),
                        "rotation": None if dp[10] == "N" else float(dp[10]),
                    }
                    it["dimensions"].append(dim)
                plan["items"].append(it)
            for _ in range(n_skip):
                sp = raw_lines[idx].split("\t")
                idx += 1
                plan["skipped"].append({
                    "handle": dec_str(sp[1]),
                    "reason": dec_str(sp[2]),
                })
            for _ in range(n_prob):
                prp = raw_lines[idx].split("\t")
                idx += 1
                plan["problems"].append(dec_str(prp[1]))
            plans[(ptag, name)] = plan
        else:
            raise ValueError("Unknown output tag: %s" % tag)
    return rounds, styles, plans


def close_num(a, b, tol=1.0e-6):
    if a is None or b is None:
        return a is b
    return abs(a - b) <= tol


def close_pt(a, b, tol=1.0e-6):
    if a is None or b is None:
        return a is b
    return len(a) == len(b) and all(abs(x - y) <= tol for x, y in zip(a, b))


def compare_style(label, py_st, cs_st, failures):
    for k in ("color", "decimals"):
        if py_st[k] != cs_st[k]:
            failures.append("%s style.%s: py=%r cs=%r" % (label, k, py_st[k], cs_st[k]))
    for k in ("text_height", "arrow_size", "extension_offset", "extension_length", "text_gap"):
        if not close_num(py_st[k], cs_st[k]):
            failures.append("%s style.%s: py=%r cs=%r" % (label, k, py_st[k], cs_st[k]))


def compare_plan(label, py_plan, cs_plan, failures):
    for k in ("mode", "layer", "matched_count", "selected_handles", "baseline_colors"):
        if py_plan[k] != cs_plan[k]:
            failures.append("%s %s: py=%r cs=%r" % (label, k, py_plan[k], cs_plan[k]))
    for k in ("segmented_count", "fallback_count", "cut_reference", "cut_axis"):
        if py_plan.get(k) != cs_plan.get(k):
            failures.append("%s %s: py=%r cs=%r" % (label, k, py_plan.get(k), cs_plan.get(k)))
    compare_style(label, py_plan["style"], cs_plan["style"], failures)
    if py_plan["skipped"] != cs_plan["skipped"]:
        failures.append("%s skipped: py=%r cs=%r" % (label, py_plan["skipped"], cs_plan["skipped"]))
    if py_plan["problems"] != cs_plan["problems"]:
        failures.append("%s problems: py=%r cs=%r" % (label, py_plan["problems"], cs_plan["problems"]))
    if len(py_plan["items"]) != len(cs_plan["items"]):
        failures.append("%s items len: py=%d cs=%d" % (label, len(py_plan["items"]), len(cs_plan["items"])))
        return
    for i, (pit, cit) in enumerate(zip(py_plan["items"], cs_plan["items"])):
        pfx = "%s item[%d](%s)" % (label, i, pit["handle"])
        for k in ("handle", "kind", "cut_count", "dimension_mode"):
            if pit.get(k) != cit.get(k):
                failures.append("%s %s: py=%r cs=%r" % (pfx, k, pit.get(k), cit.get(k)))
        if not close_pt(pit["center"], cit["center"]):
            failures.append("%s center: py=%r cs=%r" % (pfx, pit["center"], cit["center"]))
        if not close_pt(pit["bbox"], cit["bbox"]):
            failures.append("%s bbox: py=%r cs=%r" % (pfx, pit["bbox"], cit["bbox"]))
        for k in ("radius", "diameter", "offset", "width", "height"):
            if not close_num(pit.get(k), cit.get(k)):
                failures.append("%s %s: py=%r cs=%r" % (pfx, k, pit.get(k), cit.get(k)))
        if len(pit["dimensions"]) != len(cit["dimensions"]):
            failures.append("%s dims len: py=%d cs=%d" % (
                pfx, len(pit["dimensions"]), len(cit["dimensions"])))
            continue
        for j, (pd, cd) in enumerate(zip(pit["dimensions"], cit["dimensions"])):
            dpfx = "%s dim[%d]" % (pfx, j)
            for k in ("kind", "text", "display_text"):
                if pd[k] != cd[k]:
                    failures.append("%s %s: py=%r cs=%r" % (dpfx, k, pd[k], cd[k]))
            for k in ("p1", "p2", "location", "text_location"):
                if not close_pt(pd.get(k), cd.get(k)):
                    failures.append("%s %s: py=%r cs=%r" % (dpfx, k, pd.get(k), cd.get(k)))
            for k in ("leader", "text_clearance", "rotation"):
                if not close_num(pd.get(k), cd.get(k)):
                    failures.append("%s %s: py=%r cs=%r" % (dpfx, k, pd.get(k), cd.get(k)))


def main():
    exe_path = os.path.join(HERE, "_DimensionCompareRunner.tmp.exe")
    in_path = None
    out_path = None
    try:
        sources = [
            os.path.join(PURECS_ROOT, "src", "Contracts", "Defaults.cs"),
            os.path.join(PURECS_ROOT, "src", "Core", "Dimension", "DimensionCore.cs"),
            os.path.join(PURECS_ROOT, "src", "Core", "Dimension", "DimensionCore.Part2.cs"),
            os.path.join(HERE, "DimensionCompareRunner.cs"),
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

        round_cases, style_cases, plain_cases, cutline_cases = build_cases()
        fd, in_path = tempfile.mkstemp(prefix="dim_in_", suffix=".tsv")
        os.close(fd)
        fd, out_path = tempfile.mkstemp(prefix="dim_out_", suffix=".tsv")
        os.close(fd)

        write_input(in_path, round_cases, style_cases, plain_cases, cutline_cases)
        run_proc = subprocess.Popen(
            [exe_path, in_path, out_path],
            stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        r_out, r_err = run_proc.communicate()
        if run_proc.returncode != 0:
            print("Runner exit=%d" % run_proc.returncode)
            print("Runner stdout:", ascii(r_out.decode("gbk", "replace")))
            print("Runner stderr:", ascii(r_err.decode("gbk", "replace")))
            return 1

        cs_rounds, cs_styles, cs_plans = parse_output(out_path)
        failures = []
        passed = 0

        for name, val, dec in round_cases:
            py_res = v2_dc._rounded_text(val, dec)
            cs_res = cs_rounds.get(name)
            if py_res != cs_res:
                failures.append("ROUND %s: py=%r cs=%r" % (name, py_res, cs_res))
            else:
                passed += 1

        for name, opts in style_cases:
            py_res = v2_dc._style(opts)
            cs_res = cs_styles.get(name)
            f0 = len(failures)
            compare_style("STYLE %s" % name, py_res, cs_res, failures)
            if len(failures) == f0:
                passed += 1

        for name, contours, selected, colors, opts in plain_cases:
            py_plan = v2_dc.build_plan(contours, selected_handles=selected,
                                       baseline_colors=colors, options=opts)
            v2_dc.validate_plan(py_plan)
            f0 = len(failures)
            compare_plan("PLAIN %s" % name, py_plan, cs_plans[("PLAIN", name)], failures)
            if len(failures) == f0:
                passed += 1

        for name, contours, cut_lines, selected, colors, opts, ref in cutline_cases:
            py_plan = v2_dc.build_cutline_plan(
                contours, cut_lines, selected_handles=selected,
                baseline_colors=colors, options=opts, reference=ref)
            v2_dc.validate_plan(py_plan)
            f0 = len(failures)
            compare_plan("CUTLINE %s" % name, py_plan, cs_plans[("CUTLINE", name)], failures)
            if len(failures) == f0:
                passed += 1

        total = len(round_cases) + len(style_cases) + len(plain_cases) + len(cutline_cases)
        print("TOTAL=%d passed=%d failed=%d (round=%d style=%d plain=%d cutline=%d real_contours=%d)" % (
            total, passed, len(failures),
            len(round_cases), len(style_cases), len(plain_cases), len(cutline_cases),
            len(load_real_contours())))
        if failures:
            for msg in failures[:40]:
                print("FAIL: " + msg)
            return 1
        return 0
    finally:
        for p in (exe_path, in_path, out_path):
            if p and os.path.isfile(p):
                try:
                    os.remove(p)
                except OSError as exc:
                    print("Cleanup warning for %s: %s" % (p, exc))


if __name__ == "__main__":
    sys.exit(main())
