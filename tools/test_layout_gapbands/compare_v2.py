# -*- coding: utf-8 -*-
"""Compare PureCS GapBandsAndVerify against V2 Python (pure offline)."""
from __future__ import print_function

import copy
import glob
import io
import json
import math
import os
import subprocess
import sys
import time

sys.dont_write_bytecode = True

HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
CSC = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
TOLERANCE = 1.0e-4


def _find_v2_root():
    parent = os.path.dirname(PURECS_ROOT)
    candidates = []
    for name in os.listdir(parent):
        root = os.path.join(parent, name)
        target = os.path.join(
            root, "src", "core", "layout", "gap_bands_and_verify.py")
        if os.path.isfile(target):
            candidates.append(root)
    if not candidates:
        raise RuntimeError("Cannot find V2 project with gap_bands_and_verify.py")
    for root in candidates:
        if os.path.basename(root).startswith("CAD") and not root.endswith("PureCS"):
            return root
    return candidates[0]


V2_ROOT = _find_v2_root()
sys.path.insert(0, os.path.join(V2_ROOT, "src"))

from core import align as align_core  # noqa: E402
from core.layout import gap_bands_and_verify as gb  # noqa: E402
from core.layout.options_and_pieces import (  # noqa: E402
    PROFILE_STEP,
    collect_selected_pieces,
    normalize_options,
)
from core.layout.packing_strategy import (  # noqa: E402
    _build_synthetic_groups_for_unlabeled,
    _pack_boards,
    _selection_box,
)

DATASETS = [
    u"666",
    u"众屹26-10-05订单非标亚克力",
    u"2026-12-4-华俊鹏",
]


def _read_json(path):
    with io.open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def _write_json(path, value):
    with io.open(path, "w", encoding="utf-8") as handle:
        json.dump(value, handle, ensure_ascii=False, separators=(",", ":"))


