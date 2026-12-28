# -*- coding: utf-8 -*-
"""Capture the V2 golden CAD dataset without modifying fixture drawings.

The script runs against temporary copies of the real DWG fixtures, records
production BH/DQ/PB inputs and outputs, and writes deterministic UTF-8 JSON.
It is compatible with 32-bit Python 3.4.4 and AutoCAD 2007.
"""
import sys

sys.dont_write_bytecode = True

import argparse
import ast
import copy
import glob
import io
import json
import math
import os
import shutil
import subprocess
import tempfile
import time


DEFAULT_SOURCE_ROOT = u"C:\\Users\\HaHa\\Desktop\\ge\\CAD插件_V1.7.16_T3交接独立版"
DEFAULT_OUT_DIR = u"C:\\Users\\HaHa\\Desktop\\ge\\CAD插件_PureCS\\tests\\golden\\v2_baseline"
SPECIAL_SERIAL_DWG = u"众屹26-10-05订单非标亚克力.dwg"

SCHEMA_BH_DIMS = u"v2_golden_bh_dims_v1"
SCHEMA_DQ_INPUT = u"v2_golden_dq_input_v1"
SCHEMA_DQ_OUTPUT = u"v2_golden_dq_output_v1"
SCHEMA_DQ_DWG_AFTER = u"v2_golden_dq_dwg_after_v1"
SCHEMA_PB_INPUT = u"v2_golden_pb_input_v1"
SCHEMA_PB_OUTPUT = u"v2_golden_pb_output_v1"
SCHEMA_PB_DWG_AFTER = u"v2_golden_pb_dwg_after_v1"
SCHEMA_MANIFEST = u"v2_golden_manifest_v1"

BH_TOLERANCE_MM = 1.0e-9
MAX_SELECTED_FOR_SINGLE_PB = 120

_ACAD_PROGIDS = (
    "AutoCAD.Application.17",
    "AutoCAD.Application.17.1",
    "AutoCAD.Application.17.2",
    "AutoCAD.Application.18",
    "AutoCAD.Application.18.1",
    "AutoCAD.Application",
)

_FALLBACK_MATRIX = {
    u"666.dwg": [4, 5, 6, 7],
    u"众屹26-08-31订单非标亚克力.dwg": [2, 3, 4, 5, 6, 7],
    u"众屹26-10-05订单非标亚克力.dwg": [1, 3, 5, 7],
    u"2026-12-4-华俊鹏.dwg": [1, 2, 3, 5, 7, 8],
    u"光一美26-11-15订单-定制线型灯.dwg": [1, 2, 3, 5, 7, 8],
    u"河源黄总-01(1).dwg": [2, 3, 5, 7, 8],
}
_FALLBACK_TASKS = [2, 3, 5, 7, 8]

_DRAWING_FILE_NAMES = (
    "bh_before_dims.json",
    "bh_after_dims.json",
    "dq_input.json",
    "dq_output.json",
    "dq_dwg_after.json",
    "pb_input.json",
    "pb_output.json",
    "pb_dwg_after.json",
)


def _safe_print(message):
    text = u"%s" % (message,)
    try:
        print(text)
    except UnicodeError:
        try:
            sys.stdout.write(
                (text + u"\n").encode("gbk", "replace").decode("gbk", "replace")
            )
        except Exception as exc:
            sys.stderr.write("print failed: %r\n" % (exc,))


def _exc_text(exc):
    return u"%s: %s" % (type(exc).__name__, exc)


def _utc_now():
    return u"%s" % time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


def _norm_path(path):
    return os.path.normcase(os.path.abspath(path))


def _ensure_dir(path):
    if os.path.isdir(path):
        return
    try:
        os.makedirs(path)
    except OSError:
        if not os.path.isdir(path):
            raise


def _jsonable(value, path=u"$", seen=None):
    if value is None or isinstance(value, bool):
        return value
    if isinstance(value, int):
        return value
    if isinstance(value, float):
        if not math.isfinite(value):
            raise ValueError(u"non-finite float at %s: %r" % (path, value))
        return value
    if isinstance(value, str):
        return value
    if isinstance(value, bytes):
        return value.decode("utf-8")
    if isinstance(value, (dict, list, tuple, set, frozenset)):
        if seen is None:
            seen = set()
        object_id = id(value)
        if object_id in seen:
            raise ValueError(u"cyclic value at %s" % path)
        seen.add(object_id)
        try:
            if isinstance(value, dict):
                out = {}
                for key, item in value.items():
                    if isinstance(key, str):
                        key_text = key
                    elif isinstance(key, bytes):
                        key_text = key.decode("utf-8")
                    else:
                        key_text = u"%s" % (key,)
                    if key_text.startswith(u"_"):
                        continue
                    if key_text in out:
                        raise ValueError(
                            u"duplicate JSON key at %s after string conversion: %r"
                            % (path, key_text)
                        )
                    out[key_text] = _jsonable(
                        item, path + u"." + key_text, seen
                    )
                result = {}
                for key in sorted(out.keys()):
                    result[key] = out[key]
                return result
            if isinstance(value, (list, tuple)):
                return [
                    _jsonable(item, u"%s[%d]" % (path, index), seen)
                    for index, item in enumerate(value)
                ]
            converted = [
                _jsonable(item, path + u"{}", seen) for item in value
            ]
            converted.sort(
                key=lambda item: json.dumps(
                    item,
                    ensure_ascii=False,
                    sort_keys=True,
                    allow_nan=False,
                    separators=(",", ":"),
                )
            )
            return converted
        finally:
            seen.remove(object_id)
    raise TypeError(
        u"unsupported JSON value at %s: %s" % (path, type(value).__name__)
    )


def _write_json_atomic(path, payload):
    parent = os.path.dirname(os.path.abspath(path))
    _ensure_dir(parent)
    normalized = _jsonable(payload)
    temporary = u"%s.tmp.%d" % (path, os.getpid())
    try:
        with io.open(temporary, "w", encoding="utf-8", newline="\n") as handle:
            json.dump(
                normalized,
                handle,
                ensure_ascii=False,
                allow_nan=False,
                indent=2,
                sort_keys=True,
            )
            handle.write(u"\n")
        os.replace(temporary, path)
    finally:
        if os.path.exists(temporary):
            try:
                os.remove(temporary)
            except OSError as exc:
                _safe_print(u"[WARN] could not remove temp JSON %s: %r" % (
                    temporary, exc
                ))


def _safe_remove_path(path, parent_root, warnings):
    absolute = os.path.abspath(path)
    root = os.path.abspath(parent_root)
    absolute_key = os.path.normcase(absolute)
    root_key = os.path.normcase(root)
    if absolute_key == root_key or not absolute_key.startswith(
        root_key + os.sep
    ):
        warnings.append(u"refusing to remove path outside temp root: %s" % absolute)
        return False
    last_error = None
    for _ in range(4):
        try:
            shutil.rmtree(absolute)
            return True
        except OSError as exc:
            last_error = exc
            time.sleep(0.25)
    warnings.append(u"could not remove temp path %s: %r" % (absolute, last_error))
    return False


def _remove_file_if_exists(path, warnings):
    if not os.path.exists(path):
        return
    try:
        os.remove(path)
    except OSError as exc:
        warnings.append(u"could not remove stale file %s: %r" % (path, exc))


def _load_task_matrix(source_root):
    matrix = {}
    for name, tasks in _FALLBACK_MATRIX.items():
        matrix[name.lower()] = list(tasks)
    fallback_tasks = list(_FALLBACK_TASKS)
    matrix_path = os.path.join(
        source_root, "tests", "live", "real_dwg_regression_live.py"
    )
    if not os.path.isfile(matrix_path):
        return matrix, fallback_tasks
    try:
        with io.open(matrix_path, "r", encoding="utf-8-sig") as handle:
            text = handle.read()
        tree = ast.parse(text, matrix_path)
    except (IOError, OSError, SyntaxError, ValueError) as exc:
        _safe_print(u"[WARN] cannot read task matrix %s: %s" % (
            matrix_path, _exc_text(exc)
        ))
        return matrix, fallback_tasks
    found_matrix = None
    found_fallback = None
    for node in tree.body:
        if not isinstance(node, ast.Assign):
            continue
        targets = node.targets
        for target in targets:
            if not isinstance(target, ast.Name):
                continue
            if target.id == "DEFAULT_TASK_MATRIX":
                try:
                    raw = ast.literal_eval(node.value)
                except (ValueError, SyntaxError, TypeError) as exc:
                    _safe_print(u"[WARN] cannot parse DEFAULT_TASK_MATRIX: %s" % (
                        _exc_text(exc)
                    ))
                    raw = None
                if isinstance(raw, dict):
                    found_matrix = raw
            elif target.id == "FALLBACK_DEFAULT_TASKS":
                try:
                    raw = ast.literal_eval(node.value)
                except (ValueError, SyntaxError, TypeError) as exc:
                    _safe_print(u"[WARN] cannot parse FALLBACK_DEFAULT_TASKS: %s" % (
                        _exc_text(exc)
                    ))
                    raw = None
                if isinstance(raw, (list, tuple)):
                    found_fallback = [int(value) for value in raw]
    if found_matrix is not None:
        matrix = {}
        for raw_name, raw_tasks in found_matrix.items():
            if isinstance(raw_name, bytes):
                raw_name = raw_name.decode("utf-8")
            name = (u"%s" % (raw_name,)).strip().lower()
            try:
                tasks = [int(value) for value in raw_tasks]
            except (TypeError, ValueError) as exc:
                _safe_print(u"[WARN] invalid task list for %s: %s" % (
                    name, _exc_text(exc)
                ))
                continue
            matrix[name] = tasks
    if found_fallback:
        fallback_tasks = found_fallback
    return matrix, fallback_tasks


def _collect_fixture_dwgs(fixture_dir, filters):
    if not os.path.isdir(fixture_dir):
        raise RuntimeError(u"fixture directory not found: %s" % fixture_dir)
    items = []
    for name in sorted(os.listdir(fixture_dir)):
        lower = name.lower()
        if not lower.endswith(".dwg"):
            continue
        stem, _ext = os.path.splitext(name)
        if stem.lower().endswith(u"-完成"):
            continue
        if filters and not any(token in lower for token in filters):
            continue
        path = os.path.join(fixture_dir, name)
        if os.path.isfile(path):
            items.append((path, name))
    return items


def _stages_for_drawing(dwg_name, matrix, fallback_tasks):
    lower = (u"%s" % (dwg_name,)).strip().lower()
    matrix_tasks = matrix.get(lower)
    if matrix_tasks is None:
        matrix_tasks = list(fallback_tasks)
    if lower == SPECIAL_SERIAL_DWG.lower():
        return list(matrix_tasks), [u"BH", u"DQ", u"PB"], u"serial"
    stages = []
    if 1 in matrix_tasks:
        stages.append(u"BH")
    if 4 in matrix_tasks:
        stages.append(u"DQ")
    if 5 in matrix_tasks:
        stages.append(u"PB")
    return list(matrix_tasks), stages, u"single"


def _safe_folder_name(stem):
    text = (u"%s" % (stem,)).strip()
    for char in u'<>:"/\\|?*':
        text = text.replace(char, u"_")
    text = u"".join(
        char if ord(char) >= 32 and ord(char) != 127 else u"_"
        for char in text
    )
    if text in (u"", u".", u".."):
        text = u"dwg"
    return text


def _lisp_string(value):
    source = u"" if value is None else value
    text = (u"%s" % (source,)).replace(u"\\", u"/").replace(u'"', u'\\"')
    return u"".join(
        u" " if ord(char) < 32 or ord(char) == 127 else char
        for char in text
    )


def _escape_layer_pattern(name):
    out = []
    for char in (u"%s" % (name or u"",)):
        if char in u"#@.*?~[],`":
            out.append(u"`")
        out.append(char)
    return u"".join(out)


