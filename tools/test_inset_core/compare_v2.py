# -*- coding: utf-8 -*-
"""Compile Inset*.cs with .NET 2.0 csc.exe (/warn:4 /warnaserror+) and run V2 parity tests.

Python 3.4.4 compatible.
"""
import base64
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
TOL = 1e-6

sys.path.insert(0, os.path.join(V2_ROOT, "src"))
import acut_geometry as v2_ag
import autoinset as v2_ai
import autoinset_cad as v2_cad
import autoinset_geometry as v2_geo
import autoinset_lisp as v2_lisp


def _rect_pts(x0, y0, x1, y1):
    return [[float(x0), float(y0)], [float(x1), float(y0)],
            [float(x1), float(y1)], [float(x0), float(y1)]]


def _rect_obj(h, x0, y0, x1, y1, area=None, eff=7, tc=0, layflag=0, layer="0", bulges=None):
    pts = _rect_pts(x0, y0, x1, y1)
    bl = list(bulges) if bulges is not None else [0.0, 0.0, 0.0, 0.0]
    w = float(x1) - float(x0)
    ht = float(y1) - float(y0)
    a = float(area) if area is not None else abs(w * ht)
    return {
        "h": h, "ty": "P", "raw": eff, "eff": eff, "tc": tc,
        "layflag": layflag, "layer": layer,
        "pts": pts, "bl": bl,
        "bb": [float(min(x0, x1)), float(min(y0, y1)), float(max(x0, x1)), float(max(y0, y1))],
        "area": a,
        "cen": [(x0 + x1) * 0.5, (y0 + y1) * 0.5],
    }


def _poly_obj(h, pts, bl=None, area=None, eff=7, tc=0, layflag=0, layer="0", include_bb=True):
    b_list = list(bl) if bl is not None else [0.0] * len(pts)
    p_list = [[float(p[0]), float(p[1])] for p in pts]
    xs = [p[0] for p in p_list]
    ys = [p[1] for p in p_list]
    bb = [min(xs), min(ys), max(xs), max(ys)] if p_list else [0.0, 0.0, 0.0, 0.0]
    a = float(area) if area is not None else (abs(v2_ag.area_exact([tuple(p) for p in p_list], b_list)) if len(p_list) >= 2 else 0.0)
    d = {
        "h": h, "ty": "P", "raw": eff, "eff": eff, "tc": tc,
        "layflag": layflag, "layer": layer,
        "pts": p_list, "bl": b_list,
        "area": a,
        "cen": [(bb[0] + bb[2]) * 0.5, (bb[1] + bb[3]) * 0.5],
    }
    if include_bb:
        d["bb"] = bb
    return d


def _circle_obj(h, cx, cy, r, eff=7, tc=0, layflag=0, layer="0", include_bb=True):
    cx, cy, r = float(cx), float(cy), float(r)
    d = {
        "h": h, "ty": "C", "raw": eff, "eff": eff, "tc": tc,
        "layflag": layflag, "layer": layer,
        "cx": cx, "cy": cy, "r": r,
        "pts": None, "bl": None,
        "area": math.pi * r * r,
        "cen": [cx, cy],
    }
    if include_bb:
        d["bb"] = [cx - r, cy - r, cx + r, cy + r]
    return d


def _to_v2_obj(d):
    o = dict(d)
    if o.get("pts") is not None:
        o["pts"] = [tuple(p) for p in o["pts"]]
    if o.get("bl") is not None:
        o["bl"] = list(o["bl"])
    if o.get("bb") is not None:
        o["bb"] = tuple(o["bb"])
    if o.get("cen") is not None:
        o["cen"] = tuple(o["cen"])
    return o


def _float_close(a, b, tol=TOL):
    return abs(float(a) - float(b)) <= tol


def _list_close(a, b, tol=TOL):
    if len(a) != len(b):
        return False
    for x, y in zip(a, b):
        if abs(float(x) - float(y)) > tol:
            return False
    return True


def _pts_close(a, b, tol=TOL):
    if len(a) != len(b):
        return False
    for p, q in zip(a, b):
        if abs(float(p[0]) - float(q[0])) > tol or abs(float(p[1]) - float(q[1])) > tol:
            return False
    return True


def _load_real_contours():
    tsv_path = os.path.join(PURECS_ROOT, "tools", "test_align_part1", "fixtures", "contours.tsv")
    if not os.path.exists(tsv_path):
        return []
    objs = []
    with open(tsv_path, "rb") as f:
        raw = f.read().decode("utf-8")
    for line in raw.splitlines():
        if not line.strip():
            continue
        cols = line.split("\t")
        if len(cols) < 16:
            continue
        h = base64.b64decode(cols[1][1:].encode("ascii")).decode("utf-8")
        etype = base64.b64decode(cols[2][1:].encode("ascii")).decode("utf-8")
        layer = base64.b64decode(cols[3][1:].encode("ascii")).decode("utf-8")
        eff = int(cols[5])
        area = float(cols[8])
        if etype == "AcDbCircle":
            r = float(cols[10])
            c_xy = cols[11].split(",")
            cx, cy = float(c_xy[0]), float(c_xy[1])
            objs.append(_circle_obj(h, cx, cy, r, eff=eff, layer=layer))
        else:
            if len(cols) < 16:
                continue
            bul_str = cols[14]
            pts_str = cols[15]
            bul = [float(x) for x in bul_str.split(";") if x != ""]
            pts = []
            for ps in pts_str.split(";"):
                if not ps:
                    continue
                xy = ps.split(",")
                pts.append([float(xy[0]), float(xy[1])])
            if len(pts) >= 3 and len(bul) == len(pts):
                objs.append(_poly_obj(h, pts, bl=bul, area=area, eff=eff, layer=layer))
    print("Loaded real contours from contours.tsv: %d" % len(objs))
    if len(objs) == 0:
        raise RuntimeError("Failed to load real contours from contours.tsv")
    return objs


def _make_ellipse_obj(h, rx, ry, n=64):
    pts = [[rx * math.cos(2.0 * math.pi * i / float(n)),
            ry * math.sin(2.0 * math.pi * i / float(n))] for i in range(n)]
    return _poly_obj(h, pts, bl=[0.0] * n, area=math.pi * rx * ry, eff=7)