def _sources():
    paths = []
    for path in sorted(glob.glob(os.path.join(
            PURECS_ROOT, "src", "Contracts", "*.cs"))):
        paths.append(path)
    paths.append(os.path.join(
        PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs"))
    for pattern in (
        os.path.join(PURECS_ROOT, "src", "Core", "Align", "*.cs"),
        os.path.join(PURECS_ROOT, "src", "Core", "Layout", "*.cs"),
    ):
        for path in sorted(glob.glob(pattern)):
            if path not in paths:
                paths.append(path)
    paths.append(os.path.join(HERE, "GapBandsCompareRunner.cs"))
    return paths


def _compile(exe_path):
    cmd = [
        CSC,
        "/nologo",
        "/target:exe",
        "/platform:x86",
        "/warn:4",
        "/warnaserror+",
        "/codepage:65001",
        "/r:System.dll",
        "/r:System.Drawing.dll",
        "/out:" + exe_path,
    ] + _sources()
    proc = subprocess.Popen(
        cmd, cwd=PURECS_ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    out, _ = proc.communicate()
    if not isinstance(out, str):
        try:
            out = out.decode("mbcs", "replace")
        except (LookupError, UnicodeError):
            out = out.decode("utf-8", "replace")
    print("[compile] exit=%d sources=%d" % (proc.returncode, len(cmd) - 10))
    if out.strip():
        print(out.rstrip())
    if proc.returncode != 0:
        raise RuntimeError("csc compile failed")


def _clean_text(t):
    if not t:
        return None
    out = {}
    for k in (
        "handle", "etype", "layer", "raw", "label", "text",
        "insert", "height", "width", "actual_width", "actual_height",
        "rotation", "ll", "ur",
    ):
        if k in t and t[k] is not None:
            out[k] = t[k]
    return out


def _clean_contour(r):
    out = {}
    for k in (
        "handle", "etype", "layer", "closed", "color", "effective_color",
        "area", "length", "radius", "flags", "ll", "ur", "p10", "bulges",
    ):
        if k in r and r[k] is not None:
            out[k] = r[k]
    return out


def _clean_group(g):
    return {
        "label": g.get("label") or u"",
        "bbox": list(g["bbox"]) if g.get("bbox") else None,
        "text": _clean_text(g.get("text")),
        "members": [_clean_contour(m) for m in (g.get("members") or [])],
        "unlabeled": bool(g.get("unlabeled")),
    }


def _extract_item_loops(item, vertices):
    psets = align_core.member_point_sets(
        item.get("members") or (), vertices, max_sag=0.1)
    rot_pt = item.get("rotation_point") or (0.0, 0.0)
    rot_ang = float(item.get("rotation_angle") or 0.0)
    rot_x, rot_y = float(rot_pt[0]), float(rot_pt[1])
    cosine = math.cos(rot_ang)
    sine = math.sin(rot_ang)
    dx = float(item.get("shape_dx") or 0.0)
    dy = float(item.get("shape_dy") or 0.0)
    loops = []
    for ps in psets:
        if len(ps) < 2:
            continue
        moved = []
        for pt in ps:
            px = float(pt[0]) - rot_x
            py = float(pt[1]) - rot_y
            moved.append([
                rot_x + px * cosine - py * sine + dx,
                rot_y + px * sine + py * cosine + dy,
            ])
        loops.append(moved)
    return loops


def _serialize_band_map(bm):
    out = {}
    for k in sorted(bm.keys()):
        out[str(k)] = [[float(s[0]), float(s[1])] for s in bm[k]]
    return out


def _serialize_single_bands(bm):
    out = {}
    for k in sorted(bm.keys()):
        out[str(k)] = [float(bm[k][0]), float(bm[k][1])]
    return out


def _serialize_profile_band_input(item):
    profile = item["profile"]
    spans = []
    for row in profile.get("spans") or ():
        if not row:
            spans.append(None)
        else:
            spans.append([[float(s[0]), float(s[1])] for s in row])
    return {
        "base": int(item["profile_base"]),
        "x0": float(item["shape_target"][0]),
        "spans": spans,
    }


def _make_profile_map_py(prof_data):
    spans_tuple = tuple(
        tuple((float(s[0]), float(s[1])) for s in row) if row else ()
        for row in prof_data["spans"]
    )
    bands = tuple(
        (i, row[0][0]) for i, row in enumerate(spans_tuple) if row
    )
    prof = {"spans": spans_tuple, "bands": bands}
    return gb._ProfileBandMap(prof, prof_data["base"], prof_data["x0"])


def _cmp_float(a, b, tol=TOLERANCE):
    if a is None and b is None:
        return True
    if a is None or b is None:
        return False
    return abs(float(a) - float(b)) <= tol


def _cmp_box(a, b, tol=TOLERANCE):
    if a is None and b is None:
        return True
    if a is None or b is None or len(a) != 4 or len(b) != 4:
        return False
    return all(_cmp_float(a[i], b[i], tol) for i in range(4))


def _cmp_pt(a, b, tol=TOLERANCE):
    if a is None and b is None:
        return True
    if a is None or b is None or len(a) != 2 or len(b) != 2:
        return False
    return _cmp_float(a[0], b[0], tol) and _cmp_float(a[1], b[1], tol)


def _strip_profile_key(boards):
    cloned = copy.deepcopy(boards)
    for b in cloned:
        for it in b.get("items") or []:
            it.pop("_profile_key", None)
    return cloned


def _main():
    t0 = time.time()
    exe_path = os.path.join(HERE, "GapBandsCompareRunner.exe")
    _compile(exe_path)
    failures = []
    passed = 0
    golden_root = os.path.join(PURECS_ROOT, "tests", "golden", "v2_baseline")

    # 1. gap_check_thresholds
    threshold_cases = []
    threshold_py = []
    test_gaps = [None, -2.0, 0.0, 1.0e-7, 1.0e-6, 0.1, 0.4, 0.5, 1.0, 1.2, 1.5, 5.0, 15.0]
    for g in test_gaps:
        for mode in ("preverify", "validate", "cad_verify", "other"):
            threshold_cases.append({"piece_gap": g, "mode": mode})
            threshold_py.append(gb.gap_check_thresholds(g, mode=mode))

    # 2. Synthetic single & multi outline bands (negative Y, exact boundary, holes)
    outline_single_cases = [
        {
            "name": "neg_rect",
            "step": 1.5,
            "points": [[-10.0, -7.5], [12.0, -7.5], [12.0, 6.0], [-10.0, 6.0]],
        },
        {
            "name": "slanted_tri",
            "step": 2.0,
            "points": [[0.0, 0.0], [10.0, 4.0], [3.0, 11.5]],
        },
    ]
    outline_multi_cases = [
        {
            "name": "neg_outer_with_hole",
            "step": 1.5,
            "loops": [
                [[-20.0, -15.0], [20.0, -15.0], [20.0, 15.0], [-20.0, 15.0]],
                [[-6.0, -6.0], [6.0, -6.0], [6.0, 6.0], [-6.0, 6.0]],
            ],
        },
        {
            "name": "boundary_horizontal_edges",
            "step": 1.5,
            "loops": [
                [[0.0, 0.0], [10.0, 0.0], [10.0, 3.0], [5.0, 3.0], [5.0, 6.0], [0.0, 6.0]],
            ],
        },
    ]
    min_gap_cases = [
        {
            "name": "synth_neg_disjoint_multi",
            "kind": "multi",
            "step": 1.5,
            "search_gap": 20.0,
            "stop_below": None,
            "fast_mode": False,
            "first_loops": [
                [[-20.0, -15.0], [0.0, -15.0], [0.0, 15.0], [-20.0, 15.0]],
            ],
            "second_loops": [
                [[5.5, -10.0], [25.0, -10.0], [25.0, 10.0], [5.5, 10.0]],
            ],
        },
        {
            "name": "synth_nested_hole_gap",
            "kind": "multi",
            "step": 1.5,
            "search_gap": 15.0,
            "stop_below": None,
            "fast_mode": False,
            "first_loops": [
                [[0.0, 0.0], [40.0, 0.0], [40.0, 40.0], [0.0, 40.0]],
                [[10.0, 10.0], [30.0, 10.0], [30.0, 30.0], [10.0, 30.0]],
            ],
            "second_loops": [
                [[15.0, 15.0], [25.0, 15.0], [25.0, 25.0], [15.0, 25.0]],
            ],
        },
    ]
    overlap_cases = [
        {
            "name": "synth_touching",
            "step": 1.5,
            "tol": 0.5,
            "first_loops": [[[0.0, 0.0], [10.0, 0.0], [10.0, 10.0], [0.0, 10.0]]],
            "second_loops": [[[9.8, 0.0], [20.0, 0.0], [20.0, 10.0], [9.8, 10.0]]],
        },
        {
            "name": "synth_penetrating",
            "step": 1.5,
            "tol": 0.5,
            "first_loops": [[[0.0, 0.0], [10.0, 0.0], [10.0, 10.0], [0.0, 10.0]]],
            "second_loops": [[[9.0, 0.0], [20.0, 0.0], [20.0, 10.0], [9.0, 10.0]]],
        },
    ]

    dataset_cases = []
    dataset_py = []

    for ds_name in DATASETS:
        pb_in = _read_json(os.path.join(golden_root, ds_name, "pb_input.json"))
        raw_opts = pb_in.get("options")
        opts = normalize_options(raw_opts)
        scan = pb_in["scan"]
        verts = scan.get("vertices_map") or {}
        contours = scan.get("contours") or []
        texts = scan.get("texts") or []
        sel_list = [str(h).strip().upper()
                    for h in (pb_in.get("selected_handles") or [])
                    if str(h).strip()]
        sel_set = set(sel_list)
        sel_contours = [
            r for r in contours
            if str(r.get("handle") or "").strip().upper() in sel_set
        ]
        plan = align_core.build_groups(texts, sel_contours, verts, {})
        groups = plan.get("groups") or []
        col = collect_selected_pieces(
            plan, sel_set, verts, opts["inner_w"], opts["inner_h"],
            features=opts["layout_pian_features"])
        if col["missing_handles"]:
            missing_set = set(col["missing_handles"])
            synth_groups = _build_synthetic_groups_for_unlabeled(
                contours, missing_set, verts)
            if synth_groups:
                synth_col = collect_selected_pieces(
                    {"groups": synth_groups}, missing_set, verts,
                    opts["inner_w"], opts["inner_h"],
                    features=opts["layout_pian_features"])
                col["pieces"].extend(synth_col["pieces"])

        dbox = _selection_box(contours, sel_set)
        if not dbox:
            dbox = align_core.robust_anchor_box(
                [p.get("component_box") for p in col["pieces"]])

        # Pack once for preverify & sample real piece loops/pairs
        boards, _items = _pack_boards(
            copy.deepcopy(col["pieces"]), dbox, opts, verts,
            progress_cb=None, skip_labels=True)

        # Sample up to 3 real items for _global_outline_bands_multi + _global_bands_min_gap
        sample_items = []
        for b in boards:
            for it in b.get("items") or []:
                loops = _extract_item_loops(it, verts)
                if loops:
                    sample_items.append((it, loops))
                if len(sample_items) >= 4:
                    break
            if len(sample_items) >= 4:
                break

        for idx, (it, loops) in enumerate(sample_items[:2]):
            outline_single_cases.append({
                "name": "%s_item%d_outer" % (ds_name, idx),
                "step": PROFILE_STEP,
                "points": loops[0],
            })
            outline_multi_cases.append({
                "name": "%s_item%d_multi" % (ds_name, idx),
                "step": PROFILE_STEP,
                "loops": loops,
            })

        # Pairwise real gaps (multi BandMap & ProfileBandMap)
        if len(sample_items) >= 2:
            it0, loops0 = sample_items[0]
            it1, loops1 = sample_items[1]
            pg = float(opts.get("piece_gap") or 15.0)
            for stop_val, fast in ((None, False), (pg + 2.0, True)):
                min_gap_cases.append({
                    "name": "%s_multi_pair_stop%s_fast%s" % (ds_name, stop_val, fast),
                    "kind": "multi",
                    "step": PROFILE_STEP,
                    "search_gap": max(pg, 20.0),
                    "stop_below": stop_val,
                    "fast_mode": fast,
                    "first_loops": loops0,
                    "second_loops": loops1,
                })
                if it0.get("profile") and it1.get("profile") and \
                        it0.get("profile_base") is not None and \
                        it1.get("profile_base") is not None:
                    min_gap_cases.append({
                        "name": "%s_prof_pair_stop%s_fast%s" % (ds_name, stop_val, fast),
                        "kind": "profile",
                        "step": PROFILE_STEP,
                        "search_gap": max(pg, 20.0),
                        "stop_below": stop_val,
                        "fast_mode": fast,
                        "first": _serialize_profile_band_input(it0),
                        "second": _serialize_profile_band_input(it1),
                    })
            overlap_cases.append({
                "name": "%s_pair_overlap" % ds_name,
                "step": PROFILE_STEP,
                "tol": 0.5,
                "first_loops": loops0,
                "second_loops": loops1,
            })

        # Preverify runs: normal gap, zero gap, small gap, inflated gap (to trigger violations)
        base_pg = float(opts.get("piece_gap") or 0.0)
        pv_gaps = [base_pg, 0.0, 0.5, base_pg + 10.0]
        pv_py = []
        for g in pv_gaps:
            fast_v = gb._global_band_preverify(boards, g, verts, PROFILE_STEP)
            fb_boards = _strip_profile_key(boards)
            fb_v = gb._global_band_preverify(fb_boards, g, verts, PROFILE_STEP)
            pv_py.append({
                "gap": g,
                "fast": [[v[0], v[1], v[2], float(v[3])] for v in fast_v],
                "fallback": [[v[0], v[1], v[2], float(v[3])] for v in fb_v],
            })

        # Full _pack_with_preverify_heal
        h_boards, h_items, h_notes, h_clean = gb._pack_with_preverify_heal(
            copy.deepcopy(col["pieces"]), dbox, opts, verts,
            progress_cb=None, return_preverify_clean=True)
        heal_items_py = []
        for b in h_boards:
            for it in b.get("items") or []:
                lt = it.get("label_target")
                lb = it.get("label_box")
                heal_items_py.append({
                    "board_index": b.get("index"),
                    "label": it.get("label") or u"",
                    "shape_target": [float(v) for v in it["shape_target"]],
                    "label_target": [float(lt[0]), float(lt[1])] if lt else None,
                    "label_box": [float(v) for v in lb] if lb else None,
                    "label_rotation": (
                        None if it.get("label_rotation") is None
                        else float(it["label_rotation"])
                    ),
                })

        dataset_cases.append({
            "name": ds_name,
            "options": raw_opts,
            "groups": [_clean_group(g) for g in groups],
            "contours": [_clean_contour(c) for c in contours],
            "selected_handles": sel_list,
            "vertices": verts,
            "drawing_box": list(dbox),
            "preverify_gaps": pv_gaps,
        })
        dataset_py.append({
            "name": ds_name,
            "preverify_runs": pv_py,
            "heal_board_count": len(h_boards),
            "heal_item_count": len(h_items),
            "heal_clean": bool(h_clean),
            "heal_notes": list(h_notes),
            "heal_items": heal_items_py,
        })

    # Compute expected Python outputs for single/multi/min_gap/overlap
    outline_single_py = [
        _serialize_single_bands(
            gb._global_outline_bands(c["points"], c["step"]))
        for c in outline_single_cases
    ]
    outline_multi_py = [
        _serialize_band_map(
            gb._global_outline_bands_multi(c["loops"], c["step"]))
        for c in outline_multi_cases
    ]
    min_gap_py = []
    for c in min_gap_cases:
        if c["kind"] == "profile":
            m1 = _make_profile_map_py(c["first"])
            m2 = _make_profile_map_py(c["second"])
        else:
            m1 = gb._global_outline_bands_multi(c["first_loops"], c["step"])
            m2 = gb._global_outline_bands_multi(c["second_loops"], c["step"])
        old_fast = gb._GLOBAL_GAP_FAST_MODE
        gb._GLOBAL_GAP_FAST_MODE = bool(c["fast_mode"])
        try:
            g = gb._global_bands_min_gap(
                m1, m2, c["step"], c["search_gap"],
                stop_below=c["stop_below"])
        finally:
            gb._GLOBAL_GAP_FAST_MODE = old_fast
        min_gap_py.append(None if g is None else float(g))

    overlap_py = []
    for c in overlap_cases:
        m1 = gb._global_outline_bands_multi(c["first_loops"], c["step"])
        m2 = gb._global_outline_bands_multi(c["second_loops"], c["step"])
        overlap_py.append(bool(gb._bands_interior_overlap(m1, m2, tol=c["tol"])))

    cases_path = os.path.join(HERE, "_tmp_cases.json")
    res_path = os.path.join(HERE, "_tmp_results.json")
    try:
        _write_json(cases_path, {
            "thresholdCases": threshold_cases,
            "outlineSingleCases": outline_single_cases,
            "outlineMultiCases": outline_multi_cases,
            "minGapCases": min_gap_cases,
            "overlapCases": overlap_cases,
            "datasetCases": dataset_cases,
        })
        proc = subprocess.Popen(
            [exe_path, cases_path, res_path],
            cwd=HERE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        out, _ = proc.communicate()
        if not isinstance(out, str):
            out = out.decode("utf-8", "replace")
        if proc.returncode != 0:
            raise RuntimeError("runner failed (%d): %s" % (proc.returncode, out))
        res = _read_json(res_path)
    finally:
        for p in (exe_path, cases_path, res_path):
            if os.path.isfile(p):
                os.remove(p)

    # Compare thresholdCases
    for i, (py_t, cs_t) in enumerate(zip(threshold_py, res["thresholdCases"])):
        c = threshold_cases[i]
        ok = (
            bool(py_t[0]) == bool(cs_t["zero_gap_mode"]) and
            _cmp_float(py_t[1], cs_t["threshold"], 1e-9) and
            _cmp_float(py_t[2], cs_t["overlap_tol"], 1e-9)
        )
        if ok:
            passed += 1
        else:
            failures.append("threshold[%s,%s]: py=%r cs=%r" % (
                c["piece_gap"], c["mode"], py_t, cs_t))

    # Compare outlineSingleCases
    for i, (py_b, cs_b) in enumerate(zip(outline_single_py, res["outlineSingleCases"])):
        name = outline_single_cases[i]["name"]
        if set(py_b.keys()) != set(cs_b.keys()):
            failures.append("outline_single[%s]: keys py=%d cs=%d" % (
                name, len(py_b), len(cs_b)))
            continue
        bad = None
        for k in py_b:
            pv, cv = py_b[k], cs_b[k]
            if not (_cmp_float(pv[0], cv[0]) and _cmp_float(pv[1], cv[1])):
                bad = (k, pv, cv)
                break
        if bad is None:
            passed += 1
        else:
            failures.append("outline_single[%s] band %s: py=%r cs=%r" % (
                name, bad[0], bad[1], bad[2]))

    # Compare outlineMultiCases
    for i, (py_b, cs_b) in enumerate(zip(outline_multi_py, res["outlineMultiCases"])):
        name = outline_multi_cases[i]["name"]
        if set(py_b.keys()) != set(cs_b.keys()):
            only_py = sorted(set(py_b.keys()) - set(cs_b.keys()))[:5]
            only_cs = sorted(set(cs_b.keys()) - set(py_b.keys()))[:5]
            failures.append("outline_multi[%s]: keys py=%d cs=%d only_py=%r only_cs=%r" % (
                name, len(py_b), len(cs_b), only_py, only_cs))
            continue
        bad = None
        for k in py_b:
            pv, cv = py_b[k], cs_b[k]
            if len(pv) != len(cv):
                bad = (k, pv, cv)
                break
            for s1, s2 in zip(pv, cv):
                if not (_cmp_float(s1[0], s2[0]) and _cmp_float(s1[1], s2[1])):
                    bad = (k, pv, cv)
                    break
            if bad is not None:
                break
        if bad is None:
            passed += 1
        else:
            failures.append("outline_multi[%s] band %s: py=%r cs=%r" % (
                name, bad[0], bad[1], bad[2]))

    # Compare minGapCases
    for i, (py_g, cs_g) in enumerate(zip(min_gap_py, res["minGapCases"])):
        name = min_gap_cases[i]["name"]
        if _cmp_float(py_g, cs_g):
            passed += 1
        else:
            failures.append("min_gap[%s]: py=%r cs=%r" % (name, py_g, cs_g))

    # Compare overlapCases
    for i, (py_o, cs_o) in enumerate(zip(overlap_py, res["overlapCases"])):
        name = overlap_cases[i]["name"]
        if bool(py_o) == bool(cs_o):
            passed += 1
        else:
            failures.append("overlap[%s]: py=%r cs=%r" % (name, py_o, cs_o))

    # Compare datasetCases (preverify + heal)
    for py_ds, cs_ds in zip(dataset_py, res["datasetCases"]):
        ds_name = py_ds["name"]
        for py_pv, cs_pv in zip(py_ds["preverify_runs"], cs_ds["preverify_runs"]):
            g = py_pv["gap"]
            for branch in ("fast", "fallback"):
                pv_list = py_pv[branch]
                cv_list = cs_pv[branch]
                tag = "preverify[%s,gap=%s,%s]" % (ds_name, g, branch)
                if len(pv_list) != len(cv_list):
                    failures.append("%s: len py=%d cs=%d (py0=%r cs0=%r)" % (
                        tag, len(pv_list), len(cv_list),
                        pv_list[:2], cv_list[:2]))
                    continue
                bad = None
                for v1, v2 in zip(pv_list, cv_list):
                    if (v1[0] != v2[0] or v1[1] != v2[1] or v1[2] != v2[2] or
                            not _cmp_float(v1[3], v2[3])):
                        bad = (v1, v2)
                        break
                if bad is None:
                    passed += 1
                else:
                    failures.append("%s: py=%r cs=%r" % (tag, bad[0], bad[1]))

        tag_h = "heal[%s]" % ds_name
        if (py_ds["heal_board_count"] != cs_ds["heal_board_count"] or
                py_ds["heal_item_count"] != cs_ds["heal_item_count"] or
                py_ds["heal_clean"] != cs_ds["heal_clean"] or
                py_ds["heal_notes"] != cs_ds["heal_notes"]):
            failures.append(
                "%s meta: py=(b=%d,i=%d,clean=%s,notes=%r) cs=(b=%d,i=%d,clean=%s,notes=%r)"
                % (tag_h, py_ds["heal_board_count"], py_ds["heal_item_count"],
                   py_ds["heal_clean"], py_ds["heal_notes"],
                   cs_ds["heal_board_count"], cs_ds["heal_item_count"],
                   cs_ds["heal_clean"], cs_ds["heal_notes"]))
        else:
            bad = None
            for pi, ci in zip(py_ds["heal_items"], cs_ds["heal_items"]):
                if (pi["board_index"] != ci["board_index"] or
                        pi["label"] != ci["label"] or
                        not _cmp_box(pi["shape_target"], ci["shape_target"]) or
                        not _cmp_pt(pi["label_target"], ci["label_target"]) or
                        not _cmp_box(pi["label_box"], ci["label_box"]) or
                        not _cmp_float(pi["label_rotation"], ci["label_rotation"])):
                    bad = (pi, ci)
                    break
            if bad is None:
                passed += 1
            else:
                failures.append("%s item: py=%r cs=%r" % (tag_h, bad[0], bad[1]))

    elapsed = time.time() - t0
    print("[summary] passed=%d failed=%d elapsed=%.2fs" % (
        passed, len(failures), elapsed))
    for msg in failures[:20]:
        print("  FAIL:", msg)
    if failures:
        sys.exit(1)


if __name__ == "__main__":
    _main()
