# -*- coding: utf-8 -*-
"""Live AutoCAD 2007 Stage 2 verification for remaining 5 CAD cards:
  02 NS (PURECS_NS_REQ)
  03 QG (PURECS_QG_REQ)
  06 BZ (PURECS_BZ_REQ)
  07 QC (PURECS_QC_REQ)
  08 JT + JTH (PURECS_JT_REQ -> PURECS_JTH_REQ)

All tests run on temporary copies in a newly created isolated AutoCAD 2007
process. Original DWG files, the V2 repo, and preexisting AutoCAD processes
are never modified, saved, or closed.

Compatible with 32-bit Python 3.4.4.
"""
import sys

sys.dont_write_bytecode = True

import argparse
import json
import math
import os
import re
import shutil
import tempfile
import time


TOOLS_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(TOOLS_DIR, ".."))
if TOOLS_DIR not in sys.path:
    sys.path.insert(0, TOOLS_DIR)

import capture_v2_golden as golden
import verify_bh_live as bhv
import verify_stage1_serial_live as s1


DEFAULT_OUT_DIR = os.path.join(
    PROJECT_ROOT, "tests", "golden", "stage2_live_verify"
)
CLEAN_LAYER = u"杂质隔离层"
INSET_LAYER = u"内缩图形"
CUT_LAYER = u"切割图层"


def _u(val):
    if isinstance(val, bytes):
        for enc in ("utf-8", "gbk", "cp936"):
            try:
                return val.decode(enc)
            except UnicodeDecodeError:
                continue
        return val.decode("utf-8", "replace")
    return u"%s" % (val,)


def _req_dir():
    return s1._req_dir()


def _safe_remove(path):
    s1._safe_remove(path)


def _lisp_escape(val):
    return s1._lisp_escape_str(val)


def _send_and_wait(
    ctx, log_path, cmd, marker_json, marker_status, marker_start, timeout=180.0
):
    before_sys = bhv._read_sysvars(ctx)
    log_off = bhv._log_offset(log_path)
    t0 = time.time()
    bhv._send_cad_command(ctx, cmd, timeout=timeout)
    _txt, parsed = s1._wait_task_completion(
        log_path, log_off, marker_json, marker_status, marker_start,
        timeout=timeout
    )
    elapsed = round(time.time() - t0, 3)
    cmdactive = bhv._wait_cmdactive_zero(ctx, timeout=8.0)
    after_sys = bhv._read_sysvars(ctx)
    sys_cmp = bhv._compare_sysvars(before_sys, after_sys)
    return {
        "parsed": parsed,
        "elapsed_s": elapsed,
        "cmdactive": cmdactive,
        "before_sys": before_sys,
        "after_sys": after_sys,
        "sys_cmp": sys_cmp,
    }


def _export_handles_exists(ctx, handles, tag):
    """Return dict handle -> (layer, dxf_type, has_ic_xdata) for given handles."""
    hs = [h.strip().upper() for h in (handles or []) if h and h.strip()]
    if not hs:
        return {}
    tmp_dir = getattr(getattr(ctx, "runtime", None), "temp_dir", None) or tempfile.gettempdir()
    hs_file = os.path.join(tmp_dir, u"s2_hs_%s.txt" % tag)
    f = open(hs_file, "wb")
    try:
        f.write((u"\n".join(hs) + u"\n").encode("ascii"))
    finally:
        f.close()
    hf_lisp = _lisp_escape(hs_file.replace(u"\\", u"/"))
    lisp = u"""((lambda (/ *error* olderr out f hf in_f line h e ed lay ty xd has_ic)
  (setq olderr *error* out "@OUT@" f nil in_f nil)
  (defun *error* (msg)
    (if in_f (vl-catch-all-apply 'close (list in_f)))
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out "a")))
    (if (and f (not (vl-catch-all-error-p f)))
      (progn (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f) (write-line "#DONE" f) (close f) (setq f nil)))
    (setq *error* olderr) (princ))
  (setq hf "@HF@")
  (setq f (open out "w"))
  (setq in_f (open hf "r"))
  (if (and f in_f)
    (while (setq line (read-line in_f))
      (setq h (strcase (vl-string-trim " \\t\\r\\n" line)))
      (if (> (strlen h) 0)
        (progn
          (setq e (handent h))
          (if (and e (setq ed (entget e '("CADPLUGIN_IC"))))
            (progn
              (setq lay (cdr (assoc 8 ed))
                    ty (cdr (assoc 0 ed))
                    xd (cdr (assoc -3 ed))
                    has_ic (if (and xd (assoc "CADPLUGIN_IC" xd)) "1" "0"))
              (if (null lay) (setq lay ""))
              (if (null ty) (setq ty ""))
              (write-line (strcat "EX|" h "|" lay "|" ty "|" has_ic) f))
            (write-line (strcat "MISS|" h) f))))))
  (if in_f (progn (close in_f) (setq in_f nil)))
  (if f (progn (write-line "#DONE" f) (close f) (setq f nil)))
  (setq *error* olderr) (princ)))""".replace(u"@HF@", hf_lisp)
    try:
        text = ctx.run_lisp(lisp, u"s2_hx_%s" % tag, timeout=60.0)
    finally:
        _safe_remove(hs_file)
    res = {}
    for line in text.splitlines():
        if line.startswith(u"EX|"):
            parts = line.split(u"|", 4)
            if len(parts) == 5:
                res[parts[1].upper()] = {
                    "layer": parts[2],
                    "dxf_type": parts[3],
                    "has_ic": (parts[4].strip() == u"1"),
                }
    return res


def _count_ic_xdata(ctx, tag):
    """Count all entities in ModelSpace carrying CADPLUGIN_IC XData."""
    lisp = u"""((lambda (/ *error* olderr out f ss i n e ed)
  (setq olderr *error* out "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq *error* olderr) (princ))
  (setq ss (ssget "_X" (list (cons 410 "Model") (list -3 (list "CADPLUGIN_IC")))))
  (setq n (if ss (sslength ss) 0))
  (setq f (open out "w"))
  (if f (progn
    (write-line (strcat "CNT|" (itoa n)) f)
    (write-line "#DONE" f)
    (close f) (setq f nil)))
  (setq *error* olderr) (princ)))"""
    text = ctx.run_lisp(lisp, u"s2_iccnt_%s" % tag, timeout=60.0)
    for line in text.splitlines():
        if line.startswith(u"CNT|"):
            try:
                return int(line.split(u"|", 1)[1].strip())
            except ValueError:
                return -1
    return -1


def _export_dim_styles(ctx, handles, tag):
    """Read dimension entity properties via ActiveX for live style assertion."""
    hs = [h.strip().upper() for h in (handles or []) if h and h.strip()]
    if not hs:
        return []
    hs_expr = u" ".join(u'"%s"' % _lisp_escape(h) for h in hs)
    lisp = u"""((lambda (/ *error* olderr out f h e ed lay clr ty vo txt_h dec asz dtxt ovr meas)
  (setq olderr *error* out "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out "a")))
    (if (and f (not (vl-catch-all-error-p f)))
      (progn (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f) (write-line "#DONE" f) (close f) (setq f nil)))
    (setq *error* olderr) (princ))
  (setq f (open out "w"))
  (if f
    (progn
      (foreach h (list @HS@)
        (setq e (handent h))
        (if (and e (setq ed (entget e)))
          (progn
            (setq lay (cdr (assoc 8 ed))
                  clr (cdr (assoc 62 ed))
                  ty (cdr (assoc 0 ed))
                  ovr (cdr (assoc 1 ed))
                  txt_h "" dec "" asz "" meas "")
            (if (null lay) (setq lay ""))
            (if (null clr) (setq clr 256))
            (if (null ovr) (setq ovr ""))
            (setq vo (vl-catch-all-apply 'vlax-ename->vla-object (list e)))
            (if (not (vl-catch-all-error-p vo))
              (progn
                (setq dtxt (vl-catch-all-apply 'vlax-get (list vo 'TextHeight)))
                (if (not (vl-catch-all-error-p dtxt)) (setq txt_h (rtos (float dtxt) 2 6)))
                (setq dtxt (vl-catch-all-apply 'vlax-get (list vo 'PrimaryUnitsPrecision)))
                (if (not (vl-catch-all-error-p dtxt)) (setq dec (itoa dtxt)))
                (setq dtxt (vl-catch-all-apply 'vlax-get (list vo 'ArrowheadSize)))
                (if (not (vl-catch-all-error-p dtxt)) (setq asz (rtos (float dtxt) 2 6)))
                (setq dtxt (vl-catch-all-apply 'vlax-get (list vo 'Measurement)))
                (if (not (vl-catch-all-error-p dtxt)) (setq meas (rtos (float dtxt) 2 6)))))
            (write-line (strcat "DIM|" h "|" ty "|" lay "|" (itoa clr) "|" txt_h "|" dec "|" asz "|" meas "|" (vl-string-translate "\\r\\n|" "   " ovr)) f))))
      (write-line "#DONE" f)
      (close f) (setq f nil)))
  (setq *error* olderr) (princ)))""".replace(u"@HS@", hs_expr)
    text = ctx.run_lisp(lisp, u"s2_dimst_%s" % tag, timeout=60.0)
    rows = []
    for line in text.splitlines():
        if line.startswith(u"DIM|"):
            p = line.split(u"|", 9)
            if len(p) >= 10:
                rows.append({
                    "handle": p[1].upper(),
                    "dxf_type": p[2],
                    "layer": p[3],
                    "color": int(p[4]) if p[4].strip() else 256,
                    "text_height": float(p[5]) if p[5].strip() else None,
                    "precision": int(p[6]) if p[6].strip() else None,
                    "arrow_size": float(p[7]) if p[7].strip() else None,
                    "measurement": float(p[8]) if p[8].strip() else None,
                    "text_override": p[9],
                })
    return rows