def _make_frame_cases():
    cases = []
    # Standard rect
    cases.append({"name": "rect_4pt", "obj": _rect_obj("R1", 0, 0, 100, 50)})
    # Rect with slight bulge <= 0.02 vs > 0.02
    cases.append({"name": "rect_tiny_bulge", "obj": _rect_obj("R2", 0, 0, 100, 50, bulges=[0.02, 0, 0, 0])})
    cases.append({"name": "rect_curved_edge", "obj": _rect_obj("R3", 0, 0, 100, 50, bulges=[0.021, 0, 0, 0])})
    # 4-pt area ratios around 0.92
    cases.append({"name": "rect_4pt_092", "obj": _rect_obj("R4", 0, 0, 100, 100, area=9200.0)})
    cases.append({"name": "rect_4pt_0919", "obj": _rect_obj("R5", 0, 0, 100, 100, area=9190.0)})
    # 6-pt and 8-pt and 9-pt area ratios around 0.96
    p6 = [[0, 0], [50, 0], [100, 0], [100, 100], [50, 100], [0, 100]]
    cases.append({"name": "rect_6pt_096", "obj": _poly_obj("R6", p6, area=9600.0)})
    cases.append({"name": "rect_6pt_0959", "obj": _poly_obj("R7", p6, area=9590.0)})
    p8 = [[0, 0], [30, 0], [70, 0], [100, 0], [100, 100], [70, 100], [30, 100], [0, 100]]
    cases.append({"name": "rect_8pt_096", "obj": _poly_obj("R8", p8, area=9600.0)})
    p9 = list(p8) + [[0, 50]]
    cases.append({"name": "rect_9pt_100", "obj": _poly_obj("R9", p9, area=10000.0)})
    # Big frames
    cases.append({"name": "big_frame_4pt_exact", "obj": _rect_obj("F1", 0, 0, 10000, 10000, area=1.0e8)})
    cases.append({"name": "big_frame_below", "obj": _rect_obj("F2", 0, 0, 10000, 10000, area=9.99e7)})
    p6_big = [[0, 0], [5000, 0], [10000, 0], [10000, 10000], [5000, 10000], [0, 10000]]
    cases.append({"name": "big_frame_6pt_098", "obj": _poly_obj("F3", p6_big, area=0.98e8 + 2.0e6)})
    cases.append({"name": "big_frame_6pt_0979", "obj": _poly_obj("F4", p6_big, area=0.979e8 + 2.1e6, include_bb=True)})
    cases[-1]["obj"]["area"] = 1.0e8
    cases[-1]["obj"]["bb"] = [0.0, 0.0, 10200.0, 10200.0]
    cases.append({"name": "big_frame_6pt_no_bb", "obj": _poly_obj("F5", p6_big, area=1.5e8, include_bb=False)})
    cases.append({"name": "big_frame_7pt", "obj": _poly_obj("F6", p6_big + [[0, 5000]], area=1.5e8)})
    # Circle and no-bb bbox fallback
    cases.append({"name": "circle_no_bb", "obj": _circle_obj("C1", 10, 20, 5, include_bb=False)})
    cases.append({"name": "poly_no_bb", "obj": _poly_obj("P0", [[1, 2], [5, 3], [3, 9]], include_bb=False)})
    cases.append({"name": "poly_empty_no_bb", "obj": _poly_obj("PE", [], include_bb=False)})
    return cases


def _make_box_cases():
    return [
        {"name": "strict_inside", "a": [0, 0, 100, 100], "b": [10, 10, 90, 90]},
        {"name": "exact_eps", "a": [0, 0, 100, 100], "b": [-0.0009, -0.0009, 100.0009, 100.0009]},
        {"name": "outside_eps", "a": [0, 0, 100, 100], "b": [-0.0011, 0, 100, 100]},
        {"name": "partial", "a": [0, 0, 100, 100], "b": [50, 50, 120, 80]},
    ]


def _make_winding_cases():
    cases = []
    # V2 test_autoinset_point_winding_large_coords
    ox, oy = 1.0e8, -1.0e8
    cases.append({
        "name": "large_coords_rect",
        "obj": _rect_obj("LG", ox, oy, ox + 100.0, oy + 60.0),
        "pts": [[ox + 50.0, oy + 30.0], [ox + 150.0, oy + 30.0], [ox + 50.0, oy], [ox, oy]],
    })
    # Circle
    cases.append({
        "name": "circle",
        "obj": _circle_obj("C1", 10.0, -5.0, 20.0),
        "pts": [[10.0, -5.0], [30.0, -5.0], [30.00005, -5.0], [30.01, -5.0], [10.0, 15.0]],
    })
    # Degenerate 1-pt polygon ("B" kind)
    cases.append({
        "name": "degenerate_B",
        "obj": _poly_obj("B1", [[10.0, 20.0]], area=0.0, include_bb=True),
        "pts": [[10.0, 20.0], [11.0, 20.0]],
    })
    # Stadium / arc-bulge contour (semicircle ends)
    cases.append({
        "name": "stadium_arcs",
        "obj": _poly_obj("ST", [[0, 0], [100, 0], [100, 40], [0, 40]], bl=[0.0, 1.0, 0.0, 1.0]),
        "pts": [[50, 20], [119.5, 20], [120.0, 20], [121.0, 20], [-19.5, 20], [-21.0, 20], [50, 0]],
    })
    # Negative bulge (concave scallop)
    cases.append({
        "name": "concave_neg_bulge",
        "obj": _poly_obj("NC", [[0, 0], [100, 0], [100, 100], [0, 100]], bl=[0.0, -0.5, 0.0, 0.0]),
        "pts": [[50, 50], [90, 50], [99, 50], [80, 10], [80, 90]],
    })
    # Tiny bulge 1e-8 and major arc > 1
    cases.append({
        "name": "tiny_bulge_1e8",
        "obj": _poly_obj("TB", [[0, 0], [100, 0], [100, 100], [0, 100]], bl=[1e-8, 0.0, -1e-11, 0.0]),
        "pts": [[50, 50], [50, 0], [50, -0.0001], [50, 0.0001]],
    })
    cases.append({
        "name": "major_arc",
        "obj": _poly_obj("MA", [[0, 0], [20, 0], [10, 40]], bl=[-1.8, 0.0, 0.0]),
        "pts": [[10, 10], [10, -10], [10, -20], [10, -40], [10, 35]],
    })
    # Real contours with sample points around bbox
    real_objs = _load_real_contours()
    rng = random.Random(2026)
    for ro in real_objs[:12]:
        if ro["ty"] != "P":
            continue
        bb = ro["bb"]
        w = max(1.0, bb[2] - bb[0])
        h = max(1.0, bb[3] - bb[1])
        pts = [
            [(bb[0] + bb[2]) * 0.5, (bb[1] + bb[3]) * 0.5],
            [bb[0] - 0.1 * w, bb[1] - 0.1 * h],
            [bb[2] + 0.1 * w, bb[3] + 0.1 * h],
        ]
        for _ in range(8):
            pts.append([rng.uniform(bb[0] - 0.05 * w, bb[2] + 0.05 * w),
                        rng.uniform(bb[1] - 0.05 * h, bb[3] + 0.05 * h)])
        cases.append({"name": "real_" + ro["h"], "obj": ro, "pts": pts})
    return cases


def _make_outline_cases():
    return [
        {"name": "circle_16", "obj": _circle_obj("C1", 10, 20, 50), "n": 16},
        {"name": "circle_8", "obj": _circle_obj("C2", -5, 3, 12.5), "n": 8},
        {"name": "poly_arc", "obj": _poly_obj("P1", [[0, 0], [100, 0], [100, 40], [0, 40]], bl=[0.0, 1.0, 0.0, 1.0])},
        {"name": "poly_empty", "obj": _poly_obj("PE", [], bl=[])},
    ]


