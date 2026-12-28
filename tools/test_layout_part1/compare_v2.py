# -*- coding: utf-8 -*-
"""Compare the PureCS Layout implementation against the V2 Python source.

The script is intentionally self-contained and only writes temporary files
inside ``tools/test_layout_part1``.  It never imports the V2 project with
bytecode writing enabled and never opens AutoCAD.
"""
from __future__ import print_function

import copy
import io
import json
import math
import os
import random
import subprocess
import sys
import time

sys.dont_write_bytecode = True


HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
CSC = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
TOL = 1.0e-6


def _find_v2_root():
    parent = os.path.dirname(PURECS_ROOT)
    candidates = []
    for name in os.listdir(parent):
        path = os.path.join(parent, name)
        if (os.path.isdir(path) and name.startswith("CAD") and
                "V1.7.16" in name and
                os.path.isfile(os.path.join(
                    path, "src", "core", "layout",
                    "profile_and_frontier.py"))):
            candidates.append(path)
    if not candidates:
        raise RuntimeError("V2 Python source directory was not found")
    for path in candidates:
        if "T3" in os.path.basename(path):
            return path
    return sorted(candidates)[0]


V2_ROOT = _find_v2_root()
sys.path.insert(0, os.path.join(V2_ROOT, "src"))
sys.path.insert(0, V2_ROOT)

from core.layout import options_and_pieces as op  # noqa: E402
from core.layout import packing_board as packing  # noqa: E402
from core.layout import placement_and_dilation as pd  # noqa: E402
from core.layout import profile_and_frontier as pf  # noqa: E402


def _load_json(path):
    with io.open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def _find_dataset(key):
    root = os.path.join(PURECS_ROOT, "tests", "golden", "v2_baseline")
    for name in os.listdir(root):
        if key == "666" and name == "666":
            return name, os.path.join(root, name, "pb_input.json")
        if key == "zy" and "10-05" in name:
            return name, os.path.join(root, name, "pb_input.json")
    raise RuntimeError("dataset was not found: %s" % key)


def _number(value):
    if value is None:
        return None
    return float(value)


def _nullable_numbers(values):
    return [None if value is None else float(value) for value in values]


def _number_list(values):
    return [float(value) for value in values]


def _span_row(values):
    if values is None:
        return []
    return [[float(item[0]), float(item[1])] for item in values]


def _span_rows(values):
    if values is None:
        return []
    return [_span_row(row) for row in values]


def _band_left_rows(values):
    return [[int(item[0]), float(item[1])] for item in (values or ())]


def _band_full_rows(values):
    return [
        [int(item[0]), float(item[1]), float(item[2])]
        for item in (values or ())
    ]


def _band_multi_rows(values):
    return [
        [int(item[0]), _span_row(item[1])]
        for item in (values or ())
    ]


def _band_multi_fast_rows(values):
    if values is None:
        return None
    return [
        [
            int(item[0]), float(item[1]), bool(item[2]),
            float(item[3]), float(item[4]), _span_row(item[5]),
        ]
        for item in values
    ]


def _min_legal_rows_json(rows):
    if rows is None:
        return None
    return {
        "indices": [int(value) for value in rows.indices],
        "widths": _number_list(rows.widths),
        "singles": [bool(value) for value in rows.singles],
        "los": _number_list(rows.los),
        "his": _number_list(rows.his),
        "rows": _span_rows(rows.rows),
    }


def _profile_json(profile):
    return {
        "left": _nullable_numbers(profile.get("left") or ()),
        "right": _nullable_numbers(profile.get("right") or ()),
        "spans": _span_rows(profile.get("spans") or ()),
        "hasMulti": bool(profile.get("has_multi")),
        "step": float(profile.get("step")),
        "bands": _band_left_rows(profile.get("bands") or ()),
        "bandsFull": _band_full_rows(profile.get("bands_full") or ()),
        "bandsMulti": _band_multi_rows(profile.get("bands_multi") or ()),
        "probeBands": _band_left_rows(profile.get("probe_bands") or ()),
        "probeFull": _band_full_rows(profile.get("probe_full") or ()),
        "probeMulti": _band_multi_rows(profile.get("probe_multi") or ()),
        "bandsMultiFast": _band_multi_fast_rows(
            profile.get("bands_multi_fast")),
        "probeMultiFast": _band_multi_fast_rows(
            profile.get("probe_multi_fast")),
        "minLegalRowsFull": _min_legal_rows_json(
            profile.get("_min_legal_rows_full")),
        "minLegalRowsProbe": _min_legal_rows_json(
            profile.get("_min_legal_rows_probe")),
        "lastBand": int(profile.get("last_band", -1)),
        "maxBandThickness": _number(profile.get("max_band_thickness")),
        "profileArea": _number(profile.get("profile_area")),
        "isNonrect": bool(profile.get("_is_nonrect")),
        "stepEdges": [int(value) for value in (profile.get("step_edges") or ())],
    }


def _member_json(member):
    result = {
        "handle": str(member.get("handle") or ""),
        "etype": str(member.get("etype") or ""),
        "bulges": _number_list(member.get("bulges") or ()),
    }
    for source_key, target_key in (
            ("ll", "ll"), ("ur", "ur"), ("p10", "p10")):
        value = member.get(source_key)
        if value is not None:
            result[target_key] = [float(value[0]), float(value[1])]
    radius = member.get("radius")
    if radius is not None:
        result["radius"] = float(radius)
    return result


