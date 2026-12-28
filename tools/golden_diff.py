# -*- coding: utf-8 -*-
"""Compare two V2 golden JSON outputs or directory trees.

The comparator is compatible with 32-bit Python 3.4.4 and only uses the
standard library.  Identifiers and counts must match exactly, ordinary
floating point geometry uses a configurable coordinate tolerance, and BH
dimension snapshots use a separate, zero-displacement tolerance by default.
"""
import sys

sys.dont_write_bytecode = True

import argparse
import collections
import io
import json
import math
import os


DEFAULT_COORD_TOL = 0.01
DEFAULT_BH_TOL = 0.0
DEFAULT_MAX_DIFFS = 200

_BH_FILES = frozenset((
    u"bh_before_dims.json",
    u"bh_after_dims.json",
))

_IGNORED_KEYS = frozenset((
    u"generated_at",
    u"captured_at",
    u"elapsed_seconds",
    u"stage_elapsed_seconds",
    u"source_root",
    u"fixture_dir",
    u"out_dir",
    u"temp_dir",
    u"temp_root",
    u"open_documents_before",
    u"open_documents_after",
    u"t_scan",
    u"t_filter",
    u"t_apply",
    u"t_total",
    u"marker",
))

_IDENTITY_SPECS = (
    (u"handle",),
    (u"id",),
    (u"index",),
    (u"text", u"handle"),
    (u"group", u"text", u"handle"),
    (u"anchor", u"handle"),
    (u"__member_handles__",),
    (u"plate", u"label"),
    (u"board_index", u"label"),
    (u"board", u"label"),
    (u"label",),
    (u"name",),
)


class GoldenDiffError(Exception):
    pass


def _safe_print(message):
    text = u"%s" % (message,)
    try:
        sys.stdout.write(text + u"\n")
    except UnicodeError:
        encoding = getattr(sys.stdout, "encoding", None) or u"ascii"
        try:
            safe = text.encode(encoding, "replace").decode(encoding, "replace")
            sys.stdout.write(safe + u"\n")
        except Exception:
            sys.stdout.write(
                text.encode("ascii", "replace").decode("ascii") + u"\n"
            )
        return


def _format_value(value, limit=240):
    try:
        text = json.dumps(
            value,
            ensure_ascii=False,
            sort_keys=True,
            allow_nan=False,
            separators=(",", ":"),
        )
    except Exception:
        text = repr(value)
    text = u"%s" % (text,)
    if len(text) > limit:
        return text[:max(0, limit - 3)] + u"..."
    return text