def _build_bh_snapshot_lisp(clean_layer):
    clean = _lisp_string(clean_layer)
    return u"""((lambda (/ *error* olderr oldz oldecho oldhl out-path f ss i n e ed o h ty lay co on r mn mx ll ur meas br tbl lc lflg elig closed)
  (vl-load-com)
  (setq olderr *error* oldz nil oldecho nil oldhl nil out-path "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out-path "a")))
    (if (or (null f) (vl-catch-all-error-p f)) (setq f nil))
    (if f (progn (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f) (write-line "#DONE" f) (close f) (setq f nil)))
    (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
    (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
    (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
    (setq *error* olderr)
    (princ))
  (setq oldz (vl-catch-all-apply 'getvar (list "DIMZIN"))
        oldecho (vl-catch-all-apply 'getvar (list "CMDECHO"))
        oldhl (vl-catch-all-apply 'getvar (list "HIGHLIGHT")))
  (if (vl-catch-all-error-p oldz) (setq oldz nil))
  (if (vl-catch-all-error-p oldecho) (setq oldecho nil))
  (if (vl-catch-all-error-p oldhl) (setq oldhl nil))
  (vl-catch-all-apply 'setvar (list "DIMZIN" 0))
  (vl-catch-all-apply 'setvar (list "CMDECHO" 0))
  (vl-catch-all-apply 'setvar (list "HIGHLIGHT" 0))
  (setq f (open out-path "w"))
  (if f
    (progn
      (setq ss (ssget "_X" '((0 . "DIMENSION") (410 . "Model"))))
      (if ss
        (progn
          (setq i 0 n (sslength ss))
          (while (< i n)
            (setq e (ssname ss i) ed (entget e))
            (setq h (cdr (assoc 5 ed)) ty (cdr (assoc 0 ed))
                  lay (cdr (assoc 8 ed)) co (cdr (assoc 62 ed)))
            (if (null h) (setq h ""))
            (if (null ty) (setq ty ""))
            (if (null lay) (setq lay ""))
            (if (null co) (setq co 256))
            (setq o (vl-catch-all-apply 'vlax-ename->vla-object (list e)))
            (if (vl-catch-all-error-p o) (setq o nil))
            (setq on "")
            (if o
              (progn
                (setq on (vl-catch-all-apply 'vla-get-ObjectName (list o)))
                (if (or (null on) (vl-catch-all-error-p on) (/= (type on) 'STR))
                  (setq on ""))))
            (setq mn nil mx nil ll nil ur nil)
            (if o
              (progn
                (setq r (vl-catch-all-apply 'vla-GetBoundingBox (list o 'mn 'mx)))
                (if (and r (not (vl-catch-all-error-p r)))
                  (progn
                    (setq ll (vl-catch-all-apply 'vlax-safearray->list (list mn))
                          ur (vl-catch-all-apply 'vlax-safearray->list (list mx)))
                    (if (or (null ll) (null ur) (vl-catch-all-error-p ll) (vl-catch-all-error-p ur))
                      (setq ll nil ur nil))))))
            (setq meas nil)
            (if o
              (progn
                (setq meas (vl-catch-all-apply 'vla-get-Measurement (list o)))
                (if (or (null meas) (vl-catch-all-error-p meas) (not (numberp meas)))
                  (setq meas nil))))
            (write-line
              (strcat "D|"
                (if (= (type h) 'STR) h "") "|"
                (if (= (type ty) 'STR) ty "") "|"
                on "|"
                (if (= (type lay) 'STR) lay "") "|"
                (itoa co) "|"
                (if (and (listp ll) (>= (length ll) 2))
                  (strcat (rtos (car ll) 2 12) "," (rtos (cadr ll) 2 12) ","
                          (rtos (if (caddr ll) (caddr ll) 0.0) 2 12))
                  "") "|"
                (if (and (listp ur) (>= (length ur) 2))
                  (strcat (rtos (car ur) 2 12) "," (rtos (cadr ur) 2 12) ","
                          (rtos (if (caddr ur) (caddr ur) 0.0) 2 12))
                  "") "|"
                (if (numberp meas) (rtos meas 2 12) ""))
              f)
            (setq i (1+ i)))))
      (setq ss (ssget "_X" '((0 . "CIRCLE,LWPOLYLINE,POLYLINE,SPLINE,ELLIPSE") (410 . "Model"))))
      (if ss
        (progn
          (setq i 0 n (sslength ss))
          (while (< i n)
            (setq e (ssname ss i) ed (entget e))
            (setq h (cdr (assoc 5 ed)) ty (cdr (assoc 0 ed))
                  lay (cdr (assoc 8 ed)))
            (if (null h) (setq h ""))
            (if (null ty) (setq ty ""))
            (if (null lay) (setq lay ""))
            (setq closed nil)
            (cond
              ((= ty "CIRCLE") (setq closed T))
              (T
                (setq br (vl-catch-all-apply 'vlax-curve-isClosed (list e)))
                (if (and br (not (vl-catch-all-error-p br)))
                  (setq closed (if br T nil))
                  (setq closed nil))))
            (if closed
              (progn
                (setq tbl (tblsearch "LAYER" lay) lflg 0 lc 7)
                (if tbl
                  (progn
                    (setq lflg (cdr (assoc 70 tbl)) lc (cdr (assoc 62 tbl)))
                    (if (null lflg) (setq lflg 0))
                    (if (null lc) (setq lc 7))))
                (setq elig
                  (if (and (>= lc 0)
                           (= (logand lflg 1) 0)
                           (= (logand lflg 4) 0)
                           (/= (strcase lay) (strcase "%(clean)s")))
                    1 0))
                (write-line
                  (strcat "C|" h "|" ty "|" lay "|1|" (itoa elig))
                  f)))
            (setq i (1+ i)))))
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
  (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
  (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
  (setq *error* olderr)
  (princ)))""" % {
        "clean": clean,
    }


def _build_layer_snapshot_lisp(layers):
    escaped = [
        u'"%s"' % _lisp_string(_escape_layer_pattern(layer)) for layer in layers
    ]
    layer_expr = u"(list %s)" % u" ".join(escaped)
    return u"""((lambda (/ *error* olderr oldz oldecho oldhl out-path f targets ly ss i n e ed o h ty on lay co ec tx ins meas closed r mn mx ll ur tbl lc lflg)
  (vl-load-com)
  (setq olderr *error* oldz nil oldecho nil oldhl nil out-path "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out-path "a")))
    (if (or (null f) (vl-catch-all-error-p f)) (setq f nil))
    (if f (progn (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f) (write-line "#DONE" f) (close f) (setq f nil)))
    (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
    (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
    (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
    (setq *error* olderr)
    (princ))
  (setq oldz (vl-catch-all-apply 'getvar (list "DIMZIN"))
        oldecho (vl-catch-all-apply 'getvar (list "CMDECHO"))
        oldhl (vl-catch-all-apply 'getvar (list "HIGHLIGHT")))
  (if (vl-catch-all-error-p oldz) (setq oldz nil))
  (if (vl-catch-all-error-p oldecho) (setq oldecho nil))
  (if (vl-catch-all-error-p oldhl) (setq oldhl nil))
  (vl-catch-all-apply 'setvar (list "DIMZIN" 0))
  (vl-catch-all-apply 'setvar (list "CMDECHO" 0))
  (vl-catch-all-apply 'setvar (list "HIGHLIGHT" 0))
  (setq f (open out-path "w"))
  (if f
    (progn
      (setq targets %(layers)s)
      (foreach ly targets
        (setq ss (ssget "_X" (list (cons 8 ly) (cons 410 "Model"))))
        (if ss
          (progn
            (setq i 0 n (sslength ss))
            (while (< i n)
              (setq e (ssname ss i) ed (entget e))
              (setq h (cdr (assoc 5 ed)) ty (cdr (assoc 0 ed))
                    lay (cdr (assoc 8 ed)) co (cdr (assoc 62 ed)))
              (if (null h) (setq h ""))
              (if (null ty) (setq ty ""))
              (if (null lay) (setq lay ""))
              (if (null co) (setq co 256))
              (setq tbl (tblsearch "LAYER" lay) lc 7)
              (if tbl
                (progn
                  (setq lc (cdr (assoc 62 tbl)))
                  (if (null lc) (setq lc 7))))
              (setq ec
                (cond
                  ((= co 0) 7)
                  ((= co 256) (abs lc))
                  (T co)))
              (setq o (vl-catch-all-apply 'vlax-ename->vla-object (list e)))
              (if (vl-catch-all-error-p o) (setq o nil))
              (setq on "")
              (if o
                (progn
                  (setq on (vl-catch-all-apply 'vla-get-ObjectName (list o)))
                  (if (or (null on) (vl-catch-all-error-p on) (/= (type on) 'STR))
                    (setq on ""))))
              (setq mn nil mx nil ll nil ur nil)
              (if o
                (progn
                  (setq r (vl-catch-all-apply 'vla-GetBoundingBox (list o 'mn 'mx)))
                  (if (and r (not (vl-catch-all-error-p r)))
                    (progn
                      (setq ll (vl-catch-all-apply 'vlax-safearray->list (list mn))
                            ur (vl-catch-all-apply 'vlax-safearray->list (list mx)))
                      (if (or (null ll) (null ur) (vl-catch-all-error-p ll) (vl-catch-all-error-p ur))
                        (setq ll nil ur nil))))))
              (setq ins nil)
              (if (and o (member ty '("TEXT" "MTEXT" "ATTRIB" "INSERT")))
                (progn
                  (setq ins (vl-catch-all-apply 'vla-get-InsertionPoint (list o)))
                  (if (or (null ins) (vl-catch-all-error-p ins))
                    (setq ins nil)
                    (progn
                      (setq ins (vl-catch-all-apply 'vlax-safearray->list (list ins)))
                      (if (or (null ins) (vl-catch-all-error-p ins) (not (listp ins)))
                        (setq ins nil))))))
              (setq tx "")
              (if (and o (member ty '("TEXT" "MTEXT" "ATTRIB")))
                (progn
                  (setq tx (vl-catch-all-apply 'vla-get-TextString (list o)))
                  (if (or (null tx) (vl-catch-all-error-p tx) (/= (type tx) 'STR))
                    (setq tx "")
                    (progn
                      (setq tx (vl-string-translate (strcat (chr 13) (chr 10)) "  " tx))
                      (setq tx (vl-string-translate "|" " " tx))))))
              (setq meas nil)
              (if (and o (= ty "DIMENSION"))
                (progn
                  (setq meas (vl-catch-all-apply 'vla-get-Measurement (list o)))
                  (if (or (null meas) (vl-catch-all-error-p meas) (not (numberp meas)))
                    (setq meas nil))))
              (setq closed nil)
              (if (and o (member ty '("CIRCLE" "LWPOLYLINE" "POLYLINE" "SPLINE" "ELLIPSE" "ARC")))
                (if (= ty "CIRCLE")
                  (setq closed T)
                  (progn
                    (setq r (vl-catch-all-apply 'vlax-curve-isClosed (list e)))
                    (if (and r (not (vl-catch-all-error-p r)))
                      (setq closed (if r T nil))
                      (setq closed nil)))))
              (write-line
                (strcat "E|"
                  (if (= (type h) 'STR) h "") "|"
                  (if (= (type ty) 'STR) ty "") "|"
                  on "|"
                  (if (= (type lay) 'STR) lay "") "|"
                  (itoa co) "|" (itoa ec) "|"
                  (if (and (listp ll) (>= (length ll) 2))
                    (strcat (rtos (car ll) 2 12) "," (rtos (cadr ll) 2 12) ","
                            (rtos (if (caddr ll) (caddr ll) 0.0) 2 12))
                    "") "|"
                  (if (and (listp ur) (>= (length ur) 2))
                    (strcat (rtos (car ur) 2 12) "," (rtos (cadr ur) 2 12) ","
                            (rtos (if (caddr ur) (caddr ur) 0.0) 2 12))
                    "") "|"
                  (if (and (listp ins) (>= (length ins) 2))
                    (strcat (rtos (car ins) 2 12) "," (rtos (cadr ins) 2 12) ","
                            (rtos (if (caddr ins) (caddr ins) 0.0) 2 12))
                    "") "|"
                  tx "|"
                  (if (numberp meas) (rtos meas 2 12) "") "|"
                  (if closed "1" "0"))
                f)
              (setq i (1+ i))))))
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
  (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
  (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
  (setq *error* olderr)
  (princ)))""" % {
        "layers": layer_expr,
    }


