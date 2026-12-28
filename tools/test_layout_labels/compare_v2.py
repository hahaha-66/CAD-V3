# -*- coding: utf-8 -*-
"""Compare PureCS Labels against the V2 Python labels implementation."""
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
        labels = os.path.join(root, "src", "core", "layout", "labels.py")
        if os.path.isfile(labels):
            candidates.append(root)
    if not candidates:
        raise RuntimeError("Cannot find V2 project with labels.py")
    for root in candidates:
        if os.path.basename(root).startswith("CAD") and not root.endswith("PureCS"):
            return root
    return candidates[0]


V2_ROOT = _find_v2_root()
sys.path.insert(0, os.path.join(V2_ROOT, "src"))

from core.layout.labels import (  # noqa: E402
    _place_board_labels,
    _place_item_label_inside,
)
from core.layout.options_and_pieces import (  # noqa: E402
    DEFAULT_LABEL_HEIGHT,
    _label_metrics,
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
        json.dump(
            value,
            handle,
            ensure_ascii=False,
            separators=(",", ":"),
        )


def _prepare_profile(profile):
    profile = copy.deepcopy(profile or {})
    spans = profile.get("spans") or []
    profile["spans"] = tuple(spans)
    left = profile.get("left") or []
    profile["_label_indices"] = tuple(
        index for index, value in enumerate(left)
        if value is not None
    )
    profile["_label_precomp_box"] = [None]
    profile.pop("_label_precomp", None)
    return profile


def _prepare_board(board, layout):
    board = copy.deepcopy(board)
    label_text_height = float(layout.get("label_text_height") or 0.0)
    for item in board.get("items") or []:
        item["label_text_height"] = label_text_height
        if label_text_height > 0.0:
            metrics = _label_metrics(
                item.get("group") or {},
                DEFAULT_LABEL_HEIGHT,
                text_height_override=label_text_height,
            )
            item["label_width"] = metrics["width"]
            item["label_height"] = metrics["height"]
        item["profile"] = _prepare_profile(item.get("profile"))
        for key in (
                "label_rotation",
                "label_target",
                "label_box",
                "label_inside_piece"):
            item.pop(key, None)
    board["repeat_count"] = int(board.get("repeat_count") or 0)
    return board


def _compact_profile(profile):
    spans = []
    for row in profile.get("spans") or ():
        spans.append([
            [float(segment[0]), float(segment[1])]
            for segment in row
        ])
    left = [
        None if value is None else float(value)
        for value in (profile.get("left") or ())
    ]
    max_thickness = profile.get("max_band_thickness")
    return {
        "spans": spans,
        "left": left,
        "step": float(profile.get("step") or 1.5),
        "maxBandThickness": (
            None if max_thickness is None else float(max_thickness)
        ),
        "labelIndices": list(profile.get("_label_indices") or ()),
    }


def _compact_item(item):
    return {
        "label": item.get("label") or u"",
        "pianExpanded": bool(item.get("_pian_expanded")),
        "pianSourceLabel": item.get("_pian_source_label") or u"",
        "pianSourceKey": item.get("_pian_source_key") or u"",
        "shapeTarget": [float(value) for value in item["shape_target"]],
        "labelWidth": float(item.get("label_width") or 0.0),
        "labelHeight": float(item.get("label_height") or 0.0),
        "labelTextHeight": (
            None if item.get("label_text_height") is None
            else float(item.get("label_text_height"))
        ),
        "profile": _compact_profile(item.get("profile") or {}),
    }


def _capture_item(item):
    target = item.get("label_target")
    box = item.get("label_box")
    return {
        "label": item.get("label") or u"",
        "label_width": (
            None if item.get("label_width") is None
            else float(item.get("label_width"))
        ),
        "label_height": (
            None if item.get("label_height") is None
            else float(item.get("label_height"))
        ),
        "label_text_height": (
            None if item.get("label_text_height") is None
            else float(item.get("label_text_height"))
        ),
        "label_rotation": (
            None if item.get("label_rotation") is None
            else float(item.get("label_rotation"))
        ),
        "label_target": (
            None if target is None
            else [float(target[0]), float(target[1])]
        ),
        "label_box": (
            None if box is None
            else [float(box[0]), float(box[1]),
                  float(box[2]), float(box[3])]
        ),
        "label_inside_piece": item.get("label_inside_piece"),
    }


def _capture_footer(lines):
    result = []
    for line in lines or []:
        result.append({
            "kind": line.get("kind") or u"",
            "text": line.get("text") or u"",
            "x": float(line["x"]),
            "y": float(line["y"]),
            "height": float(line["height"]),
            "max_width": float(line["max_width"]),
            "color": int(line["color"]),
        })
    return result


def _compact_options(options):
    return {
        "material": options.get("material") or u"",
        "quantity": options.get("quantity") or u"",
        "customer": options.get("customer") or u"",
        "labelGap": float(options.get("label_gap", 15.0)),
        "layoutPianFeatures": list(
            options.get("layout_pian_features") or ()
        ),
    }


def _make_case(case_id, source_board, layout, options, repeat_count):
    board = _prepare_board(source_board, layout)
    board["repeat_count"] = int(repeat_count)
    expected_board = copy.deepcopy(board)
    _place_board_labels(expected_board, options)

    expected_standalone = copy.deepcopy(board)
    for item in expected_standalone.get("items") or []:
        _place_item_label_inside(item, preferred_y=None)

    return {
        "caseId": case_id,
        "board": {
            "box": [float(value) for value in board["box"]],
            "pianSourceKey": board.get("_pian_source_key") or u"",
            "repeatCount": int(repeat_count),
            "items": [
                _compact_item(item)
                for item in (board.get("items") or [])
            ],
        },
        "options": _compact_options(options),
        "repeatCount": int(repeat_count),
        "expectedBoardItems": [
            _capture_item(item)
            for item in (expected_board.get("items") or [])
        ],
        "expectedStandaloneItems": [
            _capture_item(item)
            for item in (expected_standalone.get("items") or [])
        ],
        "expectedFooterLines": _capture_footer(
            expected_board.get("footer_lines")
        ),
    }


def _build_cases():
    cases = []
    dataset_stats = {}
    base = os.path.join(PURECS_ROOT, "tests", "golden", "v2_baseline")
    for dataset in DATASETS:
        path = os.path.join(base, dataset, "pb_output.json")
        data = _read_json(path)
        layout = data["layout"]
        options = copy.deepcopy(layout.get("params") or {})
        boards = layout.get("boards") or []
        dataset_stats[dataset] = {
            "boards": len(boards),
            "items": sum(len(board.get("items") or []) for board in boards),
            "footer_cases": 0,
        }
        for board_index, board in enumerate(boards):
            cases.append(_make_case(
                u"%s/board%d" % (dataset, board_index),
                board,
                layout,
                options,
                int(board.get("repeat_count") or 0),
            ))
        if boards:
            footer_options = copy.deepcopy(options)
            footer_options["material"] = u"亚克力"
            footer_options["quantity"] = u"12"
            footer_options["customer"] = dataset
            footer_board = copy.deepcopy(boards[0])
            footer_board["_pian_source_key"] = "golden-footer"
            footer_items = footer_board.get("items") or []
            if footer_items:
                footer_items[0]["_pian_source_key"] = "golden-footer"
                footer_items[0]["_pian_expanded"] = True
            cases.append(_make_case(
                u"%s/footer" % dataset,
                footer_board,
                layout,
                footer_options,
                3,
            ))
            dataset_stats[dataset]["footer_cases"] = 1
    return cases, dataset_stats


def _compile_runner(output_path):
    sources = []
    for path in sorted(glob.glob(
            os.path.join(PURECS_ROOT, "src", "Contracts", "*.cs"))):
        sources.append(path)
    sources.append(os.path.join(
        PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs"))
    for pattern in (
            os.path.join(PURECS_ROOT, "src", "Core", "Align", "*.cs"),
            os.path.join(
                PURECS_ROOT, "src", "Core", "Layout", "LayoutModels*.cs"),
            os.path.join(
                PURECS_ROOT, "src", "Core", "Layout",
                "OptionsAndPieces*.cs"),
            os.path.join(
                PURECS_ROOT, "src", "Core", "Layout",
                "ProfileAndFrontier*.cs"),
            os.path.join(
                PURECS_ROOT, "src", "Core", "Layout",
                "PlacementAndDilation*.cs"),
            os.path.join(
                PURECS_ROOT, "src", "Core", "Layout", "Labels*.cs")):
        for path in sorted(glob.glob(pattern)):
            if path not in sources:
                sources.append(path)
    sources.append(os.path.join(
        HERE, "LabelsCompareRunner.cs"))
    command = [
        CSC,
        "/nologo",
        "/target:exe",
        "/platform:x86",
        "/warn:4",
        "/warnaserror+",
        "/codepage:65001",
        "/r:System.dll",
        "/r:System.Drawing.dll",
        "/out:" + output_path,
    ] + sources
    process = subprocess.Popen(
        command,
        cwd=PURECS_ROOT,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
    )
    output, _ = process.communicate()
    if not isinstance(output, str):
        output = output.decode("utf-8", "replace")
    print("[compile] exit=%d" % process.returncode)
    if output.strip():
        print(output.rstrip())
    else:
        print("[compile] 0 warnings, 0 errors")
    if process.returncode != 0:
        raise RuntimeError("C# runner compilation failed")


class Comparator(object):
    def __init__(self):
        self.failed = 0
        self.checks = 0
        self.max_abs_error = 0.0
        self.failures = []
        self.per_dataset = {}

    def _stats(self, case_id):
        dataset = case_id.split(u"/", 1)[0]
        if dataset not in self.per_dataset:
            self.per_dataset[dataset] = {
                "checks": 0,
                "failed": 0,
                "max_abs_error": 0.0,
            }
        return self.per_dataset[dataset]

    def _fail(self, case_id, path, expected, actual):
        self.failed += 1
        self._stats(case_id)["failed"] += 1
        if len(self.failures) < 20:
            self.failures.append((
                case_id, path, expected, actual))

    def _count(self, case_id):
        self.checks += 1
        self._stats(case_id)["checks"] += 1

    def exact(self, case_id, path, expected, actual):
        self._count(case_id)
        if expected != actual:
            self._fail(case_id, path, expected, actual)

    def number(self, case_id, path, expected, actual):
        self._count(case_id)
        if expected is None or actual is None:
            if expected is not None or actual is not None:
                self._fail(case_id, path, expected, actual)
            return
        try:
            difference = abs(float(expected) - float(actual))
        except (TypeError, ValueError):
            self._fail(case_id, path, expected, actual)
            return
        if difference > self.max_abs_error:
            self.max_abs_error = difference
        stats = self._stats(case_id)
        if difference > stats["max_abs_error"]:
            stats["max_abs_error"] = difference
        if difference > TOLERANCE:
            self._fail(case_id, path, expected, actual)

    def number_list(self, case_id, path, expected, actual):
        self._count(case_id)
        if expected is None or actual is None:
            if expected is not None or actual is not None:
                self._fail(case_id, path, expected, actual)
            return
        if len(expected) != len(actual):
            self._fail(
                case_id, path + ".len", len(expected), len(actual))
            return
        for index in range(len(expected)):
            self.number(
                case_id,
                u"%s[%d]" % (path, index),
                expected[index],
                actual[index],
            )

    def items(self, case_id, path, expected, actual):
        self._count(case_id)
        if len(expected) != len(actual):
            self._fail(
                case_id, path + ".len", len(expected), len(actual))
            return
        for index in range(len(expected)):
            exp = expected[index]
            act = actual[index]
            prefix = u"%s[%d]" % (path, index)
            self.exact(case_id, prefix + ".label",
                       exp["label"], act["label"])
            for key in (
                    "label_width",
                    "label_height",
                    "label_text_height",
                    "label_rotation"):
                self.number(
                    case_id, prefix + "." + key, exp[key], act[key])
            self.number_list(
                case_id, prefix + ".label_target",
                exp["label_target"], act["label_target"])
            self.number_list(
                case_id, prefix + ".label_box",
                exp["label_box"], act["label_box"])
            self.exact(
                case_id, prefix + ".label_inside_piece",
                exp["label_inside_piece"], act["label_inside_piece"])

    def footer(self, case_id, expected, actual):
        self._count(case_id)
        if len(expected) != len(actual):
            self._fail(
                case_id, "footerLines.len",
                len(expected), len(actual))
            return
        for index in range(len(expected)):
            exp = expected[index]
            act = actual[index]
            prefix = u"footerLines[%d]" % index
            self.exact(case_id, prefix + ".kind",
                       exp["kind"], act["kind"])
            self.exact(case_id, prefix + ".text",
                       exp["text"], act["text"])
            for key in ("x", "y", "height", "max_width", "color"):
                self.number(
                    case_id, prefix + "." + key, exp[key], act[key])


def _compare_cases(cases, results):
    by_id = {}
    for result in results:
        by_id[result.get("caseId")] = result
    comparator = Comparator()
    for case in cases:
        case_id = case["caseId"]
        actual = by_id.get(case_id)
        if actual is None:
            comparator._count(case_id)
            comparator._fail(
                case_id, "case", "present", "missing")
            continue
        comparator.items(
            case_id,
            "boardItems",
            case["expectedBoardItems"],
            actual.get("boardItems") or [],
        )
        comparator.items(
            case_id,
            "standaloneItems",
            case["expectedStandaloneItems"],
            actual.get("standaloneItems") or [],
        )
        comparator.footer(
            case_id,
            case["expectedFooterLines"],
            actual.get("footerLines") or [],
        )
    return comparator


def main():
    started = time.time()
    cases, dataset_stats = _build_cases()
    print("[cases] boards=%d footer_cases=%d items=%d" % (
        sum(value["boards"] for value in dataset_stats.values()),
        sum(value["footer_cases"] for value in dataset_stats.values()),
        sum(value["items"] for value in dataset_stats.values()),
    ))
    cases_path = os.path.join(HERE, "labels_cases.json")
    results_path = os.path.join(HERE, "labels_results.json")
    runner_path = os.path.join(HERE, "LabelsCompareRunner.exe")
    _write_json(cases_path, {"cases": cases})
    try:
        _compile_runner(runner_path)
        process = subprocess.Popen(
            [runner_path, cases_path, results_path],
            cwd=PURECS_ROOT,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
        )
        output, _ = process.communicate()
        if not isinstance(output, str):
            output = output.decode("utf-8", "replace")
        if output.strip():
            print(output.rstrip())
        print("[runner] exit=%d" % process.returncode)
        if process.returncode != 0:
            raise RuntimeError("C# runner failed")
        results = _read_json(results_path).get("results") or []
        comparator = _compare_cases(cases, results)
        for dataset in DATASETS:
            stats = comparator.per_dataset.get(dataset)
            if stats is None:
                stats = {
                    "checks": 0,
                    "failed": 0,
                    "max_abs_error": 0.0,
                }
            print(
                "[dataset] %s boards=%d items=%d checks=%d "
                "failed=%d max_abs_error=%.12g" % (
                    dataset.encode("unicode_escape").decode("ascii"),
                    dataset_stats[dataset]["boards"],
                    dataset_stats[dataset]["items"],
                    stats["checks"],
                    stats["failed"],
                    stats["max_abs_error"],
                )
            )
        print(
            "[result] cases=%d board_items=%d standalone_items=%d "
            "footer_lines=%d checks=%d failed=%d max_abs_error=%.12g" % (
                len(cases),
                sum(len(case["expectedBoardItems"]) for case in cases),
                sum(len(case["expectedStandaloneItems"]) for case in cases),
                sum(len(case["expectedFooterLines"]) for case in cases),
                comparator.checks,
                comparator.failed,
                comparator.max_abs_error,
            )
        )
        if comparator.failed:
            for failure in comparator.failures:
                print(
                    "[failure] %s %s expected=%r actual=%r" % failure
                )
            return 1
        print("[time] %.3fs" % (time.time() - started))
        return 0
    finally:
        if os.path.isfile(runner_path):
            os.remove(runner_path)
        if os.path.isfile(cases_path):
            os.remove(cases_path)
        if os.path.isfile(results_path):
            os.remove(results_path)


if __name__ == "__main__":
    sys.exit(main())