def _export_entity_areas(ctx, handles, tag):
    """Export handle -> abs(area) via ActiveX for closed curves."""
    hs = [h.strip().upper() for h in (handles or []) if h and h.strip()]
    if not hs:
        return {}
    out = {}
    for start in range(0, len(hs), 120):
        chunk = hs[start:start + 120]
        hs_expr = u" ".join(u'"%s"' % _lisp_escape(h) for h in chunk)
        lisp = u"""((lambda (/ *error* olderr out f h e vo ar)
  (setq olderr *error* out "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq *error* olderr) (princ))
  (setq f (open out "w"))
  (if f
    (progn
      (foreach h (list @HS@)
        (setq e (handent h))
        (if e
          (progn
            (setq vo (vl-catch-all-apply 'vlax-ename->vla-object (list e)))
            (if (not (vl-catch-all-error-p vo))
              (progn
                (setq ar (vl-catch-all-apply 'vlax-get (list vo 'Area)))
                (if (and (not (vl-catch-all-error-p ar)) (numberp ar))
                  (write-line (strcat "A|" h "|" (rtos (abs (float ar)) 2 6)) f)))))))
      (write-line "#DONE" f)
      (close f) (setq f nil)))
  (setq *error* olderr) (princ)))""".replace(u"@HS@", hs_expr)
        text = ctx.run_lisp(lisp, u"s2_area_%s_%d" % (tag, start), timeout=60.0)
        for line in text.splitlines():
            if line.startswith(u"A|"):
                p = line.split(u"|", 2)
                if len(p) == 3:
                    try:
                        out[p[1].upper()] = float(p[2])
                    except ValueError:
                        pass
    return out


def _scan_closed_contours_lisp(ctx, exclude_layers, min_area=100.0, max_count=60):
    """Find closed contours on visible unlocked layers (returns list of dicts)."""
    excl_expr = u" ".join(u'"%s"' % _lisp_escape(l.upper()) for l in exclude_layers)
    lisp = u"""((lambda (/ *error* olderr out f excl ss i n e ed h lay ty clr vo ar okbb pmin pmax mn mx dx dy cnt)
  (setq olderr *error* out "@OUT@" f nil excl (list @EXCL@) cnt 0)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq *error* olderr) (princ))
  (setq f (open out "w"))
  (if f
    (progn
      (setq ss (ssget "_X" (list (cons 410 "Model") (cons 0 "LWPOLYLINE,CIRCLE"))))
      (if ss
        (progn
          (setq i 0 n (sslength ss))
          (while (and (< i n) (< cnt @MAX@))
            (setq e (ssname ss i) ed (entget e)
                  h (cdr (assoc 5 ed))
                  lay (cdr (assoc 8 ed))
                  ty (cdr (assoc 0 ed))
                  clr (cdr (assoc 62 ed)))
            (if (null clr) (setq clr 256))
            (if (and h lay (not (member (strcase lay) excl))
                     (or (= ty "CIRCLE") (= (logand 1 (cond ((cdr (assoc 70 ed))) (0))) 1)))
              (progn
                (setq vo (vl-catch-all-apply 'vlax-ename->vla-object (list e)))
                (if (not (vl-catch-all-error-p vo))
                  (progn
                    (setq ar (vl-catch-all-apply 'vlax-get (list vo 'Area)))
                    (if (and (not (vl-catch-all-error-p ar)) (numberp ar) (>= (abs (float ar)) @MINA@))
                      (progn
                        (setq okbb (vl-catch-all-apply '(lambda () (vla-GetBoundingBox vo 'pmin 'pmax))))
                        (if (not (vl-catch-all-error-p okbb))
                          (progn
                            (setq mn (vl-catch-all-apply 'vlax-safearray->list (list pmin)))
                            (setq mx (vl-catch-all-apply 'vlax-safearray->list (list pmax)))
                            (if (and (not (vl-catch-all-error-p mn)) (not (vl-catch-all-error-p mx)))
                              (progn
                                (setq dx (abs (- (car mx) (car mn)))
                                      dy (abs (- (cadr mx) (cadr mn))))
                                (if (and (>= dx 10.0) (>= dy 10.0))
                                  (progn
                                    (if (= clr 256)
                                      (setq clr (cond ((cdr (assoc 62 (tblsearch "LAYER" lay)))) (7))))
                                    (write-line (strcat "C|" h "|" lay "|" (itoa (abs clr)) "|" ty "|" (rtos (abs (float ar)) 2 3)) f)
                                    (setq cnt (1+ cnt))))))))))))))
            (setq i (1+ i)))))
      (write-line "#DONE" f)
      (close f) (setq f nil)))
  (setq *error* olderr) (princ)))""".replace(
        u"@EXCL@", excl_expr
    ).replace(u"@MAX@", str(int(max_count))).replace(
        u"@MINA@", u"%.3f" % float(min_area)
    )
    text = ctx.run_lisp(lisp, u"s2_scan_closed", timeout=60.0)
    rows = []
    for line in text.splitlines():
        if line.startswith(u"C|"):
            p = line.split(u"|", 5)
            if len(p) == 6:
                rows.append({
                    "handle": p[1].upper(),
                    "layer": p[2],
                    "eff": int(p[3]),
                    "dxf_type": p[4],
                    "area": float(p[5]),
                })
    return rows


def _scan_impurity_samples(ctx, exclude_layers, max_count=5):
    """Find non-label entities (INSERT/HATCH/POINT/LINE/LWPOLYLINE) as JT impurity targets."""
    excl_expr = u" ".join(u'"%s"' % _lisp_escape(l.upper()) for l in exclude_layers)
    lisp = u"""((lambda (/ *error* olderr out f excl ss i n e ed h lay ty clr cnt)
  (setq olderr *error* out "@OUT@" f nil excl (list @EXCL@) cnt 0)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq *error* olderr) (princ))
  (setq f (open out "w"))
  (if f
    (progn
      (foreach target_ty (list "INSERT" "HATCH" "POINT" "LINE" "ARC" "LWPOLYLINE")
        (if (< cnt @MAX@)
          (progn
            (setq ss (ssget "_X" (list (cons 410 "Model") (cons 0 target_ty))))
            (if ss
              (progn
                (setq i 0 n (sslength ss))
                (while (and (< i n) (< cnt @MAX@))
                  (setq e (ssname ss i) ed (entget e)
                        h (cdr (assoc 5 ed))
                        lay (cdr (assoc 8 ed))
                        ty (cdr (assoc 0 ed))
                        clr (cdr (assoc 62 ed)))
                  (if (null clr) (setq clr 256))
                  (if (and h lay (not (member (strcase lay) excl)))
                    (progn
                      (write-line (strcat "S|" h "|" lay "|" ty "|" (itoa clr)) f)
                      (setq cnt (1+ cnt))))
                  (setq i (1+ i))))))))
      (write-line "#DONE" f)
      (close f) (setq f nil)))
  (setq *error* olderr) (princ)))""".replace(
        u"@EXCL@", excl_expr
    ).replace(u"@MAX@", str(int(max_count)))
    text = ctx.run_lisp(lisp, u"s2_scan_imp", timeout=60.0)
    rows = []
    for line in text.splitlines():
        if line.startswith(u"S|"):
            p = line.split(u"|", 4)
            if len(p) == 5:
                rows.append({
                    "handle": p[1].upper(),
                    "layer": p[2],
                    "dxf_type": p[3],
                    "color": int(p[4]),
                })
    return rows