def _build_layer_counts_lisp(layers):
    escaped = [
        u'"%s"' % _lisp_string(_escape_layer_pattern(layer)) for layer in layers
    ]
    layer_expr = u"(list %s)" % u" ".join(escaped)
    return u"""((lambda (/ *error* olderr oldz oldecho oldhl out-path f targets ly ss cnt)
  (setq olderr *error* oldz nil oldecho nil oldhl nil out-path "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out-path "a")))
    (if (or (null f) (vl-catch-all-error-p f)) (setq f nil))
    (if f (progn (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f) (write-line "#DONE" f) (close f) (setq f nil)))
    (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
    (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
    (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
    (setq *error* olderr)
    (princ))
  (setq oldz (vl-catch-all-apply 'getvar (list "DIMZIN"))
        oldecho (vl-catch-all-apply 'getvar (list "CMDECHO"))
        oldhl (vl-catch-all-apply 'getvar (list "HIGHLIGHT")))
  (if (vl-catch-all-error-p oldz) (setq oldz nil))
  (if (vl-catch-all-error-p oldecho) (setq oldecho nil))
  (if (vl-catch-all-error-p oldhl) (setq oldhl nil))
  (vl-catch-all-apply 'setvar (list "DIMZIN" 0))
  (vl-catch-all-apply 'setvar (list "CMDECHO" 0))
  (vl-catch-all-apply 'setvar (list "HIGHLIGHT" 0))
  (setq f (open out-path "w"))
  (if f
    (progn
      (setq targets %(layers)s)
      (foreach ly targets
        (setq ss (ssget "_X" (list (cons 8 ly) (cons 410 "Model"))))
        (setq cnt (if ss (sslength ss) 0))
        (if (> cnt 0)
          (write-line (strcat "LC|" ly "|" (itoa cnt)) f)))
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
  (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
  (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
  (setq *error* olderr)
  (princ)))""" % {
        "layers": layer_expr,
    }


def _build_layer_states_lisp():
    return u"""((lambda (/ *error* olderr oldz oldecho oldhl out-path f tbl nm flg color frozen locked ison)
  (setq olderr *error* oldz nil oldecho nil oldhl nil out-path "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out-path "a")))
    (if (or (null f) (vl-catch-all-error-p f)) (setq f nil))
    (if f (progn (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f) (write-line "#DONE" f) (close f) (setq f nil)))
    (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
    (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
    (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
    (setq *error* olderr)
    (princ))
  (setq oldz (vl-catch-all-apply 'getvar (list "DIMZIN"))
        oldecho (vl-catch-all-apply 'getvar (list "CMDECHO"))
        oldhl (vl-catch-all-apply 'getvar (list "HIGHLIGHT")))
  (if (vl-catch-all-error-p oldz) (setq oldz nil))
  (if (vl-catch-all-error-p oldecho) (setq oldecho nil))
  (if (vl-catch-all-error-p oldhl) (setq oldhl nil))
  (vl-catch-all-apply 'setvar (list "DIMZIN" 0))
  (vl-catch-all-apply 'setvar (list "CMDECHO" 0))
  (vl-catch-all-apply 'setvar (list "HIGHLIGHT" 0))
  (setq f (open out-path "w"))
  (if f
    (progn
      (setq tbl (tblnext "LAYER" T))
      (while tbl
        (setq nm (cdr (assoc 2 tbl)) flg (cdr (assoc 70 tbl))
              color (cdr (assoc 62 tbl)))
        (if (null flg) (setq flg 0))
        (if (null color) (setq color 7))
        (setq frozen (if (= (logand flg 1) 1) 1 0))
        (setq locked (if (= (logand flg 4) 4) 1 0))
        (setq ison (if (< color 0) 0 1))
        (write-line
          (strcat "L|" nm "|" (itoa ison) "|" (itoa frozen) "|"
                  (itoa locked) "|" (itoa (abs color)))
          f)
        (setq tbl (tblnext "LAYER" nil)))
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
  (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
  (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
  (setq *error* olderr)
  (princ)))"""


def _build_open_candidates_lisp(max_count):
    return u"""((lambda (/ *error* olderr oldz oldecho oldhl out-path f ss i n e ed h ty lay col flg tbl lc lflg cnt maxcnt)
  (setq olderr *error* oldz nil oldecho nil oldhl nil out-path "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out-path "a")))
    (if (or (null f) (vl-catch-all-error-p f)) (setq f nil))
    (if f (progn (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f) (write-line "#DONE" f) (close f) (setq f nil)))
    (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
    (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
    (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
    (setq *error* olderr)
    (princ))
  (setq oldz (vl-catch-all-apply 'getvar (list "DIMZIN"))
        oldecho (vl-catch-all-apply 'getvar (list "CMDECHO"))
        oldhl (vl-catch-all-apply 'getvar (list "HIGHLIGHT")))
  (if (vl-catch-all-error-p oldz) (setq oldz nil))
  (if (vl-catch-all-error-p oldecho) (setq oldecho nil))
  (if (vl-catch-all-error-p oldhl) (setq oldhl nil))
  (vl-catch-all-apply 'setvar (list "DIMZIN" 0))
  (vl-catch-all-apply 'setvar (list "CMDECHO" 0))
  (vl-catch-all-apply 'setvar (list "HIGHLIGHT" 0))
  (setq cnt 0 maxcnt %(maxcnt)d)
  (setq f (open out-path "w"))
  (if f
    (progn
      (setq ss (ssget "_X" '((0 . "LINE,LWPOLYLINE") (410 . "Model"))))
      (if ss
        (progn
          (setq i 0 n (sslength ss))
          (while (and (< i n) (< cnt maxcnt))
            (setq e (ssname ss i))
            (setq ed (entget e))
            (setq ty (cdr (assoc 0 ed)))
            (setq lay (cdr (assoc 8 ed)))
            (setq flg (cdr (assoc 70 ed)))
            (if (or (= ty "LINE") (null flg) (= (logand flg 1) 0))
              (progn
                (setq tbl (tblsearch "LAYER" lay))
                (setq lflg (if tbl (cdr (assoc 70 tbl)) 0))
                (setq lc (if tbl (cdr (assoc 62 tbl)) 7))
                (if (null lflg) (setq lflg 0))
                (if (null lc) (setq lc 7))
                (if (and (>= lc 0) (= (logand lflg 1) 0) (= (logand lflg 4) 0))
                  (progn
                    (setq col (cdr (assoc 62 ed)))
                    (if (null col) (setq col 256))
                    (setq h (cdr (assoc 5 ed)))
                    (if (null h) (setq h ""))
                    (write-line
                      (strcat "O|" h "|" ty "|" lay "|" (itoa col))
                      f)
                    (setq cnt (1+ cnt))))))
            (setq i (1+ i)))))
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
  (if oldhl (vl-catch-all-apply 'setvar (list "HIGHLIGHT" oldhl)))
  (if oldecho (vl-catch-all-apply 'setvar (list "CMDECHO" oldecho)))
  (setq *error* olderr)
  (princ)))""" % {
        "maxcnt": int(max_count * 4),
    }


def _parse_finite_number(token, warnings, context):
    text = (u"%s" % (token,)).strip()
    if not text:
        return None
    try:
        value = float(text)
    except (TypeError, ValueError) as exc:
        warnings.append(u"%s invalid number %r: %r" % (context, text, exc))
        return None
    if not math.isfinite(value):
        warnings.append(u"%s non-finite number %r" % (context, text))
        return None
    return value


def _parse_int_or(token, default, warnings, context):
    text = (u"%s" % (token,)).strip()
    if not text:
        return default
    try:
        return int(text)
    except (TypeError, ValueError) as exc:
        warnings.append(u"%s invalid integer %r: %r" % (context, text, exc))
        return default


def _parse_vec3(token, warnings, context):
    text = (u"%s" % (token,)).strip()
    if not text:
        return None
    parts = text.split(",")
    if len(parts) != 3:
        warnings.append(u"%s invalid vector %r" % (context, text))
        return None
    numbers = []
    for part in parts:
        value = _parse_finite_number(part, warnings, context)
        if value is None:
            return None
        numbers.append(value)
    return numbers


def _box_from_points(ll, ur):
    if not ll or not ur or len(ll) < 2 or len(ur) < 2:
        return None
    return [ll[0], ll[1], ur[0], ur[1]]


def _parse_dimension_line(line, warnings):
    fields = line.split("|")
    if len(fields) < 9:
        warnings.append(u"short dimension line: %r" % line)
        return None
    handle = fields[1].strip().upper()
    ll = _parse_vec3(fields[6], warnings, u"dimension %s ll" % handle)
    ur = _parse_vec3(fields[7], warnings, u"dimension %s ur" % handle)
    bbox = None
    extents = None
    if ll is not None and ur is not None:
        bbox = {"ll": ll, "ur": ur}
        extents = _box_from_points(ll, ur)
    measurement = _parse_finite_number(
        fields[8], warnings, u"dimension %s measurement" % handle
    )
    if measurement is not None:
        measurement = round(measurement, 9)
        if measurement == 0.0:
            measurement = 0.0
    return {
        "handle": handle,
        "dxf_type": fields[2].strip(),
        "object_name": fields[3].strip(),
        "layer": fields[4],
        "color": _parse_int_or(fields[5], 256, warnings, u"dimension %s color" % handle),
        "bbox": bbox,
        "extents": extents,
        "measurement": measurement,
    }


def _parse_layer_entity_line(line, warnings):
    fields = line.split("|")
    if len(fields) < 13:
        warnings.append(u"short layer entity line: %r" % line)
        return None
    handle = fields[1].strip().upper()
    ll = _parse_vec3(fields[7], warnings, u"entity %s ll" % handle)
    ur = _parse_vec3(fields[8], warnings, u"entity %s ur" % handle)
    bbox = None
    extents = None
    if ll is not None and ur is not None:
        bbox = {"ll": ll, "ur": ur}
        extents = _box_from_points(ll, ur)
    return {
        "handle": handle,
        "dxf_type": fields[2].strip(),
        "object_name": fields[3].strip(),
        "layer": fields[4],
        "color": _parse_int_or(fields[5], 256, warnings, u"entity %s color" % handle),
        "effective_color": _parse_int_or(
            fields[6], 256, warnings, u"entity %s effective_color" % handle
        ),
        "bbox": bbox,
        "extents": extents,
        "insert": _parse_vec3(fields[9], warnings, u"entity %s insert" % handle),
        "text": fields[10],
        "measurement": _parse_finite_number(
            fields[11], warnings, u"entity %s measurement" % handle
        ),
        "closed": fields[12].strip() == "1",
    }


def _copy_scan(scan):
    scan = scan if isinstance(scan, dict) else {}
    return {
        "texts": copy.deepcopy(list(scan.get("texts") or [])),
        "contours": copy.deepcopy(list(scan.get("contours") or [])),
        "blocks": copy.deepcopy(list(scan.get("blocks") or [])),
        "vertices_map": copy.deepcopy(dict(scan.get("vertices_map") or {})),
        "errors": copy.deepcopy(list(scan.get("errors") or [])),
    }


class _Runtime(object):
    pass


