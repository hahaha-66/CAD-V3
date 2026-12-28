# -*- coding: utf-8 -*-
"""Live AutoCAD 2007 Stage 1D-2 serial & 4-drawing verification.

Tests:
  1. 众屹26-10-05订单非标亚克力.dwg: FULL SERIAL BH -> DQ -> PB
  2. 666.dwg: DQ (41) + PB (42 boards / 88 items)
  3. 众屹26-08-31订单非标亚克力.dwg: DQ (23) + PB (2 boards / 4 items / 22 oversized)
  4. 2026-12-4-华俊鹏.dwg: PB (1 board / 114 items / 1 oversized)

All tests run on temporary copies in a newly created isolated AutoCAD 2007
process. Original DWG files, the V2 repo, and preexisting AutoCAD processes
are never modified, saved, or closed.

Compatible with 32-bit Python 3.4.4.
"""
import sys

sys.dont_write_bytecode = True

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


DEFAULT_OUT_DIR = os.path.join(
    PROJECT_ROOT, "tests", "golden", "stage1_serial_live_verify"
)


def _req_dir():
    base = os.environ.get("LOCALAPPDATA") or os.path.join(
        os.path.expanduser("~"), "AppData", "Local"
    )
    path = os.path.join(base, "AutoCutCADPlugin")
    if not os.path.isdir(path):
        os.makedirs(path)
    return path


def _safe_remove(path):
    if path and os.path.isfile(path):
        try:
            os.remove(path)
        except OSError:
            pass


def _parse_task_log(text, marker_json, marker_status, marker_start):
    parsed = {
        "json": None,
        "json_error": u"",
        "status": u"",
        "started_count": int(text.count(marker_start)) if text else 0,
        "error_lines": [],
        "raw_tail": u"",
    }
    if not text:
        return parsed
    lines = text.splitlines()
    parsed["raw_tail"] = u"\n".join(lines[-25:])
    for line in lines:
        stripped = line.strip()
        if u"[ERROR]" in stripped:
            parsed["error_lines"].append(stripped)
        m = re.search(
            r"%s=(OK|FAILED|ERROR|CANCELED)\b" % re.escape(marker_status),
            stripped,
        )
        if m:
            parsed["status"] = m.group(1)
    idx = text.rfind(marker_json)
    if idx >= 0:
        payload = text[idx + len(marker_json):].lstrip()
        try:
            val, _end = json.JSONDecoder().raw_decode(payload)
            if isinstance(val, dict):
                parsed["json"] = val
            else:
                parsed["json_error"] = u"%s is not an object" % marker_json
        except Exception as exc:
            parsed["json_error"] = u"%s" % (exc,)
    return parsed


def _wait_task_completion(
    log_path, offset, marker_json, marker_status, marker_start, timeout=180.0
):
    deadline = time.time() + float(timeout)
    last_text = u""
    while time.time() < deadline:
        last_text = bhv._read_log_since(log_path, offset)
        parsed = _parse_task_log(
            last_text, marker_json, marker_status, marker_start
        )
        status = parsed.get("status")
        if status and (parsed.get("json") is not None or status != u"OK"):
            return last_text, parsed
        time.sleep(0.20)
    return last_text, _parse_task_log(
        last_text, marker_json, marker_status, marker_start
    )


def _lisp_escape_str(value):
    return (u"%s" % (value or u"")).replace(u"\\", u"\\\\").replace(u'"', u'\\"')


def _build_layer_export_lisp(layers):
    layer_list = u" ".join(u'"%s"' % _lisp_escape_str(lay) for lay in layers)
    return u"""((lambda (/ *error* olderr out f target_layers ss i n e ed h ty lay
                  vobj mn mx pmin pmax okbb txt ip ht raw_s)
  (setq olderr *error* out "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out "a")))
    (if (and f (not (vl-catch-all-error-p f)))
      (progn
        (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f)
        (write-line "#DONE" f)
        (close f)
        (setq f nil)))
    (setq *error* olderr)
    (princ))
  (setq target_layers (list @LAYERS@))
  (setq f (open out "w"))
  (if f
    (progn
      (foreach tlay target_layers
        (setq ss (ssget "_X" (list (cons 410 "Model") (cons 8 tlay))))
        (if ss
          (progn
            (setq i 0 n (sslength ss))
            (while (< i n)
              (setq e (ssname ss i)
                    ed (entget e)
                    h (cdr (assoc 5 ed))
                    ty (cdr (assoc 0 ed))
                    lay (cdr (assoc 8 ed))
                    mn nil mx nil txt "" ip "" ht ""
                    vobj (vl-catch-all-apply 'vlax-ename->vla-object (list e)))
              (if (null h) (setq h ""))
              (if (null ty) (setq ty ""))
              (if (null lay) (setq lay ""))
              (if (not (vl-catch-all-error-p vobj))
                (progn
                  (setq okbb (vl-catch-all-apply
                    '(lambda () (vla-GetBoundingBox vobj 'pmin 'pmax))))
                  (if (not (vl-catch-all-error-p okbb))
                    (progn
                      (setq mn (vl-catch-all-apply 'vlax-safearray->list (list pmin)))
                      (setq mx (vl-catch-all-apply 'vlax-safearray->list (list pmax)))
                      (if (or (vl-catch-all-error-p mn) (vl-catch-all-error-p mx))
                        (progn (setq mn nil mx nil)))))))
              (if (or (= ty "TEXT") (= ty "MTEXT"))
                (progn
                  (setq raw_s (cdr (assoc 1 ed)))
                  (if (and raw_s (= (type raw_s) 'STR))
                    (setq txt (vl-string-translate "\\r\\n|" "   " raw_s)))
                  (if (cdr (assoc 10 ed))
                    (setq ip (strcat
                      (rtos (float (car (cdr (assoc 10 ed)))) 2 6) ","
                      (rtos (float (cadr (cdr (assoc 10 ed)))) 2 6))))
                  (if (cdr (assoc 40 ed))
                    (setq ht (rtos (float (cdr (assoc 40 ed))) 2 6)))))
              (write-line
                (strcat "ENT|" h "|" ty "|" lay "|"
                  (if (and mn mx)
                    (strcat
                      (rtos (float (car mn)) 2 6) ","
                      (rtos (float (cadr mn)) 2 6) ","
                      (rtos (float (car mx)) 2 6) ","
                      (rtos (float (cadr mx)) 2 6))
                    "")
                  "|" ip "|" ht "|" txt)
                f)
              (setq i (1+ i))))))
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (setq *error* olderr)
  (princ)))""".replace(u"@LAYERS@", layer_list)