def _bind_v2_doc(runtime, app, doc):
    runtime.ac._COM_APP[0] = app
    if hasattr(runtime.ac, "_COM_ON"):
        runtime.ac._COM_ON[0] = True
    runtime.ac._COM_DOC[0] = doc
    if hasattr(runtime.ac, "_COM_DOC_KEY"):
        try:
            runtime.ac._COM_DOC_KEY[0] = doc.get("FullName")
        except Exception:
            runtime.ac._COM_DOC_KEY[0] = None


def _run_v2_ns(runtime, app, doc, eff_colors, inset_dist, inset_color):
    import autoinset as ai
    _bind_v2_doc(runtime, app, doc)
    orig_acad = ai.acad
    ai.acad = lambda *a, **kw: (app, ai.Doc(doc))
    try:
        ai_doc = ai.Doc(doc)
        objs_all = ai.export_objs(ai_doc, clean_layer=CLEAN_LAYER)
        keep, _sk_ins, _sk_cln, _nt = ai.filter_candidate_objs(
            objs_all, list(eff_colors), key="eff",
            inset_layer=INSET_LAYER, clean_layer=CLEAN_LAYER, scope=None,
        )
        pieces = ai.build_pieces(keep)
        acts, skips, _rows = ai.plan(pieces, keep, float(inset_dist), int(inset_color))
        if not acts:
            return {"ok": False, "ok_count": 0, "bad_count": 0, "act_count": 0, "keep_count": len(keep)}
        res = ai.apply_actions(ai_doc, acts, int(inset_color), inset_layer=INSET_LAYER)
        return {
            "ok": True,
            "ok_count": int(res.get("ok", 0)),
            "bad_count": int(res.get("bad", 0)),
            "act_count": len(acts),
            "skip_count": len(skips),
            "keep_count": len(keep),
            "exported_count": len(objs_all),
        }
    finally:
        ai.acad = orig_acad


def _run_v2_qc(runtime, app, doc, guard_layers, remove_subsumed=False):
    import overlap_cleanup_cad as oc
    _bind_v2_doc(runtime, app, doc)
    ents = oc._dump_handles(clean_layer=CLEAN_LAYER)
    guard_up = set(g.upper() for g in guard_layers)
    ents = [
        e for e in (ents or ())
        if _u(e.get("layer") or u"").strip().upper() not in guard_up
    ]
    plan = oc.core.build_plan(
        ents, clean_layer=CLEAN_LAYER, remove_subsumed=bool(remove_subsumed)
    )
    problems = oc.core.validate_plan(plan)
    del_hs = sorted(set(_u(h).strip().upper() for h in (plan.get("delete_handles") or [])))
    return {
        "ok": (not problems),
        "scanned_count": len(ents),
        "group_count": len(plan.get("groups") or []),
        "delete_handles": del_hs,
        "delete_count": len(del_hs),
        "problems": list(problems),
    }


def _run_v2_bz(runtime, app, doc, targets, colors, dim_opts):
    import dimension_cad
    _bind_v2_doc(runtime, app, doc)
    _scan, plan = dimension_cad._scan_and_plan(doc, targets, colors, dim_opts)
    res = dimension_cad._apply(doc, plan)
    return {
        "ok": True,
        "actual": int(res.get("actual", 0)) if isinstance(res, dict) else 0,
        "expected": len((plan.get("dimensions") or [])) if isinstance(plan, dict) else 0,
        "handles": list(res.get("handles") or []) if isinstance(res, dict) else [],
        "raw": res if isinstance(res, dict) else {},
    }


def _run_v2_jt(runtime, app, doc, sample_handles, mode="hide", scope="region"):
    import impurity_cleanup_cad as ic
    _bind_v2_doc(runtime, app, doc)
    tmp = tempfile.mkdtemp(prefix="s2_v2_jt_")
    try:
        t_path = os.path.join(tmp, "imp_task.txt")
        o_path = os.path.join(tmp, "imp_out.txt")
        f = open(t_path, "wb")
        try:
            f.write((u"\n".join(sample_handles) + u"\n").encode("ascii"))
        finally:
            f.close()
        lisp = ic.build_apply_lisp(
            CLEAN_LAYER, mode,
            t_path.replace("\\", "/"), o_path.replace("\\", "/")
        )
        runtime.ac.send([runtime.ac._lisp_via_file("s2_v2_jt.lsp", lisp)], delay=0.2)
        out = runtime.ac.read_file(o_path, timeout=30.0) or u""
        iso_hs = []
        for line in _u(out).splitlines():
            if line.startswith(u"OK|") or line.startswith(u"ISO|") or line.startswith(u"HIDE|"):
                iso_hs.append(line.split(u"|")[1].strip().upper())
        return {
            "ok": (u"#DONE" in _u(out)) and (u"ERR" not in _u(out).upper()),
            "raw_tail": _u(out).strip().splitlines()[-5:],
            "isolated_count": len(iso_hs),
            "isolated_handles": iso_hs,
        }
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def _run_v2_qg_cut_plan_count(runtime, app, doc, tie_colors, over_mm=3.0):
    """Count pieces V2 autocut_sel produces on INSET_LAYER -> CUT_LAYER."""
    import autocut_sel as ac_sel
    import autocut_sel_pick as ac_pick
    _bind_v2_doc(runtime, app, doc)
    if not runtime.ac.lisp_dump(clean_layer=CLEAN_LAYER, include_blocks=True, skip_locked=True):
        return {"ok": False, "error": "lisp_dump failed"}
    el = runtime.ac.parse_dump(clean_layer=CLEAN_LAYER) or []
    inset_hs = [
        _u(e["h"]).strip().upper()
        for e in el
        if not e.get("in_block")
        and _u(e.get("layer") or u"").strip().upper() == INSET_LAYER.upper()
        and e.get("closed")
    ]
    ents = {}
    for e in el:
        if not e.get("in_block"):
            ents[_u(e["h"]).strip().upper()] = e
    ties = []
    for e in el:
        if e.get("in_block"):
            continue
        lay = _u(e.get("layer") or u"").strip().upper()
        if lay in (CLEAN_LAYER.upper(), CUT_LAYER.upper()):
            continue
        if (e.get("eff"), e.get("tc", 0)) in tie_colors or e.get("eff") in [c[0] for c in tie_colors]:
            if e.get("type") in ("LINE", "LWPOLYLINE", "ARC") and not e.get("closed"):
                ties.append(e)
    plans = []
    # Match using V2 autocut_sel._plan_shape if available
    if hasattr(ac_sel, "group_by_outer"):
        groups = ac_sel.group_by_outer(inset_hs, ents)
    else:
        groups = [[h] for h in inset_hs]
    return {
        "ok": True,
        "inset_count": len(inset_hs),
        "tie_count": len(ties),
        "group_count": len(groups),
        "inset_handles": inset_hs,
    }