class _DocContext(object):
    def __init__(self, runtime, app, doc, temp_path, dwg_name):
        self.rt = runtime
        self.app = app
        self.doc = doc
        self.temp_path = temp_path
        self.dwg_name = dwg_name

    def ensure_active(self):
        _ensure_active_own_doc(self.rt, self.app, self.doc, self.temp_path)

    def run_lisp(self, body, tag, timeout=90.0):
        self.ensure_active()
        text = self.rt.cr.run_lisp_temp(
            body, tag=tag, marker_prefix="#DONE", timeout=timeout
        )
        if not text:
            _esc_recovery(self.rt)
            self.ensure_active()
            text = self.rt.cr.run_lisp_temp(
                body, tag=tag + "_retry", marker_prefix="#DONE", timeout=timeout
            )
        if not text:
            raise RuntimeError(u"LISP timed out or returned empty output: %s" % tag)
        errors = [
            line for line in text.splitlines() if line.startswith("#ERR|")
        ]
        if errors:
            raise RuntimeError(u"LISP failed (%s): %s" % (tag, errors[0]))
        if "#DONE" not in text:
            raise RuntimeError(u"LISP output missing #DONE marker: %s" % tag)
        return text


def _load_runtime(source_root, run_root):
    source_src = os.path.join(source_root, "src")
    if not os.path.isdir(source_src):
        raise RuntimeError(u"source src directory not found: %s" % source_src)
    sandbox = tempfile.mkdtemp(prefix="v2_golden_src_", dir=run_root)
    fake_exe = os.path.join(sandbox, "AutoCutRuntime.exe")
    with io.open(fake_exe, "wb") as handle:
        handle.write(b"")
    had_frozen = hasattr(sys, "frozen")
    old_frozen = getattr(sys, "frozen", None)
    old_executable = sys.executable
    old_cwd = os.getcwd()
    if source_src not in sys.path:
        sys.path.insert(0, source_src)
    try:
        sys.frozen = True
        sys.executable = fake_exe
        os.chdir(sandbox)
        import cad_defaults
        import acom
        import autocut as ac
        import cad_runtime as cr
        import align_core
        import align_cad
        import layout_core
        import layout_cad
        import autobh
        from infra.cad import transport as cad_transport
    finally:
        if had_frozen:
            sys.frozen = old_frozen
        else:
            try:
                delattr(sys, "frozen")
            except AttributeError as exc:
                _safe_print(u"[WARN] could not restore sys.frozen: %r" % (exc,))
        sys.executable = old_executable
        try:
            os.chdir(old_cwd)
        except OSError as exc:
            _safe_print(u"[WARN] could not restore cwd: %r" % (exc,))
    if _norm_path(ac.APP_BASE) != _norm_path(sandbox):
        raise RuntimeError(
            u"source runtime unexpectedly resolved APP_BASE outside sandbox: %s"
            % ac.APP_BASE
        )
    runtime = _Runtime()
    runtime.source_root = os.path.abspath(source_root)
    runtime.sandbox = sandbox
    runtime.run_root = run_root
    runtime.cad_defaults = cad_defaults
    runtime.acom = acom
    runtime.ac = ac
    runtime.cr = cr
    runtime.align_core = align_core
    runtime.align_cad = align_cad
    runtime.layout_core = layout_core
    runtime.layout_cad = layout_cad
    runtime.autobh = autobh
    runtime.transport = cad_transport
    runtime.warnings = []
    runtime.clean_layer = (
        getattr(cad_defaults, "CLEAN_DEFAULT_LAYER", None) or u"杂质隔离层"
    )
    runtime.align_layer = (
        getattr(cad_defaults, "ALIGN_DEFAULT_LAYER", None) or u"水平对齐图层"
    )
    runtime.layout_layer = (
        getattr(cad_defaults, "LAYOUT_DEFAULT_LAYER", None) or u"排版对齐图层"
    )
    runtime.frame_layer = (
        getattr(cad_defaults, "FRAME_DEFAULT_LAYER", None) or u"排版板框"
    )
    runtime.output_layers = (
        getattr(cad_defaults, "INSET_DEFAULT_LAYER", u"内缩图形"),
        getattr(cad_defaults, "CUT_DEFAULT_LAYER", u"切割图层"),
        getattr(cad_defaults, "ALIGN_DEFAULT_LAYER", u"水平对齐图层"),
        getattr(cad_defaults, "LAYOUT_DEFAULT_LAYER", u"排版对齐图层"),
        getattr(cad_defaults, "FRAME_DEFAULT_LAYER", u"排版板框"),
        getattr(cad_defaults, "DIMENSION_DEFAULT_LAYER", u"尺寸标注层"),
        getattr(cad_defaults, "CLEAN_DEFAULT_LAYER", u"杂质隔离层"),
    )
    return runtime


def _find_acad_exe():
    env_path = os.environ.get("ACAD_EXE", "").strip()
    if env_path and os.path.isfile(env_path):
        return env_path
    try:
        import winreg
    except ImportError:
        winreg = None
    if winreg is not None:
        for root_key in (winreg.HKEY_LOCAL_MACHINE, winreg.HKEY_CURRENT_USER):
            try:
                key = winreg.OpenKey(
                    root_key,
                    r"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\acad.exe",
                )
                try:
                    value, _kind = winreg.QueryValueEx(key, "")
                finally:
                    winreg.CloseKey(key)
                if value and os.path.isfile(value):
                    return value
            except (OSError, ValueError):
                continue
    patterns = [
        r"C:\Program Files (x86)\AutoCAD*\acad.exe",
        r"C:\Program Files\AutoCAD*\acad.exe",
        r"C:\Program Files\Autodesk\AutoCAD*\acad.exe",
        r"C:\Program Files (x86)\Autodesk\AutoCAD*\acad.exe",
        r"D:\Program Files*\AutoCAD*\acad.exe",
        r"D:\Program Files*\Autodesk\AutoCAD*\acad.exe",
        r"D:\AutoCAD*\acad.exe",
    ]
    for pattern in patterns:
        hits = sorted(glob.glob(pattern))
        if hits:
            return hits[0]
    return None


def _connect_autocad(runtime, launch_timeout=45.0):
    acknowledged = runtime.acom
    last_error = u""
    if not acknowledged.is_autocad_running():
        exe = _find_acad_exe()
        if not exe:
            raise RuntimeError(
                u"AutoCAD is not running and acad.exe could not be found; "
                u"set ACAD_EXE or start AutoCAD 2007 manually"
            )
        _safe_print(u"[LIVE] launch AutoCAD: %s" % exe)
        subprocess.Popen([exe], close_fds=True)
    deadline = time.time() + float(launch_timeout)
    while time.time() < deadline:
        if acknowledged.is_autocad_running():
            try:
                app = acknowledged.connect_any(_ACAD_PROGIDS, timeout=12.0)
                if app is not None:
                    return app, True
                last_error = u"connect_any returned None"
            except Exception as exc:
                last_error = _exc_text(exc)
        time.sleep(1.0)
    raise RuntimeError(
        u"AutoCAD did not become ready within %.0fs: %s"
        % (float(launch_timeout), last_error)
    )


def _doc_fullname(doc, warnings=None):
    if doc is None:
        return u""
    try:
        return u"%s" % (doc.get("FullName") or doc.get("Name") or u"")
    except Exception as exc:
        if warnings is not None:
            warnings.append(u"could not read document FullName: %s" % _exc_text(exc))
        return u""


def _same_path(left, right):
    if not left or not right:
        return False
    return _norm_path(left) == _norm_path(right)


def _list_open_docs(app, warnings):
    paths = []
    try:
        docs = app.get("Documents")
        count = int(docs.get("Count") or 0)
    except Exception as exc:
        warnings.append(u"could not list open documents: %s" % _exc_text(exc))
        return paths
    for index in range(count):
        try:
            doc = docs.call("Item", index)
            full = _doc_fullname(doc, warnings)
            if full:
                paths.append(full)
        except Exception as exc:
            warnings.append(
                u"could not read Documents[%d]: %s" % (index, _exc_text(exc))
            )
    return paths


def _wait_active_document(runtime, app, target_path, timeout=30.0):
    last_error = u""
    active = None
    deadline = time.time() + float(timeout)
    while time.time() < deadline:
        try:
            active = app.get("ActiveDocument")
            active_path = _doc_fullname(active, runtime.warnings)
            if _same_path(active_path, target_path):
                try:
                    runtime.ac.refresh_com_document()
                except Exception as exc:
                    runtime.warnings.append(
                        u"refresh_com_document failed: %s" % _exc_text(exc)
                    )
                return active
        except Exception as exc:
            last_error = _exc_text(exc)
        time.sleep(0.25)
    raise RuntimeError(
        u"temporary document did not become active: %s (last error: %s)"
        % (target_path, last_error or u"<none>")
    )


def _ensure_active_own_doc(runtime, app, doc, temp_path):
    try:
        active = app.get("ActiveDocument")
        active_path = _doc_fullname(active, runtime.warnings)
        if _same_path(active_path, temp_path):
            return doc
    except Exception as exc:
        runtime.warnings.append(u"ActiveDocument read failed: %s" % _exc_text(exc))
    try:
        doc.call("Activate")
    except Exception as exc:
        runtime.warnings.append(u"document Activate failed: %s" % _exc_text(exc))
    try:
        return _wait_active_document(runtime, app, temp_path, timeout=10.0)
    except RuntimeError:
        active_path = _doc_fullname(app.get("ActiveDocument"), runtime.warnings)
        raise RuntimeError(
            u"refusing to send commands to non-temp document: %s (expected %s)"
            % (active_path or u"<unknown>", temp_path)
        )


def _close_own_doc(runtime, app, doc, temp_path):
    if doc is None:
        return True
    full = _doc_fullname(doc, runtime.warnings)
    if not _same_path(full, temp_path):
        runtime.warnings.append(
            u"refusing to close non-temp document: %s (expected %s)"
            % (full or u"<unknown>", temp_path)
        )
        return False
    last_error = None
    for attempt in range(3):
        try:
            doc.call("Close", False)
            last_error = None
            break
        except Exception as exc:
            last_error = exc
            _esc_recovery(runtime)
            time.sleep(0.35)
    if last_error is not None:
        runtime.warnings.append(
            u"Close(False) failed for temp document %s: %s"
            % (temp_path, _exc_text(last_error))
        )
        return False
    time.sleep(0.2)
    try:
        runtime.ac.refresh_com_document()
    except Exception as exc:
        runtime.warnings.append(
            u"refresh_com_document after Close(False) failed: %s" % _exc_text(exc)
        )
    return True


def _open_temp_doc(runtime, app, temp_path):
    docs = app.get("Documents")
    opened = docs.call("Open", temp_path)
    try:
        doc = _wait_active_document(runtime, app, temp_path, timeout=30.0)
    except Exception:
        if opened is not None and _same_path(
            _doc_fullname(opened, runtime.warnings), temp_path
        ):
            _close_own_doc(runtime, app, opened, temp_path)
        raise
    time.sleep(0.35)
    return doc


def _with_temp_doc(runtime, app, orig_path, stage_label, callback):
    temp_dir = tempfile.mkdtemp(
        prefix="v2_golden_doc_%s_" % stage_label, dir=runtime.run_root
    )
    temp_path = os.path.join(temp_dir, os.path.basename(orig_path))
    doc = None
    try:
        shutil.copy2(orig_path, temp_path)
        doc = _open_temp_doc(runtime, app, temp_path)
        return callback(doc, temp_path)
    finally:
        if doc is not None:
            _close_own_doc(runtime, app, doc, temp_path)
        _safe_remove_path(temp_dir, runtime.run_root, runtime.warnings)


def _esc_recovery(runtime):
    try:
        runtime.ac.esc(2)
    except Exception as exc:
        runtime.warnings.append(u"ESC recovery failed: %s" % _exc_text(exc))
    time.sleep(0.25)
    try:
        if runtime.ac.com_up():
            runtime.ac.com_drain(fast=True)
    except Exception as exc:
        runtime.warnings.append(u"COM drain failed: %s" % _exc_text(exc))