def _make_all_inside_cases():
    return [
        {"name": "rect_in_rect", "inner": _rect_obj("I", 10, 10, 90, 90), "outer": _rect_obj("O", 0, 0, 100, 100)},
        {"name": "rect_shared_edge", "inner": _rect_obj("I", 0, 10, 50, 90), "outer": _rect_obj("O", 0, 0, 100, 100)},
        {"name": "rect_outside", "inner": _rect_obj("I", 110, 10, 150, 50), "outer": _rect_obj("O", 0, 0, 100, 100)},
        {"name": "circle_in_circle", "inner": _circle_obj("IC", 50, 50, 10), "outer": _circle_obj("OC", 50, 50, 50)},
        {"name": "circle_in_stadium", "inner": _circle_obj("IC2", 110, 20, 5),
         "outer": _poly_obj("ST", [[0, 0], [100, 0], [100, 40], [0, 40]], bl=[0, 1, 0, 1])},
        {"name": "circle_out_stadium", "inner": _circle_obj("IC3", 125, 20, 5),
         "outer": _poly_obj("ST", [[0, 0], [100, 0], [100, 40], [0, 40]], bl=[0, 1, 0, 1])},
        {"name": "identical_rects", "inner": _rect_obj("I", 0, 0, 100, 100), "outer": _rect_obj("O", 0, 0, 100, 100)},
    ]


def _make_iter_pt_cases():
    return [
        {"name": "circle", "obj": _circle_obj("C", 1, 2, 10)},
        {"name": "rect", "obj": _rect_obj("R", 0, 0, 100, 50)},
        {"name": "poly_arc_5", "obj": _poly_obj("P5", [[0, 0], [10, 0], [15, 5], [10, 10], [0, 10]], bl=[0.2, 0.0, -0.3, 0.0, 1.0])},
        {"name": "poly_1pt", "obj": _poly_obj("P1", [[5, 6]])},
    ]


def _make_scene_cases():
    cases = []

    # 1. V2 test_autoinset_build_pieces_y_bucket_equivalence
    objs1 = []
    idx = 0
    for row in range(20):
        y0 = row * 120.0
        objs1.append(_rect_obj("R%d" % idx, 0.0, y0, 300.0, y0 + 100.0)); idx += 1
        objs1.append(_rect_obj("R%d" % idx, 20.0, y0 + 20.0, 120.0, y0 + 80.0)); idx += 1
        objs1.append(_rect_obj("R%d" % idx, 40.0, y0 + 35.0, 80.0, y0 + 65.0)); idx += 1
        objs1.append(_rect_obj("R%d" % idx, 150.0, y0 + 15.0, 260.0, y0 + 85.0)); idx += 1
    objs1.append(_rect_obj("SPAN", -10.0, -10.0, 320.0, 750.0))
    cases.append({"name": "v2_y_bucket_equiv", "objs": objs1, "dist": 3.0, "to_color": 2})

    # 2. V2 test_autoinset_hole_hint_sign_ccw_and_cw
    ccw_hole = [[20.0, 20.0], [40.0, 20.0], [40.0, 40.0], [20.0, 40.0]]
    cw_hole = list(reversed(ccw_hole))
    objs2 = [
        _poly_obj("H_OUT", [[0, 0], [100, 0], [100, 100], [0, 100]], bl=[0, 0, 0, 0], area=10000.0),
        _poly_obj("H_CCW", ccw_hole, bl=[0, 0, 0, 0], area=400.0),
        _poly_obj("H_CW", cw_hole, bl=[0, 0, 0, 0], area=400.0),
    ]
    cases.append({"name": "v2_hole_hint_sign", "objs": objs2, "dist": 5.0, "to_color": 1})

    # 3. V2 test_autoinset_large_panel_small_hole_and_frame_exclusion
    objs3 = [
        _rect_obj("FRM", -1000.0, -1000.0, 39000.0, 19000.0, area=8.0e8),
        _rect_obj("PNL", 0.0, 0.0, 2000.0, 1000.0, area=2000000.0),
        _circle_obj("HOL", 500.0, 500.0, 25.0),
    ]
    cases.append({"name": "v2_large_panel_frame", "objs": objs3, "dist": 3.0, "to_color": 2})

    # 4. V2 test_b2_large_panel_tiny_bolt_hole_and_partition_frame
    objs4 = [
        _rect_obj("F1", 0, 0, 10000, 8000, area=8.0e7),
        _rect_obj("P1", 100, 100, 3100, 1600, area=4.5e6),
        _circle_obj("H1", 500.0, 500.0, 5.0),
        _rect_obj("P2", 4000, 100, 6000, 1600, area=3.0e6),
    ]
    cases.append({"name": "v2_b2_partition_frame", "objs": objs4, "dist": 3.0, "to_color": 2})

    # 5. V2 test_p1_1_autoinset_skips_thin_stroke_keeps_normal_narrow_part
    thin_l = [[0.0, 0.0], [15.0, 0.0], [15.0, 1.0], [1.0, 1.0], [1.0, 15.0], [0.0, 15.0]]
    norm_r = [[100.0, 0.0], [110.0, 0.0], [110.0, 100.0], [100.0, 100.0]]
    cases.append({"name": "v2_thin_stroke", "objs": [_poly_obj("THIN_L", thin_l), _poly_obj("NORM_RECT", norm_r)],
                  "dist": 1.5, "to_color": 4})

    # 6. V2 test_task2_and_task3_ellipse_and_spline_inset_and_cut_support (concentric hollow ellipse)
    objs6 = [_make_ellipse_obj("E_OUT", 1200.0, 700.0, 64), _make_ellipse_obj("E_IN", 1120.0, 620.0, 64)]
    cases.append({"name": "v2_hollow_ellipse_64", "objs": objs6, "dist": 3.0, "to_color": 2})

    # 7. Concentric hollow ellipse 128-pt
    objs7 = [_make_ellipse_obj("E_OUT128", 1200.0, 700.0, 128), _make_ellipse_obj("E_IN128", 1120.0, 620.0, 128)]
    cases.append({"name": "hollow_ellipse_128", "objs": objs7, "dist": 3.0, "to_color": 2})

    # 8. Skips: degenerate zero area, locked layer, frozen layer, tiny circle, tiny poly, 4-level nesting
    objs8 = [
        _poly_obj("ZERO", [[0, 0], [10, 0]], area=0.0),
        _rect_obj("LOCK", 200, 0, 300, 100, layflag=4, layer="L_LOCK"),
        _rect_obj("FRZ", 400, 0, 500, 100, layflag=1, layer="L_FRZ"),
        _circle_obj("TINY_C", 600, 50, 3.2),
        _rect_obj("TINY_P", 700, 0, 706.4, 50),
        _rect_obj("L0", 1000, 0, 1400, 400),
        _rect_obj("L1", 1020, 20, 1380, 380),
        _rect_obj("L2", 1040, 40, 1360, 360),
        _rect_obj("L3", 1060, 60, 1340, 340),
        _circle_obj("L4C", 1200, 200, 30),
    ]
    cases.append({"name": "skips_and_4level", "objs": objs8, "dist": 3.0, "to_color": 2})

    # 9. Real-world contours from contours.tsv
    real_objs = _load_real_contours()
    if real_objs:
        cases.append({"name": "real_contours_tsv", "objs": real_objs, "dist": 3.0, "to_color": 2})

    # 10. Partition frame cascade + ratio limit
    objs10 = [
        _rect_obj("OUTER_P", 0, 0, 15000, 10000, area=1.5e8 * 0.5),  # 7.5e7
        _rect_obj("MID_P", 100, 100, 6000, 5000, area=2.9e7),
        _rect_obj("K1", 200, 200, 1000, 1000),
        _rect_obj("K2", 1200, 200, 2000, 1000),
        _rect_obj("BIG_SINGLE", 7000, 200, 14000, 9000, area=6.1e7),
        _circle_obj("S_HOLE", 10000, 4000, 100.0),
    ]
    cases.append({"name": "partition_cascade", "objs": objs10, "dist": 3.0, "to_color": 2})
    cases.append({"name": "with_ratio_50", "objs": objs10, "dist": 3.0, "to_color": 2, "ratio": 50.0})

    # 11. Fuzz scenes (30 random mixed circle/rect/arc scenes)
    rng = random.Random(42)
    for fi in range(30):
        fobjs = []
        n_obj = rng.randint(5, 25)
        for j in range(n_obj):
            if rng.random() < 0.35:
                cx = rng.uniform(-500, 500)
                cy = rng.uniform(-500, 500)
                r = rng.uniform(5, 180)
                fobjs.append(_circle_obj("F%d_%d" % (fi, j), cx, cy, r))
            else:
                x0 = rng.uniform(-500, 400)
                y0 = rng.uniform(-500, 400)
                w = rng.uniform(8, 300)
                h = rng.uniform(8, 300)
                if rng.random() < 0.3:
                    b = [0.0, rng.uniform(-0.5, 0.5), 0.0, rng.uniform(-0.5, 0.5)]
                    fobjs.append(_poly_obj("F%d_%d" % (fi, j), _rect_pts(x0, y0, x0 + w, y0 + h), bl=b))
                else:
                    pts = _rect_pts(x0, y0, x0 + w, y0 + h)
                    if rng.random() < 0.5:
                        pts = list(reversed(pts))
                    fobjs.append(_poly_obj("F%d_%d" % (fi, j), pts, bl=[0, 0, 0, 0]))
        cases.append({"name": "fuzz_%02d" % fi, "objs": fobjs, "dist": rng.choice([1.5, 3.0, 5.0]), "to_color": 2})

    return cases