def _test_ns(ctx_factory, runtime, dll_path, log_path, out_dir, dwg_name, fixture_dir, loaded_once):
    profiles = {
        u"2026-12-4-华俊鹏.dwg": ([[7, 0]], [7], 3.0, 5),
        u"众屹26-08-31订单非标亚克力.dwg": ([[7, 0]], [7], 3.0, 5),
        u"河源黄总-01(1).dwg": ([[2, 0], [40, 0]], [2, 40], 3.0, 5),
    }
    tc_req, eff_list, dist_mm, to_color = profiles[dwg_name]
    orig_path = os.path.join(fixture_dir, dwg_name)
    folder = os.path.splitext(dwg_name)[0]
    res_holder = {}

    # 1. Run PureCS NS
    def _run_cs(doc, temp_path):
        ctx = golden._DocContext(runtime, ctx_factory["app"], doc, temp_path, dwg_name)
        ctx.ensure_active()
        nl = bhv._netload_engine(ctx, dll_path, log_path, allow_already_loaded=loaded_once[0])
        loaded_once[0] = True
        if not nl.get("ok"):
            res_holder["error"] = u"NETLOAD failed: %r" % (nl,)
            return
        req_result = os.path.join(out_dir, u"ns_%s_result.json" % folder)
        _safe_remove(req_result)
        payload = {
            "inset_mm": dist_mm,
            "to_color": to_color,
            "match_mode": "eff",
            "scope": "all_same_color",
            "inset_layer": INSET_LAYER,
            "clean_layer": CLEAN_LAYER,
            "target_colors": tc_req,
            "check_only": False,
            "result_path": req_result,
        }
        bhv._write_json(os.path.join(_req_dir(), u"req_ns.json"), payload)
        run = _send_and_wait(
            ctx, log_path, u"PURECS_NS_REQ\n",
            u"NS_JSON=", u"NS_STATUS", u"PURECS_NS_REQ 请求文件模式开始", timeout=180.0
        )
        cs_json = bhv._load_json(req_result) if os.path.isfile(req_result) else (run["parsed"].get("json") or {})
        exported = s1._export_layer_entities(ctx, [INSET_LAYER], u"ns_%s" % folder)
        # Check area direction per item: outer (level even) shrunk, inner hole (level odd) expanded
        area_dir_bad = []
        items = cs_json.get("items") or []
        for it in items:
            if not it.get("success"):
                area_dir_bad.append({"h": it.get("source_handle"), "reason": "item_failed"})
                continue
            ba = float(it.get("before_area") or 0.0)
            aa = float(it.get("after_area") or 0.0)
            want = int(it.get("want") or -1)
            # want < 0 -> shrink (inset), want > 0 -> expand (hole)
            if want < 0 and not (aa < ba):
                area_dir_bad.append({"h": it.get("source_handle"), "want": want, "before": ba, "after": aa})
            elif want > 0 and not (aa > ba):
                area_dir_bad.append({"h": it.get("source_handle"), "want": want, "before": ba, "after": aa})
        # Single Undo rollback check
        undo_res = s1._run_undo_once_check(ctx, [INSET_LAYER], u"ns_%s" % folder)
        res_holder["cs"] = {
            "status": run["parsed"].get("status"),
            "elapsed_s": run["elapsed_s"],
            "cmdactive": run["cmdactive"],
            "sysvars_ok": run["sys_cmp"].get("ok"),
            "sysvar_diffs": run["sys_cmp"].get("diffs"),
            "success": bool(cs_json.get("success")),
            "ok_count": int(cs_json.get("ok_count") or 0),
            "bad_count": int(cs_json.get("bad_count") or 0),
            "action_count": int(cs_json.get("action_count") or 0),
            "skip_count": int(cs_json.get("skip_count") or 0),
            "inset_layer_count": exported["count"],
            "verify_problems": cs_json.get("verify_problems") or [],
            "problems": cs_json.get("problems") or [],
            "area_dir_bad": area_dir_bad,
            "undo": undo_res,
            "message": cs_json.get("message") or u"",
            "error_lines": run["parsed"].get("error_lines"),
        }

    bhv._with_tracked_temp_doc(runtime, ctx_factory["app"], orig_path, u"s2_ns_cs_" + golden._safe_folder_name(folder), _run_cs, {})

    # 2. Run V2 autoinset on fresh copy
    def _run_v2(doc, temp_path):
        ctx = golden._DocContext(runtime, ctx_factory["app"], doc, temp_path, dwg_name)
        ctx.ensure_active()
        v2_res = _run_v2_ns(runtime, ctx_factory["app"], doc, eff_list, dist_mm, to_color)
        exp = s1._export_layer_entities(ctx, [INSET_LAYER], u"ns_v2_%s" % folder)
        v2_res["inset_layer_count"] = exp["count"]
        res_holder["v2"] = v2_res

    bhv._with_tracked_temp_doc(runtime, ctx_factory["app"], orig_path, u"s2_ns_v2_" + golden._safe_folder_name(folder), _run_v2, {})

    cs = res_holder.get("cs") or {}
    v2 = res_holder.get("v2") or {}
    ok = (
        not res_holder.get("error")
        and cs.get("status") == u"OK"
        and cs.get("success")
        and cs.get("bad_count") == 0
        and cs.get("cmdactive") == 0
        and cs.get("sysvars_ok")
        and len(cs.get("area_dir_bad") or []) == 0
        and cs.get("undo", {}).get("ok")
        and cs.get("ok_count") == v2.get("ok_count")
        and cs.get("inset_layer_count") == v2.get("inset_layer_count")
    )
    res_holder["dwg"] = dwg_name
    res_holder["ok"] = bool(ok)
    return res_holder


def _test_qg(ctx_factory, runtime, dll_path, log_path, out_dir, dwg_name, fixture_dir, loaded_once):
    """Run T7 -> T2 prep, then PURECS_QG_REQ (keep & delete source tests) + V2 compare."""
    orig_path = os.path.join(fixture_dir, dwg_name)
    folder = os.path.splitext(dwg_name)[0]
    res_holder = {"dwg": dwg_name, "runs": {}}

    # Both 众屹26-08-31 and 众屹26-10-05 share tie_color=1, inset_eff=7, over_mm=3.0
    v2_expected = {
        u"众屹26-08-31订单非标亚克力.dwg": 284,
        u"众屹26-10-05订单非标亚克力.dwg": 210,
    }[dwg_name]

    def _run_case(delete_source, label):
        case_out = {}

        def _body(doc, temp_path):
            ctx = golden._DocContext(runtime, ctx_factory["app"], doc, temp_path, dwg_name)
            ctx.ensure_active()
            nl = bhv._netload_engine(ctx, dll_path, log_path, allow_already_loaded=loaded_once[0])
            loaded_once[0] = True
            if not nl.get("ok"):
                case_out["error"] = u"NETLOAD failed: %r" % (nl,)
                return
            # Prep Step 1: T7 dedup (remove_subsumed=True matches V2 real_dwg pipeline)
            bhv._write_json(os.path.join(_req_dir(), u"req_qc.json"), {
                "clean_layer": CLEAN_LAYER,
                "remove_subsumed": True,
                "check_only": False,
                "result_path": os.path.join(out_dir, u"qg_prep_qc_%s_%s.json" % (folder, label)),
            })
            _send_and_wait(
                ctx, log_path, u"PURECS_QC_REQ\n",
                u"QC_JSON=", u"QC_STATUS", u"PURECS_QC_REQ 请求文件模式开始", timeout=180.0
            )
            # Prep Step 2: T2 inset eff=7 -> 内缩图形 (color=5, dist=3.0)
            ns_res_path = os.path.join(out_dir, u"qg_prep_ns_%s_%s.json" % (folder, label))
            _safe_remove(ns_res_path)
            bhv._write_json(os.path.join(_req_dir(), u"req_ns.json"), {
                "inset_mm": 3.0,
                "to_color": 5,
                "match_mode": "eff",
                "scope": "all_same_color",
                "inset_layer": INSET_LAYER,
                "clean_layer": CLEAN_LAYER,
                "target_colors": [[7, 0]],
                "check_only": False,
                "result_path": ns_res_path,
            })
            _send_and_wait(
                ctx, log_path, u"PURECS_NS_REQ\n",
                u"NS_JSON=", u"NS_STATUS", u"PURECS_NS_REQ 请求文件模式开始", timeout=180.0
            )
            inset_exp = s1._export_layer_entities(ctx, [INSET_LAYER], u"qg_in_%s_%s" % (folder, label))
            inset_hs = [r["handle"] for r in inset_exp["entities"] if r["handle"]]
            case_out["prep_inset_count"] = len(inset_hs)

            # Capture ALL Dimension points BEFORE QG
            dim_before = bhv._capture_bundle(ctx, CLEAN_LAYER, u"qg_bef_%s_%s" % (folder, label))
            # Run PURECS_QG_REQ
            qg_res_path = os.path.join(out_dir, u"qg_%s_%s_result.json" % (folder, label))
            _safe_remove(qg_res_path)
            bhv._write_json(os.path.join(_req_dir(), u"req_qg.json"), {
                "clean_layer": CLEAN_LAYER,
                "cut_layer": CUT_LAYER,
                "over_mm": 3.0,
                "delete_source": bool(delete_source),
                "has_tie_color": True,
                "tie_color": 1,
                "tie_true_color": 0,
                "handles": inset_hs,
                "check_only": False,
                "result_path": qg_res_path,
            })
            run = _send_and_wait(
                ctx, log_path, u"PURECS_QG_REQ\n",
                u"QG_JSON=", u"QG_STATUS", u"PURECS_QG_REQ 请求文件模式开始", timeout=300.0
            )
            qg_json = bhv._load_json(qg_res_path) if os.path.isfile(qg_res_path) else (run["parsed"].get("json") or {})
            dim_after = bhv._capture_bundle(ctx, CLEAN_LAYER, u"qg_aft_%s_%s" % (folder, label))
            dim_cmp = bhv._compare_dimension_points(
                dim_before["dimension_points"], dim_after["dimension_points"]
            )
            cut_exp = s1._export_layer_entities(ctx, [CUT_LAYER], u"qg_cut_%s_%s" % (folder, label))
            undo_res = s1._run_undo_once_check(ctx, [CUT_LAYER], u"qg_%s_%s" % (folder, label))
            case_out.update({
                "delete_source": bool(delete_source),
                "status": run["parsed"].get("status"),
                "elapsed_s": run["elapsed_s"],
                "cmdactive": run["cmdactive"],
                "sysvars_ok": run["sys_cmp"].get("ok"),
                "sysvar_diffs": run["sys_cmp"].get("diffs"),
                "success": bool(qg_json.get("success")),
                "ok_shape_count": int(qg_json.get("ok_shape_count") or 0),
                "failed_shape_count": int(qg_json.get("failed_shape_count") or 0),
                "total_piece_count": int(qg_json.get("total_piece_count") or 0),
                "dim_disassoc": int(qg_json.get("dim_disassoc") or 0),
                "dim_locked": int(qg_json.get("dim_locked") or 0),
                "cut_layer_count": cut_exp["count"],
                "v2_expected_count": v2_expected,
                "max_dim_displacement_mm": float(dim_cmp.get("max_displacement") or 0.0),
                "compared_dim_points": dim_cmp.get("compared_points"),
                "dim_ok": bool(dim_cmp.get("ok")) and float(dim_cmp.get("max_displacement") or 0.0) < 1e-9,
                "problems": qg_json.get("problems") or [],
                "message": qg_json.get("message") or u"",
                "undo": undo_res,
                "error_lines": run["parsed"].get("error_lines"),
            })

        bhv._with_tracked_temp_doc(runtime, ctx_factory["app"], orig_path, u"s2_qg_%s_%s" % (golden._safe_folder_name(folder), label), _body, {})
        return case_out

    res_holder["runs"]["keep_src"] = _run_case(False, u"keep")
    res_holder["runs"]["del_src"] = _run_case(True, u"del")

    # Compare against V2 baseline reference if available
    all_ok = True
    for k, c in res_holder["runs"].items():
        c_ok = (
            not c.get("error")
            and c.get("status") == u"OK"
            and c.get("success")
            and c.get("failed_shape_count") == 0
            and c.get("cmdactive") == 0
            and c.get("sysvars_ok")
            and c.get("dim_ok")
            and c.get("undo", {}).get("ok")
            and c.get("cut_layer_count") == v2_expected
        )
        c["ok"] = bool(c_ok)
        if not c_ok:
            all_ok = False
    res_holder["ok"] = bool(all_ok)
    return res_holder


