# -*- coding: utf-8 -*-
"""Compile src/Core/Impurity/*.cs with .NET 2.0 csc.exe (/warn:4 /warnaserror+)
and run comprehensive V2 Python parity tests. Python 3.4.4 compatible.
"""
import base64
import io
import json
import math
import os
import random
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
V2_ROOT = os.path.join(os.path.dirname(PURECS_ROOT), u"CAD\u63d2\u4ef6_V1.7.16_T3\u4ea4\u63a5\u72ec\u7acb\u7248")
CSC_EXE = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
TOL = 1e-6

sys.path.insert(0, os.path.join(V2_ROOT, "src"))
import impurity_cleanup_core as ic
import impurity_cleanup_core_classify as ic_cls
import impurity_cleanup_core_consts as ic_con
import impurity_cleanup_core_geometry as ic_geo
import impurity_cleanup_core_text as ic_txt


def _close(a, b, tol=TOL):
    return abs(float(a) - float(b)) <= tol


def _list_close(a, b, tol=TOL):
    if a is None or b is None:
        return a is None and b is None
    if len(a) != len(b):
        return False
    for x, y in zip(a, b):
        if isinstance(x, (list, tuple)) and isinstance(y, (list, tuple)):
            if not _list_close(x, y, tol):
                return False
        elif not _close(x, y, tol):
            return False
    return True


def _b64_utf8(s):
    if not s or not s.startswith("B"):
        return s or ""
    return base64.b64decode(s[1:].encode("ascii")).decode("utf-8")


def _rect_pts(x0, y0, w, h):
    return [
        [float(x0), float(y0)],
        [float(x0 + w), float(y0)],
        [float(x0 + w), float(y0 + h)],
        [float(x0), float(y0 + h)],
    ]


def _load_real_align_entities(max_contours=60, max_texts=30):
    c_path = os.path.join(PURECS_ROOT, "tools", "test_align_part1", "fixtures", "contours.tsv")
    t_path = os.path.join(PURECS_ROOT, "tools", "test_align_part1", "fixtures", "normal_texts.tsv")
    ents = []
    if os.path.exists(c_path):
        with io.open(c_path, "r", encoding="utf-8") as fh:
            for idx, line in enumerate(fh):
                if idx >= max_contours:
                    break
                parts = line.rstrip("\r\n").split("\t")
                if len(parts) < 14:
                    continue
                h = _b64_utf8(parts[1])
                et = _b64_utf8(parts[2])
                layer = _b64_utf8(parts[3])
                eff = int(parts[5])
                tc = int(parts[6]) if len(parts) > 6 and parts[6].isdigit() else 0
                ll = [float(x) for x in parts[12].split(",")]
                ur = [float(x) for x in parts[13].split(",")]
                ent = {
                    "handle": h,
                    "etype": et,
                    "layer": layer,
                    "eff": eff,
                    "tc": tc if tc > 100 else 0,
                    "closed": True,
                    "area": float(parts[8]),
                    "bbox": [ll[0], ll[1], ur[0], ur[1]],
                }
                if "Circle" in et and len(parts) > 15:
                    cen = [float(x) for x in parts[15].split(",")]
                    ent["center"] = cen
                    ent["radius"] = float(parts[10])
                else:
                    ent["pts"] = _rect_pts(ll[0], ll[1], ur[0] - ll[0], ur[1] - ll[1])
                    ent["bulges"] = [0.0, 0.0, 0.0, 0.0]
                ents.append(ent)
    if os.path.exists(t_path):
        with io.open(t_path, "r", encoding="utf-8") as fh:
            for idx, line in enumerate(fh):
                if idx >= max_texts:
                    break
                parts = line.rstrip("\r\n").split("\t")
                if len(parts) < 8:
                    continue
                h = _b64_utf8(parts[1]) if parts[1].startswith("B") else ("TXT_%d" % idx)
                layer = _b64_utf8(parts[2]) if parts[2].startswith("B") else "0"
                text_val = _b64_utf8(parts[3]) if parts[3].startswith("B") else parts[3]
                ents.append({
                    "handle": h,
                    "etype": "TEXT",
                    "layer": layer,
                    "eff": 7,
                    "tc": 0,
                    "text": text_val,
                    "text_height": 30.0,
                })
    return ents