def _make_filter_cases():
    objs = [
        _circle_obj("A1", 0, 0, 10, eff=1, layer="0"),
        _circle_obj("A2", 30, 0, 10, eff=1, layer="0"),
        _circle_obj("A3", 60, 0, 10, eff=1, layer="0"),
        _circle_obj("B1", 90, 0, 10, eff=3, layer="0"),
        _circle_obj("C1", 120, 0, 10, eff=1, layer=u"\u5185\u7f29\u56fe\u5f62"),
        _circle_obj("D1", 150, 0, 10, eff=1, layer=u"\u6742\u8d28\u9694\u79bb\u5c42"),
        _circle_obj("W1", 180, 0, 10, eff=7, tc=16777215, layer="0"),
        _circle_obj("G1", 210, 0, 10, eff=7, tc=65280, layer="0"),
    ]
    return [
        {
            "name": "v2_selected_scope",
            "objs": objs,
            "targets": [[1, 0]],
            "key": "eff",
            "refs": [{"h": "a1", "raw": 1, "eff": 1, "tc": 0, "type": "AcDbCircle", "layer": "0"}],
            "inset_layer": u"\u5185\u7f29\u56fe\u5f62",
            "clean_layer": u"\u6742\u8d28\u9694\u79bb\u5c42",
            "scope": "selected",
            "scope_handles": ["A1", "A2", "B1", "C1", "D1"],
        },
        {
            "name": "v2_explicit_inset_layer",
            "objs": objs,
            "targets": [[1, 0]],
            "key": "eff",
            "refs": [{"h": "C1", "raw": 1, "eff": 1, "tc": 0, "type": "AcDbCircle", "layer": u"\u5185\u7f29\u56fe\u5f62"}],
            "inset_layer": u"\u5185\u7f29\u56fe\u5f62",
            "clean_layer": u"\u6742\u8d28\u9694\u79bb\u5c42",
            "scope": "selected",
            "scope_handles": None,
        },
        {
            "name": "v2_all_same_color_normalized",
            "objs": objs,
            "targets": [[1, 0]],
            "key": "eff",
            "refs": [{"h": "A1", "raw": 1, "eff": 1, "tc": 0, "type": "AcDbCircle", "layer": "0"}],
            "inset_layer": u"\u5185\u7f29\u56fe\u5f62",
            "clean_layer": u"\u6742\u8d28\u9694\u79bb\u5c42",
            "scope": "all_same_color",
            "scope_handles": None,
        },
        {
            "name": "scope_none_legacy_full_scan",
            "objs": objs,
            "targets": [[7, 0], [7, 16777215], [7, 65280]],
            "key": "eff",
            "refs": [{"h": "W1", "raw": 7, "eff": 7, "tc": 0, "type": "AcDbCircle", "layer": "0"}],
            "inset_layer": u"\u5185\u7f29\u56fe\u5f62",
            "clean_layer": u"\u6742\u8d28\u9694\u79bb\u5c42",
            "scope": None,
            "scope_handles": None,
        },
    ]


def _make_parse_refs_cases():
    return [
        "READY\nA1 1 1 AcDbCircle 0\nSCOPE a1\nSCOPE A2\nSCOPE B1\nEND\n",
        "READY\nH1 256 7:65280 AcDbPolyline Layer With Spaces\nBADLINE\nH2 x 1 AcDbCircle 0\nSCOPE h9\n",
        "",
    ]


def _make_parse_apply_cases():
    return [
        "ITEM|A1|R|A1:1234.500000\nITEM|B2|O|N1:500.1,N2:200.2\nDONE ok=2 bad=0 msg=\n",
        "ITEM|X1|O|Y1:badnum,Y2:100.0\nBAD\nDONE ok=1 bad=2 msg=|err1|err2|\n",
        "NO_DONE_LINE\n",
        "",
    ]


def _make_parse_export_cases():
    return [
        (
            "C H1 256 1 10.0 20.0 5.0 0 Layer 0\n"
            "P H2 2 2:65280 0.0 0.0 100.0 50.0 0.0 0 4 My Layer\n"
            "V 0.0 0.0 0.0\n"
            "V 100.0 0.0 0.0\n"
            "V 100.0 0.01 0.0\n"
            "V 100.0 50.0 0.0\n"
            "V 0.0 50.0 0.0\n"
            "P BAD 1 1 0 0 10 10 100 0 2 0\n"
            "V 0.0 0.0 0.0\n"
            "V nan 1.0 0.0\n"
            "#DONE\n"
        ),
        "",
    ]