def _test_bz(ctx_factory, runtime, dll_path, log_path, out_dir, dwg_name, fixture_dir, loaded_once):
    """Test BZ with CUSTOM style params vs V2 dimension_cad."""
    profiles = {
        u"666.dwg": {
            "dimension_layer": u"自定义标注测试层",
            "text_height": 8.5,
            "decimals": 1,
            "offset": 18.0,
            "arrow_size": 4.5,
            "color": 3,
        },
        u"众屹26-08-31订单非标亚克力.dwg": {
            "dimension_layer": u"尺寸标注层",
            "text_height": 12.0,
            "decimals": 2,
            "offset": 22.0,
            "arrow_size": 6.0,
            "color": 6,
        },
    }
    style = profiles[dwg_name]
    orig_path = os.path.join(fixture_dir, dwg_name)
    folder = os.path.splitext(dwg_name)[0]
    res_holder = {"dwg": dwg_name, "style": style}
    picked_info = {}

    def _run_cs(doc, temp_path):
        ctx = golden._DocContext(runtime, ctx_factory["app"], doc, temp_path, dwg_name)
        ctx.ensure_active()
        nl = bhv._netload_engine(ctx, dll_path, log_path, allow_already_loaded=loaded_once[0])
        loaded_once[0] = True
        if not nl.get("ok"):
            res_holder["error"] = u"NETLOAD failed: %r" % (nl,)
            return
        layer_states = golden._read_layer_states(ctx)
        guard = golden._guard_layers(layer_states)
        excl = list(guard) + [style["dimension_layer"], CLEAN_LAYER]
        contours = _scan_closed_contours_lisp(ctx, excl, min_area=100.0, max_count=60)
        picked = contours[:5]
        targets = [c["handle"] for c in picked]
        colors = []
        for c in picked:
            if c["eff"] not in colors:
                colors.append(c["eff"])
        picked_info["targets"] = targets
        picked_info["colors"] = colors

        bz_res_path = os.path.join(out_dir, u"bz_%s_result.json" % folder)
        _safe_remove(bz_res_path)
        bhv._write_json(os.path.join(_req_dir(), u"req_bz.json"), {
            "clean_layer": CLEAN_LAYER,
            "mode": "plain",
            "handles": targets,
            "baseline_colors": colors,
            "check_only": False,
            "dimension_options": dict(style),
            "result_path": bz_res_path,
        })
        run = _send_and_wait(
            ctx, log_path, u"PURECS_BZ_REQ\n",
            u"BZ_JSON=", u"BZ_STATUS", u"PURECS_BZ_REQ 请求文件模式开始", timeout=180.0
        )
        bz_json = bhv._load_json(bz_res_path) if os.path.isfile(bz_res_path) else (run["parsed"].get("json") or {})
        dim_hs = [d.get("handle") for d in (bz_json.get("dimensions") or []) if d.get("handle")]
        dim_props = _export_dim_styles(ctx, dim_hs, u"bz_%s" % folder)
        exp = s1._export_layer_entities(ctx, [style["dimension_layer"]], u"bz_%s" % folder)
        # Verify custom style properties took effect
        style_mismatches = []
        for dp in dim_props:
            if dp["layer"].upper() != style["dimension_layer"].upper():
                style_mismatches.append({"h": dp["handle"], "field": "layer", "got": dp["layer"], "want": style["dimension_layer"]})
            if dp["text_height"] is None or abs(dp["text_height"] - style["text_height"]) > 1e-3:
                style_mismatches.append({"h": dp["handle"], "field": "text_height", "got": dp["text_height"], "want": style["text_height"]})
            if dp["precision"] is None or dp["precision"] != style["decimals"]:
                style_mismatches.append({"h": dp["handle"], "field": "decimals", "got": dp["precision"], "want": style["decimals"]})
            if dp["arrow_size"] is None or abs(dp["arrow_size"] - style["arrow_size"]) > 1e-3:
                style_mismatches.append({"h": dp["handle"], "field": "arrow_size", "got": dp["arrow_size"], "want": style["arrow_size"]})
        undo_res = s1._run_undo_once_check(ctx, [style["dimension_layer"]], u"bz_%s" % folder)
        res_holder["cs"] = {
            "status": run["parsed"].get("status"),
            "elapsed_s": run["elapsed_s"],
            "cmdactive": run["cmdactive"],
            "sysvars_ok": run["sys_cmp"].get("ok"),
            "sysvar_diffs": run["sys_cmp"].get("diffs"),
            "success": bool(bz_json.get("success")),
            "actual_count": int(bz_json.get("actual_count") or 0),
            "expected_count": int(bz_json.get("expected_count") or 0),
            "layer_entity_count": exp["count"],
            "dim_style_name": bz_json.get("dim_style_name") or u"",
            "style_checked_count": len(dim_props),
            "style_mismatches": style_mismatches,
            "problems": bz_json.get("problems") or [],
            "undo": undo_res,
            "message": bz_json.get("message") or u"",
            "error_lines": run["parsed"].get("error_lines"),
        }

    bhv._with_tracked_temp_doc(runtime, ctx_factory["app"], orig_path, u"s2_bz_cs_" + golden._safe_folder_name(folder), _run_cs, {})

    def _run_v2(doc, temp_path):
        ctx = golden._DocContext(runtime, ctx_factory["app"], doc, temp_path, dwg_name)
        ctx.ensure_active()
        v2_res = _run_v2_bz(
            runtime, ctx_factory["app"], doc,
            picked_info.get("targets") or [],
            picked_info.get("colors") or [],
            dict(style),
        )
        res_holder["v2"] = {
            "ok": v2_res["ok"],
            "actual_count": v2_res["actual"],
            "expected_count": v2_res["expected"],
        }

    bhv._with_tracked_temp_doc(runtime, ctx_factory["app"], orig_path, u"s2_bz_v2_" + golden._safe_folder_name(folder), _run_v2, {})

    cs = res_holder.get("cs") or {}
    v2 = res_holder.get("v2") or {}
    ok = (
        not res_holder.get("error")
        and cs.get("status") == u"OK"
        and cs.get("success")
        and cs.get("cmdactive") == 0
        and cs.get("sysvars_ok")
        and cs.get("style_checked_count", 0) >= 1
        and len(cs.get("style_mismatches") or []) == 0
        and cs.get("undo", {}).get("ok")
        and cs.get("actual_count") == v2.get("actual_count")
        and cs.get("layer_entity_count") == v2.get("actual_count")
    )
    res_holder["ok"] = bool(ok)
    return res_holder