def _read_layer_states(ctx):
    text = ctx.run_lisp(_build_layer_states_lisp(), u"v2_layers", timeout=35.0)
    states = {}
    for line in text.splitlines():
        if not line.startswith("L|"):
            continue
        parts = line.split("|")
        if len(parts) < 6:
            continue
        name = parts[1]
        try:
            color = int(parts[5])
        except ValueError:
            color = 7
        states[name.upper()] = {
            "name": name,
            "on": parts[2] == "1",
            "frozen": parts[3] == "1",
            "locked": parts[4] == "1",
            "color": color if color > 0 else 7,
        }
    return states


def _read_layer_counts(ctx, layers):
    text = ctx.run_lisp(
        _build_layer_counts_lisp(layers), u"v2_lcounts", timeout=35.0
    )
    counts = {}
    for line in text.splitlines():
        if not line.startswith("LC|"):
            continue
        parts = line.split("|")
        if len(parts) < 3:
            continue
        try:
            count = int(parts[2])
        except ValueError:
            count = 0
        if count > 0:
            counts[parts[1].upper()] = (parts[1], count)
    return counts


def _guard_layers(layer_states):
    guards = []
    for key in sorted(layer_states.keys()):
        info = layer_states[key]
        if info.get("locked") or info.get("frozen") or not info.get("on", True):
            guards.append(info.get("name") or key)
    return guards


def _build_scan_exclude_layers(runtime, guard_layers, output_counts):
    excluded = list(guard_layers)
    clean_upper = runtime.clean_layer.upper()
    for layer in runtime.output_layers:
        upper = layer.upper()
        if upper not in output_counts:
            excluded.append(layer)
        elif upper == clean_upper:
            excluded.append(layer)
    return excluded


def _scan_open_line_candidates(ctx, layer_states, exclude_layers, max_count=200):
    text = ctx.run_lisp(
        _build_open_candidates_lisp(max_count), u"v2_open", timeout=35.0
    )
    excluded = set(
        (u"%s" % layer).strip().upper() for layer in (exclude_layers or [])
    )
    by_color = {}
    line_color_counts = {}
    for line in text.splitlines():
        if not line.startswith("O|"):
            continue
        parts = line.split("|")
        if len(parts) < 5:
            continue
        layer = parts[3]
        if layer.strip().upper() in excluded:
            continue
        color = _parse_int_or(parts[4], 256, ctx.rt.warnings, u"open color")
        layer_info = layer_states.get(layer.upper()) or {}
        effective = layer_info.get("color", 7) if color == 256 else (7 if color == 0 else color)
        handle = parts[1].strip().upper()
        by_color.setdefault(effective, []).append(handle)
        if parts[2] == "LINE":
            line_color_counts[effective] = line_color_counts.get(effective, 0) + 1
    if not by_color:
        return None, []
    if line_color_counts:
        best_color = sorted(
            line_color_counts.items(), key=lambda pair: (-pair[1], pair[0])
        )[0][0]
    else:
        best_color = sorted(
            by_color.items(), key=lambda pair: (-len(pair[1]), pair[0])
        )[0][0]
    return best_color, by_color[best_color][:max_count]


def _snapshot_bh_state(ctx, clean_layer, label):
    text = ctx.run_lisp(
        _build_bh_snapshot_lisp(clean_layer),
        u"v2_bh_%s" % label,
        timeout=90.0,
    )
    parse_warnings = []
    dimensions = []
    total = 0
    eligible_total = 0
    by_type = {}
    eligible_by_type = {}
    for line in text.splitlines():
        if line.startswith("D|"):
            row = _parse_dimension_line(line, parse_warnings)
            if row is not None:
                dimensions.append(row)
        elif line.startswith("C|"):
            parts = line.split("|")
            if len(parts) < 6:
                parse_warnings.append(u"short closed curve line: %r" % line)
                continue
            etype = parts[2].strip()
            if parts[4].strip() != "1":
                continue
            total += 1
            by_type[etype] = by_type.get(etype, 0) + 1
            if parts[5].strip() == "1":
                eligible_total += 1
                eligible_by_type[etype] = eligible_by_type.get(etype, 0) + 1
    return {
        "dimensions": dimensions,
        "dimension_count": len(dimensions),
        "closed_curves": {
            "total": total,
            "eligible_total": eligible_total,
            "by_type": by_type,
            "eligible_by_type": eligible_by_type,
        },
        "parse_warnings": parse_warnings,
    }


def _snapshot_layer_entities(ctx, layers, label):
    unique_layers = []
    for layer in layers:
        if layer and layer not in unique_layers:
            unique_layers.append(layer)
    text = ctx.run_lisp(
        _build_layer_snapshot_lisp(unique_layers),
        u"v2_layer_%s" % label,
        timeout=90.0,
    )
    parse_warnings = []
    entities = []
    for line in text.splitlines():
        if line.startswith("E|"):
            row = _parse_layer_entity_line(line, parse_warnings)
            if row is not None:
                entities.append(row)
    return {
        "layers": list(unique_layers),
        "entities": entities,
        "entity_count": len(entities),
        "parse_warnings": parse_warnings,
    }


def _scan_layer_snapshot(ctx, layers, guard_layers, warnings):
    ctx.ensure_active()
    scan = ctx.rt.align_cad.scan_document(
        ctx.doc,
        only_layers=list(layers),
        exclude_layers=list(guard_layers or []),
    )
    captured = _copy_scan(scan)
    text_bboxes = []
    for row in captured.get("texts") or []:
        handle = (u"%s" % (row.get("handle") or u"")).strip().upper()
        raw_ll = row.get("raw_ll") or row.get("ll")
        raw_ur = row.get("raw_ur") or row.get("ur")
        raw_box = _box_from_points(raw_ll, raw_ur)
        visual_box = None
        try:
            visual = ctx.rt.align_core._text_visual_bbox(row)
        except Exception as exc:
            warnings.append(
                u"text visual bbox failed for %s: %s" % (handle, _exc_text(exc))
            )
            visual = None
        if visual is not None and len(visual) >= 4:
            visual_box = [
                float(visual[0]),
                float(visual[1]),
                float(visual[2]),
                float(visual[3]),
            ]
        elif row.get("ll") and row.get("ur"):
            visual_box = _box_from_points(row.get("ll"), row.get("ur"))
        text_bboxes.append({
            "handle": handle,
            "etype": row.get("etype") or u"",
            "layer": row.get("layer") or u"",
            "text": row.get("raw") or u"",
            "label": row.get("label") or u"",
            "raw_bbox": raw_box,
            "visual_bbox": visual_box,
            "insert": list(row.get("insert")) if row.get("insert") is not None else None,
            "height": row.get("height"),
        })
    return captured, text_bboxes


def _point_distance(left, right):
    if left is None or right is None:
        return None
    count = min(len(left), len(right), 3)
    total = 0.0
    for index in range(count):
        delta = float(left[index]) - float(right[index])
        total += delta * delta
    return math.sqrt(total)


def _summarize_bh(before, after):
    before_rows = dict(
        (row["handle"], row) for row in before.get("dimensions") or []
        if row.get("handle")
    )
    after_rows = dict(
        (row["handle"], row) for row in after.get("dimensions") or []
        if row.get("handle")
    )
    before_handles = set(before_rows.keys())
    after_handles = set(after_rows.keys())
    added = sorted(after_handles - before_handles)
    removed = sorted(before_handles - after_handles)
    max_displacement = 0.0
    max_measurement_delta = 0.0
    bbox_presence_changed = []
    measurement_presence_changed = []
    layer_changed = []
    type_changed = []
    object_name_changed = []
    for handle in sorted(before_handles & after_handles):
        left = before_rows[handle]
        right = after_rows[handle]
        if (left.get("layer") or u"") != (right.get("layer") or u""):
            layer_changed.append(handle)
        if (left.get("dxf_type") or u"") != (right.get("dxf_type") or u""):
            type_changed.append(handle)
        if (left.get("object_name") or u"") != (right.get("object_name") or u""):
            object_name_changed.append(handle)
        left_bbox = left.get("bbox")
        right_bbox = right.get("bbox")
        if (left_bbox is None) != (right_bbox is None):
            bbox_presence_changed.append(handle)
        elif left_bbox is not None and right_bbox is not None:
            for corner in ("ll", "ur"):
                distance = _point_distance(
                    left_bbox.get(corner), right_bbox.get(corner)
                )
                if distance is not None and distance > max_displacement:
                    max_displacement = distance
        left_measurement = left.get("measurement")
        right_measurement = right.get("measurement")
        if (left_measurement is None) != (right_measurement is None):
            measurement_presence_changed.append(handle)
        elif left_measurement is not None and right_measurement is not None:
            delta = abs(float(left_measurement) - float(right_measurement))
            if delta > max_measurement_delta:
                max_measurement_delta = delta
    before_closed = before.get("closed_curves") or {}
    after_closed = after.get("closed_curves") or {}
    return {
        "dimension_count_before": before.get("dimension_count", 0),
        "dimension_count_after": after.get("dimension_count", 0),
        "closed_curves_before": copy.deepcopy(before_closed),
        "closed_curves_after": copy.deepcopy(after_closed),
        "closed_curve_total_delta": int(after_closed.get("total", 0)) - int(before_closed.get("total", 0)),
        "closed_curve_eligible_delta": int(after_closed.get("eligible_total", 0)) - int(before_closed.get("eligible_total", 0)),
        "dimension_handle_set_preserved": before_handles == after_handles,
        "dimension_added_handles": added,
        "dimension_removed_handles": removed,
        "max_dimension_displacement": max_displacement,
        "dimension_measurement_max_delta": max_measurement_delta,
        "dimension_bbox_presence_changed_handles": bbox_presence_changed,
        "dimension_measurement_presence_changed_handles": measurement_presence_changed,
        "dimension_layer_changed_handles": layer_changed,
        "dimension_type_changed_handles": type_changed,
        "dimension_object_name_changed_handles": object_name_changed,
    }


def _write_stage_file(out_root, folder, filename, payload, files):
    path = os.path.join(out_root, folder, filename)
    _write_json_atomic(path, payload)
    relative = folder + u"/" + filename
    if relative not in files:
        files.append(relative)
    return path


def _capture_bh_stage(ctx, dwg_name, folder, out_root, files):
    rt = ctx.rt
    layer_states = _read_layer_states(ctx)
    guard = _guard_layers(layer_states)
    before = _snapshot_bh_state(ctx, rt.clean_layer, u"before")
    before_payload = {
        "schema": SCHEMA_BH_DIMS,
        "dwg": dwg_name,
        "snapshot": u"before",
        "captured_at": _utc_now(),
        "dimensions": before["dimensions"],
        "dimension_count": before["dimension_count"],
        "closed_curves": before["closed_curves"],
        "parse_warnings": before["parse_warnings"],
    }
    _write_stage_file(
        out_root, folder, u"bh_before_dims.json", before_payload, files
    )
    best_color, region_handles = _scan_open_line_candidates(
        ctx, layer_states, list(guard) + [rt.clean_layer], max_count=200
    )
    executed = False
    bh_result = None
    error = u""
    if best_color is not None and region_handles:
        executed = True
        try:
            ctx.ensure_active()
            bh_result = rt.autobh.run(
                closed_color=2,
                target_colors=[(best_color, 0)],
                clean_layer=rt.clean_layer,
                region_handles=region_handles,
            )
            if not isinstance(bh_result, dict):
                error = u"autobh.run returned %r" % (bh_result,)
            elif int(bh_result.get("bad", 0) or 0) > 0:
                error = u"autobh.run reported bad=%s" % bh_result.get("bad")
        except Exception as exc:
            error = _exc_text(exc)
    time.sleep(0.25)
    after = _snapshot_bh_state(ctx, rt.clean_layer, u"after")
    after_payload = {
        "schema": SCHEMA_BH_DIMS,
        "dwg": dwg_name,
        "snapshot": u"after",
        "captured_at": _utc_now(),
        "dimensions": after["dimensions"],
        "dimension_count": after["dimension_count"],
        "closed_curves": after["closed_curves"],
        "parse_warnings": after["parse_warnings"],
        "bh_execution": {
            "executed": executed,
            "best_color": best_color,
            "region_count": len(region_handles),
            "error": error,
            "result": copy.deepcopy(bh_result),
        },
    }
    _write_stage_file(
        out_root, folder, u"bh_after_dims.json", after_payload, files
    )
    summary = _summarize_bh(before, after)
    summary["executed"] = executed
    summary["best_color"] = best_color
    summary["region_count"] = len(region_handles)
    summary["bh_result"] = copy.deepcopy(bh_result)
    summary["not_executed_reason"] = (
        u"no open LINE/LWPOLYLINE candidates" if not executed else u""
    )
    flags_ok = (
        summary["dimension_handle_set_preserved"]
        and not summary["dimension_added_handles"]
        and not summary["dimension_removed_handles"]
        and not summary["dimension_bbox_presence_changed_handles"]
        and not summary["dimension_measurement_presence_changed_handles"]
        and not summary["dimension_layer_changed_handles"]
        and not summary["dimension_type_changed_handles"]
        and not summary["dimension_object_name_changed_handles"]
        and summary["max_dimension_displacement"] <= BH_TOLERANCE_MM
        and summary["dimension_measurement_max_delta"] <= BH_TOLERANCE_MM
    )
    if not executed and not error:
        error = u"BH was not executed: no open LINE/LWPOLYLINE candidates"
    summary["ok"] = bool(executed and not error and flags_ok)
    summary["error"] = error
    if not flags_ok and not summary["error"]:
        summary["error"] = u"BH changed dimension handles or geometry"
    return summary