def _make_verify_apply_cases():
    objs = [
        _rect_obj("O1", 0, 0, 100, 100, area=10000.0),
        _circle_obj("H1", 50, 50, 10.0),
        _rect_obj("S1", 200, 0, 300, 100, area=10000.0),
    ]
    pieces = [[[0, 0], [1, 1]], [[2, 0]]]
    return [
        {
            "name": "all_pass",
            "objs": objs,
            "pieces": pieces,
            "act_hands": ["O1", "H1"],
            "item_map": {"O1": [["N1", 9000.0]], "H1": [["H1", 400.0]]},
        },
        {
            "name": "wrong_dir_and_missing",
            "objs": objs,
            "pieces": pieces,
            "act_hands": ["O1", "H1"],
            "item_map": {"O1": [["N1", 11000.0]]},
        },
    ]


def _make_verify_export_cases():
    objs = [
        _rect_obj("O1", 0, 0, 100, 100, area=10000.0),
        _circle_obj("H1", 50, 50, 10.0),
    ]
    pieces = [[[0, 0], [1, 1]]]
    after_ok = [
        _rect_obj("N1", 3, 3, 97, 97, area=8836.0),
        _circle_obj("H1", 50, 50, 13.0),
    ]
    after_shift = [
        _rect_obj("N1", 50, 50, 144, 144, area=8836.0),
    ]
    after_bad_cnt = [
        _rect_obj("N1", 3, 3, 97, 97, area=8836.0),
    ]
    after_bad_dir = [
        _rect_obj("N1", 0, 0, 100, 100, area=12000.0),
        _circle_obj("H1", 50, 50, 7.0),
    ]
    return [
        {"name": "pass", "objs": objs, "pieces": pieces, "dist": 3.0, "act_hands": ["O1", "H1"], "after": after_ok},
        {"name": "none_after", "objs": objs, "pieces": pieces, "dist": 3.0, "act_hands": ["O1", "H1"], "after": None},
        {"name": "shifted", "objs": objs, "pieces": pieces, "dist": 3.0, "act_hands": ["O1", "H1"], "after": after_shift},
        {"name": "count_mismatch", "objs": objs, "pieces": pieces, "dist": 3.0, "act_hands": ["O1", "H1"], "after": after_bad_cnt},
        {"name": "dir_bad", "objs": objs, "pieces": pieces, "dist": 3.0, "act_hands": ["O1", "H1"], "after": after_bad_dir},
    ]


def _make_color_cases():
    return [
        {"raw": 7, "eff": 7, "tc": 16777215, "key": "eff"},
        {"raw": 7, "eff": 7, "tc": 65280, "key": "eff"},
        {"raw": 256, "eff": 1, "tc": 0, "key": "eff"},
        {"raw": 256, "eff": 2, "tc": 0, "key": "raw"},
        {"raw": 250, "eff": 250, "tc": 0, "key": "eff"},
        {"raw": 190, "eff": 190, "tc": 0, "key": "eff"},
    ]


def _make_curve_cases():
    return [
        {"name": "ellipse_64_export", "kind": "ellipse", "cx": 100.0, "cy": -50.0,
         "mx": 1200.0, "my": 0.0, "ratio": 700.0 / 1200.0, "sp": 0.0, "ep": 2.0 * math.pi, "nseg": 64},
        {"name": "ellipse_128_fallback", "kind": "ellipse", "cx": 100.0, "cy": -50.0,
         "mx": 800.0, "my": 600.0, "ratio": 0.5, "sp": 0.0, "ep": 2.0 * math.pi, "nseg": 128},
        {"name": "arc_128_fallback", "kind": "arc", "cx": 10.0, "cy": 20.0,
         "r": 50.0, "sp": 0.0, "ep": math.pi, "nseg": 128},
    ]


def _make_offset_dir_cases():
    return [
        {"name": "first_dir_ok_shrink", "orig_area": 10000.0, "first_offset": -3.0,
         "first_areas": [8836.0], "second_areas": [11236.0], "want": -1},
        {"name": "fallback_dir_expand", "orig_area": 10000.0, "first_offset": -3.0,
         "first_areas": [8836.0], "second_areas": [11236.0], "want": 1},
        {"name": "drop_degenerate_sum_valid", "orig_area": 10000.0, "first_offset": 3.0,
         "first_areas": [0.0, 1e-7, 6000.0, 5200.0], "second_areas": [], "want": 1},
        {"name": "both_fail", "orig_area": 10000.0, "first_offset": -3.0,
         "first_areas": [], "second_areas": [0.0, 1e-8], "want": -1},
    ]


def _make_tail_clean_cases():
    return [
        {"name": "dup_tail_removed", "pts": [[0, 0], [100, 0], [100, 100], [0, 100], [0.05, 0.0]],
         "bl": [0, 0, 0, 0, 0]},
        {"name": "keep_bulged_tail", "pts": [[0, 0], [100, 0], [100, 100], [0, 100], [0.05, 0.0]],
         "bl": [0, 0, 0, 0, 0.1]},
        {"name": "keep_min_3_verts", "pts": [[0, 0], [10, 0], [0.01, 0.01]],
         "bl": [0, 0, 0]},
        {"name": "keep_far_tail", "pts": [[0, 0], [100, 0], [100, 100], [0.2, 0.0]],
         "bl": [0, 0, 0, 0]},
    ]