def _object_pairs_no_duplicates(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(u"duplicate JSON key: %s" % key)
        result[key] = value
    return result


def _reject_constant(token):
    raise ValueError(u"non-finite JSON constant: %s" % token)


def _load_json(path):
    if not os.path.isfile(path):
        raise GoldenDiffError(u"JSON file not found: %s" % path)
    try:
        with io.open(path, "r", encoding="utf-8-sig") as handle:
            return json.load(
                handle,
                object_pairs_hook=_object_pairs_no_duplicates,
                parse_constant=_reject_constant,
            )
    except GoldenDiffError:
        raise
    except Exception as exc:
        raise GoldenDiffError(
            u"cannot read JSON %s: %s: %s"
            % (path, type(exc).__name__, exc)
        )


def _is_number(value):
    return (
        isinstance(value, (int, float))
        and not isinstance(value, bool)
    )


def _path_for_key(path, key):
    text = u"%s" % (key,)
    if text and (
        text[0] == u"_" or text[0].isalpha()
    ) and all(
        ch == u"_" or ch.isalnum() for ch in text
    ):
        return path + u"." + text
    return path + u"[" + _format_value(text, 80) + u"]"


def _is_bh_key(key):
    text = (u"%s" % (key or u"")).strip().lower()
    if text in (
        u"measurement",
        u"measurement_before",
        u"measurement_after",
        u"max_dimension_displacement",
        u"dimension_measurement_max_delta",
        u"dimension_displacement",
        u"dimension_measurement_delta",
    ):
        return True
    if u"dimension" in text and (
        u"displacement" in text or u"measurement" in text
    ):
        return True
    return False


class Report(object):
    def __init__(self, max_diffs):
        self.max_diffs = int(max_diffs)
        self.diffs = []
        self.suppressed = 0
        self.files_compared = 0
        self.bh_pairs_checked = 0

    def add(self, label, path, expected, actual, reason):
        if len(self.diffs) >= self.max_diffs:
            self.suppressed += 1
            return
        self.diffs.append((
            u"%s" % (label,),
            u"%s" % (path,),
            expected,
            actual,
            u"%s" % (reason,),
        ))


class Comparator(object):
    def __init__(self, report, coord_tol, bh_tol):
        self.report = report
        self.coord_tol = float(coord_tol)
        self.bh_tol = float(bh_tol)

    def compare_json(self, expected, actual, label, bh_context=False):
        self.report.files_compared += 1
        self._compare_value(
            expected,
            actual,
            u"$",
            label,
            bool(bh_context),
        )

    def _numeric_tolerance(self, bh_context):
        return self.bh_tol if bh_context else self.coord_tol

    def _compare_value(
        self, expected, actual, path, label, bh_context, key_name=u""
    ):
        if isinstance(expected, dict) and isinstance(actual, dict):
            self._compare_dict(
                expected, actual, path, label, bh_context
            )
            return
        if isinstance(expected, list) and isinstance(actual, list):
            self._compare_list(
                expected, actual, path, label, bh_context, key_name
            )
            return
        if _is_number(expected) and _is_number(actual):
            self._compare_number(
                expected, actual, path, label, bh_context
            )
            return
        if type(expected) is not type(actual):
            self.report.add(
                label,
                path,
                expected,
                actual,
                u"type mismatch: %s vs %s"
                % (type(expected).__name__, type(actual).__name__),
            )
            return
        if expected != actual:
            self.report.add(
                label,
                path,
                expected,
                actual,
                u"value mismatch",
            )

    def _compare_number(
        self, expected, actual, path, label, bh_context
    ):
        if isinstance(expected, int) or isinstance(actual, int):
            if expected == actual:
                return
            self.report.add(
                label,
                path,
                expected,
                actual,
                u"identifier/count must match exactly",
            )
            return
        tolerance = self._numeric_tolerance(bh_context)
        delta = abs(float(expected) - float(actual))
        if tolerance <= 0.0:
            if expected == actual:
                return
        elif delta <= tolerance + 1.0e-12:
            return
        self.report.add(
            label,
            path,
            expected,
            actual,
            u"numeric delta %.12g exceeds tolerance %.12g"
            % (delta, tolerance),
        )

    def _compare_dict(
        self, expected, actual, path, label, bh_context
    ):
        expected_keys = set(
            key for key in expected.keys()
            if (u"%s" % key).lower() not in _IGNORED_KEYS
        )
        actual_keys = set(
            key for key in actual.keys()
            if (u"%s" % key).lower() not in _IGNORED_KEYS
        )
        for key in sorted(expected_keys - actual_keys):
            self.report.add(
                label,
                _path_for_key(path, key),
                expected.get(key),
                u"<missing>",
                u"missing key",
            )
        for key in sorted(actual_keys - expected_keys):
            self.report.add(
                label,
                _path_for_key(path, key),
                u"<missing>",
                actual.get(key),
                u"unexpected key",
            )
        for key in sorted(expected_keys & actual_keys):
            self._compare_value(
                expected.get(key),
                actual.get(key),
                _path_for_key(path, key),
                label,
                bh_context or _is_bh_key(key),
                key,
            )

    def _compare_list(
        self, expected, actual, path, label, bh_context, key
    ):
        if self._is_handle_list(key, expected, actual):
            self._compare_handle_list(
                expected, actual, path, label
            )
            return
        identity = self._identity_spec(expected, actual)
        if identity is not None:
            self._compare_identified_list(
                expected, actual, path, label, bh_context, identity
            )
            return
        if len(expected) != len(actual):
            self.report.add(
                label,
                path + u".length",
                len(expected),
                len(actual),
                u"list length mismatch",
            )
        for index in range(min(len(expected), len(actual))):
            self._compare_value(
                expected[index],
                actual[index],
                u"%s[%d]" % (path, index),
                label,
                bh_context,
            )

    def _is_handle_list(self, key, expected, actual):
        if u"handle" not in (u"%s" % (key or u"")).lower():
            return False
        for item in list(expected) + list(actual):
            if isinstance(item, bool) or not isinstance(item, (str, int)):
                return False
        return True

    def _compare_handle_list(
        self, expected, actual, path, label
    ):
        expected_sorted = sorted(u"%s" % item for item in expected)
        actual_sorted = sorted(u"%s" % item for item in actual)
        if expected_sorted == actual_sorted:
            return
        expected_counts = collections.Counter(expected_sorted)
        actual_counts = collections.Counter(actual_sorted)
        missing = list((expected_counts - actual_counts).elements())
        extra = list((actual_counts - expected_counts).elements())
        for item in sorted(missing):
            self.report.add(
                label,
                path,
                item,
                u"<missing>",
                u"missing handle/id",
            )
        for item in sorted(extra):
            self.report.add(
                label,
                path,
                u"<missing>",
                item,
                u"unexpected handle/id",
            )

    def _identity_spec(self, expected, actual):
        if not expected or not actual:
            return None
        if not all(isinstance(item, dict) for item in expected):
            return None
        if not all(isinstance(item, dict) for item in actual):
            return None
        for spec in _IDENTITY_SPECS:
            expected_keys = [
                self._extract_identity(item, spec)
                for item in expected
            ]
            actual_keys = [
                self._extract_identity(item, spec)
                for item in actual
            ]
            if any(key is None for key in expected_keys):
                continue
            if any(key is None for key in actual_keys):
                continue
            if len(set(expected_keys)) != len(expected_keys):
                continue
            if len(set(actual_keys)) != len(actual_keys):
                continue
            return spec
        return None

    def _extract_identity(self, item, spec):
        if spec == (u"__member_handles__",):
            members = item.get(u"members")
            if not isinstance(members, list) or not members:
                return None
            handles = []
            for member in members:
                if not isinstance(member, dict):
                    return None
                handle = member.get(u"handle")
                if handle is None or (u"%s" % handle).strip() == u"":
                    return None
                handles.append((u"%s" % handle).strip().upper())
            return tuple(sorted(handles))
        current = item
        for part in spec:
            if not isinstance(current, dict) or part not in current:
                return None
            current = current.get(part)
        if isinstance(current, (dict, list)) or current is None:
            return None
        if isinstance(current, bool):
            return None
        value = u"%s" % current
        if not value.strip():
            return None
        return (value.strip(),)

    def _identity_label(self, spec, identity):
        if spec == (u"__member_handles__",):
            return u"members=" + u",".join(identity)
        parts = []
        for part, value in zip(spec, identity):
            parts.append(u"%s=%s" % (part, value))
        return u",".join(parts)

    def _compare_identified_list(
        self, expected, actual, path, label, bh_context, spec
    ):
        expected_map = {}
        actual_map = {}
        expected_labels = {}
        actual_labels = {}
        for item in expected:
            identity = self._extract_identity(item, spec)
            expected_map[identity] = item
            expected_labels[identity] = self._identity_label(spec, identity)
        for item in actual:
            identity = self._extract_identity(item, spec)
            actual_map[identity] = item
            actual_labels[identity] = self._identity_label(spec, identity)
        for identity in sorted(
            set(expected_map.keys()) - set(actual_map.keys())
        ):
            self.report.add(
                label,
                u"%s[%s]" % (path, expected_labels[identity]),
                expected_map[identity],
                u"<missing>",
                u"missing list item",
            )
        for identity in sorted(
            set(actual_map.keys()) - set(expected_map.keys())
        ):
            self.report.add(
                label,
                u"%s[%s]" % (path, actual_labels[identity]),
                u"<missing>",
                actual_map[identity],
                u"unexpected list item",
            )
        for identity in sorted(
            set(expected_map.keys()) & set(actual_map.keys())
        ):
            item_label = expected_labels.get(
                identity, actual_labels.get(identity, identity)
            )
            self._compare_value(
                expected_map[identity],
                actual_map[identity],
                u"%s[%s]" % (path, item_label),
                label,
                bh_context,
            )


def _bh_file_context(path):
    return os.path.basename(path).lower() in _BH_FILES


def _collect_relative_json(root):
    result = {}
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames.sort()
        for filename in sorted(filenames):
            if not filename.lower().endswith(".json"):
                continue
            absolute = os.path.join(dirpath, filename)
            relative = os.path.relpath(absolute, root)
            relative = relative.replace(u"\\", u"/")
            result[relative] = absolute
    return result


def _find_bh_pairs(root):
    pairs = []
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames.sort()
        lower_names = dict(
            (u"%s" % filename.lower(), filename)
            for filename in filenames
        )
        if (
            u"bh_before_dims.json" in lower_names
            and u"bh_after_dims.json" in lower_names
        ):
            before = os.path.join(
                dirpath, lower_names[u"bh_before_dims.json"]
            )
            after = os.path.join(
                dirpath, lower_names[u"bh_after_dims.json"]
            )
            pairs.append((dirpath, before, after))
    pairs.sort(key=lambda item: item[0])
    return pairs


def _dimension_map(payload, side, label, report):
    dimensions = (
        payload.get(u"dimensions")
        if isinstance(payload, dict) else None
    )
    if not isinstance(dimensions, list):
        report.add(
            label,
            u"$.[%s].dimensions" % side,
            dimensions,
            u"<list required>",
            u"BH dimension snapshot is not a list",
        )
        return {}
    mapping = {}
    for index, row in enumerate(dimensions):
        handle = u""
        if isinstance(row, dict):
            handle = (u"%s" % (row.get(u"handle") or u"")).strip().upper()
        if not handle:
            report.add(
                label,
                u"$.[%s].dimensions[%d]" % (side, index),
                u"<missing handle>",
                u"<missing handle>",
                u"BH dimension row has no handle",
            )
            continue
        if handle in mapping:
            report.add(
                label,
                u"$.[%s].dimensions[handle=%s]" % (side, handle),
                u"<duplicate handle>",
                u"<duplicate handle>",
                u"duplicate BH dimension handle",
            )
            continue
        mapping[handle] = row
    declared = payload.get(u"dimension_count") if isinstance(payload, dict) else None
    if isinstance(declared, int) and not isinstance(declared, bool):
        if declared != len(dimensions):
            report.add(
                label,
                u"$.[%s].dimension_count" % side,
                declared,
                len(dimensions),
                u"dimension_count does not match dimensions length",
            )
    return mapping


def _check_bh_pair(comparator, root, before_path, after_path):
    before = _load_json(before_path)
    after = _load_json(after_path)
    relative_dir = os.path.relpath(
        os.path.dirname(before_path), root
    ).replace(u"\\", u"/")
    if relative_dir == u".":
        relative_dir = u""
    label = (
        u"BH_PAIR:%s" % relative_dir
        if relative_dir else u"BH_PAIR:."
    )
    before_map = _dimension_map(
        before, u"before", label, comparator.report
    )
    after_map = _dimension_map(
        after, u"after", label, comparator.report
    )
    for handle in sorted(set(before_map.keys()) - set(after_map.keys())):
        comparator.report.add(
            label,
            u"$.dimensions[handle=%s]" % handle,
            before_map[handle],
            u"<missing>",
            u"BH removed a dimension handle",
        )
    for handle in sorted(set(after_map.keys()) - set(before_map.keys())):
        comparator.report.add(
            label,
            u"$.dimensions[handle=%s]" % handle,
            u"<missing>",
            after_map[handle],
            u"BH added a dimension handle",
        )
    for handle in sorted(
        set(before_map.keys()) & set(after_map.keys())
    ):
        comparator._compare_value(
            before_map[handle],
            after_map[handle],
            u"$.dimensions[handle=%s]" % handle,
            label,
            True,
        )
    comparator.report.bh_pairs_checked += 1


def _compare_directory_trees(
    comparator, expected_root, actual_root
):
    expected_files = _collect_relative_json(expected_root)
    actual_files = _collect_relative_json(actual_root)
    expected_names = set(expected_files.keys())
    actual_names = set(actual_files.keys())
    for relative in sorted(expected_names - actual_names):
        comparator.report.add(
            u"TREE",
            relative,
            relative,
            u"<missing>",
            u"missing JSON file in actual tree",
        )
    for relative in sorted(actual_names - expected_names):
        comparator.report.add(
            u"TREE",
            relative,
            u"<missing>",
            relative,
            u"unexpected JSON file in actual tree",
        )
    for relative in sorted(expected_names & actual_names):
        expected_payload = _load_json(expected_files[relative])
        actual_payload = _load_json(actual_files[relative])
        bh_context = (
            _bh_file_context(expected_files[relative])
            or _bh_file_context(actual_files[relative])
        )
        comparator.compare_json(
            expected_payload,
            actual_payload,
            relative,
            bh_context=bh_context,
        )
    for root in (expected_root, actual_root):
        for _pair_dir, before_path, after_path in _find_bh_pairs(root):
            _check_bh_pair(
                comparator, root, before_path, after_path
            )


def _compare_single_files(
    comparator, expected_path, actual_path
):
    expected_payload = _load_json(expected_path)
    actual_payload = _load_json(actual_path)
    bh_context = (
        _bh_file_context(expected_path)
        or _bh_file_context(actual_path)
    )
    label = os.path.basename(expected_path)
    comparator.compare_json(
        expected_payload,
        actual_payload,
        label,
        bh_context=bh_context,
    )


def _print_report(report):
    for label, path, expected, actual, reason in report.diffs:
        _safe_print(
            u"[DIFF] %s :: %s | expected=%s | actual=%s | reason=%s"
            % (
                label,
                path,
                _format_value(expected, 160),
                _format_value(actual, 160),
                reason,
            )
        )
    if report.suppressed:
        _safe_print(
            u"[DIFF] ... %d additional difference(s) suppressed by --max-diffs"
            % report.suppressed
        )
    total = len(report.diffs) + report.suppressed
    if total:
        _safe_print(
            u"[FAIL] files=%d bh_pairs=%d differences=%d"
            % (
                report.files_compared,
                report.bh_pairs_checked,
                total,
            )
        )
    else:
        _safe_print(
            u"[PASS] files=%d bh_pairs=%d differences=0"
            % (
                report.files_compared,
                report.bh_pairs_checked,
            )
        )


def _build_parser():
    parser = argparse.ArgumentParser(
        description=(
            "Compare two V2 golden JSON outputs or directory trees. "
            "IDs/handles/counts must match exactly; coordinates use "
            "--coord-tol; BH dimension displacement uses --bh-tol."
        )
    )
    parser.add_argument(
        "expected",
        help="Expected JSON file or golden baseline directory",
    )
    parser.add_argument(
        "actual",
        help="Actual JSON file or directory to validate",
    )
    parser.add_argument(
        "--coord-tol",
        type=float,
        default=DEFAULT_COORD_TOL,
        help=(
            "Coordinate tolerance in mm (default: %.6g)"
            % DEFAULT_COORD_TOL
        ),
    )
    parser.add_argument(
        "--bh-tol",
        type=float,
        default=DEFAULT_BH_TOL,
        help=(
            "BH dimension bbox/extents/measurement tolerance in mm "
            "(default: %.6g, i.e. 0.000mm)"
            % DEFAULT_BH_TOL
        ),
    )
    parser.add_argument(
        "--max-diffs",
        type=int,
        default=DEFAULT_MAX_DIFFS,
        help=(
            "Maximum individual differences to print (default: %d)"
            % DEFAULT_MAX_DIFFS
        ),
    )
    return parser


def main(argv=None):
    parser = _build_parser()
    args = parser.parse_args(argv)
    if not math.isfinite(args.coord_tol) or args.coord_tol < 0.0:
        parser.error("--coord-tol must be a finite non-negative number")
    if not math.isfinite(args.bh_tol) or args.bh_tol < 0.0:
        parser.error("--bh-tol must be a finite non-negative number")
    if args.max_diffs < 0:
        parser.error("--max-diffs must be non-negative")

    expected_path = os.path.abspath(args.expected)
    actual_path = os.path.abspath(args.actual)
    report = Report(args.max_diffs)
    comparator = Comparator(
        report, args.coord_tol, args.bh_tol
    )
    try:
        expected_is_dir = os.path.isdir(expected_path)
        actual_is_dir = os.path.isdir(actual_path)
        expected_is_file = os.path.isfile(expected_path)
        actual_is_file = os.path.isfile(actual_path)
        if expected_is_dir and actual_is_dir:
            _compare_directory_trees(
                comparator, expected_path, actual_path
            )
        elif expected_is_file and actual_is_file:
            _compare_single_files(
                comparator, expected_path, actual_path
            )
        elif not os.path.exists(expected_path):
            raise GoldenDiffError(
                u"expected path not found: %s" % expected_path
            )
        elif not os.path.exists(actual_path):
            raise GoldenDiffError(
                u"actual path not found: %s" % actual_path
            )
        else:
            raise GoldenDiffError(
                u"expected and actual must both be JSON files or both "
                u"be directories"
            )
    except GoldenDiffError as exc:
        _safe_print(u"[ERROR] %s" % exc)
        return 2

    _print_report(report)
    return 1 if (report.diffs or report.suppressed) else 0


if __name__ == "__main__":
    sys.exit(main())