def _piece_json(piece, include_profile):
    result = {
        "width": float(piece["width"]),
        "height": float(piece["height"]),
        "rotatedBBox": _number_list(piece["rotated_bbox"]),
        "rotationAngle": float(piece.get("rotation_angle", 0.0)),
        "rotationPoint": _number_list(piece["rotation_point"]),
        "members": [_member_json(member) for member in (piece.get("members") or ())],
    }
    if include_profile:
        result["profile"] = _profile_json(piece["profile"])
    return result


def _make_member(contour):
    member = {
        "handle": str(contour.get("handle") or ""),
        "etype": str(contour.get("etype") or ""),
        "bulges": _number_list(contour.get("bulges") or ()),
    }
    for key in ("ll", "ur", "p10"):
        value = contour.get(key)
        if value is not None:
            member[key] = [float(value[0]), float(value[1])]
    if contour.get("radius") is not None:
        member["radius"] = float(contour["radius"])
    return member


def _member_vertices(vertices_map, member):
    handle = str(member.get("handle") or "")
    points = vertices_map.get(handle)
    if points is None:
        points = vertices_map.get(handle.upper())
    if points is None:
        points = []
    return [[float(point[0]), float(point[1])] for point in points]


def _subset_vertices(vertices_map, members):
    result = {}
    for member in members:
        handle = str(member.get("handle") or "")
        points = _member_vertices(vertices_map, member)
        result[handle] = points
        if handle.upper() != handle:
            result[handle.upper()] = points
    return result


def _sample_from_contours(dataset_key, dataset_name, contours, vertices_map,
                          outer, inner=None, tag="contour"):
    outer_box = [
        float(outer["ll"][0]), float(outer["ll"][1]),
        float(outer["ur"][0]), float(outer["ur"][1]),
    ]
    width = max(0.0, outer_box[2] - outer_box[0])
    height = max(0.0, outer_box[3] - outer_box[1])
    members = [_make_member(outer)]
    if inner is not None:
        members.append(_make_member(inner))
    piece = {
        "width": width,
        "height": height,
        "rotated_bbox": list(outer_box),
        "rotation_angle": 0.0,
        "rotation_point": [
            (outer_box[0] + outer_box[2]) / 2.0,
            (outer_box[1] + outer_box[3]) / 2.0,
        ],
        "members": members,
    }
    return {
        "id": "%s_%s_%s" % (
            dataset_key, tag, str(outer.get("handle") or "unknown")),
        "dataset": dataset_key,
        "dataset_name": dataset_name,
        "kind": tag,
        "piece": piece,
        "vertices": _subset_vertices(vertices_map, members),
    }


def _rotate_sample(sample, angle, suffix):
    rotated = copy.deepcopy(sample)
    rotated["id"] = sample["id"] + "_" + suffix
    rotated.pop("profile", None)
    piece = rotated["piece"]
    pivot = piece["rotation_point"]
    cosine = math.cos(angle)
    sine = math.sin(angle)
    point_sets = pf.align_core.member_point_sets(
        piece["members"], rotated["vertices"], max_sag=0.15)
    points = []
    for point_set in point_sets:
        for point in point_set:
            dx = point[0] - pivot[0]
            dy = point[1] - pivot[1]
            points.append((
                pivot[0] + dx * cosine - dy * sine,
                pivot[1] + dx * sine + dy * cosine,
            ))
    if points:
        xs = [point[0] for point in points]
        ys = [point[1] for point in points]
        box = [min(xs), min(ys), max(xs), max(ys)]
    else:
        box = list(piece["rotated_bbox"])
    piece["rotation_angle"] = angle
    piece["rotated_bbox"] = box
    piece["width"] = max(0.0, box[2] - box[0])
    piece["height"] = max(0.0, box[3] - box[1])
    return rotated