def main():
    exe_path = os.path.join(HERE, "_tmp_inset_compare.exe")
    in_path = None
    out_path = None
    try:
        sources = [
            os.path.join(PURECS_ROOT, "src", "Contracts", "Defaults.cs"),
            os.path.join(PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs"),
            os.path.join(PURECS_ROOT, "src", "Core", "Inset", "InsetModels.cs"),
            os.path.join(PURECS_ROOT, "src", "Core", "Inset", "InsetGeometry.cs"),
            os.path.join(PURECS_ROOT, "src", "Core", "Inset", "InsetPlanner.cs"),
            os.path.join(HERE, "InsetCompareRunner.cs"),
        ]
        cmd = [
            CSC_EXE, "/nologo", "/target:exe", "/platform:x86",
            "/warn:4", "/warnaserror+", "/codepage:65001", "/out:" + exe_path,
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

        frame_cases = _make_frame_cases()
        box_cases = _make_box_cases()
        winding_cases = _make_winding_cases()
        outline_cases = _make_outline_cases()
        all_inside_cases = _make_all_inside_cases()
        iter_pt_cases = _make_iter_pt_cases()
        scene_cases = _make_scene_cases()
        filter_cases = _make_filter_cases()
        parse_refs_cases = _make_parse_refs_cases()
        parse_apply_cases = _make_parse_apply_cases()
        parse_export_cases = _make_parse_export_cases()
        verify_apply_cases = _make_verify_apply_cases()
        verify_export_cases = _make_verify_export_cases()
        color_cases = _make_color_cases()
        scope_cases = [None, "", "selected", "all_same_color", "unknown"]
        curve_cases = _make_curve_cases()
        offset_dir_cases = _make_offset_dir_cases()
        tail_clean_cases = _make_tail_clean_cases()

        fd, in_path = tempfile.mkstemp(prefix="ins_in_", suffix=".json")
        os.close(fd)
        fd, out_path = tempfile.mkstemp(prefix="ins_out_", suffix=".json")
        os.close(fd)
        with open(in_path, "wb") as f:
            payload = json.dumps({
                "frame_cases": frame_cases,
                "box_cases": box_cases,
                "winding_cases": winding_cases,
                "outline_cases": outline_cases,
                "all_inside_cases": all_inside_cases,
                "iter_pt_cases": iter_pt_cases,
                "scene_cases": scene_cases,
                "filter_cases": filter_cases,
                "parse_refs_cases": parse_refs_cases,
                "parse_apply_cases": parse_apply_cases,
                "parse_export_cases": parse_export_cases,
                "verify_apply_cases": verify_apply_cases,
                "verify_export_cases": verify_export_cases,
                "color_cases": color_cases,
                "scope_cases": scope_cases,
                "curve_cases": curve_cases,
                "offset_dir_cases": offset_dir_cases,
                "tail_clean_cases": tail_clean_cases,
            }, ensure_ascii=True)
            f.write(payload.encode("utf-8"))

        rproc = subprocess.Popen([exe_path, in_path, out_path], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        r_out, r_err = rproc.communicate()
        if rproc.returncode != 0:
            print("RUNNER FAILED exit=%d" % rproc.returncode)
            print(r_out.decode("utf-8", "replace"))
            print(r_err.decode("utf-8", "replace"))
            return 2

        with open(out_path, "rb") as f:
            cs_data = json.loads(f.read().decode("utf-8-sig"))

        passed = 0
        failed = 0

        def check(label, ok, detail=""):
            nonlocal_box[0 if ok else 1] += 1
            if not ok:
                print("FAIL %s: %s" % (label, detail))

        nonlocal_box = [0, 0]

        # 1. Frame & RectLike
        for tc, cs in zip(frame_cases, cs_data["frame_results"]):
            vo = _to_v2_obj(tc["obj"])
            ok = (v2_geo._is_rect_like(vo) == cs["is_rect_like"] and
                  v2_geo.is_frame_entity(vo) == cs["is_frame_entity"] and
                  _list_close(v2_geo._obj_bbox(vo), cs["bbox"]))
            check("frame[%s]" % tc["name"], ok,
                  "V2=(%s,%s,%s) CS=(%s,%s,%s)" % (
                      v2_geo._is_rect_like(vo), v2_geo.is_frame_entity(vo), v2_geo._obj_bbox(vo),
                      cs["is_rect_like"], cs["is_frame_entity"], cs["bbox"]))

        # 2. BoxContains
        for tc, cs in zip(box_cases, cs_data["box_results"]):
            v2_c = v2_geo.box_contains(tuple(tc["a"]), tuple(tc["b"]))
            check("box[%s]" % tc["name"], v2_c == cs["contains"], "V2=%s CS=%s" % (v2_c, cs["contains"]))

        # 3. Winding
        for tc, cs in zip(winding_cases, cs_data["winding_results"]):
            vo = _to_v2_obj(tc["obj"])
            pre = v2_geo._precompute_contour(vo)
            edge_cnt = len(pre[2]) if pre[0] == "P" else 0
            ok = (pre[0] == cs["kind"] and edge_cnt == cs["edge_count"])
            for pt, cr in zip(tc["pts"], cs["results"]):
                vin, von = v2_geo._point_winding_and_boundary(tuple(pt), pre)
                vpi = v2_geo.point_in(tuple(pt), vo)
                if vin != cr["inside"] or von != cr["on_bnd"] or vpi != cr["point_in"]:
                    ok = False
                    break
            check("winding[%s]" % tc["name"], ok, "kind V2=%s CS=%s edges V2=%d CS=%d" % (pre[0], cs["kind"], edge_cnt, cs["edge_count"]))

        # 4. OutlinePts
        for tc, cs in zip(outline_cases, cs_data["outline_results"]):
            vo = _to_v2_obj(tc["obj"])
            vp = v2_geo.outline_pts(vo, tc.get("n", 16))
            check("outline[%s]" % tc["name"], _pts_close(vp, cs["pts"]), "len V2=%d CS=%d" % (len(vp), len(cs["pts"])))

        # 5. AllInside & ContourContains
        for tc, cs in zip(all_inside_cases, cs_data["all_inside_results"]):
            vi = _to_v2_obj(tc["inner"])
            vo = _to_v2_obj(tc["outer"])
            vai = v2_geo.all_inside(vi, vo)
            vcc = v2_geo._contour_contains(v2_geo._precompute_contour(vo), vi)
            check("all_inside[%s]" % tc["name"], vai == cs["all_inside"] and vcc == cs["contour_contains"],
                  "V2=(%s,%s) CS=(%s,%s)" % (vai, vcc, cs["all_inside"], cs["contour_contains"]))

        # 6. IterInnerTestPoints
        for tc, cs in zip(iter_pt_cases, cs_data["iter_pt_results"]):
            vo = _to_v2_obj(tc["obj"])
            vp = list(v2_geo._iter_inner_test_points(vo))
            check("iter_pts[%s]" % tc["name"], _pts_close(vp, cs["pts"]), "len V2=%d CS=%d" % (len(vp), len(cs["pts"])))

        # 7. Scene BuildPieces + Plan
        for tc, cs in zip(scene_cases, cs_data["scene_results"]):
            vobjs = [_to_v2_obj(o) for o in tc["objs"]]
            ratio = tc.get("ratio", None)
            vpieces = v2_geo.build_pieces(vobjs, ratio=ratio)
            vacts, vskips, vrows = v2_ai.plan(vpieces, vobjs, tc["dist"], tc["to_color"])
            vframes = [bool(o.get("_is_frame")) for o in vobjs]
            cpieces = [[(p[0], p[1]) for p in grp] for grp in cs["pieces"]]
            ok = (vpieces == cpieces and vframes == cs["is_frames"] and len(vrows) == cs["row_count"])
            detail = ""
            if not ok:
                detail = "pieces_eq=%s frames_eq=%s rows=(%d vs %d)" % (
                    vpieces == cpieces, vframes == cs["is_frames"], len(vrows), cs["row_count"])
            if ok and (len(vacts) != len(cs["acts"]) or len(vskips) != len(cs["skips"])):
                ok = False
                detail = "acts=(%d vs %d) skips=(%d vs %d)" % (len(vacts), len(cs["acts"]), len(vskips), len(cs["skips"]))
            if ok:
                for va, ca in zip(vacts, cs["acts"]):
                    if (va["act"] != ca["act"] or va["h"] != ca["h"] or
                            va["want"] != ca["want"] or va["lvl"] != ca["lvl"] or
                            not _float_close(va["v"], ca["v"])):
                        ok = False
                        detail = "act mismatch V2=%r CS=%r" % (va, ca)
                        break
            if ok:
                for (vo_s, vwhy), cs_s in zip(vskips, cs["skips"]):
                    if vo_s["h"] != cs_s["h"] or vwhy != cs_s["why"]:
                        ok = False
                        detail = "skip mismatch V2=(%s,%r) CS=(%s,%r)" % (vo_s["h"], vwhy, cs_s["h"], cs_s["why"])
                        break
            if ok:
                vlines = []
                for va in vacts:
                    if va["act"] == "R":
                        vlines.append("R|%s|%.6f" % (va["h"], va["v"]))
                    else:
                        vlines.append("O|%s|%.6f|%d" % (va["h"], va["v"], va["want"]))
                if vlines != cs["task_lines"]:
                    ok = False
                    detail = "task_lines mismatch"
            check("scene[%s]" % tc["name"], ok, detail)

        # 8. FilterCandidateObjs
        for tc, cs in zip(filter_cases, cs_data["filter_results"]):
            vobjs = [_to_v2_obj(o) for o in tc["objs"]]
            vtargets = [(t[0], t[1]) if t[1] > 0 else t[0] for t in tc["targets"]]
            vsh = set(tc["scope_handles"]) if tc["scope_handles"] is not None else None
            vkeep, vski, vskc, vnorm = v2_cad.filter_candidate_objs(
                vobjs, vtargets, key=tc["key"], refs=tc["refs"],
                inset_layer=tc["inset_layer"], clean_layer=tc["clean_layer"],
                scope=tc["scope"], scope_handles=vsh)
            vnorm_pairs = [[t[0], t[1]] if isinstance(t, tuple) else [t, 0] for t in vnorm]
            ok = ([o["h"] for o in vkeep] == cs["keep"] and
                  vski == cs["n_skip_inset"] and vskc == cs["n_skip_clean"] and
                  vnorm_pairs == cs["norm_targets"])
            check("filter[%s]" % tc["name"], ok,
                  "V2=(%r,%d,%d,%r) CS=(%r,%d,%d,%r)" % (
                      [o["h"] for o in vkeep], vski, vskc, vnorm_pairs,
                      cs["keep"], cs["n_skip_inset"], cs["n_skip_clean"], cs["norm_targets"]))

        # 9. ParseRefsAndScope
        for idx, (text, cs) in enumerate(zip(parse_refs_cases, cs_data["parse_refs_results"])):
            vrefs, vsh = v2_cad._parse_refs_and_scope(text)
            ok = (vrefs == cs["refs"] and sorted(list(vsh)) == cs["scope_handles"] and
                  len(v2_cad._parse_refs(text)) == cs["parse_refs_count"])
            check("parse_refs[%d]" % idx, ok, "V2=(%r,%r) CS=(%r,%r)" % (vrefs, sorted(list(vsh)), cs["refs"], cs["scope_handles"]))

        # 10. ParseApplyOutput
        for idx, (text, cs) in enumerate(zip(parse_apply_cases, cs_data["parse_apply_results"])):
            vao = v2_ai._parse_apply_output(text)
            if vao is None:
                ok = cs["is_null"]
            else:
                vitems = dict((k, [[p[0], p[1]] for p in v]) for k, v in vao["items"].items())
                ok = (not cs["is_null"] and vao["ok"] == cs["ok"] and vao["bad"] == cs["bad"] and
                      vao["msg"] == cs["msg"] and sorted(vitems.keys()) == sorted(cs["items"].keys()))
                if ok:
                    for k in vitems:
                        if len(vitems[k]) != len(cs["items"][k]):
                            ok = False
                            break
                        for vp, cp in zip(vitems[k], cs["items"][k]):
                            if vp[0] != cp[0] or not _float_close(vp[1], cp[1]):
                                ok = False
                                break
            check("parse_apply[%d]" % idx, ok, "V2=%r CS=%r" % (vao, cs))

        # 11. ParseExportText (compare against V2 export_objs parser via fake run_lisp)
        orig_run = v2_ai.run_lisp
        for idx, (text, cs) in enumerate(zip(parse_export_cases, cs_data["parse_export_results"])):
            v2_ai.run_lisp = lambda doc, body, _t=text, **kw: _t
            try:
                vobjs = v2_cad.export_objs(None)
            finally:
                v2_ai.run_lisp = orig_run
            if vobjs is None:
                ok = cs["is_null"]
            else:
                ok = (not cs["is_null"] and len(vobjs) == len(cs["objs"]))
                if ok:
                    for vo, co in zip(vobjs, cs["objs"]):
                        if (vo["h"] != co["h"] or vo["ty"] != co["ty"] or
                                vo["eff"] != co["eff"] or vo["tc"] != co["tc"] or
                                vo["layer"] != co["layer"] or vo["layflag"] != co["layflag"] or
                                not _float_close(vo["area"], co["area"]) or
                                not _list_close(vo["bb"], co["bb"])):
                            ok = False
                            break
                        if vo["ty"] == "C":
                            if not (_float_close(vo["cx"], co["cx"]) and _float_close(vo["cy"], co["cy"]) and _float_close(vo["r"], co["r"])):
                                ok = False
                                break
                        else:
                            if not (_pts_close(vo["pts"], co["pts"]) and _list_close(vo["bl"], co["bl"])):
                                ok = False
                                break
            check("parse_export[%d]" % idx, ok, "V2=%r CS=%r" % (vobjs, cs))

        # 12. VerifyFromApplyItems
        for tc, cs in zip(verify_apply_cases, cs_data["verify_apply_results"]):
            vobjs = [_to_v2_obj(o) for o in tc["objs"]]
            vpieces = [[(p[0], p[1]) for p in grp] for grp in tc["pieces"]]
            vmap = dict((k, [(p[0], p[1]) for p in v]) for k, v in tc["item_map"].items())
            vnpass, vncheck, vprobs = v2_ai._verify_from_apply_items(vpieces, vobjs, set(tc["act_hands"]), vmap)
            check("verify_apply[%s]" % tc["name"],
                  vnpass == cs["npass"] and vncheck == cs["ncheck"] and vprobs == cs["probs"],
                  "V2=(%d,%d,%r) CS=(%d,%d,%r)" % (vnpass, vncheck, vprobs, cs["npass"], cs["ncheck"], cs["probs"]))

        # 13. VerifyFromExport
        for tc, cs in zip(verify_export_cases, cs_data["verify_export_results"]):
            vobjs = [_to_v2_obj(o) for o in tc["objs"]]
            vpieces = [[(p[0], p[1]) for p in grp] for grp in tc["pieces"]]
            vafter = [_to_v2_obj(o) for o in tc["after"]] if tc["after"] is not None else None
            orig_exp = v2_ai.export_objs
            v2_ai.export_objs = lambda doc, clean_layer=None, _a=vafter: _a
            try:
                vnpass, vncheck, vprobs = v2_ai.verify(None, vpieces, vobjs, tc["dist"], set(tc["act_hands"]))
            finally:
                v2_ai.export_objs = orig_exp
            if vnpass is None:
                ok = (not cs["has_count"] and vprobs == cs["probs"])
            else:
                ok = (cs["has_count"] and vnpass == cs["npass"] and vncheck == cs["ncheck"] and vprobs == cs["probs"])
            check("verify_export[%s]" % tc["name"], ok,
                  "V2=(%r,%r,%r) CS=(%r,%d,%d,%r)" % (vnpass, vncheck, vprobs, cs["has_count"], cs["npass"], cs["ncheck"], cs["probs"]))

        # 14. Color token / label / name
        for idx, (tc, cs) in enumerate(zip(color_cases, cs_data["color_results"])):
            vtok = v2_cad._color_token({"raw": tc["raw"], "eff": tc["eff"], "tc": tc["tc"]}, tc["key"])
            vc, vtc = (vtok[0], vtok[1]) if isinstance(vtok, tuple) else (vtok, 0)
            vlab = v2_cad._color_label(vtok)
            vnm = v2_ai.color_name(vc)
            check("color[%d]" % idx, vc == cs["color"] and vtc == cs["tc"] and vlab == cs["label"] and vnm == cs["name"],
                  "V2=(%d,%d,%r,%r) CS=(%d,%d,%r,%r)" % (vc, vtc, vlab, vnm, cs["color"], cs["tc"], cs["label"], cs["name"]))

        # 15. NormalizeScope
        for raw, cs in zip(scope_cases, cs_data["scope_results"]):
            vsc = v2_lisp.normalize_scope(raw)
            check("scope[%r]" % (raw,), vsc == cs, "V2=%r CS=%r" % (vsc, cs))

        # 16. Curve discretization (64-seg export & 128-seg fallback)
        for tc, cs in zip(curve_cases, cs_data["curve_results"]):
            pts = cs["pts"]
            ok = (cs["count"] == tc["nseg"] and len(pts) == tc["nseg"])
            detail = ""
            if ok and tc["kind"] == "ellipse":
                cx, cy, mx, my, ratio = tc["cx"], tc["cy"], tc["mx"], tc["my"], tc["ratio"]
                a = math.hypot(mx, my)
                b = a * ratio
                ux, uy = mx / a, my / a
                vx, vy = -uy, ux
                max_eq_err = 0.0
                segs = []
                for i in range(len(pts)):
                    px, py = pts[i]
                    dx, dy = px - cx, py - cy
                    lx = dx * ux + dy * uy
                    ly = dx * vx + dy * vy
                    err = abs((lx / a) ** 2 + (ly / b) ** 2 - 1.0)
                    if err > max_eq_err:
                        max_eq_err = err
                    nx, ny = pts[(i + 1) % len(pts)]
                    segs.append(math.hypot(nx - px, ny - py))
                # Uniform arc length: chord spread stays tiny on smooth ellipses
                spread = max(segs) - min(segs)
                ok = (max_eq_err <= 1e-6 and spread <= 1.0)
                detail = "max_eq_err=%.3e chord_spread=%.4f" % (max_eq_err, spread)
            elif ok and tc["kind"] == "arc":
                cx, cy, r, sp, ep, nseg = tc["cx"], tc["cy"], tc["r"], tc["sp"], tc["ep"], tc["nseg"]
                step = (ep - sp) / float(nseg)
                exp_pts = [[cx + r * math.cos(sp + step * i), cy + r * math.sin(sp + step * i)] for i in range(nseg)]
                ok = _pts_close(exp_pts, pts)
                detail = "arc 128-seg mismatch"
            check("curve[%s]" % tc["name"], ok, detail)

        # 17. Offset direction validation & fallback (mirror of APPLY_LSP ad:try-dir / ad:try)
        def _v2_try_dir(oa, areas, want):
            kept = [a for a in areas if a > 1e-6]
            tot = sum(kept)
            ok = bool(kept) and ((want == 1 and tot > oa) or (want == -1 and tot < oa))
            return ok, tot, len(kept), len(areas) - len(kept)

        for tc, cs in zip(offset_dir_cases, cs_data["offset_dir_results"]):
            ok1, tot1, k1, d1 = _v2_try_dir(tc["orig_area"], tc["first_areas"], tc["want"])
            if ok1:
                exp = (True, tc["first_offset"], tot1, k1, d1, False)
            else:
                ok2, tot2, k2, d2 = _v2_try_dir(tc["orig_area"], tc["second_areas"], tc["want"])
                if ok2:
                    exp = (True, -tc["first_offset"], tot2, k2, d2, True)
                else:
                    exp = (False, 0.0, 0.0, 0, 0, False)
            same = (exp[0] == cs["ok"] and _float_close(exp[1], cs["offset"]) and
                    _float_close(exp[2], cs["tot_area"]) and exp[3] == cs["kept"] and
                    exp[4] == cs["dropped"] and exp[5] == cs["fallback"])
            check("offset_dir[%s]" % tc["name"], same, "V2=%r CS=%r" % (exp, cs))

        # 18. Pseudo-closed tail cleanup (mirror of APPLY_LSP ad:prep-wk)
        for tc, cs in zip(tail_clean_cases, cs_data["tail_clean_results"]):
            pts = [list(p) for p in tc["pts"]]
            bl = list(tc["bl"])
            if len(pts) >= 3:
                p0 = pts[0]
                while len(pts) >= 3:
                    pn = pts[-1]
                    if math.hypot(p0[0] - pn[0], p0[1] - pn[1]) <= 0.1 and abs(bl[-1]) <= 1e-8:
                        pts.pop()
                        bl.pop()
                    else:
                        break
            ok = _pts_close(pts, cs["pts"]) and _list_close(bl, cs["bl"])
            check("tail_clean[%s]" % tc["name"], ok, "V2=(%r,%r) CS=(%r,%r)" % (pts, bl, cs["pts"], cs["bl"]))

        passed, failed = nonlocal_box[0], nonlocal_box[1]
        print(
            "SUMMARY frame=%d box=%d winding=%d outline=%d all_inside=%d iter_pts=%d "
            "scene=%d filter=%d refs=%d apply=%d export=%d v_apply=%d v_export=%d "
            "color=%d scope=%d curve=%d offset_dir=%d tail_clean=%d "
            "total=%d passed=%d failed=%d" % (
                len(frame_cases), len(box_cases), len(winding_cases), len(outline_cases),
                len(all_inside_cases), len(iter_pt_cases), len(scene_cases), len(filter_cases),
                len(parse_refs_cases), len(parse_apply_cases), len(parse_export_cases),
                len(verify_apply_cases), len(verify_export_cases), len(color_cases),
                len(scope_cases), len(curve_cases), len(offset_dir_cases), len(tail_clean_cases),
                passed + failed, passed, failed,
            )
        )
        return 0 if failed == 0 else 3
    finally:
        for p in (exe_path, in_path, out_path):
            if p and os.path.exists(p):
                os.remove(p)


if __name__ == "__main__":
    sys.exit(main())