def _compile_runner(exe_path):
    imp_dir = os.path.join(PURECS_ROOT, "src", "Core", "Impurity")
    sources = [
        os.path.join(PURECS_ROOT, "src", "Contracts", "Defaults.cs"),
        os.path.join(PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs"),
    ]
    for fn in sorted(os.listdir(imp_dir)):
        if fn.endswith(".cs"):
            sources.append(os.path.join(imp_dir, fn))
    sources.append(os.path.join(HERE, "ImpurityCompareRunner.cs"))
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
    out, err = proc.communicate()
    out_s = out.decode("utf-8", errors="replace").strip()
    err_s = err.decode("utf-8", errors="replace").strip()
    if out_s:
        print("CSC STDOUT:", out_s)
    if err_s:
        print("CSC STDERR:", err_s)
    if proc.returncode != 0:
        raise RuntimeError("csc.exe failed with exit code %d" % proc.returncode)
    print("CSC OK (0 errors, 0 warnings, /warn:4 /warnaserror+, /platform:x86)")


def _build_cases():
    mode_cases = [None, "", "hide", "HIDE", " delete ", "lock_dim", "invalid"]
    scope_cases = [None, "", "region", " REGION ", "full", "all"]
    clean_handle_cases = [None, "", "  ab12  ", "f9", "A0b1"]
    strip_text_cases = [
        None,
        "",
        u"{\\fSimSun|b0|i0;A1}",
        u"\\pt200;\\pxi-2,l2;Hello\\PWorld",
        u"\\S1/2;\\Oover\\Lunder\\Kstrike~keep",
        u"%%c12 %%C15 %%d90 %%D45 %%p0.5 %%P0.2",
        u"{\\fSimSun;一号门头灯箱}\\P客户要求：暖白光",
        u"   \\P  ",
    ]
    dim_numeric_cases = [
        "", "   ", "=5", "@99", "Z100", "A50", "B12",
        "+10", "-25.5", u"Ø12", u"Φ8", "R5", u"±0.5", u"100±0.2", "100mm",
        "100 mm", "45.5°", "2026-12-28", "123456789012345678901", "100-120", "100/200",
    ]
    compact_label_cases = [
        "", "A1", "BH1", "1#", u"C1-2个", u"A1-3片", "B2 5PCS", "100*200*300",
        u"厚10mm", u"亚克力A1", u"灯箱1", "2026-12-28", "A" * 19, "   ", "C_01.2",
    ]
    protected_raw_cases = [
        {"etype": "DIMENSION"},
        {"etype": "ROTATEDDIMENSION"},
        {"etype": "MY_CUSTOM_DIMENSION"},
        {"etype": "TEXT", "text": u"A1"},
        {"etype": "TEXT", "text": u"   "},
        {"etype": "MTEXT", "text": u"{\\fSimSun;标题}"},
        {"etype": "ATTDEF", "text": u"TAG"},
        {"etype": "INSERT", "attr_texts": [u"A1", u""]},
        {"etype": "INSERT", "attr_texts": [u"A%d" % i for i in range(9)]},
        {"etype": "INSERT", "attr_texts": [u"A1"], "bbox": [0, 0, 900, 100]},
        {"etype": "INSERT", "attr_texts": [u"A1"], "bbox": [0, 0, 800, 100]},
        {"etype": "LWPOLYLINE"},
    ]
    feature_key_cases = [
        None,
        {"layer": "0", "eff": 1, "tc": 0, "etype": "LWPOLYLINE"},
        {"layer": u" a-墙 ", "eff": 0, "tc": 0, "etype": "line"},
        {"layer": "0", "eff": -5, "tc": 0, "etype": "CIRCLE"},
        {"layer": "0", "eff": 256, "tc": 0, "etype": "ARC"},
        {"layer": "0", "eff": None, "tc": 0, "etype": "TEXT"},
        {"layer": "0", "eff": 3, "tc": 16711680, "etype": "LWPOLYLINE"},
        {"layer": "0", "eff": "bad", "tc": "bad", "etype": "TEXT"},
        {"layer": "", "etype": "LINE"},
    ]
    match_feature_cases = [
        {
            "entities": [
                {"handle": "a1", "layer": "0", "eff": 1, "tc": 0, "etype": "LWPOLYLINE"},
                {"handle": "a2", "layer": "0", "eff": 1, "tc": 0, "etype": "LWPOLYLINE"},
                {"handle": "a3", "layer": u"杂质隔离层", "eff": 1, "tc": 0, "etype": "LWPOLYLINE"},
                {"handle": "a4", "layer": "0", "eff": 2, "tc": 0, "etype": "LWPOLYLINE"},
                {"handle": "a5", "layer": "0", "eff": 1, "tc": 0, "etype": "CIRCLE"},
                {"handle": "a2", "layer": "0", "eff": 1, "tc": 0, "etype": "LWPOLYLINE"},
            ],
            "samples": ["A1", "MISSING"],
            "clean_layer": u"杂质隔离层",
        },
        {
            "entities": [{"handle": "a1", "layer": "0", "eff": 1, "etype": "LINE"}],
            "samples": ["NOPE"],
            "clean_layer": u"杂质隔离层",
        },
    ]
    manual_keep_cases = [
        {
            "entities": [
                {"handle": "A1", "layer": "0", "etype": "LWPOLYLINE"},
                {"handle": "A2", "layer": "0", "etype": "LWPOLYLINE"},
                {"handle": "A3", "layer": u"杂质隔离层", "etype": "LINE"},
                {"handle": "D1", "layer": "0", "etype": "DIMENSION"},
                {"handle": "T1", "layer": "0", "etype": "TEXT", "text": u"A1"},
                {"handle": "T2", "layer": "0", "etype": "TEXT", "text": u"备注说明：厚10mm铝材"},
                {"handle": "T3", "layer": "0", "etype": "MTEXT", "text": u"{\\fSimSun;一号门头灯箱}\\P客户要求：暖白光"},
                {"handle": "T4", "layer": "0", "etype": "TEXT", "text": u"   "},
            ],
            "picked": ["a1", "EXTRA"],
            "options": {
                "clean_mode": "hide",
                "use_clean_output_layer": True,
                "sample_handles": ["a1", "A1"],
                "auto_matched_handles": ["x1"],
                "feature_keys": ["0|ACI:7|LWPOLYLINE"],
            },
        },
        {
            "entities": [
                {"handle": "A1", "layer": "0", "etype": "LWPOLYLINE"},
                {"handle": "A2", "layer": "0", "etype": "CIRCLE"},
            ],
            "picked": ["A1"],
            "options": {"clean_mode": "lock_dim", "use_clean_output_layer": False},
        },
    ]
    eff_text_h_cases = [
        {"text_height": 25.0, "h_dim": 100.0},
        {"text_height": 0.1, "h_dim": 42.5},
        {"text_height": 0.0, "h_dim": 0.0},
    ]

    canon_etype_cases = [
        "AcDbPolyline", "POLYLINE", "AcDbBlockReference", "p", "c", "l", "a", "t", "m", "CIRCLE", "HATCH", ""
    ]
    poly_ap_cases = [
        {"pts": [[0, 0], [100, 0], [100, 50], [0, 50]], "bulges": [0, 0, 0, 0], "closed": True},
        {"pts": [[0, 0], [100, 0]], "bulges": [1.0, 1.0], "closed": True},
        {"pts": [[0, 0], [100, 0]], "bulges": [1e-4, 0.0], "closed": True},
        {"pts": [[1e6, -1e6], [1e6 + 50, -1e6], [1e6 + 50, -1e6 + 30]], "bulges": [0, 0.25, 0], "closed": False},
        {"pts": [[0, 0]], "bulges": [0], "closed": True},
    ]
    arc_bbox_cases = [
        {"p0": [0, 0], "p1": [0, 100], "bulge": 1.0, "xmin": 0, "ymin": 0, "xmax": 0, "ymax": 100},
        {"p0": [0, 0], "p1": [0, 100], "bulge": -1.0, "xmin": 0, "ymin": 0, "xmax": 0, "ymax": 100},
        {"p0": [0, 0], "p1": [0, 100], "bulge": 1e-10, "xmin": 1, "ymin": 2, "xmax": 3, "ymax": 4},
        {"p0": [0, 0], "p1": [100, 0], "bulge": 0.4, "xmin": 0, "ymin": 0, "xmax": 100, "ymax": 0},
    ]
    poly_bbox_cases = [
        {"pts": [], "bulges": [], "closed": True},
        {"pts": [[0, 0], [100, 0]], "bulges": [1.0, 1.0], "closed": True},
        {"pts": [[0, 0], [100, 0], [100, 50]], "bulges": [0.5, 0.0, 0.5], "closed": False},
    ]
    style_cases = [
        {"style": [7, 16777215], "allowed": [[7, 0]]},
        {"style": [7, 0], "allowed": [[7, 16777215]]},
        {"style": [3, 0], "allowed": [[7, 0], [1, 0]]},
        {"style": [3, 12345], "allowed": [[3, 12345]]},
    ]
    sample_closed_cases = [
        {"pts": [[0, 0], [100, 0]], "bulges": [1.0, 1.0]},
        {"pts": [[0, 0], [100, 0], [100, 50], [0, 50]], "bulges": [0.0, 0.25, 0.0, -0.5]},
    ]
    pip_cases = [
        {"px": 50, "py": 25, "poly": [[0, 0], [100, 0], [100, 50], [0, 50]]},
        {"px": 150, "py": 25, "poly": [[0, 0], [100, 0], [100, 50], [0, 50]]},
        {"px": 50, "py": 50, "poly": [[0, 0], [100, 0]]},
    ]
    point_in_closed_cases = [
        {"px": 10, "py": 10, "ent": {"handle": "C1", "etype": "CIRCLE", "center": [10, 10], "radius": 20}},
        {"px": 30, "py": 10, "ent": {"handle": "C1", "etype": "CIRCLE", "center": [10, 10], "radius": 20}},
        {"px": 50, "py": 50, "ent": {"handle": "P1", "etype": "LWPOLYLINE", "closed": True, "pts": [[0, 50], [100, 50]], "bulges": [1.0, 1.0]}},
        {"px": 50, "py": 105, "ent": {"handle": "P1", "etype": "LWPOLYLINE", "closed": True, "pts": [[0, 50], [100, 50]], "bulges": [1.0, 1.0]}},
    ]
    probe_cases = [
        {"ent": {"handle": "C1", "etype": "CIRCLE", "center": [12, 34], "radius": 5}},
        {"ent": {"handle": "P1", "etype": "LWPOLYLINE", "closed": True, "pts": [[0, 0], [100, 0], [100, 50], [0, 50]]}},
        {"ent": {"handle": "U1", "etype": "LWPOLYLINE", "closed": True, "pts": [[0, 0], [100, 0], [100, 100], [80, 100], [80, 20], [20, 20], [20, 100], [0, 100]]}},
        {"ent": {"handle": "B1", "etype": "LWPOLYLINE", "closed": True, "bbox": [10, 20, 30, 40]}},
    ]
    box_pred_cases = [
        {"a": [0, 0, 100, 100], "b": [10, 10, 90, 90], "tol": 0.05},
        {"a": [0, 0, 100, 100], "b": [100.5, 0, 120, 100], "tol": 0.0},
        {"a": [0, 0, 100, 100], "b": [100.5, 0, 120, 100], "tol": 1.0},
    ]
    grid_cases = [
        {
            "bboxes": [[0, 0, 10, 10], [5, 5, 15, 15], None, [0, 0, 5000, 5000], [100, 100, 120, 120]],
            "cell_size": 0.0,
            "max_item_cells": 64,
            "max_query_cells": 256,
            "queries": [
                {"box": [2, 2, 8, 8], "pad": 1.0},
                {"box": [105, 105, 110, 110], "pad": 0.0},
                {"box": [0, 0, 2000, 2000], "pad": 0.0},
            ],
        },
        {
            "bboxes": [[0, 0, 10, 10], [0, 0, 20, 20], [50, 50, 60, 60]],
            "cell_size": 5.0,
            "max_item_cells": 4,
            "max_query_cells": 4,
            "queries": [{"box": [0, 0, 100, 100], "pad": 0.0}],
        },
    ]
    arrowhead_cases = [
        {"handle": "A1", "etype": "LWPOLYLINE", "closed": False, "pts": [[0, 0], [6, 8], [12, 0]]},
        {"handle": "A2", "etype": "LWPOLYLINE", "closed": False, "pts": [[0, 0], [60, 80], [120, 0]]},
        {"handle": "A3", "etype": "LWPOLYLINE", "closed": False, "pts": [[0, 0], [5, 1], [10, 0]]},
    ]
    pt_seg_dist_cases = [
        {"px": 5, "py": 5, "p0": [0, 0], "p1": [10, 0]},
        {"px": -3, "py": 4, "p0": [0, 0], "p1": [10, 0]},
        {"px": 3, "py": 4, "p0": [0, 0], "p1": [0, 0]},
    ]
    segs_intersect_cases = []
    for s in (1e-3, 1.0, 1e4):
        segs_intersect_cases.append({"a1": [0, 0], "a2": [s, s], "b1": [0, s], "b2": [s, 0]})
        segs_intersect_cases.append({"a1": [0, 0], "a2": [s, 0], "b1": [0, 0.5 * s], "b2": [s, 0.5 * s]})
    segs_intersect_cases.append({"a1": [0, 0], "a2": [1e4, 0], "b1": [0, 1e-2], "b2": [1e4, 2e-2]})
    segs_intersect_cases.append({"a1": [0, 0], "a2": [10, 0], "b1": [5, 0], "b2": [15, 0]})

    open_pts_cases = [
        {"handle": "O1", "etype": "LINE", "start_pt": [0, 100], "end_pt": [100, 0], "bbox": [0, 0, 100, 100]},
        {"handle": "O2", "etype": "ARC", "bbox": [1, 2, 3, 4]},
    ]
    open_touch_cases = [
        {
            "open_ent": {"handle": "O1", "etype": "LINE", "closed": False, "pts": [[50, 100], [50, 120]], "bbox": [50, 100, 50, 120]},
            "contour_ent": {"handle": "P1", "etype": "LWPOLYLINE", "closed": True, "pts": [[0, 50], [100, 50]], "bulges": [1.0, 1.0], "bbox": [0, 0, 100, 100]},
            "tol": 2.0,
        },
        {
            "open_ent": {"handle": "O2", "etype": "LINE", "closed": False, "pts": [[0, 0], [50, 50]]},
            "contour_ent": {"handle": "C1", "etype": "CIRCLE", "center": [0, 0], "radius": 30},
            "tol": 5.0,
        },
        {
            "open_ent": {"handle": "O3", "etype": "LINE", "closed": False, "pts": [[200, 200], [250, 250]]},
            "contour_ent": {"handle": "C1", "etype": "CIRCLE", "center": [0, 0], "radius": 30},
            "tol": 5.0,
        },
    ]
    loop_chain_cases = [
        {
            "open_ents": [
                {"handle": "L1", "etype": "LINE", "closed": False, "pts": [[0, 0], [200, 0]]},
                {"handle": "L2", "etype": "LINE", "closed": False, "pts": [[201, 0], [201, 150]]},
                {"handle": "L3", "etype": "LINE", "closed": False, "pts": [[201, 150], [0, 150]]},
                {"handle": "L4", "etype": "LINE", "closed": False, "pts": [[0, 150], [0, 1]]},
                {"handle": "T1", "etype": "LINE", "closed": False, "pts": [[201, 0], [240, 0]]},  # dangle
                {"handle": "DIV", "etype": "LINE", "closed": False, "pts": [[100, 0.2], [100, 149.8]]},  # T-junction divider
                {"handle": "SC", "etype": "LWPOLYLINE", "closed": False, "pts": [[500, 0], [600, 0], [600, 80], [500, 80], [500, 2]]},
            ],
            "min_loop_dim": 20.0,
            "join_tol": 8.0,
            "max_loop_dim": 25000.0,
        },
    ]

    normalize_cases = [
        None,
        {"handle": "", "etype": "LINE"},
        {"handle": "BLK", "in_block": True, "etype": "LINE"},
        {"h": "c1", "ty": "C", "layer": " L1 ", "eff": 3, "tc": 0, "pts": [[0, 0], [20, 0]]},
        {"handle": "p1", "type": "POLYLINE", "eff_color": 256, "true_color": -1, "closed": False,
         "pts": [[0, 0], [100, 0], [100, 80], [0, 80], [0, 0.1]], "bul": [0, 0, 0, 0, 0]},
        {"handle": "deg", "etype": "LWPOLYLINE", "closed": True, "pts": [[0, 0], [10, 0]], "bulges": [0, 0]},
        {"handle": "ins", "etype": "AcDbBlockReference", "block_name": " *U42 ", "sub_colors": [1, 998, 2, 1], "attr_texts": [u"{\\fSimSun;A1}", u"  "]},
        {"handle": "txt", "etype": "MTEXT", "text": u"{\\fSimSun;120mm}", "text_height": -5.0, "bbox": [0, 0, 50, 20]},
    ]

    # Cleanup plan test suites
    cleanup_plan_cases = []

    # 1. V2 test_a4_impurity_isolation_and_lisp_balance
    cleanup_plan_cases.append({
        "name": "v2_a4_impurity_isolation",
        "entities": [
            {"h": "F1", "etype": "LWPOLYLINE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 4.0e7, "nv": 4, "bbox": [0, 0, 8000, 5000],
             "pts": [[0, 0], [8000, 0], [8000, 5000], [0, 5000]], "text": ""},
            {"h": "W1", "etype": "LWPOLYLINE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 1.2e6, "nv": 4, "bbox": [500, 500, 2500, 1100],
             "pts": [[500, 500], [2500, 500], [2500, 1100], [500, 1100]], "text": ""},
            {"h": "W1_IN", "etype": "LWPOLYLINE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 8.0e5, "nv": 4, "bbox": [560, 560, 2440, 1040],
             "pts": [[560, 560], [2440, 560], [2440, 1040], [560, 1040]], "text": ""},
            {"h": "W2", "etype": "LWPOLYLINE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 1.0e6, "nv": 4, "bbox": [3500, 500, 5500, 1000],
             "pts": [[3500, 500], [5500, 500], [5500, 1000], [3500, 1000]], "text": ""},
            {"h": "H_IN", "etype": "CIRCLE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 78.5, "nv": 2, "bbox": [3600, 700, 3610, 710],
             "center": [3605, 705], "radius": 5.0, "text": ""},
            {"h": "H_OUT1", "etype": "CIRCLE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 78.5, "nv": 2, "bbox": [7000, 4000, 7010, 4010],
             "center": [7005, 4005], "radius": 5.0, "text": ""},
            {"h": "H_OUT2", "etype": "CIRCLE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 78.5, "nv": 2, "bbox": [7050, 4000, 7060, 4010],
             "center": [7055, 4005], "radius": 5.0, "text": ""},
            {"h": "H_OUT3", "etype": "CIRCLE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 78.5, "nv": 2, "bbox": [7100, 4000, 7110, 4010],
             "center": [7105, 4005], "radius": 5.0, "text": ""},
            {"h": "H_OUT4", "etype": "CIRCLE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 78.5, "nv": 2, "bbox": [7150, 4000, 7160, 4010],
             "center": [7155, 4005], "radius": 5.0, "text": ""},
            {"h": "H_OUT5", "etype": "CIRCLE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 78.5, "nv": 2, "bbox": [7200, 4000, 7210, 4010],
             "center": [7205, 4005], "radius": 5.0, "text": ""},
            {"h": "H_OUT6", "etype": "CIRCLE", "layer": u"A-天花", "eff": 234, "tc": 0,
             "closed": True, "area": 78.5, "nv": 2, "bbox": [7250, 4000, 7260, 4010],
             "center": [7255, 4005], "radius": 5.0, "text": ""},
            {"h": "D1", "etype": "DIMENSION", "layer": "DIM", "eff": 3, "tc": 0,
             "closed": False, "area": 0.0, "nv": 0, "bbox": [500, 1200, 2500, 1300], "text": ""},
            {"h": "C1", "etype": "LINE", "layer": "CLUTTER", "eff": 5, "tc": 0,
             "closed": False, "area": 0.0, "nv": 2, "bbox": [100, 100, 200, 200], "text": ""},
            {"h": "T1", "etype": "MTEXT", "layer": "Defpoints", "eff": 234, "tc": 0,
             "closed": False, "area": 0.0, "nv": 0, "bbox": [1000, 700, 1080, 760],
             "text": u"{\\fSimSun|b0|i0;A1}"},
            {"h": "T2", "etype": "MTEXT", "layer": "Defpoints", "eff": 234, "tc": 0,
             "closed": False, "area": 0.0, "nv": 0, "bbox": [100, 4500, 3000, 4700],
             "text": u"造型直长35275.4mm，展开面积12.5平方米，合计18件，注意切割方向"},
        ],
        "picked": ["W1", "T1"],
        "options": {},
    })

    # 2. V2 replay fixture
    fx_path = os.path.join(V2_ROOT, "tests", "fixtures", "overlap_and_clean_snapshot.json")
    with io.open(fx_path, "r", encoding="utf-8") as fh:
        fx = json.load(fh)
    cleanup_plan_cases.append({
        "name": "v2_replay_fixture",
        "entities": fx["cleanup_entities"],
        "picked": fx["cleanup_picked"],
        "options": {"clean_layer": fx["custom_clean_layer"], "clean_mode": "hide"},
    })

    # 3. V2 fuzz exact seed 20261224
    rng = random.Random(20261224)
    ic_fuzz = []
    for idx in range(45):
        h = "%X" % (0x100 + idx)
        ox = rng.choice((-1.0e6, 0.0, 1.0e6, rng.uniform(-500.0, 500.0)))
        oy = rng.choice((-1.0e6, 0.0, 1.0e6, rng.uniform(-500.0, 500.0)))
        w = rng.choice((0.0, 0.01, 0.04, 1.0, 200.0))
        ht = rng.choice((0.0, 0.01, 0.04, 1.0, 150.0))
        pts = _rect_pts(ox, oy, w, ht)
        bul = [0.0, rng.choice((0.0, 0.2, -0.3)), 0.0, 0.0]
        ic_fuzz.append({
            "handle": h,
            "etype": rng.choice(("LWPOLYLINE", "LINE", "CIRCLE", "TEXT", "HATCH")),
            "layer": rng.choice((u"0", u"LAYER_A", u"杂质隔离层")),
            "eff": rng.choice((1, 2, 7)),
            "tc": 0,
            "closed": (idx % 2 == 0),
            "pts": pts[:2] if idx % 5 == 0 else pts,
            "bulges": bul[:2] if idx % 5 == 0 else bul,
            "center": [ox, oy],
            "radius": max(0.0, w * 0.5),
            "text": u"T%d" % idx,
        })
    fuzz_picked = [e["handle"] for e in ic_fuzz if e["etype"] == "LWPOLYLINE"][:2]
    cleanup_plan_cases.append({
        "name": "v2_fuzz_seed_20261224",
        "entities": ic_fuzz,
        "picked": fuzz_picked,
        "options": {"clean_layer": u"杂质隔离层"},
    })

    # 4. Rich targeted rule coverage (frames, rings, glyphs, micro-rects, blocks, open cutlines, texts, pure white)
    rich_ents = [
        # Giant rect frame (>12m^2) enclosing 0 closed kids + 4 open/text
        {"handle": "GF", "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "tc": 16777215,
         "closed": True, "pts": _rect_pts(0, 0, 5000, 3000)},
        {"handle": "P1", "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "tc": 0,
         "closed": True, "pts": _rect_pts(10000, 0, 800, 600)},
        {"handle": "P1_IN", "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "tc": 0,
         "closed": True, "pts": _rect_pts(10100, 100, 600, 400)},
        # Concentric hollow ring (protected)
        {"handle": "RING_O", "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "tc": 0,
         "closed": True, "pts": _rect_pts(12000, 0, 1000, 1000)},
        {"handle": "RING_I", "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "tc": 0,
         "closed": True, "pts": _rect_pts(12100, 100, 800, 800)},
        # Cutline crossing P1 & floating non-cutline
        {"handle": "CUT1", "etype": "LINE", "layer": "0", "eff": 7, "tc": 0,
         "closed": False, "pts": [[10000, 300], [10800, 300]]},
        {"handle": "FLOAT1", "etype": "LINE", "layer": "0", "eff": 7, "tc": 0,
         "closed": False, "pts": [[15000, 15000], [15200, 15000]]},
        # Floating micro arrowhead
        {"handle": "ARR1", "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "tc": 0,
         "closed": False, "pts": [[20000, 0], [20006, 8], [20012, 0]]},
        # Exploded vector glyph (nv>=9, small)
        {"handle": "GLY1", "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "tc": 0,
         "closed": True, "pts": [[30000 + i, (i % 2) * 5] for i in range(10)]},
        # Micro sliver
        {"handle": "SLV1", "etype": "LINE", "layer": "0", "eff": 7, "tc": 0,
         "closed": False, "pts": [[40000, 0], [40000.5, 0]]},
        # Blocks: named, anonymous matching, anonymous wrong color, anonymous truncated, attr block
        {"handle": "BLK_NAMED", "etype": "INSERT", "layer": "0", "eff": 7, "block_name": "LED_99", "sub_colors": [7], "bbox": [10050, 50, 10200, 150]},
        {"handle": "BLK_U_OK", "etype": "INSERT", "layer": "0", "eff": 1, "block_name": "*U10", "sub_colors": [7], "bbox": [10050, 50, 10200, 150]},
        {"handle": "BLK_U_BAD", "etype": "INSERT", "layer": "0", "eff": 1, "block_name": "*U11", "sub_colors": [5], "bbox": [10050, 50, 10200, 150]},
        {"handle": "BLK_U_TR", "etype": "INSERT", "layer": "0", "eff": 1, "block_name": "*U12", "sub_colors": [7, 998], "bbox": [10050, 50, 10200, 150]},
        {"handle": "BLK_ATTR", "etype": "INSERT", "layer": "0", "eff": 2, "block_name": "TAG", "attr_texts": [u"BH2"], "bbox": [10000, 0, 10100, 80]},
        # Texts
        {"handle": "TX_KEEP", "etype": "TEXT", "layer": "0", "eff": 7, "text": u"A1", "text_height": 60.0},
        {"handle": "TX_EMPTY", "etype": "TEXT", "layer": "0", "eff": 7, "text": u"   ", "text_height": 60.0},
        {"handle": "TX_MICRO", "etype": "TEXT", "layer": "0", "eff": 7, "text": u"LL70", "text_height": 10.0},
        {"handle": "TX_DIM", "etype": "TEXT", "layer": "0", "eff": 3, "text": u"120mm", "text_height": 50.0},
        {"handle": "TX_NOTE", "etype": "TEXT", "layer": "0", "eff": 7, "text": u"灯箱发光说明：厚10mm", "text_height": 60.0},
        # Protected plugin layer & already isolated layer
        {"handle": "PROT1", "etype": "LWPOLYLINE", "layer": u"切割图层", "eff": 1, "closed": True, "pts": _rect_pts(0, 0, 100, 100)},
        {"handle": "ISO1", "etype": "LWPOLYLINE", "layer": u"杂质隔离层", "eff": 8, "closed": True, "pts": _rect_pts(0, 0, 100, 100)},
        # Clutter type
        {"handle": "HT1", "etype": "HATCH", "layer": "0", "eff": 7, "bbox": [10000, 0, 10100, 100]},
        # 4 items inside GF
        {"handle": "GF_O1", "etype": "LINE", "layer": "0", "eff": 3, "pts": [[100, 100], [200, 200]]},
        {"handle": "GF_O2", "etype": "LINE", "layer": "0", "eff": 3, "pts": [[300, 100], [400, 200]]},
        {"handle": "GF_O3", "etype": "LINE", "layer": "0", "eff": 3, "pts": [[500, 100], [600, 200]]},
        {"handle": "GF_T1", "etype": "TEXT", "layer": "0", "eff": 3, "text": u"X1", "bbox": [700, 100, 800, 200]},
    ]
    # Add 5 repeated micro accessory rects inside P1
    for i in range(5):
        rich_ents.append({
            "handle": "MR_%d" % i, "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "tc": 0,
            "closed": True, "pts": _rect_pts(10200 + i * 20, 200, 8, 5),
        })
    cleanup_plan_cases.append({
        "name": "rich_rules_with_open_pick",
        "entities": rich_ents,
        "picked": ["P1", "CUT1", "TX_KEEP"],
        "options": {},
    })
    cleanup_plan_cases.append({
        "name": "rich_rules_empty_pick",
        "entities": rich_ents,
        "picked": ["NONEXISTENT"],
        "options": {},
    })
    cleanup_plan_cases.append({
        "name": "rich_rules_closed_only_pick",
        "entities": rich_ents,
        "picked": ["P1"],
        "options": {},
    })

    # 5. Real 大货图 entity samples from PureCS align fixtures
    real_ents = _load_real_align_entities(max_contours=60, max_texts=30)
    if real_ents:
        real_closed = [e["handle"] for e in real_ents if e["etype"] != "TEXT"]
        real_text = [e["handle"] for e in real_ents if e["etype"] == "TEXT"]
        cleanup_plan_cases.append({
            "name": "real_fixture_contours_only",
            "entities": real_ents,
            "picked": real_closed[:2],
            "options": {},
        })
        if real_text:
            cleanup_plan_cases.append({
                "name": "real_fixture_contours_plus_text",
                "entities": real_ents,
                "picked": real_closed[:1] + real_text[:1],
                "options": {"protected_layers": ["CUSTOM_PROT"]},
            })

    benchmark_cases = [
        {"all": rich_ents, "picked": ["P1", "CUT1", "TX_KEEP", "BLK_ATTR", "HT1"]},
        {"all": rich_ents, "picked": ["TX_KEEP"]},
    ]

    verify_cases = [
        {
            "entities": [
                {"handle": "P1", "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "closed": True, "pts": _rect_pts(0, 0, 100, 100)},
                {"handle": "D1", "etype": "DIMENSION", "layer": "0", "eff": 3},
                {"handle": "U1", "etype": "INSERT", "layer": "0", "eff": 1, "block_name": "*U9", "block_colors": [7], "bbox": [10, 10, 20, 20]},
                {"handle": "U2", "etype": "INSERT", "layer": "0", "eff": 1, "block_name": "*U10", "sub_colors": [7], "bbox": [10, 10, 20, 20]},
                {"handle": "C1", "etype": "LINE", "layer": "0", "eff": 7, "pts": [[0, 0], [50, 50]]},
                {"handle": "F1", "etype": "LWPOLYLINE", "layer": "0", "eff": 7, "closed": True, "pts": _rect_pts(0, 0, 5000, 5000)},
            ],
            "plan": {
                "keep_handles": ["P1"],
                "isolate_handles": ["P1", "D1", "U1", "U2", "C1", "F1"],
                "isolate_reasons": {
                    "P1": "unselected_color",
                    "D1": "annotation_or_hatch_type",
                    "U1": "unselected_block",
                    "U2": "unselected_block",
                    "C1": "open_clutter_unselected",
                    "F1": "enclosing_frame",
                },
                "protected_sample_colors": [7],
                "sample_summary": {"closed_styles": [[7, 0]], "open_styles": [[7, 0]]},
            },
            "picked": ["P1"],
        }
    ]

    return {
        "mode_cases": mode_cases,
        "scope_cases": scope_cases,
        "clean_handle_cases": clean_handle_cases,
        "strip_text_cases": strip_text_cases,
        "dim_numeric_cases": dim_numeric_cases,
        "compact_label_cases": compact_label_cases,
        "protected_raw_cases": protected_raw_cases,
        "feature_key_cases": feature_key_cases,
        "match_feature_cases": match_feature_cases,
        "manual_keep_cases": manual_keep_cases,
        "eff_text_h_cases": eff_text_h_cases,
        "canon_etype_cases": canon_etype_cases,
        "poly_ap_cases": poly_ap_cases,
        "arc_bbox_cases": arc_bbox_cases,
        "poly_bbox_cases": poly_bbox_cases,
        "style_cases": style_cases,
        "sample_closed_cases": sample_closed_cases,
        "pip_cases": pip_cases,
        "point_in_closed_cases": point_in_closed_cases,
        "probe_cases": probe_cases,
        "box_pred_cases": box_pred_cases,
        "grid_cases": grid_cases,
        "arrowhead_cases": arrowhead_cases,
        "pt_seg_dist_cases": pt_seg_dist_cases,
        "segs_intersect_cases": segs_intersect_cases,
        "open_pts_cases": open_pts_cases,
        "open_touch_cases": open_touch_cases,
        "loop_chain_cases": loop_chain_cases,
        "normalize_cases": normalize_cases,
        "benchmark_cases": benchmark_cases,
        "cleanup_plan_cases": cleanup_plan_cases,
        "verify_cases": verify_cases,
    }


def _to_v2_ent(d):
    if d is None:
        return None
    out = dict(d)
    for k in ("pts", "center", "start_pt", "end_pt"):
        if k in out and out[k] is not None:
            if k == "pts":
                out[k] = [tuple(p) for p in out[k]]
            else:
                out[k] = tuple(out[k])
    if "bbox" in out and out["bbox"] is not None:
        out["bbox"] = tuple(out["bbox"])
    return out


def _norm_plan_dict(p):
    return {
        "keep_handles": list(p.get("keep_handles") or []),
        "isolate_handles": list(p.get("isolate_handles") or []),
        "isolate_reasons": dict(p.get("isolate_reasons") or {}),
        "reason_counts": dict(p.get("reason_counts") or {}),
        "clean_layer": p.get("clean_layer"),
        "clean_output_layer": p.get("clean_output_layer", ""),
        "clean_mode": p.get("clean_mode"),
        "already_isolated": int(p.get("already_isolated", 0)),
        "protected_plugin_count": int(p.get("protected_plugin_count", 0)),
        "protected_sample_colors": list(p.get("protected_sample_colors") or []),
        "auto_reverted_handles": list(p.get("auto_reverted_handles") or []),
        "empty_selection": bool(p.get("empty_selection", False)),
    }


def main():
    exe_path = os.path.join(HERE, "ImpurityCompareRunner.exe")
    fd_in, in_path = tempfile.mkstemp(prefix="imp_in_", suffix=".json")
    os.close(fd_in)
    fd_out, out_path = tempfile.mkstemp(prefix="imp_out_", suffix=".json")
    os.close(fd_out)

    passed = 0
    failed = 0

    def check(label, got, want, numeric=False):
        nonlocal_box[0] += 1
        ok = (got == want) if (not numeric or want is None or got is None) else (
            _list_close(got, want) if isinstance(want, (list, tuple)) else _close(got, want)
        )
        if ok:
            return
        nonlocal_box[1] += 1
        print("FAIL [%s]:\n  got : %r\n  want: %r" % (label, got, want))

    nonlocal_box = [0, 0]
    try:
        _compile_runner(exe_path)
        cases = _build_cases()
        with io.open(in_path, "w", encoding="utf-8") as fh:
            fh.write(json.dumps(cases, ensure_ascii=False))
        proc = subprocess.Popen([exe_path, in_path, out_path], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        out, err = proc.communicate()
        if proc.returncode != 0:
            raise RuntimeError("Runner failed (%d): %s" % (proc.returncode, err.decode("utf-8", errors="replace")))
        with io.open(out_path, "r", encoding="utf-8") as fh:
            cs = json.load(fh)

        # Text functions
        for i, v in enumerate(cases["mode_cases"]):
            check("mode[%d]" % i, cs["mode_results"][i], ic_txt.normalize_clean_mode(v))
        for i, v in enumerate(cases["scope_cases"]):
            check("scope[%d]" % i, cs["scope_results"][i], ic_txt.normalize_clean_scope(v))
        for i, v in enumerate(cases["clean_handle_cases"]):
            check("clean_handle[%d]" % i, cs["clean_handle_results"][i], ic_txt._clean_handle(v))
        for i, v in enumerate(cases["strip_text_cases"]):
            check("strip_text[%d]" % i, cs["strip_text_results"][i], ic_txt.strip_cad_text(v))
        for i, v in enumerate(cases["dim_numeric_cases"]):
            check("dim_numeric[%d](%r)" % (i, v), cs["dim_numeric_results"][i], ic_txt._is_dim_numeric_text(v))
        for i, v in enumerate(cases["compact_label_cases"]):
            check("compact_label[%d](%r)" % (i, v), cs["compact_label_results"][i], ic_txt._is_compact_label_text(v))
        for i, v in enumerate(cases["protected_raw_cases"]):
            check("protected_raw[%d]" % i, cs["protected_raw_results"][i], ic_txt._is_protected_dim_or_label_raw(v))
        for i, v in enumerate(cases["feature_key_cases"]):
            check("feature_key[%d]" % i, cs["feature_key_results"][i], ic_txt.entity_feature_key(v))
        for i, c in enumerate(cases["match_feature_cases"]):
            wm, wk = ic_txt.match_entities_by_feature(c["entities"], c["samples"], c["clean_layer"])
            check("match_feature[%d].matched" % i, cs["match_feature_results"][i]["matched"], wm)
            check("match_feature[%d].keys" % i, cs["match_feature_results"][i]["keys"], wk)
        for i, c in enumerate(cases["manual_keep_cases"]):
            wp = ic_txt.build_manual_keep_plan(c["entities"], c["picked"], c["options"])
            gp = cs["manual_keep_results"][i]
            for k in ("keep_handles", "move_to_output_handles", "preserved_handles",
                      "isolate_handles", "isolate_reasons", "reason_counts",
                      "clean_layer", "use_clean_output_layer", "clean_output_layer",
                      "clean_mode", "already_isolated", "sample_summary"):
                check("manual_keep[%d].%s" % (i, k), gp[k], wp[k])
        for i, c in enumerate(cases["eff_text_h_cases"]):
            check("eff_text_h[%d]" % i, cs["eff_text_h_results"][i], ic_txt._effective_text_height(c), numeric=True)

        # Geometry functions
        for i, v in enumerate(cases["canon_etype_cases"]):
            check("canon_etype[%d]" % i, cs["canon_etype_results"][i], ic_geo._canon_etype(v))
        for i, c in enumerate(cases["poly_ap_cases"]):
            wa, wp = ic_geo._poly_area_and_perim([tuple(p) for p in c["pts"]], c["bulges"], c["closed"])
            check("poly_ap[%d]" % i, cs["poly_ap_results"][i], [wa, wp], numeric=True)
        for i, c in enumerate(cases["arc_bbox_cases"]):
            wb = ic_geo._arc_bbox_expand(tuple(c["p0"]), tuple(c["p1"]), c["bulge"], c["xmin"], c["ymin"], c["xmax"], c["ymax"])
            check("arc_bbox[%d]" % i, cs["arc_bbox_results"][i], list(wb), numeric=True)
        for i, c in enumerate(cases["poly_bbox_cases"]):
            wb = ic_geo._poly_bbox([tuple(p) for p in c["pts"]], c["bulges"], c["closed"])
            check("poly_bbox[%d]" % i, cs["poly_bbox_results"][i], list(wb) if wb is not None else None, numeric=True)
        for i, c in enumerate(cases["style_cases"]):
            st = tuple(c["style"])
            al = set(tuple(x) for x in c["allowed"])
            check("style[%d].canon" % i, cs["style_results"][i]["canon"], list(ic_geo._canon_style(st)))
            check("style[%d].in" % i, cs["style_results"][i]["in"], ic_geo._style_in(st, al))
        for i, c in enumerate(cases["sample_closed_cases"]):
            wd = ic_geo._sample_closed_poly([tuple(p) for p in c["pts"]], c["bulges"])
            check("sample_closed[%d]" % i, cs["sample_closed_results"][i], [list(p) for p in wd], numeric=True)
        for i, c in enumerate(cases["pip_cases"]):
            check("pip[%d]" % i, cs["pip_results"][i], ic_geo._pip_ray(c["px"], c["py"], [tuple(p) for p in c["poly"]]))
        for i, c in enumerate(cases["point_in_closed_cases"]):
            we = ic_cls._normalize_entity(_to_v2_ent(c["ent"]))
            check("point_in_closed[%d]" % i, cs["point_in_closed_results"][i], ic_geo._point_in_closed_entity(c["px"], c["py"], we))
        for i, c in enumerate(cases["probe_cases"]):
            we = ic_cls._normalize_entity(_to_v2_ent(c["ent"]))
            wp = ic_geo._sample_probe_point(we)
            check("probe[%d]" % i, cs["probe_results"][i], list(wp) if wp is not None else None, numeric=True)
        for i, c in enumerate(cases["box_pred_cases"]):
            a, b = tuple(c["a"]), tuple(c["b"])
            check("box_pred[%d].contains" % i, cs["box_pred_results"][i]["contains"], ic_geo._bbox_strictly_contains(a, b, c["tol"]))
            check("box_pred[%d].overlap" % i, cs["box_pred_results"][i]["overlap"], ic_geo._bboxes_overlap(a, b, c["tol"]))
        for i, c in enumerate(cases["grid_cases"]):
            bbs = [tuple(b) if b is not None else None for b in c["bboxes"]]
            cs_val = c["cell_size"] if c["cell_size"] > 0.0 else None
            gi = ic_geo._build_bbox_grid(bbs, cell_size=cs_val, max_item_cells=c["max_item_cells"])
            for qi, q in enumerate(c["queries"]):
                wh = sorted(ic_geo._query_bbox_grid(gi, tuple(q["box"]), pad=q["pad"], max_query_cells=c["max_query_cells"]))
                check("grid[%d][%d]" % (i, qi), cs["grid_results"][i][qi], wh)
        for i, c in enumerate(cases["arrowhead_cases"]):
            we = ic_cls._normalize_entity(_to_v2_ent(c))
            check("arrowhead[%d]" % i, cs["arrowhead_results"][i], ic_geo._is_acute_arrowhead(we))
        for i, c in enumerate(cases["pt_seg_dist_cases"]):
            wd = ic_geo._point_to_seg_dist(c["px"], c["py"], tuple(c["p0"]), tuple(c["p1"]))
            check("pt_seg_dist[%d]" % i, cs["pt_seg_dist_results"][i], wd, numeric=True)
        for i, c in enumerate(cases["segs_intersect_cases"]):
            wi = ic_geo._segs_intersect(tuple(c["a1"]), tuple(c["a2"]), tuple(c["b1"]), tuple(c["b2"]))
            check("segs_intersect[%d]" % i, cs["segs_intersect_results"][i], wi)
        for i, c in enumerate(cases["open_pts_cases"]):
            we = ic_cls._normalize_entity(_to_v2_ent(c))
            wp = ic_geo._open_sample_points(we)
            check("open_pts[%d]" % i, cs["open_pts_results"][i], [list(p) for p in wp], numeric=True)
        for i, c in enumerate(cases["open_touch_cases"]):
            oe = ic_cls._normalize_entity(_to_v2_ent(c["open_ent"]))
            ce = ic_cls._normalize_entity(_to_v2_ent(c["contour_ent"]))
            check("open_touch[%d]" % i, cs["open_touch_results"][i], ic_geo._open_touches_contour_boundary(oe, ce, c["tol"]))
        for i, c in enumerate(cases["loop_chain_cases"]):
            oes = [ic_cls._normalize_entity(_to_v2_ent(r)) for r in c["open_ents"]]
            wk, wb = ic_geo._find_loop_chained_open_info(oes, c["min_loop_dim"], c["join_tol"], c["max_loop_dim"])
            check("loop_chain[%d].kept" % i, cs["loop_chain_results"][i]["kept"], sorted(wk))
            check("loop_chain[%d].bboxes" % i, cs["loop_chain_results"][i]["bboxes"], [list(b) for b in wb], numeric=True)

        # Classify functions
        for i, c in enumerate(cases["normalize_cases"]):
            we = None if c is None else ic_cls._normalize_entity(_to_v2_ent(c))
            ge = cs["normalize_results"][i]
            if we is None:
                check("normalize[%d]" % i, ge, None)
            else:
                for k in ("handle", "etype", "family", "layer", "eff", "tc", "closed", "nv", "clean_text", "block_name", "sub_colors_truncated"):
                    check("normalize[%d].%s" % (i, k), ge[k], we[k])
                for k in ("area", "perim", "gap", "w", "h_dim", "max_dim", "min_dim", "text_height"):
                    check("normalize[%d].%s" % (i, k), ge[k], we[k], numeric=True)
                check("normalize[%d].bbox" % i, ge["bbox"], list(we["bbox"]) if we["bbox"] is not None else None, numeric=True)
                check("normalize[%d].sub_colors" % i, ge["sub_colors"], list(we["sub_colors"]))
                check("normalize[%d].attr_texts" % i, ge["attr_texts"], list(we["attr_texts"]))

        for i, c in enumerate(cases["benchmark_cases"]):
            all_e = [ic_cls._normalize_entity(_to_v2_ent(r)) for r in c["all"]]
            all_e = [e for e in all_e if e is not None]
            pset = set(ic_txt._clean_handle(h) for h in c["picked"])
            pe = [e for e in all_e if e["handle"] in pset]
            wb = ic_cls._induce_sample_style_benchmarks(pe, all_e)
            gb = cs["benchmark_results"][i]
            check("benchmark[%d].closed_styles" % i, gb["closed_styles"], [list(s) for s in sorted(wb["closed_styles"])])
            check("benchmark[%d].open_styles" % i, gb["open_styles"], [list(s) for s in sorted(wb["open_styles"])])
            check("benchmark[%d].text_styles" % i, gb["text_styles"], [list(s) for s in sorted(wb["text_styles"])])
            check("benchmark[%d].insert_styles" % i, gb["insert_styles"], [list(s) for s in sorted(wb["insert_styles"])])
            check("benchmark[%d].insert_blocks" % i, gb["insert_blocks"], sorted(wb["insert_blocks"]))
            check("benchmark[%d].picked_small_circle" % i, gb["picked_small_circle"], wb["picked_small_circle"])
            check("benchmark[%d].picked_small_rect" % i, gb["picked_small_rect"], wb["picked_small_rect"])
            check("benchmark[%d].ref_contour_dim" % i, gb["ref_contour_dim"], wb["ref_contour_dim"], numeric=True)
            check("benchmark[%d].min_loop_dim" % i, gb["min_loop_dim"], wb["min_loop_dim"], numeric=True)

        for i, c in enumerate(cases["cleanup_plan_cases"]):
            name = c["name"]
            v2_ents = [_to_v2_ent(r) for r in c["entities"]]
            wp = ic.build_cleanup_plan(v2_ents, c["picked"], options=c["options"])
            gp = cs["cleanup_plan_results"][i]
            check("plan[%s]" % name, _norm_plan_dict(gp), _norm_plan_dict(wp))
            ws = wp["sample_summary"]
            gs = gp["sample_summary"]
            check("plan[%s].summary.picked" % name, gs["picked_count"], ws["picked_count"])
            check("plan[%s].summary.closed_styles" % name, gs["closed_styles"], [list(s) for s in ws.get("closed_styles") or []])
            check("plan[%s].summary.open_styles" % name, gs["open_styles"], [list(s) for s in ws.get("open_styles") or []])
            check("plan[%s].summary.text_styles" % name, gs["text_styles"], [list(s) for s in ws.get("text_styles") or []])
            if not wp.get("empty_selection"):
                check("plan[%s].summary.ref_dim" % name, gs["ref_contour_dim"], ws["ref_contour_dim"], numeric=True)

        for i, c in enumerate(cases["verify_cases"]):
            v2_ents = [_to_v2_ent(r) for r in c["entities"]]
            wp = ic.verify_cleanup_invariants(v2_ents, json.loads(json.dumps(c["plan"])), picked_handles=c["picked"])
            gp = cs["verify_results"][i]
            for k in ("keep_handles", "isolate_handles", "isolate_reasons", "reason_counts", "auto_reverted_handles"):
                check("verify[%d].%s" % (i, k), gp[k], wp[k])

        check("cancel_triggered", cs["cancel_triggered"], True)

        passed = nonlocal_box[0] - nonlocal_box[1]
        failed = nonlocal_box[1]
        print("PARITY SUMMARY: total=%d passed=%d failed=%d" % (nonlocal_box[0], passed, failed))
        if failed != 0:
            sys.exit(1)
    finally:
        for p in (exe_path, in_path, out_path):
            try:
                if os.path.exists(p):
                    os.remove(p)
            except OSError:
                pass


if __name__ == "__main__":
    main()