def _build_samples():
    samples = []
    datasets = {}
    for key in ("666", "zy"):
        name, path = _find_dataset(key)
        data = _load_json(path)
        options = op.normalize_options(data["options"])
        options["extra_safety_mm"] = 0.0
        contours = data["scan"]["contours"]
        vertices = data["scan"]["vertices_map"]
        datasets[key] = {
            "name": name,
            "data": data,
            "options": options,
            "contours": contours,
            "vertices": vertices,
        }
        for contour in contours:
            if contour.get("ll") is None or contour.get("ur") is None:
                continue
            samples.append(_sample_from_contours(
                key, name, contours, vertices, contour, None, "contour"))
        if key == "zy":
            nested_pairs = []
            for outer_index, outer in enumerate(contours):
                outer_box = outer.get("ll"), outer.get("ur")
                if outer_box[0] is None or outer_box[1] is None:
                    continue
                for inner_index, inner in enumerate(contours):
                    if outer_index == inner_index:
                        continue
                    if inner.get("ll") is None or inner.get("ur") is None:
                        continue
                    if (outer["ll"][0] <= inner["ll"][0] and
                            outer["ll"][1] <= inner["ll"][1] and
                            outer["ur"][0] >= inner["ur"][0] and
                            outer["ur"][1] >= inner["ur"][1]):
                        nested_pairs.append((outer_index, inner_index,
                                             outer, inner))
            for outer_index, inner_index, outer, inner in nested_pairs:
                samples.append(_sample_from_contours(
                    key, name, contours, vertices, outer, inner, "nested"))

    rotatable = []
    for key in ("666", "zy"):
        local = [sample for sample in samples if sample["dataset"] == key]
        if not local:
            continue
        step = max(1, len(local) // 8)
        rotatable.extend(local[::step][:8])
    for sample in rotatable:
        samples.append(_rotate_sample(
            sample, math.pi * 0.5, "rot90"))
        samples.append(_rotate_sample(
            sample, math.radians(17.0), "rot17"))
    return samples, datasets


def _portable(value):
    if isinstance(value, dict):
        return dict((key, _portable(item)) for key, item in value.items())
    if isinstance(value, (list, tuple)):
        return [_portable(item) for item in value]
    if isinstance(value, bool) or value is None or isinstance(value, str):
        return value
    if isinstance(value, (int, float)):
        return float(value)
    return value


def _board_json(board, preserve_null_forbidden=True):
    forbidden = board.get("forbidden")
    kernel = board.get("kernel")
    step_bands = board.get("step_bands")
    step_band_set = board.get("step_band_set")
    if forbidden is None:
        forbidden_json = None if preserve_null_forbidden else []
    else:
        forbidden_json = _span_rows(forbidden)
    if kernel is None:
        kernel_json = None
    else:
        kernel_json = [
            [int(item[0]), float(item[1])] for item in kernel
        ]
    if step_bands is None:
        step_bands_json = None
    else:
        step_bands_json = [int(value) for value in step_bands]
    if step_band_set is None:
        step_band_set_json = None
    else:
        step_band_set_json = sorted(int(value) for value in step_band_set)
    return {
        "occupancy": _number_list(board.get("occupancy") or ()),
        "forbidden": forbidden_json,
        "kernel": kernel_json,
        "frontier": (None if board.get("frontier") is None
                     else _number_list(board["frontier"])),
        "stepBands": step_bands_json,
        "stepBandSet": step_band_set_json,
        "innerW": _number(board.get("inner_w")),
        "step": _number(board.get("step")),
        "pieceGap": _number(board.get("piece_gap")),
        "hasNonrect": bool(board.get("has_nonrect", False)),
        "stateVersion": (0 if board.get("state_version") is None
                         else int(board["state_version"])),
        "maxFreeSpan": _number(board.get("max_free_span")),
        "totalFreeLen": _number(board.get("total_free_len")),
        "freeArea": _number(board.get("free_area")),
        "liveUsedWidth": _number(board.get("live_used_width")),
        "hasPockets": (None if board.get("has_pockets") is None
                       else bool(board["has_pockets"])),
        "pocketBandCount": (None if board.get("pocket_band_count") is None
                            else int(board["pocket_band_count"])),
        "bandMaxFree": (None if board.get("band_max_free") is None
                        else _number_list(board["band_max_free"])),
        "bandFreeLen": (None if board.get("band_free_len") is None
                        else _number_list(board["band_free_len"])),
        "bandHasPocket": (None if board.get("band_has_pocket") is None
                          else [bool(value) for value in
                                board["band_has_pocket"]]),
        "minFrontier": _number(board.get("min_frontier")),
        "minFrontierBand": (None if board.get("min_frontier_band") is None
                            else int(board["min_frontier_band"])),
    }


def _normalize_board(board):
    return _board_json(board, preserve_null_forbidden=False)


def _options_json(options):
    return {
        "innerW": float(options["inner_w"]),
        "innerH": float(options["inner_h"]),
        "pieceGap": float(options["piece_gap"]),
        "extraSafetyMm": float(options.get("extra_safety_mm", 0.0) or 0.0),
    }


def _new_board(options):
    step = float(pf.PROFILE_STEP)
    band_count = int(math.ceil(
        float(options["inner_h"]) / step)) + 2
    kernel = pf._gap_kernel(
        pf._profile_clearance(
            options["piece_gap"], options.get("extra_safety_mm", 0.0)),
        step)
    return packing._init_board(
        1, 0.0, float(options["board_h"]), options,
        band_count, kernel)


def _piece_with_profile(sample, profile):
    piece = copy.deepcopy(sample["piece"])
    piece["profile"] = copy.deepcopy(profile)
    return piece


def _fit_span_rows(rows, count, inner_w):
    result = []
    for index in range(count):
        if rows is not None and index < len(rows):
            result.append(_span_row(rows[index]))
        else:
            result.append([])
    return result


def _fit_doubles(values, count, default):
    result = []
    for index in range(count):
        if values is not None and index < len(values):
            result.append(float(values[index]))
        else:
            result.append(float(default))
    return result


def _pattern_forbidden(count, inner_w):
    rows = []
    width = float(inner_w)
    for index in range(count):
        mode = index % 5
        if mode == 0:
            rows.append([])
        elif mode == 1:
            start = min(max(0.0, 25.0 + (index % 7) * 4.0), width - 2.0)
            end = min(width - 1.0, start + 70.0)
            rows.append([[start, max(start + 0.5, end)]])
        elif mode == 2:
            a = min(width - 1.0, 40.0 + (index % 11) * 2.0)
            b = min(width - 1.0, 130.0 + (index % 13) * 2.0)
            rows.append([[0.0, max(1.0, a)], [max(a + 1.0, b), width]])
        elif mode == 3:
            a = min(width - 1.0, 60.0 + (index % 9) * 3.0)
            b = min(width - 1.0, 190.0 + (index % 7) * 3.0)
            c = min(width - 1.0, 310.0 + (index % 5) * 4.0)
            rows.append([
                [0.35 * a, a],
                [max(a + 1.0, 0.45 * b), b],
                [max(b + 1.0, c), width],
            ])
        else:
            rows.append([[max(0.0, width - 90.0), width]])
    return rows


def _compare_values(expected, actual, path, failures, case_id, func):
    if isinstance(expected, bool) or isinstance(actual, bool):
        if type(expected) is not type(actual) or expected != actual:
            failures.append((func, case_id, path, expected, actual))
        return
    if expected is None or actual is None:
        if expected is not actual:
            failures.append((func, case_id, path, expected, actual))
        return
    if isinstance(expected, (int, float)) and isinstance(actual, (int, float)):
        left = float(expected)
        right = float(actual)
        if (math.isnan(left) or math.isnan(right) or
                abs(left - right) > TOL + 1.0e-12 * max(abs(left), abs(right))):
            failures.append((func, case_id, path, expected, actual))
        return
    if isinstance(expected, dict):
        if not isinstance(actual, dict):
            failures.append((func, case_id, path, expected, actual))
            return
        expected_keys = set(expected.keys())
        actual_keys = set(actual.keys())
        if expected_keys != actual_keys:
            failures.append((
                func, case_id, path + ".keys",
                sorted(expected_keys), sorted(actual_keys)))
        for key in sorted(expected_keys & actual_keys):
            _compare_values(
                expected[key], actual[key], path + "." + key,
                failures, case_id, func)
        return
    if isinstance(expected, (list, tuple)):
        if not isinstance(actual, (list, tuple)):
            failures.append((func, case_id, path, expected, actual))
            return
        if len(expected) != len(actual):
            failures.append((
                func, case_id, path + ".len", len(expected), len(actual)))
            return
        for index in range(len(expected)):
            _compare_values(
                expected[index], actual[index],
                "%s[%d]" % (path, index), failures, case_id, func)
        return
    if expected != actual:
        failures.append((func, case_id, path, expected, actual))


def _compile_runner(output_path):
    sources = []
    for directory, pattern in (
            (os.path.join(PURECS_ROOT, "src", "Contracts"), "*.cs"),
            (os.path.join(PURECS_ROOT, "src", "Infra", "Storage"), "MiniJson.cs"),
            (os.path.join(PURECS_ROOT, "src", "Core", "Align"), "*.cs"),
            (os.path.join(PURECS_ROOT, "src", "Core", "Layout"), "*.cs")):
        if pattern == "MiniJson.cs":
            path = os.path.join(directory, pattern)
            if os.path.isfile(path):
                sources.append(path)
        else:
            for name in sorted(os.listdir(directory)):
                if name.endswith(".cs"):
                    sources.append(os.path.join(directory, name))
    runner = os.path.join(HERE, "LayoutCompareRunner.cs")
    sources.append(runner)
    command = [
        CSC, "/nologo", "/target:exe", "/platform:x86",
        "/warn:4", "/warnaserror+", "/codepage:65001",
        "/r:System.dll", "/r:System.Drawing.dll",
        "/out:" + output_path,
    ] + sources
    process = subprocess.Popen(
        command, cwd=PURECS_ROOT, stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT)
    output, _ = process.communicate()
    if not isinstance(output, str):
        output = output.decode("utf-8", "replace")
    print("[compile] exit=%d" % process.returncode)
    if output.strip():
        print(output.rstrip())
    else:
        print("[compile] no warnings/errors")
    if process.returncode != 0:
        raise RuntimeError("C# runner compilation failed")


def main():
    started = time.time()
    random.seed(20261228)
    failures = []
    samples, datasets = _build_samples()
    print("[samples] %d real contour/member samples from 666 and 10-05" %
          len(samples))
    sys.stdout.flush()

    records = []
    step = float(pf.PROFILE_STEP)
    for sample in samples:
        profile = pf._piece_profile(sample["piece"], sample["vertices"], step, False)
        record = {
            "sample": sample,
            "profile": profile,
            "id": sample["id"],
        }
        records.append(record)

    profile_cases = []
    profile_expected = []
    profile_ids = []
    multi_records = [
        record for record in records
        if record["profile"].get("has_multi") and
        record["profile"].get("bands_multi")
    ]
    nonmulti_records = [
        record for record in records
        if not record["profile"].get("has_multi")
    ]
    selected_profile_records = sorted(
        multi_records,
        key=lambda record: len(record["profile"].get("left") or ()))[:16]
    selected_profile_records.extend(sorted(
        nonmulti_records,
        key=lambda record: len(record["profile"].get("left") or ()))[:22])
    profile_case_keys = set()
    for record in selected_profile_records:
        sample = record["sample"]
        profile_cases.append({
            "caseId": sample["id"],
            "piece": _piece_json(sample["piece"], False),
            "vertices": sample["vertices"],
            "step": step,
            "forceBBox": False,
        })
        profile_ids.append(sample["id"])
        profile_expected.append(_profile_json(record["profile"]))
        profile_case_keys.add(sample["id"])

    force_records = sorted(
        records,
        key=lambda record: len(record["profile"].get("left") or ()))[::18][:6]
    for record in force_records:
        case_id = record["id"] + "_forceBBox"
        if case_id in profile_case_keys:
            continue
        sample = record["sample"]
        profile = pf._piece_profile(
            sample["piece"], sample["vertices"], step, True)
        profile_cases.append({
            "caseId": case_id,
            "piece": _piece_json(sample["piece"], False),
            "vertices": sample["vertices"],
            "step": step,
            "forceBBox": True,
        })
        profile_ids.append(case_id)
        profile_expected.append(_profile_json(profile))
        profile_case_keys.add(case_id)

    for record in sorted(
            records,
            key=lambda record: len(record["profile"].get("left") or ()))[::32][:4]:
        case_id = record["id"] + "_step05"
        if case_id in profile_case_keys:
            continue
        sample = record["sample"]
        profile = pf._piece_profile(
            sample["piece"], sample["vertices"], 0.5, False)
        profile_cases.append({
            "caseId": case_id,
            "piece": _piece_json(sample["piece"], False),
            "vertices": sample["vertices"],
            "step": 0.5,
            "forceBBox": False,
        })
        profile_ids.append(case_id)
        profile_expected.append(_profile_json(profile))
        profile_case_keys.add(case_id)

    print("[profiles] cases=%d multi_profiles=%d" %
          (len(profile_cases), len(multi_records)))
    sys.stdout.flush()

    # _gap_kernel
    kernel_cases = []
    kernel_expected = []
    kernel_ids = []
    kernel_pairs = []
    gaps = [0.0, 1.0e-10, 5.0e-10, 1.0e-9, 1.0e-8,
            0.5, 1.0, 5.0, 7.5, 15.0, 21.3, 100.0]
    steps = [0.5, 1.5, 2.0, 10.0]
    for gap in gaps:
        for kernel_step in steps:
            kernel_pairs.append((gap, kernel_step))
    for gap in [0.0, 0.5, 15.0, 100.0]:
        for extra in [0.0, 0.25, 2.0]:
            kernel_pairs.append((
                pf._profile_clearance(gap, extra), 1.5))
    for index, (gap, kernel_step) in enumerate(kernel_pairs):
        case_id = "kernel_%03d" % index
        value = pf._gap_kernel(gap, kernel_step)
        kernel_cases.append({
            "caseId": case_id,
            "gap": float(gap),
            "step": float(kernel_step),
        })
        kernel_ids.append(case_id)
        kernel_expected.append(
            [[int(item[0]), float(item[1])] for item in value])

    # Board contexts and progressive real placements.
    contexts = {}
    for key in ("666", "zy"):
        options = datasets[key]["options"]
        board0 = _new_board(options)
        contexts[key] = {
            "options": options,
            "empty": board0,
            "snapshots": [("empty", copy.deepcopy(board0))],
        }

    for key in ("666", "zy"):
        context = contexts[key]
        options = context["options"]
        local_records = [
            record for record in records
            if record["sample"]["dataset"] == key and
            record["sample"]["piece"]["width"] <= options["inner_w"] + pf.EPS and
            record["sample"]["piece"]["height"] <= options["inner_h"] + pf.EPS
        ]
        local_records.sort(key=lambda item: (
            item["sample"]["piece"]["width"] *
            item["sample"]["piece"]["height"]))
        board = copy.deepcopy(context["empty"])
        placed = []
        for record in local_records:
            if len(placed) >= 6:
                break
            spot = pd._place_on_board(
                copy.deepcopy(board),
                _piece_with_profile(record["sample"], record["profile"]),
                options, 0.0)
            if spot is None:
                continue
            changed = pd._mark_board(
                board,
                _piece_with_profile(record["sample"], record["profile"]),
                spot[0], spot[1])
            placed.append((record["id"], spot))
            if len(placed) in (1, 2, 3, 6):
                context["snapshots"].append((
                    "after_%d" % len(placed), copy.deepcopy(board)))
        context["placed"] = placed
        print("[board %s] placed=%d snapshots=%d" %
              (key, len(placed), len(context["snapshots"])))
    sys.stdout.flush()

    # _build_frontier
    frontier_cases = []
    frontier_expected = []
    frontier_ids = []
    for key in ("666", "zy"):
        context = contexts[key]
        kernel = context["empty"]["kernel"]
        for snapshot_name, board in context["snapshots"]:
            case_id = "frontier_%s_%s" % (key, snapshot_name)
            value = pf._build_frontier(board["occupancy"], kernel)
            frontier_cases.append({
                "caseId": case_id,
                "occupancy": _number_list(board["occupancy"]),
                "kernel": [[int(offset), float(required)]
                           for offset, required in kernel],
            })
            frontier_ids.append(case_id)
            frontier_expected.append(_number_list(value))
    for size in [0, 1, 2, 5, 17, 64, 150]:
        for gap in [0.0, 5.0, 15.0]:
            occupancy = [
                round(random.uniform(-15.0, 250.0), 6)
                for _ in range(size)
            ]
            kernel = pf._gap_kernel(gap, 1.5)
            case_id = "frontier_random_%d_%s" % (size, gap)
            frontier_cases.append({
                "caseId": case_id,
                "occupancy": occupancy,
                "kernel": [[int(offset), float(required)]
                           for offset, required in kernel],
            })
            frontier_ids.append(case_id)
            frontier_expected.append(_number_list(
                pf._build_frontier(occupancy, kernel)))

    # _min_legal_x_multi
    min_legal_cases = []
    min_legal_expected = []
    min_legal_ids = []
    selected_multi = []
    for key in ("666", "zy"):
        local_multi = [
            record for record in multi_records
            if record["sample"]["dataset"] == key
        ]
        if local_multi:
            selected_multi.append(local_multi[0])
            nested = [record for record in local_multi
                      if record["sample"].get("kind") == "nested"]
            if nested:
                selected_multi.append(nested[0])
        if len(selected_multi) >= 8:
            break
    unique_multi = {}
    for record in selected_multi:
        unique_multi[record["id"]] = record
    selected_multi = list(unique_multi.values())
    multi_for_forms = selected_multi[:1]
    for record_index, record in enumerate(selected_multi):
        key = record["sample"]["dataset"]
        context = contexts[key]
        options = context["options"]
        profile = record["profile"]
        piece = record["sample"]["piece"]
        inner_w = float(options["inner_w"])
        bands_multi = profile.get("bands_multi") or ()
        max_index = max(int(item[0]) for item in bands_multi)
        row_count = max_index + 14
        source_board = context["snapshots"][-1][1]
        real_rows = _fit_span_rows(source_board.get("forbidden"),
                                   row_count, inner_w)
        real_bmf = _fit_doubles(source_board.get("band_max_free"),
                                row_count, inner_w)
        empty_rows = [[] for _ in range(row_count)]
        pattern_rows = _pattern_forbidden(row_count, inner_w)
        variants = [
            ("real", real_rows, real_bmf),
            ("empty", empty_rows, None),
            ("pattern", pattern_rows, None),
        ]
        if record_index < len(multi_for_forms):
            variants.extend([
                ("real_nobmf", real_rows, None),
                ("restrictive", empty_rows, [0.0] * row_count),
            ])
        forms = []
        forms.append((
            "bandMulti", _band_multi_rows(bands_multi),
            profile.get("bands_multi")))
        if profile.get("bands_multi_fast") is not None:
            forms.append((
                "fastRows", _band_multi_fast_rows(
                    profile.get("bands_multi_fast")),
                profile.get("bands_multi_fast")))
        if profile.get("_min_legal_rows_full") is not None:
            forms.append((
                "minLegalRows", _min_legal_rows_json(
                    profile.get("_min_legal_rows_full")),
                profile.get("_min_legal_rows_full")))
        if (record_index < 1 and
                profile.get("_min_legal_rows_probe") is not None):
            forms.append((
                "minLegalRows", _min_legal_rows_json(
                    profile.get("_min_legal_rows_probe")),
                profile.get("_min_legal_rows_probe")))

        base_limit = inner_w - float(piece["width"]) + pf.EPS
        if base_limit <= 10.0:
            base_limit = max(10.0, inner_w * 0.5)
        combos = [(0, 0.0, base_limit)]
        if record_index < len(multi_for_forms):
            combos.extend([
                (2, 5.0, base_limit),
            ])
        if record_index == 0:
            combos.append((0, 12.5, min(base_limit, 400.0)))
        for form_name, rows_json, rows_object in forms:
            if record_index >= len(multi_for_forms):
                variants_to_use = variants[:1]
            else:
                variants_to_use = variants
            for variant_name, forbidden_rows, band_max_free in variants_to_use:
                for combo_index, (base, min_x, limit) in enumerate(combos):
                    case_id = "minlegal_%s_%s_%s_%s_%d" % (
                        record["id"].replace("-", "_"), form_name,
                        variant_name, combo_index, record_index)
                    min_legal_cases.append({
                        "caseId": case_id,
                        "base": int(base),
                        "minX": float(min_x),
                        "limit": float(limit),
                        "forbidden": forbidden_rows,
                        "bandMaxFree": (None if band_max_free is None
                                        else [float(v) for v in band_max_free]),
                        "form": form_name,
                        "rows": rows_json,
                    })
                    value = pf._min_legal_x_multi(
                        base, rows_object, forbidden_rows,
                        min_x, limit, band_max_free, None, None)
                    min_legal_ids.append(case_id)
                    min_legal_expected.append(float(value))
    print("[minlegal] cases=%d selected_multi=%d" %
          (len(min_legal_cases), len(selected_multi)))
    sys.stdout.flush()

    # _profile_dilation_cache
    dilation_cases = []
    dilation_expected = []
    dilation_ids = []
    nonmulti_records = [
        record for record in records
        if not record["profile"].get("has_multi")
    ]
    selected_dilation = []
    multi_for_dilation = sorted(
        [record for record in multi_records
         if record["sample"].get("kind") == "contour"],
        key=lambda record: len(record["profile"].get("left") or ()))[:4]
    if not multi_for_dilation:
        multi_for_dilation = sorted(
            multi_records,
            key=lambda record: len(record["profile"].get("left") or ()))[:4]
    selected_dilation.extend(multi_for_dilation)
    if nonmulti_records:
        selected_dilation.extend(sorted(
            nonmulti_records,
            key=lambda record: len(record["profile"].get("left") or ()))[:4])
    for record_index, record in enumerate(selected_dilation):
        key = record["sample"]["dataset"]
        options = contexts[key]["options"]
        clearance = pf._profile_clearance(
            options["piece_gap"], options.get("extra_safety_mm", 0.0))
        kernels = [
            pf._gap_kernel(clearance, step),
            pf._gap_kernel(0.0, step),
        ]
        has_multi_values = [bool(record["profile"].get("has_multi"))]
        if record_index < 6:
            has_multi_values.append(not has_multi_values[0])
        for kernel_index, kernel in enumerate(kernels):
            for has_multi in has_multi_values:
                case_id = "dilation_%s_%d_%d" % (
                    record["id"].replace("-", "_"),
                    kernel_index, int(has_multi))
                copy_profile = copy.deepcopy(record["profile"])
                result = pd._profile_dilation_cache(
                    copy_profile, kernel, step, has_multi)
                if has_multi:
                    k_pad, local_min_idx, local_spans, right_max = result
                    expected = {
                        "kPad": int(k_pad),
                        "localMinIdx": int(local_min_idx),
                        "isMulti": True,
                        "localLo": [],
                        "localHi": [],
                        "localSpans": _span_rows(local_spans),
                        "localRightMax": _nullable_numbers(right_max),
                    }
                else:
                    k_pad, local_min_idx, local_lo, local_hi = result
                    expected = {
                        "kPad": int(k_pad),
                        "localMinIdx": int(local_min_idx),
                        "isMulti": False,
                        "localLo": _nullable_numbers(local_lo),
                        "localHi": _nullable_numbers(local_hi),
                        "localSpans": [],
                        "localRightMax": [],
                    }
                dilation_cases.append({
                    "caseId": case_id,
                    "profile": _profile_json(record["profile"]),
                    "kernel": [[int(item[0]), float(item[1])]
                               for item in kernel],
                    "step": float(step),
                    "hasMulti": bool(has_multi),
                })
                dilation_ids.append(case_id)
                dilation_expected.append(expected)
    print("[dilation] cases=%d" % len(dilation_cases))
    sys.stdout.flush()

    # Representative piece records for placement and marking.
    representative = {}
    for key in ("666", "zy"):
        local = [record for record in records
                 if record["sample"]["dataset"] == key and
                 record["sample"].get("kind") in ("contour", "nested")]
        nonmulti = sorted(
            [record for record in local
             if not record["profile"].get("has_multi")],
            key=lambda record: len(record["profile"].get("left") or ()))
        multi = sorted(
            [record for record in local
             if record["profile"].get("has_multi")],
            key=lambda record: len(record["profile"].get("left") or ()))
        representative[key] = nonmulti[:3] + multi[:1]

    # _place_on_board
    place_cases = []
    place_expected = []
    place_ids = []

    def add_place_case(case_id, board_snapshot, record, min_x):
        options = contexts[record["sample"]["dataset"]]["options"]
        piece_for_python = _piece_with_profile(
            record["sample"], record["profile"])
        spot = pd._place_on_board(
            copy.deepcopy(board_snapshot), piece_for_python, options, min_x)
        expected = (None if spot is None else
                    {"x": float(spot[0]), "base": int(spot[1])})
        place_cases.append({
            "caseId": case_id,
            "board": _board_json(board_snapshot),
            "piece": _piece_json(piece_for_python, True),
            "options": _options_json(options),
            "minX": float(min_x),
        })
        place_ids.append(case_id)
        place_expected.append(expected)

    for key in ("666", "zy"):
        context = contexts[key]
        options = context["options"]
        board0 = context["empty"]
        candidates = representative[key][:4]
        for record_index, record in enumerate(candidates):
            add_place_case(
                "place_%s_empty_%d_a" % (key, record_index),
                board0, record, 0.0 + record_index * 0.37)
            if record_index < 2:
                add_place_case(
                    "place_%s_empty_%d_b" % (key, record_index),
                    board0, record, 7.5)
        lazy = copy.deepcopy(board0)
        lazy["kernel"] = None
        lazy["frontier"] = None
        for record_index, record in enumerate(candidates[:1]):
            add_place_case(
                "place_%s_lazy_frontier_%d" % (key, record_index),
                lazy, record, 0.0)
        lazy_steps = copy.deepcopy(board0)
        lazy_steps["step_bands"] = None
        lazy_steps["step_band_set"] = None
        for record_index, record in enumerate(candidates[:1]):
            add_place_case(
                "place_%s_lazy_steps_%d" % (key, record_index),
                lazy_steps, record, 0.0)
        no_forbidden = copy.deepcopy(board0)
        no_forbidden["forbidden"] = None
        for record_index, record in enumerate(candidates[:1]):
            add_place_case(
                "place_%s_no_forbidden_%d" % (key, record_index),
                no_forbidden, record, 0.0)
        for snapshot_name, board in context["snapshots"][1:]:
            for record_index, record in enumerate(candidates[:1]):
                add_place_case(
                    "place_%s_%s_%d" % (key, snapshot_name, record_index),
                    board, record, 0.0)
        if candidates:
            widest = max(candidates,
                         key=lambda item: item["sample"]["piece"]["width"])
            width = float(widest["sample"]["piece"]["width"])
            add_place_case(
                "place_%s_over_limit" % key, board0, widest,
                options["inner_w"] - width + 1.0)
    print("[place] cases=%d" % len(place_cases))
    sys.stdout.flush()

    # _mark_board
    mark_cases = []
    mark_expected = []
    mark_ids = []

    def add_mark_case(case_id, board_snapshot, record, force_spot=None):
        options = contexts[record["sample"]["dataset"]]["options"]
        piece_for_place = _piece_with_profile(
            record["sample"], record["profile"])
        if force_spot is None:
            spot = pd._place_on_board(
                copy.deepcopy(board_snapshot), piece_for_place, options, 0.0)
        else:
            spot = force_spot
        if spot is None:
            return False
        board_after = copy.deepcopy(board_snapshot)
        changed = pd._mark_board(
            board_after,
            _piece_with_profile(record["sample"], record["profile"]),
            spot[0], spot[1])
        if changed is None:
            changed_json = None
        else:
            changed_json = [
                [int(item[0]), float(item[1])] for item in changed
            ]
        mark_cases.append({
            "caseId": case_id,
            "board": _board_json(board_snapshot),
            "piece": _piece_json(
                _piece_with_profile(record["sample"], record["profile"]), True),
            "x": float(spot[0]),
            "base": int(spot[1]),
        })
        mark_ids.append(case_id)
        mark_expected.append({
            "board": _normalize_board(board_after),
            "changed": changed_json,
        })
        return True

    for key in ("666", "zy"):
        context = contexts[key]
        board0 = context["empty"]
        candidates = representative[key]
        for record_index, record in enumerate(candidates[:4]):
            add_mark_case(
                "mark_%s_empty_%d" % (key, record_index), board0, record)
        for record in [item for item in candidates
                       if item["profile"].get("has_multi")][:1]:
            add_mark_case(
                "mark_%s_multi_%s" % (
                    key, record["id"].replace("-", "_")),
                board0, record)
        for snapshot_name, board in context["snapshots"][1:]:
            for record_index, record in enumerate(candidates[:1]):
                add_mark_case(
                    "mark_%s_%s_%d" % (key, snapshot_name, record_index),
                    board, record)
        no_forbidden = copy.deepcopy(board0)
        no_forbidden["forbidden"] = None
        for record_index, record in enumerate(candidates[:1]):
            add_mark_case(
                "mark_%s_no_forbidden_%d" % (key, record_index),
                no_forbidden, record)
        lazy_steps = copy.deepcopy(board0)
        lazy_steps["step_bands"] = None
        lazy_steps["step_band_set"] = None
        for record_index, record in enumerate(candidates[:1]):
            add_mark_case(
                "mark_%s_lazy_steps_%d" % (key, record_index),
                lazy_steps, record)
        if candidates:
            record = candidates[0]
            end_base = len(board0["occupancy"])
            add_mark_case(
                "mark_%s_truncated_base" % key, board0, record,
                force_spot=(0.0, end_base))
    print("[mark] cases=%d elapsed=%.2fs" %
          (len(mark_cases), time.time() - started))
    sys.stdout.flush()

    case_root = {
        "profileCases": profile_cases,
        "kernelCases": kernel_cases,
        "frontierCases": frontier_cases,
        "minLegalCases": min_legal_cases,
        "dilationCases": dilation_cases,
        "placeCases": place_cases,
        "markCases": mark_cases,
    }
    cases_path = os.path.join(HERE, "_v2_compare_cases.json")
    results_path = os.path.join(HERE, "_v2_compare_results.json")
    runner_path = os.path.join(HERE, "_LayoutCompareRunner.exe")
    try:
        with io.open(cases_path, "w", encoding="utf-8") as handle:
            json.dump(case_root, handle, ensure_ascii=False,
                      separators=(",", ":"))
        print("[cases] wrote=%d bytes" % os.path.getsize(cases_path))
        sys.stdout.flush()
        _compile_runner(runner_path)
        sys.stdout.flush()
        process = subprocess.Popen(
            [runner_path, cases_path, results_path], cwd=PURECS_ROOT,
            stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        output, _ = process.communicate()
        if not isinstance(output, str):
            output = output.decode("utf-8", "replace")
        if output.strip():
            print(output.rstrip())
        sys.stdout.flush()
        if process.returncode != 0:
            raise RuntimeError(
                "LayoutCompareRunner failed with exit=%d" % process.returncode)
        results = _load_json(results_path)

        specs = [
            ("_piece_profile", "profileResults", profile_ids,
             profile_expected, "profile"),
            ("_gap_kernel", "kernelResults", kernel_ids,
             kernel_expected, "kernel"),
            ("_build_frontier", "frontierResults", frontier_ids,
             frontier_expected, "frontier"),
            ("_min_legal_x_multi", "minLegalResults", min_legal_ids,
             min_legal_expected, "minlegal"),
            ("_profile_dilation_cache", "dilationResults", dilation_ids,
             dilation_expected, "dilation"),
            ("_place_on_board", "placeResults", place_ids,
             place_expected, "place"),
            ("_mark_board", "markResults", mark_ids,
             mark_expected, "mark"),
        ]
        print("")
        print("[compare] tolerance=%.1e" % TOL)
        overall_failed = 0
        for func_name, key, ids, expected_values, label in specs:
            actual_values = results.get(key)
            if not isinstance(actual_values, list):
                raise RuntimeError("missing result list: %s" % key)
            if len(actual_values) != len(expected_values):
                failures.append((
                    func_name, "*", "count",
                    len(expected_values), len(actual_values)))
            local_before = len(failures)
            for index in range(min(len(actual_values), len(expected_values))):
                _compare_values(
                    expected_values[index], actual_values[index],
                    "$", failures, ids[index], func_name)
            local_failed_entries = len(failures) - local_before
            local_failed_cases = len(set(
                item[1] for item in failures[local_before:]))
            total = len(expected_values)
            passed = total - local_failed_cases
            print("FUNC %-26s TOTAL=%d PASSED=%d FAILED=%d MAXDIFF<=%.1e" % (
                func_name, total, passed, local_failed_cases, TOL))
            if local_failed_entries != local_failed_cases:
                print("     mismatch_fields=%d" % local_failed_entries)
            overall_failed += local_failed_cases
        if failures:
            print("")
            print("[mismatches] total=%d" % len(failures))
            for func_name, case_id, path, expected, actual in failures[:20]:
                print("MISMATCH %s %s %s expected=%r actual=%r" % (
                    func_name, case_id, path, expected, actual))
            print("RESULT failed=%d" % len(failures))
            return 1
        print("RESULT failed=0")
        return 0
    finally:
        for path in (cases_path, results_path, runner_path):
            try:
                if os.path.exists(path):
                    os.remove(path)
            except OSError:
                pass


if __name__ == "__main__":
    sys.exit(main())