def _export_layer_entities(ctx, layers, tag):
    text = ctx.run_lisp(
        _build_layer_export_lisp(layers),
        u"s1_export_%s" % tag,
        timeout=90.0,
    )
    rows = []
    by_handle = {}
    warnings = []
    for line in text.splitlines():
        if line.startswith(u"#ERR|"):
            warnings.append(line)
            continue
        if not line.startswith(u"ENT|"):
            continue
        parts = line.split(u"|", 7)
        if len(parts) < 8:
            warnings.append(u"short ENT line: %r" % line)
            continue
        handle = parts[1].strip().upper()
        bbox = None
        if parts[4].strip():
            vals = parts[4].split(u",")
            if len(vals) == 4:
                try:
                    bbox = [float(v) for v in vals]
                except ValueError:
                    warnings.append(u"bad bbox for %s: %r" % (handle, parts[4]))
        ip = None
        if parts[5].strip():
            vals = parts[5].split(u",")
            if len(vals) == 2:
                try:
                    ip = [float(v) for v in vals]
                except ValueError:
                    pass
        ht = None
        if parts[6].strip():
            try:
                ht = float(parts[6])
            except ValueError:
                pass
        row = {
            "handle": handle,
            "dxf_type": parts[2].strip(),
            "layer": parts[3],
            "bbox": bbox,
            "insert": ip,
            "height": ht,
            "text": parts[7],
        }
        rows.append(row)
        if handle:
            by_handle[handle] = row
    return {
        "entities": rows,
        "by_handle": by_handle,
        "count": len(rows),
        "warnings": warnings,
    }


def _strip_mtext_format(text):
    s = u"%s" % (text or u"")
    s = re.sub(r"\\[A-Za-z][^;]*;", u"", s)
    s = s.replace(u"{", u"").replace(u"}", u"")
    s = s.replace(u"\\P", u" ").replace(u"\r", u" ").replace(u"\n", u" ")
    return s.strip()


def _bbox_size(box):
    if not box or len(box) < 4:
        return None
    return (abs(float(box[2]) - float(box[0])), abs(float(box[3]) - float(box[1])))


def _bbox_union(boxes):
    xs0 = [b[0] for b in boxes if b]
    ys0 = [b[1] for b in boxes if b]
    xs1 = [b[2] for b in boxes if b]
    ys1 = [b[3] for b in boxes if b]
    if not xs0:
        return None
    return [min(xs0), min(ys0), max(xs1), max(ys1)]