def _capture_plan_from_scan(rt, scan, options, calls):
    original = rt.align_cad.plan_from_scan

    def wrapped(scan_arg, options_arg=None):
        record = {
            "input": {
                "scan": _copy_scan(scan_arg),
                "options": copy.deepcopy(options_arg),
            },
            "output": None,
            "error": u"",
        }
        calls.append(record)
        try:
            result = original(scan_arg, options_arg)
        except Exception as exc:
            record["error"] = _exc_text(exc)
            raise
        record["output"] = copy.deepcopy(result)
        return result

    rt.align_cad.plan_from_scan = wrapped
    try:
        return rt.align_cad.plan_from_scan(scan, options)
    finally:
        rt.align_cad.plan_from_scan = original


def _capture_layout_selected_calls(rt, scan, selected_handles, options, calls):
    original = rt.layout_core.layout_selected

    def wrapped(plan, scan_arg, handles_arg, options=None, progress_cb=None):
        record = {
            "input": {
                "scan": _copy_scan(scan_arg),
                "selected_handles": copy.deepcopy(list(handles_arg or [])),
                "options": copy.deepcopy(options),
            },
            "output": None,
            "error": u"",
        }
        calls.append(record)
        try:
            result = original(
                plan,
                scan_arg,
                handles_arg,
                options=options,
                progress_cb=progress_cb,
            )
        except Exception as exc:
            record["error"] = _exc_text(exc)
            raise
        record["output"] = copy.deepcopy(result)
        return result

    rt.layout_core.layout_selected = wrapped
    try:
        return rt.layout_core.layout_selected(
            None, scan, selected_handles, options=options
        )
    finally:
        rt.layout_core.layout_selected = original


def _capture_dq_stage(ctx, dwg_name, folder, out_root, files, mode):
    rt = ctx.rt
    layer_states = _read_layer_states(ctx)
    guard = _guard_layers(layer_states)
    output_counts = _read_layer_counts(ctx, rt.output_layers)
    excluded = _build_scan_exclude_layers(rt, guard, output_counts)
    align_layer = rt.align_layer
    if align_layer.upper() in output_counts:
        align_layer = align_layer + u"_回归校验"
    ctx.ensure_active()
    scan = rt.align_cad.scan_document(ctx.doc, exclude_layers=excluded)
    excluded_upper = set(
        (u"%s" % layer).strip().upper() for layer in excluded
    )
    align_upper = align_layer.strip().upper()
    by_color = {}
    eligible_closed_count = 0
    for row in scan.get("contours") or []:
        if not row.get("closed"):
            continue
        layer_upper = (u"%s" % (row.get("layer") or u"")).strip().upper()
        if layer_upper in excluded_upper or layer_upper == align_upper:
            continue
        handle = (u"%s" % (row.get("handle") or u"")).strip().upper()
        if not handle:
            continue
        color = rt.align_core.effective_color(row)
        eligible_closed_count += 1
        by_color.setdefault(color, []).append(handle)
    options = {"align_layer": align_layer}
    picked_color = None
    selected_handles = []
    if by_color:
        picked_color, selected_handles = sorted(
            by_color.items(), key=lambda pair: (-len(pair[1]), pair[0])
        )[0]
        selected_handles = list(selected_handles)
        options["selected_handles"] = selected_handles
        options["baseline_colors"] = [picked_color]
    calls = []
    plan = None
    plan_error = u""
    try:
        plan = _capture_plan_from_scan(rt, scan, options, calls)
    except Exception as exc:
        plan_error = _exc_text(exc)
    if calls:
        input_record = calls[-1]["input"]
    else:
        input_record = {
            "scan": _copy_scan(scan),
            "options": copy.deepcopy(options),
        }
    input_payload = {
        "schema": SCHEMA_DQ_INPUT,
        "dwg": dwg_name,
        "mode": mode,
        "align_layer": align_layer,
        "excluded_layers": sorted(excluded),
        "selection": {
            "picked_color": picked_color,
            "selected_count": len(selected_handles),
            "eligible_closed_count": eligible_closed_count,
            "by_color_counts": dict(
                (u"%s" % color, len(handles))
                for color, handles in by_color.items()
            ),
        },
        "scan": input_record["scan"],
        "options": input_record["options"],
    }
    _write_stage_file(
        out_root, folder, u"dq_input.json", input_payload, files
    )
    if plan is not None:
        output_payload = {
            "schema": SCHEMA_DQ_OUTPUT,
            "dwg": dwg_name,
            "mode": mode,
            "align_layer": align_layer,
            "plan": calls[-1]["output"] if calls and calls[-1]["output"] is not None else copy.deepcopy(plan),
        }
        _write_stage_file(
            out_root, folder, u"dq_output.json", output_payload, files
        )
    problems = list(plan.get("problems") or []) if isinstance(plan, dict) else []
    applied = False
    apply_result = None
    apply_error = plan_error
    if plan is not None and not problems and not plan_error:
        try:
            ctx.ensure_active()
            apply_result = rt.align_cad.apply_plan(ctx.doc, plan)
            applied = True
        except Exception as exc:
            apply_error = _exc_text(exc)
    elif not apply_error and problems:
        apply_error = u"plan problems: " + u"; ".join(
            u"%s" % problem for problem in problems[:8]
        )
    time.sleep(0.25)
    raw_after = _snapshot_layer_entities(
        ctx, [align_layer], u"dq_after_%s" % mode
    )
    after_warnings = []
    try:
        scan_after, text_bboxes = _scan_layer_snapshot(
            ctx, [align_layer], guard, after_warnings
        )
    except Exception as exc:
        after_warnings.append(u"scan after DQ failed: %s" % _exc_text(exc))
        scan_after = {
            "texts": [],
            "contours": [],
            "blocks": [],
            "vertices_map": {},
            "errors": [],
        }
        text_bboxes = []
    exec_summary = None
    moved_shapes = 0
    if isinstance(apply_result, dict):
        moved_shapes = int(apply_result.get("moved_shapes") or 0)
        exec_summary = {
            "moved_shapes": moved_shapes,
            "moved_labels": int(apply_result.get("moved_labels") or 0),
            "positions": copy.deepcopy(apply_result.get("positions") or {}),
        }
    after_payload = {
        "schema": SCHEMA_DQ_DWG_AFTER,
        "dwg": dwg_name,
        "mode": mode,
        "snapshot": u"after",
        "captured_at": _utc_now(),
        "layer": align_layer,
        "layers": raw_after["layers"],
        "entities": raw_after["entities"],
        "entity_count": raw_after["entity_count"],
        "text_bboxes": text_bboxes,
        "text_count": len(text_bboxes),
        "scan": scan_after,
        "parse_warnings": raw_after["parse_warnings"] + after_warnings,
        "exec": exec_summary,
        "applied": applied,
    }
    _write_stage_file(
        out_root, folder, u"dq_dwg_after.json", after_payload, files
    )
    groups = list(plan.get("groups") or []) if isinstance(plan, dict) else []
    members_count = 0
    for group in groups:
        if isinstance(group, dict):
            members_count += len(group.get("members") or [])
    auto_labeled_count = (
        int(plan.get("auto_labeled_count") or 0)
        if isinstance(plan, dict) else 0
    )
    ok = bool(
        plan is not None
        and not plan_error
        and not problems
        and applied
        and moved_shapes >= 1
        and not apply_error
    )
    error = apply_error
    if not ok and not error:
        if moved_shapes < 1:
            error = u"apply_plan moved_shapes=%d" % moved_shapes
        elif not applied:
            error = u"apply_plan was not executed"
    return {
        "ok": ok,
        "mode": mode,
        "error": error,
        "align_layer": align_layer,
        "picked_color": picked_color,
        "selected_handles_count": len(selected_handles),
        "eligible_closed_count": eligible_closed_count,
        "plan_group_count": len(groups),
        "plan_member_count": members_count,
        "auto_labeled_count": auto_labeled_count,
        "problem_count": len(problems),
        "problems": copy.deepcopy(problems),
        "applied": applied,
        "moved_shapes": moved_shapes,
        "dwg_after_entity_count": raw_after["entity_count"],
        "dwg_after_text_count": len(text_bboxes),
        "scan_after_error_count": len(scan_after.get("errors") or []),
        "parse_warning_count": len(raw_after["parse_warnings"]) + len(after_warnings),
    }


def _has_board_scale_problem(layout):
    if not isinstance(layout, dict):
        return False
    for problem in layout.get("problems") or []:
        if u"无法满足板材内区" in (u"%s" % problem):
            return True
    return False


def _selected_contour_dimensions(scan, selected_handles):
    selected_set = set(selected_handles)
    dims = []
    for contour in scan.get("contours") or []:
        handle = (u"%s" % (contour.get("handle") or u"")).strip().upper()
        if handle not in selected_set:
            continue
        ll = contour.get("ll")
        ur = contour.get("ur")
        if ll and ur and len(ll) >= 2 and len(ur) >= 2:
            width = abs(float(ur[0]) - float(ll[0]))
            height = abs(float(ur[1]) - float(ll[1]))
        else:
            width = abs(
                float(contour.get("right", 0.0))
                - float(contour.get("left", 0.0))
            )
            height = abs(
                float(contour.get("top", 0.0))
                - float(contour.get("bottom", 0.0))
            )
        if max(width, height) >= 1.0:
            dims.append((min(width, height), max(width, height)))
    dims.sort(key=lambda pair: (pair[1], pair[0]))
    return dims


def _clean_layout_exec(exec_result):
    if not isinstance(exec_result, dict):
        return None
    keys = (
        "ok",
        "count",
        "shapes",
        "labels",
        "boards",
        "board_labels",
        "board_footers",
        "errors",
        "missing",
        "before_handle",
        "undo_started",
    )
    out = {}
    for key in keys:
        if key in exec_result:
            out[key] = copy.deepcopy(exec_result.get(key))
    return out