def _test_qc(ctx_factory, runtime, dll_path, log_path, out_dir, dwg_name, fixture_dir, loaded_once):
    """Test QC with default remove_subsumed=False vs V2 overlap_cleanup_cad."""
    orig_path = os.path.join(fixture_dir, dwg_name)
    folder = os.path.splitext(dwg_name)[0]
    res_holder = {"dwg": dwg_name}

    def _run_cs(doc, temp_path):
        ctx = golden._DocContext(runtime, ctx_factory["app"], doc, temp_path, dwg_name)
        ctx.ensure_active()
        nl = bhv._netload_engine(ctx, dll_path, log_path, allow_already_loaded=loaded_once[0])
        loaded_once[0] = True
        if not nl.get("ok"):
            res_holder["error"] = u"NETLOAD failed: %r" % (nl,)
            return
        layer_states = golden._read_layer_states(ctx)
        guard = golden._guard_layers(layer_states)
        # First compute V2 plan on same unmodified drawing (read-only!)
        v2_res = _run_v2_qc(runtime, ctx_factory["app"], doc, guard, remove_subsumed=False)
        res_holder["v2"] = v2_res

        # Omit remove_subsumed to ALSO test default=false in PureCS!
        qc_res_path = os.path.join(out_dir, u"qc_%s_result.json" % folder)
        _safe_remove(qc_res_path)
        bhv._write_json(os.path.join(_req_dir(), u"req_qc.json"), {
            "clean_layer": CLEAN_LAYER,
            "excluded_layers": list(guard),
            "check_only": False,
            "result_path": qc_res_path,
        })
        run = _send_and_wait(
            ctx, log_path, u"PURECS_QC_REQ\n",
            u"QC_JSON=", u"QC_STATUS", u"PURECS_QC_REQ 请求文件模式开始", timeout=180.0
        )
        qc_json = bhv._load_json(qc_res_path) if os.path.isfile(qc_res_path) else (run["parsed"].get("json") or {})
        del_hs = sorted(set(_u(h).strip().upper() for h in (qc_json.get("deleted_handles") or [])))
        v2_hs = sorted(set(v2_res.get("delete_handles") or []))
        extra_del = sorted(set(del_hs) - set(v2_hs))
        missed_del = sorted(set(v2_hs) - set(del_hs))

        # Verify deleted handles are actually gone now
        gone_check = _export_handles_exists(ctx, del_hs, u"qc_gone_%s" % folder)
        still_alive = [h for h in del_hs if h in gone_check]

        # Undo 1 must restore 100% of deleted handles (if any deleted)
        undo_ok = True
        restored_cnt = 0
        if del_hs:
            bhv._send_cad_command(ctx, u"_.UNDO 1\n", timeout=60.0)
            bhv._wait_cmdactive_zero(ctx, timeout=8.0)
            after_undo = _export_handles_exists(ctx, del_hs, u"qc_undo_%s" % folder)
            restored_cnt = len(after_undo)
            undo_ok = (restored_cnt == len(del_hs))
        res_holder["cs"] = {
            "status": run["parsed"].get("status"),
            "elapsed_s": run["elapsed_s"],
            "cmdactive": run["cmdactive"],
            "sysvars_ok": run["sys_cmp"].get("ok"),
            "sysvar_diffs": run["sys_cmp"].get("diffs"),
            "success": bool(qc_json.get("success")),
            "remove_subsumed": qc_json.get("remove_subsumed"),
            "scanned_count": int(qc_json.get("scanned_count") or 0),
            "actual_delete_count": int(qc_json.get("actual_delete_count") or 0),
            "expected_delete_count": int(qc_json.get("expected_delete_count") or 0),
            "deleted_count": len(del_hs),
            "extra_vs_v2": extra_del[:10],
            "extra_vs_v2_count": len(extra_del),
            "missed_vs_v2": missed_del[:10],
            "missed_vs_v2_count": len(missed_del),
            "still_alive_after_del": len(still_alive),
            "undo_restored_count": restored_cnt,
            "undo_ok": undo_ok,
            "problems": qc_json.get("problems") or [],
            "message": qc_json.get("message") or u"",
            "error_lines": run["parsed"].get("error_lines"),
        }

    bhv._with_tracked_temp_doc(runtime, ctx_factory["app"], orig_path, u"s2_qc_" + golden._safe_folder_name(folder), _run_cs, {})

    cs = res_holder.get("cs") or {}
    v2 = res_holder.get("v2") or {}
    ok = (
        not res_holder.get("error")
        and cs.get("status") == u"OK"
        and cs.get("success")
        and cs.get("remove_subsumed") is False
        and cs.get("cmdactive") == 0
        and cs.get("sysvars_ok")
        and cs.get("extra_vs_v2_count") == 0
        and cs.get("missed_vs_v2_count") == 0
        and cs.get("still_alive_after_del") == 0
        and cs.get("undo_ok")
        and v2.get("ok")
    )
    res_holder["ok"] = bool(ok)
    return res_holder