def _analyze_dq_against_v2(dq_res, exported, v2_after, v2_manifest_dq):
    out = {
        "ok": False,
        "checks": {},
        "errors": [],
        "matched_count": 0,
        "v2_matched_count": int(v2_manifest_dq.get("plan_group_count", 0)),
        "auto_labeled_count": 0,
        "v2_auto_labeled_count": int(v2_manifest_dq.get("auto_labeled_count", 0)),
        "moved_shapes": int(dq_res.get("moved_shapes", 0)),
        "v2_moved_shapes": int(v2_manifest_dq.get("moved_shapes", 0)),
        "dwg_entity_count": exported["count"],
        "v2_dwg_entity_count": int(v2_after.get("entity_count", 0)),
        "dwg_text_count": 0,
        "v2_dwg_text_count": int(v2_after.get("text_count", 0)),
        "max_label_gap_err_mm": None,
        "max_label_center_err_mm": None,
        "flying_labels": [],
        "max_shape_size_err_mm": None,
        "max_shape_center_dx_mm": None,
        "scaled_shapes": [],
    }
    items = dq_res.get("items") or []
    out["matched_count"] = len(items)
    auto_cnt = 0
    for it in items:
        if it.get("auto_labeled") or not (it.get("orig_label_handle") or u"").strip():
            auto_cnt += 1
    # Check verify/result auto_labeled_count if provided
    if "auto_labeled_count" in dq_res:
        auto_cnt = int(dq_res.get("auto_labeled_count") or 0)
    out["auto_labeled_count"] = auto_cnt

    by_handle = exported["by_handle"]
    texts = [r for r in exported["entities"] if r["dxf_type"] in (u"TEXT", u"MTEXT")]
    out["dwg_text_count"] = len(texts)

    # Compare label position relative to its own part bbox (from live DWG entities)
    # against V2 baseline label-to-part relative gap & center offset.
    v2_pos_by_label = {}
    v2_text_by_handle = {}
    for tb in (v2_after.get("text_bboxes") or []):
        h = (tb.get("handle") or u"").upper()
        if h:
            v2_text_by_handle[h] = tb
    v2_shape_by_handle = {}
    for sc in ((v2_after.get("scan") or {}).get("contours") or []):
        h = (sc.get("handle") or u"").upper()
        if h and sc.get("ll") and sc.get("ur"):
            v2_shape_by_handle[h] = [
                sc["ll"][0], sc["ll"][1], sc["ur"][0], sc["ur"][1]
            ]

    # Collect V2 reference metrics (size & label offset relative to bottom edge)
    v2_part_sizes = []
    for key, pos in ((v2_after.get("exec") or {}).get("positions") or {}).items():
        w = float(pos["right"]) - float(pos["left"])
        h = float(pos["top"]) - float(pos["bottom"])
        lh = (pos.get("label_handle") or u"").upper()
        tb = v2_text_by_handle.get(lh)
        lbl_text = (tb.get("label") if tb else u"").strip()
        vb = tb.get("visual_bbox") if tb else None
        gap = None
        if vb is not None:
            gap = float(pos["bottom"]) - float(vb[3])
        v2_part_sizes.append({
            "key": key,
            "w": w,
            "h": h,
            "label": lbl_text,
            "gap": gap,
            "cx_off": (
                ((vb[0] + vb[2]) * 0.5 - (pos["left"] + pos["right"]) * 0.5)
                if vb is not None else None
            ),
        })
        if lbl_text:
            v2_pos_by_label.setdefault(lbl_text, []).append(v2_part_sizes[-1])

    # Reference horizontal baseline Y from V2 text_bboxes
    v2_tops = [
        float(tb["visual_bbox"][3])
        for tb in (v2_after.get("text_bboxes") or [])
        if tb.get("visual_bbox")
    ]
    v2_line_y = sorted(v2_tops)[len(v2_tops) // 2] if v2_tops else None
    actual_tops = []
    max_line_err = 0.0
    max_cx_err = 0.0
    max_size_err = 0.0
    used_v2 = set()

    for it in items:
        chs = [h.upper() for h in (it.get("copy_handles") or []) if h]
        boxes = [by_handle[h]["bbox"] for h in chs if h in by_handle and by_handle[h]["bbox"]]
        pbox = _bbox_union(boxes)
        lh = (it.get("label_handle") or u"").upper()
        lbl_row = by_handle.get(lh)
        lbl_text = _strip_mtext_format(lbl_row["text"] if lbl_row else (it.get("label") or u""))
        if pbox is None:
            out["errors"].append(u"DQ item %s missing copy bbox" % lbl_text)
            continue
        pw = pbox[2] - pbox[0]
        ph = pbox[3] - pbox[1]
        pcx = (pbox[0] + pbox[2]) * 0.5

        # Check label: (a) strictly below its part bottom, (b) centered on its
        # part X, (c) on the shared horizontal baseline Y matching V2.
        if lbl_row is not None:
            lbox = lbl_row.get("bbox")
            ip = lbl_row.get("insert")
            ht = lbl_row.get("height") or 0.0
            if lbox is not None:
                lbl_top = lbox[3]
                lbl_cx = (lbox[0] + lbox[2]) * 0.5
            elif ip is not None:
                lbl_top = ip[1] + ht * 0.5
                lbl_cx = ip[0]
            else:
                lbl_top = None
                lbl_cx = None
            if lbl_top is not None:
                actual_tops.append(lbl_top)
                cx_err = abs(lbl_cx - pcx)
                line_err = abs(lbl_top - v2_line_y) if v2_line_y is not None else 0.0
                if cx_err > max_cx_err:
                    max_cx_err = cx_err
                if line_err > max_line_err:
                    max_line_err = line_err
                # Flying/scattered if overlaps part, off horizontal line > 2mm,
                # or off part center X > 2mm.
                if lbl_top >= pbox[1] - 0.5 or cx_err > 2.0 or (v2_line_y is not None and line_err > 2.0):
                    out["flying_labels"].append({
                        "label": lbl_text,
                        "handle": lh,
                        "cx_err_mm": round(cx_err, 3),
                        "line_err_mm": round(line_err, 3),
                        "part_bottom": round(pbox[1], 3),
                        "label_top": round(lbl_top, 3),
                        "v2_line_y": round(v2_line_y, 3) if v2_line_y is not None else None,
                    })
        else:
            out["flying_labels"].append({
                "label": lbl_text,
                "handle": lh,
                "reason": "missing_label_entity",
            })

        # Match closest V2 part by (label, w, h) to verify zero scaling distortion
        best = None
        for cand in v2_part_sizes:
            if cand["key"] in used_v2:
                continue
            label_penalty = 0.0 if cand["label"] == lbl_text else 5000.0
            dist = label_penalty + abs(cand["w"] - pw) + abs(cand["h"] - ph)
            if best is None or dist < best[0]:
                best = (dist, cand)
        if best is not None:
            cand = best[1]
            used_v2.add(cand["key"])
            size_err = max(abs(cand["w"] - pw), abs(cand["h"] - ph))
            if size_err > max_size_err:
                max_size_err = size_err
            if size_err > 1.0:
                out["scaled_shapes"].append({
                    "label": lbl_text,
                    "actual_wh": [round(pw, 3), round(ph, 3)],
                    "v2_wh": [round(cand["w"], 3), round(cand["h"], 3)],
                    "err_mm": round(size_err, 3),
                })

    out["max_label_gap_err_mm"] = round(max_line_err, 6)
    out["max_label_center_err_mm"] = round(max_cx_err, 6)
    out["max_shape_size_err_mm"] = round(max_size_err, 6)
    out["v2_line_y"] = round(v2_line_y, 6) if v2_line_y is not None else None

    checks = {
        "matched_count_eq_v2": out["matched_count"] == out["v2_matched_count"],
        "moved_shapes_eq_v2": out["moved_shapes"] == out["v2_moved_shapes"],
        "auto_labeled_eq_v2": out["auto_labeled_count"] == out["v2_auto_labeled_count"],
        "dwg_entity_count_eq_v2": out["dwg_entity_count"] == out["v2_dwg_entity_count"],
        "dwg_text_count_eq_v2": out["dwg_text_count"] == out["v2_dwg_text_count"],
        "zero_flying_labels": len(out["flying_labels"]) == 0,
        "zero_scaled_shapes": len(out["scaled_shapes"]) == 0,
    }
    out["checks"] = checks
    out["ok"] = all(checks.values()) and not out["errors"]
    return out


def _rects_overlap(a, b, tol=1e-3):
    return (
        a[0] < b[2] - tol and a[2] > b[0] + tol and
        a[1] < b[3] - tol and a[3] > b[1] + tol
    )


def _analyze_pb_against_v2(pb_res, exported, v2_after, v2_manifest_pb):
    out = {
        "ok": False,
        "checks": {},
        "errors": [],
        "board_count": int(pb_res.get("board_count", 0)),
        "v2_board_count": int(v2_manifest_pb.get("board_count", 0)),
        "item_count": int(pb_res.get("item_count", 0)),
        "v2_item_count": int(v2_manifest_pb.get("item_count", 0)),
        "placed_shapes": len(pb_res.get("shape_handles") or []) - int(pb_res.get("isolated_shapes", 0)),
        "v2_placed_shapes": int(v2_manifest_pb.get("placed_shapes", 0)),
        "oversized_count": len(pb_res.get("oversized_items") or []),
        "v2_rejected_count": int(v2_manifest_pb.get("rejected_count", 0)),
        "skipped_count": int(pb_res.get("skipped_count", 0)),
        "isolated_shapes": int(pb_res.get("isolated_shapes", 0)),
        "dwg_entity_count": exported["count"],
        "v2_dwg_entity_count": int(v2_after.get("entity_count", 0)),
        "max_board_coord_err_mm": None,
        "max_shape_coord_err_mm": None,
        "max_shape_size_err_mm": None,
        "overlap_pairs": [],
        "out_of_board_items": [],
        "deformed_count": len(pb_res.get("deformed_handles") or []),
    }
    by_handle = exported["by_handle"]
    boards = pb_res.get("boards") or []
    v2_boards = ((v2_after.get("exec") or {}).get("boards") or [])

    # 1. Compare board frames against V2
    max_board_err = 0.0
    if len(boards) == len(v2_boards):
        for i, b in enumerate(boards):
            vb = v2_boards[i]
            fh = (b.get("frame_handle") or u"").upper()
            fbox = by_handle[fh]["bbox"] if fh in by_handle else None
            actual_rect = fbox if fbox else [b["left"], b["bottom"], b["right"], b["top"]]
            v2_rect = [vb["left"], vb["bottom"], vb["right"], vb["top"]]
            # Compare both absolute coordinate delta (if same anchor) and width/height
            wh_err = max(
                abs((actual_rect[2] - actual_rect[0]) - (v2_rect[2] - v2_rect[0])),
                abs((actual_rect[3] - actual_rect[1]) - (v2_rect[3] - v2_rect[1])),
            )
            abs_err = max(abs(actual_rect[k] - v2_rect[k]) for k in range(4))
            err = abs_err if abs_err < 1.0 else wh_err
            if err > max_board_err:
                max_board_err = err
    out["max_board_coord_err_mm"] = round(max_board_err, 6)

    # 2. Check every placed item: inside its board inner bounds & zero overlap with sibling items
    items = pb_res.get("items") or []
    board_map = {}
    for b in boards:
        board_map[int(b.get("index", 0))] = b

    items_by_plate = {}
    max_shape_err = 0.0
    max_size_err = 0.0
    v2_shapes_by_order = {}
    for vs in ((v2_after.get("exec") or {}).get("shapes") or []):
        v2_shapes_by_order.setdefault(int(vs.get("order", 0)), []).append(vs["box"])
    v2_item_boxes = []
    for order_id, sboxes in sorted(v2_shapes_by_order.items()):
        u = _bbox_union(sboxes)
        if u is not None:
            v2_item_boxes.append((order_id, u))

    used_v2_items = set()
    for it in items:
        plate = int(it.get("plate", 0))
        chs = [h.upper() for h in (it.get("copy_handles") or []) if h]
        boxes = [by_handle[h]["bbox"] for h in chs if h in by_handle and by_handle[h]["bbox"]]
        ibox = _bbox_union(boxes)
        if ibox is None:
            out["errors"].append(
                u"PB item %s order=%s missing copy bbox" % (it.get("label"), it.get("order"))
            )
            continue
        items_by_plate.setdefault(plate, []).append((it, ibox))
        b = board_map.get(plate)
        if b is not None:
            ib = [b["inner_left"], b["inner_bottom"], b["inner_right"], b["inner_top"]]
            if (
                ibox[0] < ib[0] - 0.5 or ibox[1] < ib[1] - 0.5 or
                ibox[2] > ib[2] + 0.5 or ibox[3] > ib[3] + 0.5
            ):
                out["out_of_board_items"].append({
                    "order": it.get("order"),
                    "plate": plate,
                    "label": it.get("label"),
                    "item_box": [round(v, 3) for v in ibox],
                    "inner_box": [round(v, 3) for v in ib],
                })
        # Match to V2 item box
        iw = ibox[2] - ibox[0]
        ih = ibox[3] - ibox[1]
        best = None
        for oid, vbox in v2_item_boxes:
            if oid in used_v2_items:
                continue
            vw = vbox[2] - vbox[0]
            vh = vbox[3] - vbox[1]
            # Consider exact rect match OR rotated 90 deg match for size
            pos_err = max(abs(ibox[k] - vbox[k]) for k in range(4))
            wh_err = min(
                max(abs(iw - vw), abs(ih - vh)),
                max(abs(iw - vh), abs(ih - vw)),
            )
            score = pos_err if pos_err < 1.0 else (1000.0 + wh_err * 100.0 + pos_err * 0.001)
            if best is None or score < best[0]:
                best = (score, oid, pos_err, wh_err)
        if best is not None:
            used_v2_items.add(best[1])
            if best[2] > max_shape_err:
                max_shape_err = best[2]
            if best[3] > max_size_err:
                max_size_err = best[3]

    # Check pairwise overlaps on each plate
    for plate, plist in items_by_plate.items():
        for i in range(len(plist)):
            for j in range(i + 1, len(plist)):
                it_a, box_a = plist[i]
                it_b, box_b = plist[j]
                if _rects_overlap(box_a, box_b, tol=0.5):
                    out["overlap_pairs"].append({
                        "plate": plate,
                        "a": it_a.get("label"),
                        "b": it_b.get("label"),
                        "box_a": [round(v, 2) for v in box_a],
                        "box_b": [round(v, 2) for v in box_b],
                    })

    # Count V2 AABB overlaps (legitimate true-shape nesting / hollow-frame packing)
    v2_aabb_overlaps = 0
    for i in range(len(v2_item_boxes)):
        for j in range(i + 1, len(v2_item_boxes)):
            if _rects_overlap(v2_item_boxes[i][1], v2_item_boxes[j][1], tol=0.5):
                v2_aabb_overlaps += 1
    out["v2_aabb_overlaps"] = v2_aabb_overlaps
    out["actual_aabb_overlaps"] = len(out["overlap_pairs"])
    verify_problems = ((pb_res.get("verify") or {}).get("problems") or [])
    out["verify_problem_count"] = len(verify_problems)

    out["max_shape_coord_err_mm"] = round(max_shape_err, 6)
    out["max_shape_size_err_mm"] = round(max_size_err, 6)

    checks = {
        "board_count_ok": out["board_count"] <= out["v2_board_count"] and out["board_count"] >= 1,
        "item_count_eq_v2": out["item_count"] == out["v2_item_count"],
        "oversized_eq_v2": out["oversized_count"] == out["v2_rejected_count"],
        "skipped_eq_oversized": out["skipped_count"] == out["v2_rejected_count"],
        "zero_deformed": out["deformed_count"] == 0,
        "verify_zero_problems": len(verify_problems) == 0,
        "aabb_overlaps_le_v2": len(out["overlap_pairs"]) <= v2_aabb_overlaps,
        "inside_board": len(out["out_of_board_items"]) == 0,
        "shape_size_match_v2": max_size_err <= 0.5,
    }
    out["checks"] = checks
    out["ok"] = all(checks.values()) and not out["errors"]
    return out


def _run_undo_once_check(ctx, target_layers, label):
    before = _export_layer_entities(ctx, target_layers, u"before_undo_%s" % label)
    bhv._send_cad_command(ctx, u"_.UNDO 1\n", timeout=60.0)
    cmdactive = bhv._wait_cmdactive_zero(ctx, timeout=8.0)
    after = _export_layer_entities(ctx, target_layers, u"after_undo_%s" % label)
    sysvars = bhv._read_sysvars(ctx)
    return {
        "label": label,
        "before_count": before["count"],
        "after_count": after["count"],
        "cmdactive": cmdactive,
        "sysvars": sysvars,
        "ok": (after["count"] == 0 and cmdactive == 0),
    }


def _run_bh_step(ctx, runtime, log_path, out_dir, dwg_name, baseline_dir):
    before_bundle = bhv._capture_bundle(ctx, runtime.clean_layer, u"bh_before")
    before_sys = bhv._read_sysvars(ctx)
    layer_states = golden._read_layer_states(ctx)
    guard_layers = golden._guard_layers(layer_states)
    best_color, region_handles = golden._scan_open_line_candidates(
        ctx, layer_states, list(guard_layers) + [runtime.clean_layer], max_count=200
    )
    req_result = os.path.join(out_dir, u"req_bh_result.json")
    cmd, _ = bhv._build_bh_region_command(
        best_color, region_handles, runtime.clean_layer, out_dir
    )
    log_off = bhv._log_offset(log_path)
    t0 = time.time()
    bhv._send_cad_command(ctx, cmd, timeout=180.0)
    _txt, parsed = bhv._wait_bh_completion(log_path, log_off, timeout=120.0, mode=u"region")
    elapsed = round(time.time() - t0, 3)
    cmdactive = bhv._wait_cmdactive_zero(ctx, timeout=8.0)
    after_bundle = bhv._capture_bundle(ctx, runtime.clean_layer, u"bh_after")
    after_sys = bhv._read_sysvars(ctx)
    dim_cmp = bhv._compare_dimension_points(
        before_bundle["dimension_points"], after_bundle["dimension_points"]
    )
    focus = bhv._focus_handle_report(before_bundle, after_bundle, after_bundle)
    sys_cmp = bhv._compare_sysvars(before_sys, after_sys)
    bh_json = parsed.get("bh_json") or {}
    if not bh_json and os.path.isfile(req_result):
        bh_json = bhv._load_json(req_result)
    base_after_path = os.path.join(
        baseline_dir, os.path.splitext(dwg_name)[0], u"bh_after_dims.json"
    )
    base_after = bhv._load_json(base_after_path)
    actual_closed = after_bundle["snapshot"]["closed_curves"]
    base_closed = base_after.get("closed_curves") or {}
    closed_ok = (
        actual_closed.get("total") == base_closed.get("total") and
        actual_closed.get("eligible_total") == base_closed.get("eligible_total")
    )
    max_disp = float(dim_cmp.get("max_displacement") or 0.0)
    focus_disp = focus.get("points_max_displacement_after")
    ok = (
        parsed.get("bh_status") == u"OK" and
        cmdactive == 0 and
        dim_cmp.get("ok") and
        max_disp < 1e-9 and
        closed_ok and
        sys_cmp.get("ok")
    )
    return {
        "ok": bool(ok),
        "status": parsed.get("bh_status"),
        "elapsed_s": elapsed,
        "cmdactive": cmdactive,
        "best_color": best_color,
        "region_count": len(region_handles),
        "bh_json": bh_json,
        "closed_actual": actual_closed,
        "closed_v2": base_closed,
        "closed_ok": closed_ok,
        "max_dim_displacement_mm": max_disp,
        "compared_dim_points": dim_cmp.get("compared_points"),
        "focus_1F43F6_disp_mm": focus_disp,
        "sysvars_ok": sys_cmp.get("ok"),
        "sysvar_diffs": sys_cmp.get("diffs"),
        "error_lines": parsed.get("error_lines"),
    }


def _run_dq_step(
    ctx, runtime, log_path, out_dir, dwg_name, base_folder, v2_manifest_dq
):
    dq_in = bhv._load_json(os.path.join(base_folder, u"dq_input.json"))
    dq_after_v2 = bhv._load_json(os.path.join(base_folder, u"dq_dwg_after.json"))
    opts = dq_in.get("options") or {}
    align_layer = opts.get("align_layer") or u"水平对齐图层"
    req_result = os.path.join(out_dir, u"req_dq_result.json")
    _safe_remove(req_result)
    req_payload = {
        "clean_layer": runtime.clean_layer,
        "align_layer": align_layer,
        "handles": opts.get("selected_handles") or [],
        "excluded_layers": dq_in.get("excluded_layers") or [],
        "baseline_colors": opts.get("baseline_colors") or [7],
        "check_only": False,
        "result_path": req_result,
    }
    req_path = os.path.join(_req_dir(), u"req_dq.json")
    bhv._write_json(req_path, req_payload)

    before_sys = bhv._read_sysvars(ctx)
    log_off = bhv._log_offset(log_path)
    t0 = time.time()
    bhv._send_cad_command(ctx, u"PURECS_DQ_REQ\n", timeout=180.0)
    _txt, parsed = _wait_task_completion(
        log_path, log_off, u"DQ_JSON=", u"DQ_STATUS",
        u"PURECS_DQ_REQ 请求文件模式开始", timeout=180.0
    )
    elapsed = round(time.time() - t0, 3)
    cmdactive = bhv._wait_cmdactive_zero(ctx, timeout=8.0)
    after_sys = bhv._read_sysvars(ctx)
    sys_cmp = bhv._compare_sysvars(before_sys, after_sys)

    dq_res = bhv._load_json(req_result) if os.path.isfile(req_result) else (parsed.get("json") or {})
    exported = _export_layer_entities(ctx, [align_layer], u"dq_%s" % dwg_name)
    cmp_res = _analyze_dq_against_v2(dq_res, exported, dq_after_v2, v2_manifest_dq)
    ok = (
        parsed.get("status") == u"OK" and
        bool(dq_res.get("success")) and
        cmdactive == 0 and
        sys_cmp.get("ok") and
        cmp_res.get("ok")
    )
    return {
        "ok": bool(ok),
        "status": parsed.get("status"),
        "elapsed_s": elapsed,
        "cmdactive": cmdactive,
        "align_layer": align_layer,
        "sysvars_ok": sys_cmp.get("ok"),
        "sysvar_diffs": sys_cmp.get("diffs"),
        "copy_handles": list(dq_res.get("copy_handles") or []),
        "created_handles": list(dq_res.get("created_handles") or []),
        "message": dq_res.get("message") or u"",
        "problems": dq_res.get("problems") or [],
        "compare": cmp_res,
        "error_lines": parsed.get("error_lines"),
        "log_tail": parsed.get("raw_tail"),
    }


def _run_pb_step(
    ctx, runtime, log_path, out_dir, dwg_name, base_folder, v2_manifest_pb,
    override_handles=None
):
    pb_in = bhv._load_json(os.path.join(base_folder, u"pb_input.json"))
    pb_after_v2 = bhv._load_json(os.path.join(base_folder, u"pb_dwg_after.json"))
    opts = dict(pb_in.get("options") or {})
    layout_layer = opts.get("layout_layer") or u"排版对齐图层"
    frame_layer = opts.get("frame_layer") or u"排版板框"
    opts["clean_layer"] = runtime.clean_layer
    opts["use_vector_glyphs"] = True
    opts["isolate_oversized"] = True
    opts["mark_oversized_red"] = True
    handles = (
        list(override_handles)
        if override_handles is not None
        else list(pb_in.get("selected_handles") or [])
    )
    req_result = os.path.join(out_dir, u"req_pb_result.json")
    _safe_remove(req_result)
    req_payload = {
        "selected_handles": handles,
        "options": opts,
        "result_path": req_result,
    }
    req_path = os.path.join(_req_dir(), u"req_pb.json")
    bhv._write_json(req_path, req_payload)

    before_sys = bhv._read_sysvars(ctx)
    log_off = bhv._log_offset(log_path)
    t0 = time.time()
    bhv._send_cad_command(ctx, u"PURECS_PB_REQ\n", timeout=300.0)
    _txt, parsed = _wait_task_completion(
        log_path, log_off, u"PB_JSON=", u"PB_STATUS",
        u"PURECS_PB_REQ 请求文件模式开始", timeout=300.0
    )
    elapsed = round(time.time() - t0, 3)
    cmdactive = bhv._wait_cmdactive_zero(ctx, timeout=8.0)
    after_sys = bhv._read_sysvars(ctx)
    sys_cmp = bhv._compare_sysvars(before_sys, after_sys)

    pb_res = bhv._load_json(req_result) if os.path.isfile(req_result) else (parsed.get("json") or {})
    exported = _export_layer_entities(ctx, [layout_layer, frame_layer], u"pb_%s" % dwg_name)
    cmp_res = _analyze_pb_against_v2(pb_res, exported, pb_after_v2, v2_manifest_pb)
    ok = (
        parsed.get("status") == u"OK" and
        bool(pb_res.get("success")) and
        cmdactive == 0 and
        sys_cmp.get("ok") and
        cmp_res.get("ok")
    )
    return {
        "ok": bool(ok),
        "status": parsed.get("status"),
        "elapsed_s": elapsed,
        "cmdactive": cmdactive,
        "input_handles_count": len(handles),
        "layout_layer": layout_layer,
        "frame_layer": frame_layer,
        "sysvars_ok": sys_cmp.get("ok"),
        "sysvar_diffs": sys_cmp.get("diffs"),
        "message": pb_res.get("message") or u"",
        "problems": pb_res.get("problems") or [],
        "oversized_count": len(pb_res.get("oversized_items") or []),
        "compare": cmp_res,
        "error_lines": parsed.get("error_lines"),
        "log_tail": parsed.get("raw_tail"),
    }


def main():
    out_dir = DEFAULT_OUT_DIR
    if not os.path.isdir(out_dir):
        os.makedirs(out_dir)
    baseline_dir = bhv.DEFAULT_BASELINE_DIR
    fixture_dir = bhv.DEFAULT_FIXTURE_DIR
    log_path = bhv._purecs_log_path()

    # Fingerprint original user DWG & preexisting AutoCAD processes
    orig_fp_before = (
        bhv._file_fingerprint(bhv.USER_ORIGINAL_DWG)
        if os.path.isfile(bhv.USER_ORIGINAL_DWG) else None
    )
    pids_before = bhv._acad_process_ids()
    windows_before = bhv._user_original_windows()
    bhv._safe_print(u"[INIT] preexisting acad PIDs=%r" % (pids_before,))

    selfcheck = bhv._run_selfcheck()
    if not selfcheck.get("ok"):
        raise RuntimeError(u"selfcheck failed: %r" % (selfcheck,))
    dll_path = selfcheck["engine_dll"]
    bhv._safe_print(u"[INIT] engine=%s sha256=%s" % (dll_path, selfcheck["engine_sha256"]))

    v2_manifest = bhv._load_json(os.path.join(baseline_dir, u"manifest.json"))
    v2_by_dwg = {}
    for e in (v2_manifest.get("entries") or []):
        v2_by_dwg[e["dwg"]] = e

    run_root = tempfile.mkdtemp(prefix="purecs_s1_live_")
    golden._esc_recovery = bhv._isolated_esc_recovery
    runtime = golden._load_runtime(bhv.DEFAULT_SOURCE_ROOT, run_root)

    def _refuse_existing(*_args, **_kwargs):
        raise RuntimeError(u"refusing to connect to pre-existing AutoCAD")

    runtime.acom.connect = _refuse_existing
    runtime.acom.connect_any = _refuse_existing
    app, iso_info = bhv._create_isolated_autocad(runtime)
    bhv._bind_runtime_to_isolated_app(runtime, app)
    bhv._safe_print(u"[INIT] isolated acad PID=%d" % iso_info["pid"])

    report = {
        "started_at": bhv._utc_now(),
        "engine_sha256": selfcheck["engine_sha256"],
        "isolated_pid": iso_info["pid"],
        "preexisting_pids_before": pids_before,
        "drawings": [],
        "ok": False,
    }
    try:
        # 1. 众屹26-10-05订单非标亚克力.dwg: FULL SERIAL BH -> DQ -> PB + Undo checks
        plan = [
            (u"众屹26-10-05订单非标亚克力.dwg", [u"BH", u"DQ", u"PB"], True),
            (u"666.dwg", [u"DQ", u"PB"], False),
            (u"众屹26-08-31订单非标亚克力.dwg", [u"DQ", u"PB"], False),
            (u"2026-12-4-华俊鹏.dwg", [u"PB"], False),
        ]
        loaded_once = [False]
        for dwg_name, stages, is_serial in plan:
            orig_path = os.path.join(fixture_dir, dwg_name)
            folder_name = os.path.splitext(dwg_name)[0]
            base_folder = os.path.join(baseline_dir, folder_name)
            dwg_out = os.path.join(out_dir, folder_name)
            if not os.path.isdir(dwg_out):
                os.makedirs(dwg_out)
            v2_entry = v2_by_dwg[dwg_name]
            d_report = {
                "dwg": dwg_name,
                "mode": u"serial" if is_serial else u"single",
                "stages_planned": list(stages),
                "stages": {},
                "undo": {},
                "ok": False,
                "errors": [],
            }
            bhv._safe_print(u"\n=== [%s] (%s) ===" % (dwg_name, u" -> ".join(stages)))

            def _run_dwg(doc, temp_path):
                ctx = golden._DocContext(runtime, app, doc, temp_path, dwg_name)
                ctx.ensure_active()
                netload = bhv._netload_engine(
                    ctx, dll_path, log_path, allow_already_loaded=loaded_once[0]
                )
                loaded_once[0] = True
                if not netload.get("ok"):
                    d_report["errors"].append(u"NETLOAD failed: %r" % (netload,))
                    return
                if is_serial:
                    # BH -> DQ -> PB all on same in-memory drawing
                    bh_r = _run_bh_step(
                        ctx, runtime, log_path, dwg_out, dwg_name, baseline_dir
                    )
                    d_report["stages"]["BH"] = bh_r
                    bhv._safe_print(
                        u"  [BH] ok=%s status=%s max_disp=%.3e focus_1F43F6=%.3e closed=%s/%s t=%.2fs"
                        % (
                            bh_r["ok"], bh_r["status"], bh_r["max_dim_displacement_mm"],
                            float(bh_r["focus_1F43F6_disp_mm"] or 0.0),
                            bh_r["closed_actual"].get("total"),
                            bh_r["closed_v2"].get("total"),
                            bh_r["elapsed_s"],
                        )
                    )
                    dq_r = _run_dq_step(
                        ctx, runtime, log_path, dwg_out, dwg_name,
                        base_folder, v2_entry["dq"]
                    )
                    d_report["stages"]["DQ"] = dq_r
                    dc = dq_r["compare"]
                    bhv._safe_print(
                        u"  [DQ] ok=%s status=%s matched=%d/%d auto=%d/%d fly=%d scaled=%d max_gap_err=%s max_sz_err=%s t=%.2fs"
                        % (
                            dq_r["ok"], dq_r["status"],
                            dc["matched_count"], dc["v2_matched_count"],
                            dc["auto_labeled_count"], dc["v2_auto_labeled_count"],
                            len(dc["flying_labels"]), len(dc["scaled_shapes"]),
                            dc["max_label_gap_err_mm"], dc["max_shape_size_err_mm"],
                            dq_r["elapsed_s"],
                        )
                    )
                    pb_r = _run_pb_step(
                        ctx, runtime, log_path, dwg_out, dwg_name,
                        base_folder, v2_entry["pb"],
                        override_handles=dq_r["copy_handles"],
                    )
                    d_report["stages"]["PB"] = pb_r
                    pc = pb_r["compare"]
                    bhv._safe_print(
                        u"  [PB] ok=%s status=%s boards=%d/%d items=%d/%d ov=%d/%d skip=%d overlap=%d out=%d sz_err=%s t=%.2fs"
                        % (
                            pb_r["ok"], pb_r["status"],
                            pc["board_count"], pc["v2_board_count"],
                            pc["item_count"], pc["v2_item_count"],
                            pc["oversized_count"], pc["v2_rejected_count"],
                            pc["skipped_count"], len(pc["overlap_pairs"]),
                            len(pc["out_of_board_items"]), pc["max_shape_size_err_mm"],
                            pb_r["elapsed_s"],
                        )
                    )
                    # Single Undo for PB (verifies PB layer rolls back cleanly to 0
                    # without touching DQ output on 水平对齐图层).
                    u_pb = _run_undo_once_check(
                        ctx, [pb_r["layout_layer"], pb_r["frame_layer"]], u"pb_serial"
                    )
                    d_report["undo"]["PB"] = u_pb
                    bhv._safe_print(
                        u"  [UNDO PB] ok=%s before=%d after=%d"
                        % (u_pb["ok"], u_pb["before_count"], u_pb["after_count"])
                    )
                    dq_after_pb_undo = _export_layer_entities(
                        ctx, [dq_r["align_layer"]], u"dq_intact_after_pb_undo"
                    )
                    d_report["undo"]["DQ_INTACT_AFTER_PB_UNDO"] = {
                        "ok": dq_after_pb_undo["count"] == dq_r["compare"]["dwg_entity_count"],
                        "count": dq_after_pb_undo["count"],
                        "expected": dq_r["compare"]["dwg_entity_count"],
                    }
                    bhv._safe_print(
                        u"  [DQ INTACT] ok=%s count=%d/%d"
                        % (
                            d_report["undo"]["DQ_INTACT_AFTER_PB_UNDO"]["ok"],
                            dq_after_pb_undo["count"],
                            dq_r["compare"]["dwg_entity_count"],
                        )
                    )
                else:
                    if u"DQ" in stages:
                        dq_r = _run_dq_step(
                            ctx, runtime, log_path, dwg_out, dwg_name,
                            base_folder, v2_entry["dq"]
                        )
                        d_report["stages"]["DQ"] = dq_r
                        dc = dq_r["compare"]
                        bhv._safe_print(
                            u"  [DQ] ok=%s status=%s matched=%d/%d auto=%d/%d fly=%d scaled=%d max_gap_err=%s max_sz_err=%s t=%.2fs"
                            % (
                                dq_r["ok"], dq_r["status"],
                                dc["matched_count"], dc["v2_matched_count"],
                                dc["auto_labeled_count"], dc["v2_auto_labeled_count"],
                                len(dc["flying_labels"]), len(dc["scaled_shapes"]),
                                dc["max_label_gap_err_mm"], dc["max_shape_size_err_mm"],
                                dq_r["elapsed_s"],
                            )
                        )
                        u_dq = _run_undo_once_check(
                            ctx, [dq_r["align_layer"]], u"dq_%s" % folder_name
                        )
                        d_report["undo"]["DQ"] = u_dq
                        bhv._safe_print(
                            u"  [UNDO DQ] ok=%s before=%d after=%d"
                            % (u_dq["ok"], u_dq["before_count"], u_dq["after_count"])
                        )
                    if u"PB" in stages:
                        pb_r = _run_pb_step(
                            ctx, runtime, log_path, dwg_out, dwg_name,
                            base_folder, v2_entry["pb"],
                            override_handles=None,
                        )
                        d_report["stages"]["PB"] = pb_r
                        pc = pb_r["compare"]
                        bhv._safe_print(
                            u"  [PB] ok=%s status=%s boards=%d/%d items=%d/%d ov=%d/%d skip=%d overlap=%d out=%d sz_err=%s t=%.2fs"
                            % (
                                pb_r["ok"], pb_r["status"],
                                pc["board_count"], pc["v2_board_count"],
                                pc["item_count"], pc["v2_item_count"],
                                pc["oversized_count"], pc["v2_rejected_count"],
                                pc["skipped_count"], len(pc["overlap_pairs"]),
                                len(pc["out_of_board_items"]), pc["max_shape_size_err_mm"],
                                pb_r["elapsed_s"],
                            )
                        )
                        u_pb = _run_undo_once_check(
                            ctx, [pb_r["layout_layer"], pb_r["frame_layer"]],
                            u"pb_%s" % folder_name,
                        )
                        d_report["undo"]["PB"] = u_pb
                        bhv._safe_print(
                            u"  [UNDO PB] ok=%s before=%d after=%d"
                            % (u_pb["ok"], u_pb["before_count"], u_pb["after_count"])
                        )

            close_info = {}
            bhv._with_tracked_temp_doc(
                runtime, app, orig_path,
                golden._safe_folder_name(folder_name),
                _run_dwg, close_info
            )
            d_report["temp_close"] = close_info
            all_stages_ok = all(
                d_report["stages"].get(s, {}).get("ok") for s in stages
            )
            all_undo_ok = all(v.get("ok") for v in d_report["undo"].values())
            d_report["ok"] = bool(
                all_stages_ok and all_undo_ok and not d_report["errors"]
            )
            report["drawings"].append(d_report)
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
    windows_after = bhv._user_original_windows()
    report["preexisting_pids_after"] = pids_after
    report["user_dwg_unchanged"] = (orig_fp_before == orig_fp_after)
    report["pids_preserved"] = (pids_before == pids_after)
    report["finished_at"] = bhv._utc_now()
    report["ok"] = bool(
        all(d.get("ok") for d in report["drawings"]) and
        report["user_dwg_unchanged"] and
        report["pids_preserved"]
    )
    manifest_path = os.path.join(out_dir, u"manifest.json")
    bhv._write_json(manifest_path, report)
    bhv._safe_print(
        u"\n[SUMMARY] ok=%s user_dwg_unchanged=%s pids_preserved=%s manifest=%s"
        % (report["ok"], report["user_dwg_unchanged"], report["pids_preserved"], manifest_path)
    )
    return 0 if report["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())
