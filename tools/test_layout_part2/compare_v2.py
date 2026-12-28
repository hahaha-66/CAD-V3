# -*- coding: utf-8 -*-
"""Compare PureCS Layout Part2 against V2 Python (pure offline)."""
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
        target = os.path.join(root, "src", "core", "layout", "packing_strategy.py")
        if os.path.isfile(target):
            candidates.append(root)
    if not candidates:
        raise RuntimeError("Cannot find V2 project with packing_strategy.py")
    for root in candidates:
        if os.path.basename(root).startswith("CAD") and not root.endswith("PureCS"):
            return root
    return candidates[0]


V2_ROOT = _find_v2_root()
sys.path.insert(0, os.path.join(V2_ROOT, "src"))

from core import align as align_core  # noqa: E402
from core.layout.options_and_pieces import (  # noqa: E402
    DEFAULT_LABEL_HEIGHT,
    collect_selected_pieces,
    layout_params,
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
    for path in sorted(glob.glob(os.path.join(PURECS_ROOT, "src", "Contracts", "*.cs"))):
        paths.append(path)
    paths.append(os.path.join(PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs"))
    for pattern in (
        os.path.join(PURECS_ROOT, "src", "Core", "Align", "*.cs"),
        os.path.join(PURECS_ROOT, "src", "Core", "Layout", "*.cs"),
    ):
        for path in sorted(glob.glob(pattern)):
            if path not in paths:
                paths.append(path)
    paths.append(os.path.join(HERE, "LayoutPart2CompareRunner.cs"))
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
        cmd, cwd=PURECS_ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT
    )
    out, _ = proc.communicate()
    if not isinstance(out, str):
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


def _extract_options_dict(opts):
    keys = (
        "board_w", "board_h", "left_margin", "right_margin",
        "top_margin", "bottom_margin", "edge_margin", "inner_w", "inner_h",
        "piece_gap", "label_gap", "label_col_gap", "label_row_gap",
        "board_gap", "board_offset_x", "pack_mode", "layout_layer",
        "frame_layer", "align_layer", "customer", "material", "quantity",
        "layout_pian_features",
    )
    out = {}
    for k in keys:
        val = opts.get(k)
        if k == "layout_pian_features":
            out[k] = list(val or [])
        else:
            out[k] = val
    return out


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


def _compare_options(tag, py_opt, cs_opt, failures):
    py_d = _extract_options_dict(py_opt)
    for k in sorted(py_d.keys()):
        pv = py_d[k]
        cv = cs_opt.get(k)
        if isinstance(pv, float):
            if not _cmp_float(pv, cv, 1e-9):
                failures.append("%s.%s: py=%r cs=%r" % (tag, k, pv, cv))
        else:
            if pv != cv:
                failures.append("%s.%s: py=%r cs=%r" % (tag, k, pv, cv))


def _main():
    failures = []
    passed = 0
    golden_root = os.path.join(PURECS_ROOT, "tests", "golden", "v2_baseline")

    norm_inputs = [
        ("default_none", None),
        ("default_empty", {}),
        ("compact_mode", {"pack_mode": "compact", "board_w": 2440, "board_h": 1220}),
        ("tail_reorder", {"pack_mode": "tail_reorder", "edge_margin": 20}),
        ("label_order_no_tail", {"pack_mode": "label_order_no_tail", "left_margin": 12, "right_margin": 18, "top_margin": 35, "bottom_margin": 9}),
        ("custom_layers_pian", {"layout_layer": u"自定义排版", "frame_layer": u"自定义框", "align_layer": u"自定义对齐", "layout_pian_features": u"P,片,PCS", "customer": u"客户A", "material": u"亚克力", "quantity": u"5"}),
        ("string_numbers", {"left_margin": "10.5", "right_margin": "12.25", "pack_mode": "box_select_order"}),
        ("legacy_edge_only", {"edge_margin": 25.0}),
    ]
    layout_inputs = [
        ("empty_layout", {}),
        ("flat_layout", {"board_width": 2500, "board_height": 2500, "edge_margin": 20, "piece_gap": 12, "pack_mode": "compact", "layout_pian_features": ["P", "X"]}),
        ("nested_params", {"board_width": 1000, "params": {"board_w": 1800, "board_h": 3000, "left_margin": 10, "right_margin": 10, "top_margin": 30, "bottom_margin": 10, "pack_mode": "tail_reorder"}}),
    ]

    norm_py = []
    for name, raw in norm_inputs:
        norm_py.append((name, normalize_options(raw)))

    lp_py = []
    for name, raw in layout_inputs:
        lp_py.append((name, layout_params(raw)))

    ds_cases = []
    ds_py = []
    for ds_name in DATASETS:
        pb_in = _read_json(os.path.join(golden_root, ds_name, "pb_input.json"))
        raw_opts = pb_in.get("options")
        opts = normalize_options(raw_opts)
        norm_inputs.append(("ds_" + ds_name, raw_opts))
        norm_py.append(("ds_" + ds_name, opts))
        layout_inputs.append(("ds_lp_" + ds_name, {"params": raw_opts}))
        lp_py.append(("ds_lp_" + ds_name, layout_params({"params": raw_opts})))

        scan = pb_in["scan"]
        verts = scan.get("vertices_map") or {}
        contours = scan.get("contours") or []
        texts = scan.get("texts") or []
        sel_list = [str(h).strip().upper() for h in (pb_in.get("selected_handles") or []) if str(h).strip()]
        sel_set = set(sel_list)
        sel_contours = [r for r in contours if str(r.get("handle") or "").strip().upper() in sel_set]
        plan = align_core.build_groups(texts, sel_contours, verts, {})
        groups = plan.get("groups") or []

        col = collect_selected_pieces(
            plan, sel_set, verts, opts["inner_w"], opts["inner_h"],
            features=opts["layout_pian_features"],
        )
        synth_count = 0
        if col["missing_handles"]:
            missing_set = set(col["missing_handles"])
            synth_groups = _build_synthetic_groups_for_unlabeled(contours, missing_set, verts)
            if synth_groups:
                synth_col = collect_selected_pieces(
                    {"groups": synth_groups}, missing_set, verts,
                    opts["inner_w"], opts["inner_h"],
                    features=opts["layout_pian_features"],
                )
                col["pieces"].extend(synth_col["pieces"])
                col["rejected"].extend(synth_col["rejected"])
                cov_all = set(col["covered_handles"]) | set(synth_col["covered_handles"])
                col["covered_handles"] = sorted(cov_all)
                col["missing_handles"] = sorted(sel_set - cov_all)
                synth_count = len(synth_col["pieces"])

        skipped_exc = []
        for m in col["missing_handles"]:
            skipped_exc.append(u"选中对象 %s 未归入任何编号切件" % m)
        for rej in col["rejected"]:
            detail = rej.get("reason") or u"无法排版"
            if rej.get("details"):
                detail += u"（%s）" % u"；".join(rej["details"])
            skipped_exc.append(u"%s：%s" % (rej.get("label") or u"未编号", detail))

        dbox = _selection_box(contours, sel_set)
        if not dbox:
            dbox = align_core.robust_anchor_box([p.get("component_box") for p in col["pieces"]])
        boards, items = _pack_boards(
            copy.deepcopy(col["pieces"]), dbox, opts, verts,
            progress_cb=None, skip_labels=True,
        )

        for extra_mode in ("box_select_order", "tail_reorder", "compact", "label_order_no_tail"):
            if extra_mode == opts["pack_mode"]:
                mode_label = ds_name
                mode_raw_opts = raw_opts
                mode_opts = opts
            else:
                mode_label = ds_name + "[" + extra_mode + "]"
                mode_raw_opts = copy.deepcopy(raw_opts) if raw_opts else {}
                mode_raw_opts["pack_mode"] = extra_mode
                mode_opts = normalize_options(mode_raw_opts)

            if extra_mode != opts["pack_mode"]:
                boards, items = _pack_boards(
                    copy.deepcopy(col["pieces"]), dbox, mode_opts, verts,
                    progress_cb=None, skip_labels=True,
                )
            ds_cases.append({
                "name": mode_label,
                "options": mode_raw_opts,
                "groups": [_clean_group(g) for g in groups],
                "contours": [_clean_contour(c) for c in contours],
                "selected_handles": sel_list,
                "vertices": verts,
                "drawing_box": list(dbox),
                "skip_labels": True,
                "run_synth": True,
            })
            ds_py.append({
                "name": mode_label,
                "options": mode_opts,
                "col": col,
                "synth_count": synth_count,
                "skipped_exceptions": skipped_exc,
                "boards": boards,
                "items": items,
            })

    bundle = {
        "normalizeCases": [{"name": n, "options": o} for n, o in norm_inputs],
        "layoutParamsCases": [{"name": n, "layout": l} for n, l in layout_inputs],
        "datasetCases": ds_cases,
    }

    exe_path = os.path.join(HERE, "LayoutPart2CompareRunner.exe")
    in_path = os.path.join(HERE, "_tmp_cases.json")
    out_path = os.path.join(HERE, "_tmp_results.json")
    try:
        _compile(exe_path)
        _write_json(in_path, bundle)
        t0 = time.time()
        proc = subprocess.Popen(
            [exe_path, in_path, out_path],
            cwd=HERE, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
        )
        stdout, stderr = proc.communicate()
        if proc.returncode != 0:
            if not isinstance(stderr, str):
                stderr = stderr.decode("utf-8", "replace")
            raise RuntimeError("Runner failed (%d): %s" % (proc.returncode, stderr))
        print("[runner] finished in %.2fs" % (time.time() - t0))
        res = _read_json(out_path)
    finally:
        for p in (exe_path, in_path, out_path):
            if os.path.isfile(p):
                os.remove(p)

    # 1. Compare normalize_options
    for idx, (name, py_opt) in enumerate(norm_py):
        cs_opt = res["normalizeCases"][idx]
        before = len(failures)
        _compare_options("normalize_options[%s]" % name, py_opt, cs_opt, failures)
        if len(failures) == before:
            passed += 1

    # 2. Compare layout_params
    for idx, (name, py_opt) in enumerate(lp_py):
        cs_opt = res["layoutParamsCases"][idx]
        before = len(failures)
        _compare_options("layout_params[%s]" % name, py_opt, cs_opt, failures)
        if len(failures) == before:
            passed += 1

    # 3. Compare datasets (collect_selected_pieces + skipped_exceptions + _pack_boards)
    for idx, py_ds in enumerate(ds_py):
        name = py_ds["name"]
        cs_ds = res["datasetCases"][idx]
        tag = "ds[%s]" % name
        before = len(failures)

        py_col = py_ds["col"]
        if len(py_col["pieces"]) != len(cs_ds["pieces"]):
            failures.append("%s.pieces.count: py=%d cs=%d" % (tag, len(py_col["pieces"]), len(cs_ds["pieces"])))
        else:
            for pi in range(len(py_col["pieces"])):
                pp = py_col["pieces"][pi]
                cp = cs_ds["pieces"][pi]
                if pp.get("label") != cp.get("label"):
                    failures.append("%s.pieces[%d].label: py=%r cs=%r" % (tag, pi, pp.get("label"), cp.get("label")))
                if list(pp.get("selected_handles") or []) != list(cp.get("handles") or []):
                    failures.append("%s.pieces[%d].handles: py=%r cs=%r" % (tag, pi, pp.get("selected_handles"), cp.get("handles")))
                for fk in ("source_left", "source_top", "rotation_angle", "width", "height"):
                    if not _cmp_float(pp.get(fk), cp.get(fk)):
                        failures.append("%s.pieces[%d].%s: py=%r cs=%r" % (tag, pi, fk, pp.get(fk), cp.get(fk)))
                if not _cmp_box(pp.get("component_box"), cp.get("component_box")):
                    failures.append("%s.pieces[%d].component_box: py=%r cs=%r" % (tag, pi, pp.get("component_box"), cp.get("component_box")))
                if not _cmp_box(pp.get("rotated_bbox"), cp.get("rotated_bbox")):
                    failures.append("%s.pieces[%d].rotated_bbox: py=%r cs=%r" % (tag, pi, pp.get("rotated_bbox"), cp.get("rotated_bbox")))

        if py_col["covered_handles"] != cs_ds["covered_handles"]:
            failures.append("%s.covered_handles mismatch: py=%d cs=%d" % (tag, len(py_col["covered_handles"]), len(cs_ds["covered_handles"])))
        if py_col["missing_handles"] != cs_ds["missing_handles"]:
            failures.append("%s.missing_handles mismatch: py=%r cs=%r" % (tag, py_col["missing_handles"], cs_ds["missing_handles"]))
        if py_ds["synth_count"] != cs_ds["synthetic_label_count"]:
            failures.append("%s.synth_count: py=%d cs=%d" % (tag, py_ds["synth_count"], cs_ds["synthetic_label_count"]))
        if py_ds["skipped_exceptions"] != cs_ds["skipped_exceptions"]:
            failures.append("%s.skipped_exceptions mismatch: py=%r cs=%r" % (tag, py_ds["skipped_exceptions"][:3], cs_ds["skipped_exceptions"][:3]))

        if len(failures) == before:
            passed += 1
            print("[PASS] %s collect_selected_pieces pieces=%d rejected=%d skipped=%d synth=%d" % (
                name, len(py_col["pieces"]), len(py_col["rejected"]),
                len(py_ds["skipped_exceptions"]), py_ds["synth_count"],
            ))
        else:
            print("[FAIL] %s collect_selected_pieces (%d diffs)" % (name, len(failures) - before))

        # _pack_boards
        before_pb = len(failures)
        py_boards = py_ds["boards"]
        cs_boards = cs_ds["boards"]
        max_err = 0.0
        if len(py_boards) != len(cs_boards):
            failures.append("%s.board_count: py=%d cs=%d" % (tag, len(py_boards), len(cs_boards)))
        if len(py_ds["items"]) != cs_ds["item_count"]:
            failures.append("%s.item_count: py=%d cs=%d" % (tag, len(py_ds["items"]), cs_ds["item_count"]))

        for bi in range(min(len(py_boards), len(cs_boards))):
            pb = py_boards[bi]
            cb = cs_boards[bi]
            if int(pb.get("index") or 0) != int(cb.get("index") or 0):
                failures.append("%s.b[%d].index: py=%r cs=%r" % (tag, bi, pb.get("index"), cb.get("index")))
            if int(pb.get("repeat_count") or 1) != int(cb.get("repeat_count") or 1):
                failures.append("%s.b[%d].repeat_count: py=%r cs=%r" % (tag, bi, pb.get("repeat_count"), cb.get("repeat_count")))
            if not _cmp_box(pb.get("box"), cb.get("box")):
                failures.append("%s.b[%d].box: py=%r cs=%r" % (tag, bi, pb.get("box"), cb.get("box")))
            if not _cmp_box(pb.get("inner_box"), cb.get("inner_box")):
                failures.append("%s.b[%d].inner_box: py=%r cs=%r" % (tag, bi, pb.get("inner_box"), cb.get("inner_box")))
            pitems = pb.get("items") or []
            citems = cb.get("items") or []
            if len(pitems) != len(citems):
                failures.append("%s.b[%d].items.len: py=%d cs=%d" % (tag, bi, len(pitems), len(citems)))
                continue
            for ii in range(len(pitems)):
                pi = pitems[ii]
                ci = citems[ii]
                if pi.get("label") != ci.get("label"):
                    failures.append("%s.b[%d].i[%d].label: py=%r cs=%r" % (tag, bi, ii, pi.get("label"), ci.get("label")))
                if list(pi.get("selected_handles") or []) != list(ci.get("handles") or []):
                    failures.append("%s.b[%d].i[%d].handles: py=%r cs=%r" % (tag, bi, ii, pi.get("selected_handles"), ci.get("handles")))
                if pi.get("profile_base") != ci.get("profile_base"):
                    failures.append("%s.b[%d].i[%d].profile_base: py=%r cs=%r" % (tag, bi, ii, pi.get("profile_base"), ci.get("profile_base")))
                for bk in ("slot_box", "shape_target"):
                    pbox = pi.get(bk)
                    cbox = ci.get(bk)
                    if pbox and cbox and len(pbox) == 4 and len(cbox) == 4:
                        for cidx in range(4):
                            err = abs(float(pbox[cidx]) - float(cbox[cidx]))
                            if err > max_err:
                                max_err = err
                    if not _cmp_box(pbox, cbox):
                        failures.append("%s.b[%d].i[%d].%s: py=%r cs=%r" % (tag, bi, ii, bk, pbox, cbox))
                for fk in ("shape_dx", "shape_dy", "rotation_angle", "width", "height"):
                    pv = pi.get(fk)
                    cv = ci.get(fk)
                    if pv is not None and cv is not None:
                        err = abs(float(pv) - float(cv))
                        if err > max_err:
                            max_err = err
                    if not _cmp_float(pv, cv):
                        failures.append("%s.b[%d].i[%d].%s: py=%r cs=%r" % (tag, bi, ii, fk, pv, cv))

        if len(failures) == before_pb:
            passed += 1
            print("[PASS] %s _pack_boards boards=%d items=%d max_err=%.2e" % (
                name, len(py_boards), len(py_ds["items"]), max_err,
            ))
        else:
            print("[FAIL] %s _pack_boards (%d diffs, max_err=%.2e)" % (
                name, len(failures) - before_pb, max_err,
            ))

    print("\nSUMMARY: passed=%d failed=%d" % (passed, len(failures)))
    for f in failures[:30]:
        print("  DIFF:", f)
    if len(failures) > 30:
        print("  ... and %d more diffs" % (len(failures) - 30))
    return 0 if not failures else 1


if __name__ == "__main__":
    sys.exit(_main())