def _test_jt_jth(ctx_factory, runtime, dll_path, log_path, out_dir, dwg_name, fixture_dir, loaded_once):
    """Test JT -> JTH closed loop + separate JT -> UNDO 1 + V2 comparison."""
    orig_path = os.path.join(fixture_dir, dwg_name)
    folder = os.path.splitext(dwg_name)[0]
    res_holder = {"dwg": dwg_name}
    picked_info = {}

    def _run_cs(doc, temp_path):
        ctx = golden._DocContext(runtime, ctx_factory["app"], doc, temp_path, dwg_name)
        ctx.ensure_active()
        nl = bhv._netload_engine(ctx, dll_path, log_path, allow_already_loaded=loaded_once[0])
        loaded_once[0] = True
        if not nl.get("ok"):
            res_holder["error"] = u"NETLOAD failed: %r" % (nl,)
            return
        layer_states = golden._read_layer_states(ctx)
        guard = golden._guard_layers(layer_states)
        excl = list(guard) + [CLEAN_LAYER]
        # Pick good product contour(s) to KEEP + impurity entities (TEXT/MTEXT/HATCH/POINT/INSERT) in region to ISOLATE
        good_candidates = _scan_closed_contours_lisp(ctx, excl, min_area=100.0, max_count=5)
        imp_samples = _scan_impurity_samples(ctx, excl, max_count=5)
        # Ensure we grab a distinct set: keep_seed = up to 1 closed contour; imp_targets = impurity entities not in keep_seed
        keep_seed = [c for c in good_candidates if c["handle"] not in set(s["handle"] for s in imp_samples)][:1]
        if not keep_seed and len(imp_samples) > 1:
            keep_seed = imp_samples[:1]
            imp_samples = imp_samples[1:]
        keep_hs = [c["handle"] for c in keep_seed]
        imp_hs = [s["handle"] for s in imp_samples]
        region_hs = keep_hs + imp_hs
        samples = imp_samples
        sample_orig_layers = dict((s["handle"], s["layer"]) for s in imp_samples)
        picked_info["keep_hs"] = keep_hs
        picked_info["imp_hs"] = imp_hs
        picked_info["region_hs"] = region_hs
        picked_info["sample_hs"] = imp_hs
        picked_info["sample_types"] = [s["dxf_type"] for s in imp_samples]

        ic_before = _count_ic_xdata(ctx, u"jt_bef_%s" % folder)
        # Step 1: Run PURECS_JT_REQ (manual_keep=True: keep keep_hs, isolate remaining region entities imp_hs)
        jt_res_path = os.path.join(out_dir, u"jt_%s_result.json" % folder)
        _safe_remove(jt_res_path)
        bhv._write_json(os.path.join(_req_dir(), u"req_jt.json"), {
            "mode": "hide",
            "scope": "region",
            "manual_keep": True,
            "clean_layer": CLEAN_LAYER,
            "sample_handles": [],
            "picked_handles": keep_hs,
            "region_handles": region_hs,
            "excluded_layers": excl,
            "prompt_delete": False,
            "check_only": False,
            "result_path": jt_res_path,
        })
        jt_run = _send_and_wait(
            ctx, log_path, u"PURECS_JT_REQ\n",
            u"JT_JSON=", u"JT_STATUS", u"PURECS_JT_REQ 请求文件模式开始", timeout=180.0
        )
        jt_json = bhv._load_json(jt_res_path) if os.path.isfile(jt_res_path) else (jt_run["parsed"].get("json") or {})
        iso_hs = [h.upper() for h in (jt_json.get("isolate_handles") or [])]
        clayer_after_jt = _u(jt_run["after_sys"].get("CLAYER") or u"")
        exp_after_jt = s1._export_layer_entities(ctx, [CLEAN_LAYER], u"jt_%s" % folder)
        ic_after_jt = _count_ic_xdata(ctx, u"jt_aft_%s" % folder)
        before_map = _export_handles_exists(ctx, iso_hs, u"jt_iso_chk_%s" % folder)

        # Step 2: Run PURECS_JTH_REQ full restore
        jth_res_path = os.path.join(out_dir, u"jth_%s_result.json" % folder)
        _safe_remove(jth_res_path)
        bhv._write_json(os.path.join(_req_dir(), u"req_jth.json"), {
            "clean_layer": CLEAN_LAYER,
            "handles": iso_hs,
            "ensure_target_layer_visible": True,
            "check_only": False,
            "result_path": jth_res_path,
        })
        jth_run = _send_and_wait(
            ctx, log_path, u"PURECS_JTH_REQ\n",
            u"JTH_JSON=", u"JTH_STATUS", u"PURECS_JTH_REQ 请求文件模式开始", timeout=180.0
        )
        jth_json = bhv._load_json(jth_res_path) if os.path.isfile(jth_res_path) else (jth_run["parsed"].get("json") or {})
        exp_after_jth = s1._export_layer_entities(ctx, [CLEAN_LAYER], u"jth_%s" % folder)
        ic_after_jth = _count_ic_xdata(ctx, u"jth_aft_%s" % folder)
        after_map = _export_handles_exists(ctx, iso_hs, u"jth_chk_%s" % folder)
        layer_restore_bad = []
        for h in imp_hs:
            if h in iso_hs:
                got_lay = (after_map.get(h) or {}).get("layer")
                want_lay = sample_orig_layers.get(h)
                if got_lay != want_lay:
                    layer_restore_bad.append({"h": h, "got": got_lay, "want": want_lay})
        leftover_ic = [h for h, info in after_map.items() if info.get("has_ic")]

        res_holder["cs"] = {
            "samples": samples,
            "ic_before": ic_before,
            "jt": {
                "status": jt_run["parsed"].get("status"),
                "elapsed_s": jt_run["elapsed_s"],
                "cmdactive": jt_run["cmdactive"],
                "sysvars_ok": jt_run["sys_cmp"].get("ok"),
                "sysvar_diffs": jt_run["sys_cmp"].get("diffs"),
                "clayer_after": clayer_after_jt,
                "clayer_not_clean": (clayer_after_jt.upper() != CLEAN_LAYER.upper()),
                "success": bool(jt_json.get("success")),
                "expected_isolate_count": int(jt_json.get("expected_isolate_count") or 0),
                "actual_isolate_count": int(jt_json.get("actual_isolate_count") or 0),
                "failed_count": int(jt_json.get("failed_count") or 0),
                "clean_layer_count": exp_after_jt["count"],
                "ic_xdata_count": ic_after_jt,
                "isolate_handles": iso_hs,
                "message": jt_json.get("message") or u"",
                "error_lines": jt_run["parsed"].get("error_lines"),
            },
            "jth": {
                "status": jth_run["parsed"].get("status"),
                "elapsed_s": jth_run["elapsed_s"],
                "cmdactive": jth_run["cmdactive"],
                "sysvars_ok": jth_run["sys_cmp"].get("ok"),
                "sysvar_diffs": jth_run["sys_cmp"].get("diffs"),
                "success": bool(jth_json.get("success")),
                "restored_count": int(jth_json.get("restored_count") or 0),
                "failed_count": int(jth_json.get("failed_count") or 0),
                "clean_layer_count": exp_after_jth["count"],
                "ic_xdata_count": ic_after_jth,
                "leftover_ic_on_iso": len(leftover_ic),
                "layer_restore_bad": layer_restore_bad,
                "message": jth_json.get("message") or u"",
                "error_lines": jth_run["parsed"].get("error_lines"),
            },
            "iso_verified_on_clean": sum(1 for h, info in before_map.items() if info.get("layer").upper() == CLEAN_LAYER.upper()),
        }

    bhv._with_tracked_temp_doc(runtime, ctx_factory["app"], orig_path, u"s2_jt_cs_" + golden._safe_folder_name(folder), _run_cs, {})

    # Separate copy: test JT -> single UNDO 1 rollback + V2 impurity_cleanup_cad compare
    def _run_undo_and_v2(doc, temp_path):
        ctx = golden._DocContext(runtime, ctx_factory["app"], doc, temp_path, dwg_name)
        ctx.ensure_active()
        # Run V2 hide on same handles
        sample_hs = picked_info.get("sample_hs") or []
        v2_res = _run_v2_jt(runtime, ctx_factory["app"], doc, sample_hs, mode="hide")
        v2_clean = s1._export_layer_entities(ctx, [CLEAN_LAYER], u"jt_v2_%s" % folder)
        v2_res["clean_layer_count"] = v2_clean["count"]
        res_holder["v2"] = v2_res

    bhv._with_tracked_temp_doc(runtime, ctx_factory["app"], orig_path, u"s2_jt_v2_" + golden._safe_folder_name(folder), _run_undo_and_v2, {})

    # Fresh copy for PureCS JT -> UNDO 1 check
    def _run_jt_undo(doc, temp_path):
        ctx = golden._DocContext(runtime, ctx_factory["app"], doc, temp_path, dwg_name)
        ctx.ensure_active()
        keep_hs = picked_info.get("keep_hs") or []
        region_hs = picked_info.get("region_hs") or []
        bhv._write_json(os.path.join(_req_dir(), u"req_jt.json"), {
            "mode": "hide",
            "scope": "region",
            "manual_keep": True,
            "clean_layer": CLEAN_LAYER,
            "sample_handles": [],
            "picked_handles": keep_hs,
            "region_handles": region_hs,
            "prompt_delete": False,
            "check_only": False,
        })
        _send_and_wait(
            ctx, log_path, u"PURECS_JT_REQ\n",
            u"JT_JSON=", u"JT_STATUS", u"PURECS_JT_REQ 请求文件模式开始", timeout=180.0
        )
        u_res = s1._run_undo_once_check(ctx, [CLEAN_LAYER], u"jt_%s" % folder)
        ic_after_undo = _count_ic_xdata(ctx, u"jt_u_%s" % folder)
        u_res["ic_xdata_after_undo"] = ic_after_undo
        u_res["ok"] = bool(u_res["ok"] and ic_after_undo == 0)
        res_holder["undo_jt"] = u_res

    bhv._with_tracked_temp_doc(runtime, ctx_factory["app"], orig_path, u"s2_jt_un_" + golden._safe_folder_name(folder), _run_jt_undo, {})

    cs = res_holder.get("cs") or {}
    jt = cs.get("jt") or {}
    jth = cs.get("jth") or {}
    v2 = res_holder.get("v2") or {}
    ujt = res_holder.get("undo_jt") or {}
    ok = (
        not res_holder.get("error")
        and jt.get("status") == u"OK"
        and jt.get("success")
        and jt.get("failed_count") == 0
        and jt.get("cmdactive") == 0
        and jt.get("clayer_not_clean")
        and jt.get("sysvars_ok")
        and jt.get("actual_isolate_count") >= 1
        and jt.get("clean_layer_count") == v2.get("clean_layer_count")
        and jth.get("status") == u"OK"
        and jth.get("success")
        and jth.get("failed_count") == 0
        and jth.get("cmdactive") == 0
        and jth.get("sysvars_ok")
        and jth.get("restored_count") == jt.get("actual_isolate_count")
        and jth.get("clean_layer_count") == 0
        and jth.get("ic_xdata_count") == cs.get("ic_before")
        and len(jth.get("layer_restore_bad") or []) == 0
        and ujt.get("ok")
    )
    res_holder["ok"] = bool(ok)
    return res_holder


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--tasks", default="NS,QG,BZ,QC,JT")
    parser.add_argument("--out", default=DEFAULT_OUT_DIR)
    parser.add_argument("--engine-dll", default="")
    args = parser.parse_args()
    wanted = [t.strip().upper() for t in args.tasks.split(",") if t.strip()]

    out_dir = args.out
    if not os.path.isdir(out_dir):
        os.makedirs(out_dir)
    fixture_dir = bhv.DEFAULT_FIXTURE_DIR
    log_path = bhv._purecs_log_path()

    orig_fp_before = (
        bhv._file_fingerprint(bhv.USER_ORIGINAL_DWG)
        if os.path.isfile(bhv.USER_ORIGINAL_DWG) else None
    )
    pids_before = bhv._acad_process_ids()
    bhv._safe_print(u"[INIT] preexisting acad PIDs=%r tasks=%r" % (pids_before, wanted))

    if args.engine_dll:
        dll_path = os.path.abspath(args.engine_dll)
        if not os.path.isfile(dll_path):
            raise RuntimeError(u"engine dll not found: %s" % dll_path)
        selfcheck = {
            "ok": True,
            "engine_dll": dll_path,
            "engine_sha256": bhv._sha256_file(dll_path),
        }
    else:
        selfcheck = bhv._run_selfcheck()
        if not selfcheck.get("ok"):
            raise RuntimeError(u"selfcheck failed: %r" % (selfcheck,))
        dll_path = selfcheck["engine_dll"]
    bhv._safe_print(u"[INIT] engine=%s sha256=%s" % (dll_path, selfcheck["engine_sha256"]))

    run_root = tempfile.mkdtemp(prefix="purecs_s2_live_")
    golden._esc_recovery = bhv._isolated_esc_recovery
    runtime = golden._load_runtime(bhv.DEFAULT_SOURCE_ROOT, run_root)

    def _refuse_existing(*_args, **_kwargs):
        raise RuntimeError(u"refusing to connect to pre-existing AutoCAD")

    runtime.acom.connect = _refuse_existing
    runtime.acom.connect_any = _refuse_existing
    app, iso_info = bhv._create_isolated_autocad(runtime)
    bhv._bind_runtime_to_isolated_app(runtime, app)
    bhv._safe_print(u"[INIT] isolated acad PID=%d" % iso_info["pid"])
    ctx_factory = {"app": app}
    loaded_once = [False]

    report = {
        "started_at": bhv._utc_now(),
        "engine_sha256": selfcheck["engine_sha256"],
        "isolated_pid": iso_info["pid"],
        "preexisting_pids_before": pids_before,
        "tasks_requested": wanted,
        "results": {},
        "ok": False,
    }

    try:
        if "NS" in wanted:
            ns_dwgs = [
                u"2026-12-4-华俊鹏.dwg",
                u"众屹26-08-31订单非标亚克力.dwg",
                u"河源黄总-01(1).dwg",
            ]
            report["results"]["NS"] = []
            for d in ns_dwgs:
                bhv._safe_print(u"\n=== [NS] %s ===" % d)
                r = _test_ns(ctx_factory, runtime, dll_path, log_path, out_dir, d, fixture_dir, loaded_once)
                report["results"]["NS"].append(r)
                cs, v2 = r.get("cs") or {}, r.get("v2") or {}
                bhv._safe_print(
                    u"  ok=%s cs_ok=%s/%s v2_ok=%s layer=%s/%s bad=%s area_bad=%d sys=%s undo=%s t=%ss"
                    % (
                        r["ok"], cs.get("ok_count"), cs.get("action_count"), v2.get("ok_count"),
                        cs.get("inset_layer_count"), v2.get("inset_layer_count"),
                        cs.get("bad_count"), len(cs.get("area_dir_bad") or []),
                        cs.get("sysvars_ok"), (cs.get("undo") or {}).get("ok"),
                        cs.get("elapsed_s"),
                    )
                )

        if "QG" in wanted:
            qg_dwgs = [
                u"众屹26-08-31订单非标亚克力.dwg",
                u"众屹26-10-05订单非标亚克力.dwg",
            ]
            report["results"]["QG"] = []
            for d in qg_dwgs:
                bhv._safe_print(u"\n=== [QG] %s ===" % d)
                r = _test_qg(ctx_factory, runtime, dll_path, log_path, out_dir, d, fixture_dir, loaded_once)
                report["results"]["QG"].append(r)
                for mode_k in ("keep_src", "del_src"):
                    c = (r.get("runs") or {}).get(mode_k) or {}
                    bhv._safe_print(
                        u"  [%s] ok=%s cut=%s/%s fail=%s dim_disp=%.3e(ok=%s) sys=%s undo=%s t=%ss"
                        % (
                            mode_k, c.get("ok"), c.get("cut_layer_count"), c.get("v2_expected_count"),
                            c.get("failed_shape_count"), float(c.get("max_dim_displacement_mm") or 0.0),
                            c.get("dim_ok"), c.get("sysvars_ok"),
                            (c.get("undo") or {}).get("ok"), c.get("elapsed_s"),
                        )
                    )

        if "BZ" in wanted:
            bz_dwgs = [
                u"666.dwg",
                u"众屹26-08-31订单非标亚克力.dwg",
            ]
            report["results"]["BZ"] = []
            for d in bz_dwgs:
                bhv._safe_print(u"\n=== [BZ] %s ===" % d)
                r = _test_bz(ctx_factory, runtime, dll_path, log_path, out_dir, d, fixture_dir, loaded_once)
                report["results"]["BZ"].append(r)
                cs, v2 = r.get("cs") or {}, r.get("v2") or {}
                bhv._safe_print(
                    u"  ok=%s actual=%s/%s layer_cnt=%s style_chk=%s style_bad=%d sys=%s undo=%s t=%ss"
                    % (
                        r["ok"], cs.get("actual_count"), v2.get("actual_count"),
                        cs.get("layer_entity_count"), cs.get("style_checked_count"),
                        len(cs.get("style_mismatches") or []), cs.get("sysvars_ok"),
                        (cs.get("undo") or {}).get("ok"), cs.get("elapsed_s"),
                    )
                )

        if "QC" in wanted:
            qc_dwgs = [
                u"666.dwg",
                u"众屹26-10-05订单非标亚克力.dwg",
                u"2026-12-4-华俊鹏.dwg",
            ]
            report["results"]["QC"] = []
            for d in qc_dwgs:
                bhv._safe_print(u"\n=== [QC] %s ===" % d)
                r = _test_qc(ctx_factory, runtime, dll_path, log_path, out_dir, d, fixture_dir, loaded_once)
                report["results"]["QC"].append(r)
                cs, v2 = r.get("cs") or {}, r.get("v2") or {}
                bhv._safe_print(
                    u"  ok=%s rem_sub=%s del=%s/%s extra=%s miss=%s sys=%s undo=%s t=%ss"
                    % (
                        r["ok"], cs.get("remove_subsumed"),
                        cs.get("deleted_count"), v2.get("delete_count"),
                        cs.get("extra_vs_v2_count"), cs.get("missed_vs_v2_count"),
                        cs.get("sysvars_ok"), cs.get("undo_ok"), cs.get("elapsed_s"),
                    )
                )

        if "JT" in wanted:
            jt_dwgs = [
                u"2026-12-4-华俊鹏.dwg",
                u"光一美26-11-15订单-定制线型灯.dwg",
                u"河源黄总-01(1).dwg",
            ]
            report["results"]["JT"] = []
            for d in jt_dwgs:
                bhv._safe_print(u"\n=== [JT+JTH] %s ===" % d)
                r = _test_jt_jth(ctx_factory, runtime, dll_path, log_path, out_dir, d, fixture_dir, loaded_once)
                report["results"]["JT"].append(r)
                cs, v2 = r.get("cs") or {}, r.get("v2") or {}
                jt, jth, ujt = cs.get("jt") or {}, cs.get("jth") or {}, r.get("undo_jt") or {}
                bhv._safe_print(
                    u"  ok=%s jt=%s/%s v2_cln=%s clayer_ok=%s jth=%s/%s ic_left=%s undo=%s(ic=%s) t=%s/%ss"
                    % (
                        r["ok"], jt.get("actual_isolate_count"), jt.get("clean_layer_count"),
                        v2.get("clean_layer_count"), jt.get("clayer_not_clean"),
                        jth.get("restored_count"), jth.get("clean_layer_count"),
                        jth.get("ic_xdata_count"), ujt.get("ok"), ujt.get("ic_xdata_after_undo"),
                        jt.get("elapsed_s"), jth.get("elapsed_s"),
                    )
                )
    finally:
        shutdown = bhv._shutdown_isolated_autocad(app)
        report["shutdown"] = shutdown
        bhv._safe_print(u"\n[SHUTDOWN] isolated acad shutdown=%r" % (shutdown,))
        shutil.rmtree(run_root, ignore_errors=True)

    orig_fp_after = (
        bhv._file_fingerprint(bhv.USER_ORIGINAL_DWG)
        if os.path.isfile(bhv.USER_ORIGINAL_DWG) else None
    )
    pids_after = bhv._acad_process_ids()
    report["preexisting_pids_after"] = pids_after
    report["user_dwg_unchanged"] = (orig_fp_before == orig_fp_after)
    report["pids_preserved"] = (pids_before == pids_after)
    report["finished_at"] = bhv._utc_now()
    all_task_ok = True
    for tk, items in report["results"].items():
        if not all(x.get("ok") for x in items):
            all_task_ok = False
    report["ok"] = bool(all_task_ok and report["user_dwg_unchanged"] and report["pids_preserved"])
    manifest_path = os.path.join(out_dir, u"manifest_%s.json" % "_".join(wanted).lower())
    bhv._write_json(manifest_path, report)
    bhv._safe_print(
        u"\n[SUMMARY] ok=%s user_dwg_unchanged=%s pids_preserved=%s manifest=%s"
        % (report["ok"], report["user_dwg_unchanged"], report["pids_preserved"], manifest_path)
    )
    return 0 if report["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())