def _capture_pb_stage(
    ctx, dwg_name, folder, out_root, files, mode, source_layer=None
):
    rt = ctx.rt
    layer_states = _read_layer_states(ctx)
    guard = _guard_layers(layer_states)
    output_counts = _read_layer_counts(ctx, rt.output_layers)
    excluded = _build_scan_exclude_layers(rt, guard, output_counts)
    selected_handles = []
    total_found = 0
    if mode == u"serial":
        if not source_layer:
            summary = {
                "ok": False,
                "mode": mode,
                "error": u"serial PB requires a DQ output layer",
                "selected_count": 0,
                "total_found": 0,
                "layout_attempts": 0,
                "board_count": 0,
                "item_count": 0,
                "exception_count": 0,
                "problem_count": 0,
                "synthetic_label_count": 0,
            }
            return summary
        source_upper = source_layer.strip().upper()
        scan_excluded = [
            layer for layer in excluded
            if (u"%s" % layer).strip().upper() != source_upper
        ]
        ctx.ensure_active()
        scan = rt.align_cad.scan_document(
            ctx.doc,
            only_layers=[source_layer],
            exclude_layers=scan_excluded,
        )
        seen = set()
        for contour in scan.get("contours") or []:
            if not contour.get("closed"):
                continue
            layer_upper = (u"%s" % (contour.get("layer") or u"")).strip().upper()
            if layer_upper != source_upper:
                continue
            handle = (u"%s" % (contour.get("handle") or u"")).strip().upper()
            if handle and handle not in seen:
                seen.add(handle)
                selected_handles.append(handle)
        total_found = len(selected_handles)
        allow_board_scale = True
        require_zero_skip = False
    else:
        ctx.ensure_active()
        scan = rt.align_cad.scan_document(ctx.doc, exclude_layers=excluded)
        excluded_upper = set(
            (u"%s" % layer).strip().upper() for layer in excluded
        )
        seen = set()
        for contour in scan.get("contours") or []:
            if not contour.get("closed"):
                continue
            handle = (u"%s" % (contour.get("handle") or u"")).strip().upper()
            if not handle or handle in seen:
                continue
            layer_upper = (u"%s" % (contour.get("layer") or u"")).strip().upper()
            if layer_upper in excluded_upper:
                continue
            ll = contour.get("ll")
            ur = contour.get("ur")
            if ll and ur and len(ll) >= 2 and len(ur) >= 2:
                width = abs(float(ur[0]) - float(ll[0]))
                height = abs(float(ur[1]) - float(ll[1]))
            else:
                width = abs(
                    float(contour.get("right", 0.0))
                    - float(contour.get("left", 0.0))
                )
                height = abs(
                    float(contour.get("top", 0.0))
                    - float(contour.get("bottom", 0.0))
                )
            if max(width, height) < 1.0:
                continue
            seen.add(handle)
            selected_handles.append(handle)
        total_found = len(selected_handles)
        if len(selected_handles) > MAX_SELECTED_FOR_SINGLE_PB:
            selected_handles = selected_handles[:MAX_SELECTED_FOR_SINGLE_PB]
        allow_board_scale = True
        require_zero_skip = False
    options = rt.layout_core.normalize_options({})
    calls = []
    layout = None
    plan_error = u""
    if selected_handles:
        try:
            layout = _capture_layout_selected_calls(
                rt, scan, selected_handles, options, calls
            )
            if allow_board_scale and _has_board_scale_problem(layout):
                dims = _selected_contour_dimensions(scan, selected_handles)
                if dims:
                    pick_n = min(len(dims), 5)
                    max_short = max(pair[0] for pair in dims[:pick_n])
                    max_long = max(pair[1] for pair in dims[:pick_n])
                    scaled_w = float(
                        int((max_short + 300.0 + 99.0) // 100.0) * 100
                    )
                    scaled_h = float(
                        int((max_long + 300.0 + 99.0) // 100.0) * 100
                    )
                    scaled_w = max(scaled_w, options["board_w"])
                    scaled_h = max(scaled_h, options["board_h"])
                    options = rt.layout_core.normalize_options({
                        "board_w": scaled_w,
                        "board_h": scaled_h,
                    })
                    layout = _capture_layout_selected_calls(
                        rt, scan, selected_handles, options, calls
                    )
        except Exception as exc:
            plan_error = _exc_text(exc)
    if calls:
        input_record = calls[-1]["input"]
    else:
        input_record = {
            "scan": _copy_scan(scan),
            "selected_handles": copy.deepcopy(selected_handles),
            "options": copy.deepcopy(options),
        }
    input_payload = {
        "schema": SCHEMA_PB_INPUT,
        "dwg": dwg_name,
        "mode": mode,
        "source_layer": source_layer,
        "selection": {
            "selected_count": len(selected_handles),
            "total_found": total_found,
            "allow_board_scale": allow_board_scale,
            "require_zero_skip": require_zero_skip,
        },
        "scan": input_record["scan"],
        "selected_handles": input_record["selected_handles"],
        "options": input_record["options"],
    }
    _write_stage_file(
        out_root, folder, u"pb_input.json", input_payload, files
    )
    final_layout = None
    if layout is not None:
        if calls and calls[-1]["output"] is not None:
            final_layout = calls[-1]["output"]
        else:
            final_layout = copy.deepcopy(layout)
        output_payload = {
            "schema": SCHEMA_PB_OUTPUT,
            "dwg": dwg_name,
            "mode": mode,
            "source_layer": source_layer,
            "layout": final_layout,
        }
        _write_stage_file(
            out_root, folder, u"pb_output.json", output_payload, files
        )
    problems = (
        list(final_layout.get("problems") or [])
        if isinstance(final_layout, dict) else []
    )
    apply_result = None
    apply_error = plan_error
    applied = False
    if final_layout is not None and not problems and not plan_error:
        try:
            ctx.ensure_active()
            apply_result = rt.layout_cad.run_layout(
                ctx.doc, final_layout, use_undo=True
            )
            applied = True
        except Exception as exc:
            apply_error = _exc_text(exc)
    elif not apply_error and problems:
        apply_error = u"layout problems: " + u"; ".join(
            u"%s" % problem for problem in problems[:8]
        )
    elif not selected_handles and not apply_error:
        apply_error = u"no selectable contours for layout"
    layout_layer = (
        final_layout.get("layout_layer")
        if isinstance(final_layout, dict) else None
    ) or rt.layout_layer
    frame_layer = (
        final_layout.get("frame_layer")
        if isinstance(final_layout, dict) else None
    ) or rt.frame_layer
    snapshot_layers = [layout_layer]
    if frame_layer and frame_layer not in snapshot_layers:
        snapshot_layers.append(frame_layer)
    time.sleep(0.25)
    raw_after = _snapshot_layer_entities(
        ctx, snapshot_layers, u"pb_after_%s" % mode
    )
    after_warnings = []
    try:
        scan_after, text_bboxes = _scan_layer_snapshot(
            ctx, snapshot_layers, guard, after_warnings
        )
    except Exception as exc:
        after_warnings.append(u"scan after PB failed: %s" % _exc_text(exc))
        scan_after = {
            "texts": [],
            "contours": [],
            "blocks": [],
            "vertices_map": {},
            "errors": [],
        }
        text_bboxes = []
    exec_summary = _clean_layout_exec(apply_result)
    after_payload = {
        "schema": SCHEMA_PB_DWG_AFTER,
        "dwg": dwg_name,
        "mode": mode,
        "snapshot": u"after",
        "captured_at": _utc_now(),
        "layers": raw_after["layers"],
        "entities": raw_after["entities"],
        "entity_count": raw_after["entity_count"],
        "text_bboxes": text_bboxes,
        "text_count": len(text_bboxes),
        "scan": scan_after,
        "parse_warnings": raw_after["parse_warnings"] + after_warnings,
        "exec": exec_summary,
        "applied": applied,
    }
    _write_stage_file(
        out_root, folder, u"pb_dwg_after.json", after_payload, files
    )
    items = (
        list(final_layout.get("items") or [])
        if isinstance(final_layout, dict) else []
    )
    boards = (
        list(final_layout.get("boards") or [])
        if isinstance(final_layout, dict) else []
    )
    collected = (
        dict(final_layout.get("collected") or {})
        if isinstance(final_layout, dict) else {}
    )
    skipped = (
        list(final_layout.get("skipped_exceptions") or [])
        if isinstance(final_layout, dict) else []
    )
    rejected = list(collected.get("rejected") or [])
    synthetic_label_count = int(collected.get("synthetic_label_count") or 0)
    expected_shapes = 0
    for item in items:
        if isinstance(item, dict):
            expected_shapes += len(item.get("members") or [])
    placed_shapes = 0
    exec_ok = False
    exec_errors = []
    exec_missing = []
    if isinstance(apply_result, dict):
        placed_shapes = len(apply_result.get("shapes") or [])
        exec_ok = bool(apply_result.get("ok"))
        exec_errors = list(apply_result.get("errors") or [])
        exec_missing = list(apply_result.get("missing") or [])
    ok = bool(
        final_layout is not None
        and not plan_error
        and not problems
        and applied
        and exec_ok
        and placed_shapes > 0
        and placed_shapes == expected_shapes
        and not exec_errors
        and not exec_missing
        and not apply_error
    )
    if require_zero_skip:
        ok = bool(
            ok
            and not rejected
            and not skipped
            and placed_shapes == len(selected_handles)
        )
    error = apply_error
    if not ok and not error:
        if not applied:
            error = u"run_layout was not executed"
        elif placed_shapes != expected_shapes:
            error = u"placed_shapes=%d expected=%d" % (
                placed_shapes, expected_shapes
            )
        elif exec_errors or exec_missing:
            error = u"layout exec reported errors or missing shapes"
        elif require_zero_skip and (rejected or skipped):
            error = u"zero-skip requirement violated"
    return {
        "ok": ok,
        "mode": mode,
        "error": error,
        "source_layer": source_layer,
        "selected_count": len(selected_handles),
        "total_found": total_found,
        "allow_board_scale": allow_board_scale,
        "require_zero_skip": require_zero_skip,
        "layout_attempts": len(calls),
        "attempt_problems": [
            copy.deepcopy((record.get("output") or {}).get("problems") or [])
            if isinstance(record.get("output"), dict) else []
            for record in calls
        ],
        "board_count": len(boards),
        "item_count": len(items),
        "expected_shapes": expected_shapes,
        "placed_shapes": placed_shapes,
        "synthetic_label_count": synthetic_label_count,
        "rejected_count": len(rejected),
        "exception_count": len(skipped),
        "problem_count": len(problems),
        "problems": copy.deepcopy(problems),
        "applied": applied,
        "exec_ok": exec_ok,
        "exec_error_count": len(exec_errors),
        "missing_count": len(exec_missing),
        "layout_layer": layout_layer,
        "frame_layer": frame_layer,
        "dwg_after_entity_count": raw_after["entity_count"],
        "dwg_after_text_count": len(text_bboxes),
        "scan_after_error_count": len(scan_after.get("errors") or []),
        "parse_warning_count": len(raw_after["parse_warnings"]) + len(after_warnings),
    }


def _reset_drawing_dir(out_root, folder, warnings):
    folder_path = os.path.join(out_root, folder)
    _ensure_dir(folder_path)
    for name in _DRAWING_FILE_NAMES:
        _remove_file_if_exists(os.path.join(folder_path, name), warnings)


def _record_stage_error(entry, stage, summary):
    message = summary.get("error") if isinstance(summary, dict) else u""
    if not message:
        return
    text = u"%s: %s" % (stage, message)
    if text not in entry["errors"]:
        entry["errors"].append(text)


def _run_serial_pipeline(rt, app, orig_path, entry, out_root):
    stages = list(entry["stages_planned"])
    serial_align_layer = None

    def callback(doc, temp_path):
        nonlocal serial_align_layer
        ctx = _DocContext(rt, app, doc, temp_path, entry["dwg"])
        for stage in stages:
            start = time.time()
            try:
                if stage == u"BH":
                    summary = _capture_bh_stage(
                        ctx, entry["dwg"], entry["folder"],
                        out_root, entry["files"]
                    )
                    entry["bh"] = summary
                elif stage == u"DQ":
                    summary = _capture_dq_stage(
                        ctx, entry["dwg"], entry["folder"],
                        out_root, entry["files"], u"serial"
                    )
                    entry["dq"] = summary
                    serial_align_layer = summary.get("align_layer")
                elif stage == u"PB":
                    summary = _capture_pb_stage(
                        ctx, entry["dwg"], entry["folder"],
                        out_root, entry["files"], u"serial",
                        source_layer=serial_align_layer
                    )
                    entry["pb"] = summary
                else:
                    summary = {"ok": False, "error": u"unknown stage: %s" % stage}
                    entry["errors"].append(summary["error"])
                entry["stages_completed"].append(stage)
                _record_stage_error(entry, stage, summary)
            except Exception as exc:
                entry["errors"].append(u"%s: %s" % (stage, _exc_text(exc)))
            finally:
                entry["stage_elapsed_seconds"][stage] = time.time() - start

    try:
        _with_temp_doc(rt, app, orig_path, u"serial", callback)
    except Exception as exc:
        entry["errors"].append(
            u"serial pipeline: %s" % _exc_text(exc)
        )


def _run_single_stages(rt, app, orig_path, entry, out_root):
    for stage in list(entry["stages_planned"]):
        start = time.time()
        stage_summary = [None]

        def callback(doc, temp_path, stage=stage, stage_summary=stage_summary):
            ctx = _DocContext(rt, app, doc, temp_path, entry["dwg"])
            if stage == u"BH":
                summary = _capture_bh_stage(
                    ctx, entry["dwg"], entry["folder"],
                    out_root, entry["files"]
                )
                entry["bh"] = summary
            elif stage == u"DQ":
                summary = _capture_dq_stage(
                    ctx, entry["dwg"], entry["folder"],
                    out_root, entry["files"], u"single"
                )
                entry["dq"] = summary
            elif stage == u"PB":
                summary = _capture_pb_stage(
                    ctx, entry["dwg"], entry["folder"],
                    out_root, entry["files"], u"single"
                )
                entry["pb"] = summary
            else:
                summary = {"ok": False, "error": u"unknown stage: %s" % stage}
                entry["errors"].append(summary["error"])
            stage_summary[0] = summary
            return summary

        try:
            callback_summary = _with_temp_doc(
                rt, app, orig_path, u"single_" + stage.lower(), callback
            )
            entry["stages_completed"].append(stage)
            _record_stage_error(entry, stage, callback_summary)
        except Exception as exc:
            entry["errors"].append(u"%s: %s" % (stage, _exc_text(exc)))
        finally:
            entry["stage_elapsed_seconds"][stage] = time.time() - start
            if stage_summary[0] is None and stage in entry["stages_completed"]:
                _record_stage_error(entry, stage, {"error": u"stage returned no summary"})


def _finalize_entry(entry):
    planned = list(entry.get("stages_planned") or [])
    summaries = [
        entry.get(key) for key in ("bh", "dq", "pb")
        if isinstance(entry.get(key), dict)
    ]
    completed_ok = (
        len(entry.get("stages_completed") or []) == len(planned)
        and len(summaries) == len(planned)
        and all(bool(summary.get("ok")) for summary in summaries)
    )
    entry["ok"] = bool(not entry.get("errors") and completed_ok)
    dq = entry.get("dq") if isinstance(entry.get("dq"), dict) else None
    pb = entry.get("pb") if isinstance(entry.get("pb"), dict) else None
    bh = entry.get("bh") if isinstance(entry.get("bh"), dict) else None
    if pb is not None:
        matched_count = int(pb.get("item_count") or 0)
    elif dq is not None:
        matched_count = int(dq.get("plan_group_count") or 0)
    else:
        matched_count = 0
    supplemented = 0
    if dq is not None:
        supplemented += int(dq.get("auto_labeled_count") or 0)
    if pb is not None:
        supplemented += int(pb.get("synthetic_label_count") or 0)
    entry["matched_count"] = matched_count
    entry["supplemented_label_count"] = supplemented
    entry["board_count"] = int(pb.get("board_count") or 0) if pb else 0
    entry["exception_count"] = int(pb.get("exception_count") or 0) if pb else 0
    entry["max_dimension_displacement"] = (
        bh.get("max_dimension_displacement") if bh is not None else None
    )
    entry["files"] = sorted(set(entry.get("files") or []))


def _refresh_manifest_summary(manifest):
    entries = list(manifest.get("entries") or [])
    max_disp = None
    for entry in entries:
        value = entry.get("max_dimension_displacement")
        if isinstance(value, (int, float)) and not isinstance(value, bool):
            if max_disp is None or value > max_disp:
                max_disp = value
    manifest["summary"] = {
        "drawings": len(entries),
        "drawings_ok": sum(1 for entry in entries if entry.get("ok")),
        "stages_planned": sum(
            len(entry.get("stages_planned") or []) for entry in entries
        ),
        "stages_completed": sum(
            len(entry.get("stages_completed") or []) for entry in entries
        ),
        "matched_total": sum(
            int(entry.get("matched_count") or 0) for entry in entries
        ),
        "supplemented_total": sum(
            int(entry.get("supplemented_label_count") or 0) for entry in entries
        ),
        "board_total": sum(
            int(entry.get("board_count") or 0) for entry in entries
        ),
        "exception_total": sum(
            int(entry.get("exception_count") or 0) for entry in entries
        ),
        "error_count": sum(
            len(entry.get("errors") or []) for entry in entries
        ),
        "max_dimension_displacement": max_disp,
    }


def _build_parser():
    parser = argparse.ArgumentParser(
        description=(
            "Capture V2 golden JSON from temporary copies of real DWG fixtures "
            "using the production BH/DQ/PB pipeline."
        )
    )
    parser.add_argument(
        "--dwg",
        action="append",
        default=[],
        help=(
            "DWG filename substring filter; repeat or comma-separate. "
            "Default: all original real_dwg fixtures."
        ),
    )
    parser.add_argument(
        "--out",
        default=DEFAULT_OUT_DIR,
        help="Output directory (default: %s)" % DEFAULT_OUT_DIR,
    )
    parser.add_argument(
        "--source-root",
        default=os.environ.get("CAD_V2_SOURCE_ROOT", DEFAULT_SOURCE_ROOT),
        help="Read-only handoff source root (default: %s)" % DEFAULT_SOURCE_ROOT,
    )
    parser.add_argument(
        "--fixture-dir",
        default=os.environ.get("CAD_PLUGIN_REAL_DWG_DIR", ""),
        help=(
            "Fixture DWG directory; default is "
            "<source-root>/tests/live/fixtures/real_dwg"
        ),
    )
    return parser


def _parse_filters(raw_values):
    filters = []
    for raw in raw_values or []:
        for part in (u"%s" % (raw,)).split(","):
            token = part.strip().lower()
            if token and token not in filters:
                filters.append(token)
    return filters


def main(argv=None):
    parser = _build_parser()
    args = parser.parse_args(argv)
    source_root = os.path.abspath(args.source_root)
    fixture_dir = (
        os.path.abspath(args.fixture_dir)
        if args.fixture_dir else os.path.join(
            source_root, "tests", "live", "fixtures", "real_dwg"
        )
    )
    out_root = os.path.abspath(args.out)
    filters = _parse_filters(args.dwg)
    try:
        dwgs = _collect_fixture_dwgs(fixture_dir, filters)
    except RuntimeError as exc:
        _safe_print(u"[ERROR] %s" % _exc_text(exc))
        return 2
    if not dwgs:
        _safe_print(
            u"[ERROR] no original DWG fixtures match filters %r in %s"
            % (filters, fixture_dir)
        )
        return 2
    matrix, fallback_tasks = _load_task_matrix(source_root)
    _ensure_dir(out_root)
    manifest_path = os.path.join(out_root, u"manifest.json")
    manifest = {
        "schema": SCHEMA_MANIFEST,
        "generated_at": _utc_now(),
        "source_root": source_root,
        "fixture_dir": fixture_dir,
        "out_dir": out_root,
        "dwg_filters": list(filters),
        "selected_dwgs": [name for _path, name in dwgs],
        "complete": False,
        "ok": False,
        "fatal_error": u"",
        "elapsed_seconds": 0.0,
        "open_documents_before": [],
        "open_documents_after": [],
        "warnings": [],
        "entries": [],
        "summary": {},
    }
    _write_json_atomic(manifest_path, manifest)
    started = time.time()
    run_root = tempfile.mkdtemp(prefix="v2_golden_run_")
    runtime = None
    app = None
    fatal_error = u""
    try:
        runtime = _load_runtime(source_root, run_root)
        app, _launched = _connect_autocad(runtime)
        before_docs = _list_open_docs(app, runtime.warnings)
        manifest["open_documents_before"] = before_docs
        for orig_path, dwg_name in dwgs:
            stem, _ext = os.path.splitext(dwg_name)
            folder = _safe_folder_name(stem)
            matrix_tasks, stages, mode = _stages_for_drawing(
                dwg_name, matrix, fallback_tasks
            )
            entry = {
                "dwg": dwg_name,
                "folder": folder,
                "matrix_tasks": matrix_tasks,
                "stages_planned": stages,
                "stages_completed": [],
                "mode": mode,
                "files": [],
                "elapsed_seconds": 0.0,
                "stage_elapsed_seconds": {},
                "ok": False,
                "errors": [],
                "bh": None,
                "dq": None,
                "pb": None,
                "matched_count": 0,
                "supplemented_label_count": 0,
                "board_count": 0,
                "exception_count": 0,
                "max_dimension_displacement": None,
            }
            entry_start = time.time()
            manifest["entries"].append(entry)
            try:
                _reset_drawing_dir(out_root, folder, runtime.warnings)
                if mode == u"serial":
                    _run_serial_pipeline(runtime, app, orig_path, entry, out_root)
                else:
                    _run_single_stages(runtime, app, orig_path, entry, out_root)
            except Exception as exc:
                entry["errors"].append(
                    u"drawing setup: %s" % _exc_text(exc)
                )
            finally:
                entry["elapsed_seconds"] = time.time() - entry_start
                _finalize_entry(entry)
                _refresh_manifest_summary(manifest)
                manifest["elapsed_seconds"] = time.time() - started
                manifest["warnings"] = list(runtime.warnings)
                _write_json_atomic(manifest_path, manifest)
        after_docs = _list_open_docs(app, runtime.warnings)
        manifest["open_documents_after"] = after_docs
        before_norm = set(_norm_path(path) for path in before_docs)
        after_norm = set(_norm_path(path) for path in after_docs)
        missing_before = sorted(before_norm - after_norm)
        if missing_before:
            manifest["warnings"].append(
                u"previously open documents no longer open: %r" % missing_before
            )
    except Exception as exc:
        fatal_error = _exc_text(exc)
        manifest["fatal_error"] = fatal_error
        _safe_print(u"[FATAL] %s" % fatal_error)
    finally:
        if app is not None and runtime is not None:
            try:
                manifest["open_documents_after"] = _list_open_docs(
                    app, runtime.warnings
                )
            except Exception as exc:
                runtime.warnings.append(
                    u"could not snapshot open documents at exit: %s"
                    % _exc_text(exc)
                )
        if runtime is not None:
            manifest["warnings"] = list(runtime.warnings)
            _safe_remove_path(run_root, tempfile.gettempdir(), runtime.warnings)
        else:
            cleanup_warnings = []
            _safe_remove_path(run_root, tempfile.gettempdir(), cleanup_warnings)
            manifest["warnings"].extend(cleanup_warnings)
        manifest["elapsed_seconds"] = time.time() - started
        manifest["complete"] = bool(not fatal_error)
        _refresh_manifest_summary(manifest)
        manifest["ok"] = bool(
            manifest["complete"]
            and not manifest["fatal_error"]
            and manifest["entries"]
            and all(entry.get("ok") for entry in manifest["entries"])
        )
        _write_json_atomic(manifest_path, manifest)
    if fatal_error:
        return 2
    if manifest["ok"]:
        _safe_print(
            u"[OK] captured %d drawing(s) into %s"
            % (len(manifest["entries"]), out_root)
        )
        return 0
    _safe_print(
        u"[PARTIAL] captured %d drawing(s) into %s; see manifest.json"
        % (len(manifest["entries"]), out_root)
    )
    return 1


if __name__ == "__main__":
    sys.exit(main())
