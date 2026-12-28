# -*- coding: utf-8 -*-
"""Generate fixtures from the golden sample and diff C# results against V2 Python."""
import base64
import io
import json
import math
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
V2_ROOT = os.environ.get("V2_REPO_ROOT") or os.path.abspath(
    os.path.join(PURECS_ROOT, "..", u"CAD插件_V1.7.16_T3交接独立版"))
GOLDEN_DIR = os.path.join(
    PURECS_ROOT, "tests", "golden", "v2_baseline", u"众屹26-10-05订单非标亚克力")
NORMAL_TEXT_GOLDEN = os.path.join(
    PURECS_ROOT, "tests", "golden", "v2_baseline", "666", "dq_input.json")
FIXTURE_DIR = os.path.join(HERE, "fixtures")
OUT_DIR = os.path.join(HERE, "out")
V2_SRC = os.path.join(V2_ROOT, "src")
if not os.path.isdir(V2_SRC):
    raise RuntimeError(
        "V2 repo src directory not found: %s (set V2_REPO_ROOT)" % V2_SRC)
if V2_SRC not in sys.path:
    sys.path.insert(0, V2_SRC)

from core.align import labels_and_probe as v2_lp
from core.align import spatial_and_geometry as v2_sg
from core.align import deviation_and_rotation as v2_dr


def ensure_dir(path):
    if not os.path.isdir(path):
        os.makedirs(path)


def b64(text):
    if text is None:
        return "N"
    return "B" + base64.b64encode(text.encode("utf-8")).decode("ascii")


def unb64(text):
    if text == "N":
        return None
    if not text.startswith("B"):
        raise ValueError("bad b64 field: %r" % (text,))
    return base64.b64decode(text[1:].encode("ascii")).decode("utf-8")


def num(value):
    if value is None:
        return "N"
    return repr(float(value))


def unum(text):
    if text == "N":
        return None
    return float(text)


def point(value):
    if value is None:
        return "N"
    return repr(float(value[0])) + "," + repr(float(value[1]))


def unpoint(text):
    if text == "N":
        return None
    parts = text.split(",")
    return (float(parts[0]), float(parts[1]))


def box(value):
    if value is None:
        return "N"
    return ",".join(repr(float(v)) for v in value)


def unbox(text):
    if text == "N":
        return None
    parts = text.split(",")
    if len(parts) != 4:
        raise ValueError("bad box field: %r" % (text,))
    return tuple(float(v) for v in parts)


def float_list(values):
    if values is None:
        return "N"
    return ";".join(repr(float(v)) for v in values)


def unfloat_list(text):
    if text == "N":
        return None
    if text == "":
        return []
    return [float(v) for v in text.split(";")]


def point_list(values):
    if values is None:
        return "N"
    return ";".join(
        repr(float(p[0])) + "," + repr(float(p[1])) for p in values)


def unpoint_list(text):
    if text == "N":
        return None
    if text == "":
        return []
    result = []
    for item in text.split(";"):
        parts = item.split(",")
        result.append((float(parts[0]), float(parts[1])))
    return result


def token_sig(tokens):
    parts = []
    for kind, value in tokens:
        if kind == 0:
            parts.append("N:%d" % int(value))
        else:
            parts.append("S:" + value)
    return "|".join(parts)


def read_json(name):
    path = os.path.join(GOLDEN_DIR, name)
    with io.open(path, "r", encoding="utf-8") as stream:
        return json.load(stream)


def write_lines(path, lines):
    with io.open(path, "w", encoding="utf-8", newline="\n") as stream:
        for line in lines:
            stream.write(line)
            stream.write(u"\n")


def text_row_fields(row):
    return [
        b64(row.get("handle")),
        b64(row.get("etype")),
        b64(row.get("layer")),
        str(int(row.get("color") or 0)),
        str(int(row.get("effective_color") if row.get("effective_color") is not None else row.get("color") or 0)),
        b64(row.get("raw")),
        b64(row.get("label")),
        point(row.get("insert")),
        point(row.get("raw_insert")),
        point(row.get("align_point")),
        point(row.get("dir_vec")),
        num(row.get("rotation")),
        num(row.get("height")),
        num(row.get("width")),
        num(row.get("actual_width")),
        num(row.get("actual_height")),
        "N" if row.get("attachment") is None else str(int(row.get("attachment"))),
        point(row.get("ll")),
        point(row.get("ur")),
    ]


def parse_text_row(f):
    return {
        "handle": unb64(f[1]),
        "etype": unb64(f[2]),
        "layer": unb64(f[3]),
        "color": int(f[4]),
        "effective_color": int(f[5]),
        "raw": unb64(f[6]),
        "label": unb64(f[7]),
        "insert": unpoint(f[8]),
        "raw_insert": unpoint(f[9]),
        "align_point": unpoint(f[10]),
        "dir_vec": unpoint(f[11]),
        "rotation": unum(f[12]),
        "height": unum(f[13]),
        "width": unum(f[14]),
        "actual_width": unum(f[15]),
        "actual_height": unum(f[16]),
        "attachment": None if f[17] == "N" else int(f[17]),
        "ll": unpoint(f[18]),
        "ur": unpoint(f[19]),
    }


def build_fixtures():
    ensure_dir(FIXTURE_DIR)
    data = read_json("dq_input.json")
    output = read_json("dq_output.json")
    scan = data["scan"]
    texts = scan["texts"]
    contours = scan["contours"]
    blocks = scan["blocks"]
    vertices_map = scan["vertices_map"]
    plan = output["plan"]
    groups = plan["groups"]
    layout_items = (plan.get("layout") or {}).get("items") or []

    # texts.tsv
    text_lines = []
    for idx, row in enumerate(texts):
        fields = [str(idx)] + text_row_fields(row)
        text_lines.append(u"\t".join(fields))
    write_lines(os.path.join(FIXTURE_DIR, "texts.tsv"), text_lines)

    # normal_texts.tsv: real normal AcDbText sample (handle 23A) from the 666 fixture.
    normal_lines = []
    if os.path.isfile(NORMAL_TEXT_GOLDEN):
        with io.open(NORMAL_TEXT_GOLDEN, "r", encoding="utf-8") as stream:
            normal_data = json.load(stream)
        for row in normal_data["scan"]["texts"]:
            if row.get("handle") == "23A":
                normal_lines.append(
                    u"\t".join([str(len(normal_lines))] + text_row_fields(row)))
                break
    write_lines(os.path.join(FIXTURE_DIR, "normal_texts.tsv"), normal_lines)

    # contours.tsv
    contour_lines = []
    for idx, row in enumerate(contours):
        handle = row.get("handle")
        points = vertices_map.get(handle, [])
        bulges = row.get("bulges") or []
        fields = [
            str(idx),
            b64(handle),
            b64(row.get("etype")),
            b64(row.get("layer")),
            str(int(row.get("color") or 0)),
            str(int(row.get("effective_color") if row.get("effective_color") is not None else row.get("color") or 0)),
            str(int(row.get("flags") or 0)),
            "1" if row.get("closed") else "0",
            num(row.get("area")),
            num(row.get("length")),
            num(row.get("radius")),
            point(row.get("p10")),
            point(row.get("ll")),
            point(row.get("ur")),
            float_list(bulges),
            point_list(points),
        ]
        contour_lines.append(u"\t".join(fields))
    write_lines(os.path.join(FIXTURE_DIR, "contours.tsv"), contour_lines)

    # label_cases.tsv
    label_lines = []
    for idx, row in enumerate(texts):
        label_text = row.get("label")
        if label_text is None:
            label_text = ""
        fields = [
            "G%d" % idx,
            b64(row.get("raw")),
            b64(label_text),
            "N",
            "N",
            "500",
        ]
        label_lines.append(u"\t".join(fields))
    extra = [
        (u"{\\fSimSun b0 i0 c134 p2;Z11}", u"Z11", None, None, "500"),
        (u"A1\\P{\\fSimSun;note}", u"A1", None, None, "500"),
        (u"\\pt200;W2", u"W2", None, None, "500"),
        (u"%%uA3%%u", u"A3", None, None, "500"),
        (u"4-4GE", u"4-4GE", None, None, "500"),
        (u"H5--6GE", u"H5--6GE", None, None, "500"),
        (u"A1-3个", u"A1-3个", None, None, "500"),
        (u"C6-7", u"C6-7", None, None, "500"),
        (u"B2-12P", u"B2-12P", None, None, "500"),
        (u"B2-12P", u"B2-12P", u"P,R", None, "500"),
        (u"A1-15件", u"A1-15件", None, u"GE,个,件,套", "10"),
        (u"A1-15件", u"A1-15件", None, u"", "500"),
        (u"产品名称A1", u"产品名称A1", None, None, "500"),
        (u"100mm", u"100mm", None, None, "500"),
        (u"R12.5", u"R12.5", None, None, "500"),
        (u"A2", u"A2", None, None, "500"),
        (u"A10", u"A10", None, None, "500"),
        (u"a02", u"a02", None, None, "500"),
        (u"", u"", None, None, "500"),
        (u" ", u" ", None, None, "500"),
        (u"A1-15件", u"A1-15件", None, u"GE,个,件,套", "N"),
    ]
    for idx, item in enumerate(extra):
        raw, label_text, features, units, max_qty = item
        fields = [
            "E%d" % idx,
            b64(raw),
            b64(label_text),
            b64(features),
            b64(units),
            max_qty,
        ]
        label_lines.append(u"\t".join(fields))
    write_lines(os.path.join(FIXTURE_DIR, "label_cases.tsv"), label_lines)

    # groups.tsv
    text_index = {}
    for idx, row in enumerate(texts):
        text_index[row.get("handle")] = idx
    contour_index = {}
    for idx, row in enumerate(contours):
        contour_index[row.get("handle")] = idx
    group_lines = []
    for gi, group in enumerate(groups):
        text_handle = group["text"].get("handle")
        text_idx = text_index[text_handle]
        member_handles = [m.get("handle") for m in group.get("members", [])]
        member_indices = [contour_index[h] for h in member_handles]
        signature = sorted(member_handles)
        layout_item = None
        for item in layout_items:
            item_group = item.get("group") or {}
            item_handles = sorted(m.get("handle") for m in item_group.get("members", []))
            if item_handles == signature and (item_group.get("text") or {}).get("handle") == text_handle:
                layout_item = item
                break
        rot_point = layout_item.get("rotation_point") if layout_item else None
        rot_angle = layout_item.get("rotation_angle") if layout_item else None
        shape_dx = layout_item.get("shape_dx") if layout_item else None
        shape_dy = layout_item.get("shape_dy") if layout_item else None
        shape_target = layout_item.get("shape_target") if layout_item else None
        item_width = None
        item_height = None
        if shape_target:
            item_width = shape_target[2] - shape_target[0]
            item_height = shape_target[3] - shape_target[1]
        fields = [
            str(gi),
            str(text_idx),
            ",".join(str(v) for v in member_indices),
            point(rot_point),
            num(rot_angle),
            num(shape_dx),
            num(shape_dy),
            num(item_width),
            num(item_height),
        ]
        group_lines.append(u"\t".join(fields))
    write_lines(os.path.join(FIXTURE_DIR, "groups.tsv"), group_lines)

    # robust_cases.tsv
    robust_cases = [
        ("R0", []),
        ("R1", [(0.0, 0.0, 10.0, 10.0)]),
        ("R2", [(0.0, 0.0, 10.0, 10.0), (100.0, 100.0, 110.0, 110.0), (200.0, 200.0, 210.0, 210.0)]),
        ("R3", [(0.0, 0.0, 100.0, 100.0), (10.0, 10.0, 90.0, 90.0), (20.0, 20.0, 80.0, 80.0), (30.0, 30.0, 70.0, 70.0)]),
        ("R4", [(0.0, 0.0, 100.0, 100.0), (10.0, 10.0, 90.0, 90.0), (20.0, 20.0, 80.0, 80.0), (1000000.0, 1000000.0, 1000010.0, 1000010.0)]),
        ("R5", [(0.0, 0.0, 10.0, 10.0), (float("nan"), 0.0, 10.0, 10.0), (float("inf"), 0.0, 10.0, 10.0), (1.0e9, 0.0, 1.0e9 + 1.0, 1.0), (20.0, 20.0, 30.0, 30.0), (5.0, 5.0, 15.0, 15.0)]),
        ("R6", [(0.0, 0.0, 0.0, 0.0), (10.0, 10.0, 10.0, 10.0), (20.0, 20.0, 20.0, 20.0), (30.0, 30.0, 30.0, 30.0)]),
        ("R7", [(100.0, 100.0, 50.0, 50.0), (0.0, 0.0, 10.0, 10.0), (15.0, 15.0, 25.0, 25.0), (30.0, 30.0, 40.0, 40.0)]),
    ]
    robust_lines = []
    for case_id, boxes in robust_cases:
        fields = [case_id, str(len(boxes))]
        for item in boxes:
            fields.append(box(item))
        robust_lines.append(u"\t".join(fields))
    write_lines(os.path.join(FIXTURE_DIR, "robust_cases.tsv"), robust_lines)

    # probe_sample.txt / vertices_sample.txt reconstructed from golden rows.
    probe_lines = []
    for row in texts:
        etype = row.get("etype")
        is_mtext = (etype or "").strip().lower() in ("acdbmtext", "mtext")
        raw_insert = row.get("raw_insert")
        raw_p11 = row.get("dir_vec") if is_mtext else row.get("align_point")
        raw_ll = row.get("raw_ll") if row.get("raw_ll") is not None else row.get("ll")
        raw_ur = row.get("raw_ur") if row.get("raw_ur") is not None else row.get("ur")
        def ps(value):
            return "" if value is None else (repr(float(value[0])) + "," + repr(float(value[1])))
        def ns(value):
            return "" if value is None else repr(float(value))
        fields = [
            "T",
            row.get("handle") or "",
            etype or "",
            row.get("layer") or "",
            str(int(row.get("color") or 0)),
            row.get("raw") or "",
            ps(raw_insert),
            ps(raw_p11),
            ns(row.get("rotation")),
            ns(row.get("height")),
            ns(row.get("width")),
            ps(raw_ll),
            ps(raw_ur),
            str(int(row.get("effective_color") if row.get("effective_color") is not None else row.get("color") or 0)),
            ns(row.get("actual_width")),
            ns(row.get("actual_height")),
            "" if row.get("attachment") is None else str(int(row.get("attachment"))),
        ]
        probe_lines.append(u"|".join(fields))
    for row in contours:
        fields = [
            "C",
            row.get("handle") or "",
            row.get("etype") or "",
            row.get("layer") or "",
            str(int(row.get("color") or 0)),
            str(int(row.get("flags") or 0)),
            "" if row.get("area") is None else repr(float(row.get("area"))),
            "" if row.get("length") is None else repr(float(row.get("length"))),
            "" if row.get("radius") is None else repr(float(row.get("radius"))),
            "" if row.get("p10") is None else (repr(float(row["p10"][0])) + "," + repr(float(row["p10"][1]))),
            "" if row.get("ll") is None else (repr(float(row["ll"][0])) + "," + repr(float(row["ll"][1]))),
            "" if row.get("ur") is None else (repr(float(row["ur"][0])) + "," + repr(float(row["ur"][1]))),
            str(int(row.get("effective_color") if row.get("effective_color") is not None else row.get("color") or 0)),
        ]
        probe_lines.append(u"|".join(fields))
    for row in blocks:
        def ps(value):
            return "" if value is None else (repr(float(value[0])) + "," + repr(float(value[1])))
        fields = [
            "B",
            row.get("handle") or "",
            row.get("etype") or "",
            row.get("layer") or "",
            str(int(row.get("color") or 0)),
            ps(row.get("insert")),
            ps(row.get("ll")),
            ps(row.get("ur")),
            str(int(row.get("effective_color") if row.get("effective_color") is not None else row.get("color") or 0)),
        ]
        probe_lines.append(u"|".join(fields))
    probe_lines.append(u"#DONE")
    with io.open(os.path.join(FIXTURE_DIR, "probe_sample.txt"), "wb") as stream:
        stream.write((u"\r\n".join(probe_lines) + u"\r\n").encode("mbcs", "replace"))

    contour_bulges = {}
    for row in contours:
        contour_bulges[row.get("handle")] = row.get("bulges") or []
    vertex_lines = []
    for handle in vertices_map:
        points = vertices_map.get(handle) or []
        if not points:
            continue
        values = ";".join(
            repr(float(coord)) for point in points for coord in point)
        bulges = contour_bulges.get(handle, [])
        bulge_text = ";".join(repr(float(v)) for v in bulges)
        vertex_lines.append(u"|".join(["V", handle or "", values, bulge_text]))
    with io.open(os.path.join(FIXTURE_DIR, "vertices_sample.txt"), "wb") as stream:
        stream.write((u"\r\n".join(vertex_lines) + u"\r\n").encode("mbcs", "replace"))

    print("PREPARE: texts=%d contours=%d groups=%d label_cases=%d" % (
        len(text_lines), len(contour_lines), len(group_lines), len(label_lines)))


def load_fixture_lines(name):
    path = os.path.join(FIXTURE_DIR, name)
    with io.open(path, "r", encoding="utf-8") as stream:
        return [line.rstrip(u"\r\n") for line in stream if line.rstrip(u"\r\n") != u""]


def load_cs_lines(name):
    path = os.path.join(OUT_DIR, name)
    with io.open(path, "r", encoding="utf-8") as stream:
        return [line.rstrip(u"\r\n") for line in stream if line.rstrip(u"\r\n") != u""]


def approx(a, b, tol=1.0e-6):
    if a is None or b is None:
        return a is None and b is None
    if math.isnan(a) or math.isnan(b):
        return math.isnan(a) and math.isnan(b)
    if math.isinf(a) or math.isinf(b):
        return a == b
    return abs(a - b) <= tol


def point_approx(a, b, tol=1.0e-6):
    if a is None or b is None:
        return a is None and b is None
    return approx(a[0], b[0], tol) and approx(a[1], b[1], tol)


def box_approx(a, b, tol=1.0e-6):
    if a is None or b is None:
        return a is None and b is None
    return all(approx(a[i], b[i], tol) for i in range(4))


def points_equal(a, b, tol=1.0e-6):
    if len(a) != len(b):
        return False
    for i in range(len(a)):
        if not point_approx(a[i], b[i], tol):
            return False
    return True


def parse_points(text):
    if text == "N" or text == "":
        return []
    result = []
    for item in text.split(";"):
        parts = item.split(",")
        result.append((float(parts[0]), float(parts[1])))
    return result


def parse_match_sig(text):
    if text == "N":
        return None
    entries = []
    if text == "":
        return entries
    for item in text.split(";"):
        parts = item.split("|")
        entries.append((parts[0], float(parts[1]), float(parts[2]), parts[3] == "1", unb64(parts[4])))
    return entries


def match_sig_v2(matches):
    entries = []
    for match in matches:
        dev = match["deviation"]
        entries.append((
            "%s>%s" % (match["member"].get("handle"), match.get("copy_handle")),
            float(dev["score"]),
            float(dev["max_deviation"]),
            bool(dev["deformed"]),
            dev.get("detail") or "",
        ))
    return entries


def match_equal(cs_text, v2_matches):
    cs_entries = parse_match_sig(cs_text)
    v2_entries = match_sig_v2(v2_matches)
    if cs_entries is None or len(cs_entries) != len(v2_entries):
        return False
    for cs, v2 in zip(cs_entries, v2_entries):
        if cs[0] != v2[0] or cs[3] != v2[3] or cs[4] != v2[4]:
            return False
        if not approx(cs[1], v2[1], 1.0e-9) or not approx(cs[2], v2[2], 1.0e-9):
            return False
    return True


def fmt_match_sig(matches):
    entries = []
    for match in matches:
        dev = match["deviation"]
        entries.append("%s>%s|%s|%s|%s|%s" % (
            match["member"].get("handle"),
            match.get("copy_handle") if False else match.get("copy_handle"),
            "",
            "",
            "",
            "",
        ))
    return entries


class Report(object):
    def __init__(self):
        self.total = 0
        self.failed = 0
        self.lines = []
        self.section = {}

    def check(self, category, label, ok, detail):
        self.total += 1
        if category not in self.section:
            self.section[category] = [0, 0]
        self.section[category][0] += 1
        if not ok:
            self.failed += 1
            self.section[category][1] += 1
        status = "PASS" if ok else "FAIL"
        line = "%s [%s] %s :: %s" % (status, category, label, detail)
        self.lines.append(line)
        return ok

    def write(self, path):
        write_lines(path, self.lines)


def verify():
    ensure_dir(OUT_DIR)
    report = Report()
    texts = []
    for line in load_fixture_lines("texts.tsv"):
        f = line.split(u"\t")
        texts.append(parse_text_row(f))

    cs_texts = {}
    for line in load_cs_lines("out_texts.tsv"):
        f = line.split(u"\t")
        cs_texts[int(f[0])] = f
    for idx, row in enumerate(texts):
        f = cs_texts[idx]
        anchor = unpoint(f[1])
        visual = unbox(f[2])
        v2_bbox = v2_lp.bbox_of(row)
        v2_anchor = v2_lp._text_anchor(row)
        v2_visual = v2_lp._text_visual_bbox(row)
        v2_label = v2_lp.row_label(row)
        v2_color = v2_lp.effective_color(row)
        ok = (point_approx(anchor, v2_anchor) and
              box_approx(visual, v2_visual) and
              box_approx(unbox(f[3]), v2_bbox) and
              unb64(f[4]) == v2_label and
              int(f[5]) == v2_color)
        detail = "handle=%s etype=%s anchor=%s v2_anchor=%s" % (
            row["handle"], row["etype"], f[1], point(v2_anchor))
        report.check("text_anchor", "text[%d]" % idx, ok, detail)
    print("INFO: text_anchor checked %d | wide MText 1FB300 idx=%d | normal Text 23A idx=%d" % (
        len(texts),
        next((i for i, r in enumerate(texts) if r["handle"] == "1FB300"), -1),
        next((i for i, r in enumerate(texts) if r["handle"] == "23A"), -1)))
    normal_rows = [parse_text_row(line.split(u"\t"))
                   for line in load_fixture_lines("normal_texts.tsv")]
    if normal_rows:
        cs_normal = {}
        for line in load_cs_lines("out_normal_texts.tsv"):
            f = line.split(u"\t")
            cs_normal[int(f[0])] = f
        for idx, row in enumerate(normal_rows):
            f = cs_normal[idx]
            anchor = unpoint(f[1])
            visual = unbox(f[2])
            v2_anchor = v2_lp._text_anchor(row)
            v2_visual = v2_lp._text_visual_bbox(row)
            ok = (point_approx(anchor, v2_anchor) and
                  box_approx(visual, v2_visual))
            detail = "handle=%s etype=%s anchor=%s v2_anchor=%s" % (
                row["handle"], row["etype"], f[1], point(v2_anchor))
            report.check("text_anchor", "normal_text[%d]" % idx, ok, detail)
        print("INFO: normal text sample checked %d (handle=23A anchor=%s)" % (
            len(normal_rows), point(v2_lp._text_anchor(normal_rows[0]))))

    contours = []
    vertices = {}
    contour_points = {}
    for line in load_fixture_lines("contours.tsv"):
        f = line.split(u"\t")
        row = {
            "handle": unb64(f[1]),
            "etype": unb64(f[2]),
            "layer": unb64(f[3]),
            "color": int(f[4]),
            "effective_color": int(f[5]),
            "flags": int(f[6]),
            "closed": f[7] == "1",
            "area": unum(f[8]),
            "length": unum(f[9]),
            "radius": unum(f[10]),
            "p10": unpoint(f[11]),
            "ll": unpoint(f[12]),
            "ur": unpoint(f[13]),
            "bulges": unfloat_list(f[14]),
        }
        points = unpoint_list(f[15])
        contours.append(row)
        vertices[row["handle"]] = points
        contour_points[row["handle"]] = points

    cs_contours = {}
    for line in load_cs_lines("out_contours.tsv"):
        f = line.split(u"\t")
        cs_contours[int(f[0])] = f
    for idx, row in enumerate(contours):
        f = cs_contours[idx]
        cs_points = parse_points(f[1])
        cs_raw = parse_points(f[2])
        v2_points = v2_sg._member_points(row, vertices, max_sag=0.1)
        v2_raw = v2_sg.raw_member_points(row, vertices)
        v2_center = v2_sg.member_geometry_center(row, vertices)
        v2_mar = v2_sg.minimum_area_rectangle(v2_points)
        ok = (points_equal(cs_points, v2_points) and
              points_equal(cs_raw, v2_raw) and
              point_approx(unpoint(f[3]), v2_center) and
              approx(float(f[4]), v2_mar[0]) and
              approx(float(f[5]), v2_mar[1]) and
              approx(float(f[6]), v2_mar[2]))
        detail = "handle=%s points=%d mar=(%.12f, %.6f, %.6f) v2_mar=(%.12f, %.6f, %.6f)" % (
            row["handle"], len(v2_points), float(f[4]), float(f[5]), float(f[6]),
            v2_mar[0], v2_mar[1], v2_mar[2])
        report.check("member_points_mar", "contour[%d]" % idx, ok, detail)

    # shape_contains matrix
    cs_shape = {}
    for line in load_cs_lines("out_shape_contains.tsv"):
        f = line.split(u"\t")
        cs_shape[(int(f[0]), int(f[1]))] = f[2] == "1"
    for i in range(len(contours)):
        for j in range(len(contours)):
            cs = cs_shape.get((i, j))
            v2 = v2_sg.shape_contains(contours[i], contours[j], vertices)
            ok = (cs == v2)
            report.check("shape_contains", "pair[%d,%d]" % (i, j), ok,
                         "outer=%s inner=%s cs=%s v2=%s" % (
                             contours[i]["handle"], contours[j]["handle"], cs, v2))

    # min_vertex_distance
    cs_mind = {}
    for line in load_cs_lines("out_min_dist.tsv"):
        f = line.split(u"\t")
        cs_mind[(int(f[0]), int(f[1]))] = float(f[2])
    for i in range(len(contours)):
        for j in range(i + 1, len(contours)):
            cs = cs_mind.get((i, j))
            v2 = v2_sg.min_vertex_distance(contours[i], contours[j], vertices)
            ok = (cs is not None and (approx(cs, v2, 1.0e-6) or (math.isinf(cs) and math.isinf(v2))))
            report.check("min_vertex_distance", "pair[%d,%d]" % (i, j), ok,
                         "cs=%s v2=%s" % (cs, v2))

    # geometry_deviation
    cs_dev = {}
    for line in load_cs_lines("out_geom_dev.tsv"):
        f = line.split(u"\t")
        cs_dev[(int(f[0]), int(f[1]), f[2])] = f
    for (i, j, mode), f in cs_dev.items():
        source = contours[i]
        aligned = contours[j]
        if mode == "raw":
            sp = v2_sg.raw_member_points(source, vertices)
            ap = v2_sg.raw_member_points(aligned, vertices)
        else:
            sp = v2_sg._member_points(source, vertices)
            ap = v2_sg._member_points(aligned, vertices)
        v2 = v2_dr.geometry_deviation(source, aligned, sp, ap)
        cs_deformed = f[3] == "1"
        cs_score = float(f[4])
        cs_maxdev = float(f[5])
        cs_detail = base64.b64decode(f[6][1:].encode("ascii")).decode("utf-8")
        ok = (cs_deformed == bool(v2["deformed"]) and
              approx(cs_score, float(v2["score"]), 1.0e-7) and
              approx(cs_maxdev, float(v2["max_deviation"]), 1.0e-7) and
              cs_detail == v2["detail"])
        report.check("geometry_deviation", "%d,%d,%s" % (i, j, mode), ok,
                     "cs_score=%.9g v2_score=%.9g cs_detail=%r" % (
                         cs_score, float(v2["score"]), cs_detail[:80]))

    # rotated bbox per contour
    cs_rot = {}
    for line in load_cs_lines("out_rot_bbox.tsv"):
        f = line.split(u"\t")
        cs_rot[(int(f[0]), int(f[1]))] = unbox(f[2])
    angles = [0.0, 0.37, math.pi / 2.0]
    for i, row in enumerate(contours):
        b = v2_lp.bbox_of(row)
        if not b:
            continue
        pivot = v2_lp.bbox_center(b)
        for ai, angle in enumerate(angles):
            cs = cs_rot.get((i, ai))
            v2 = v2_dr.rotated_bbox([row], vertices, pivot, angle)
            ok = box_approx(cs, v2)
            report.check("rotated_bbox", "contour[%d] angle[%d]" % (i, ai), ok,
                         "cs=%s v2=%s" % (box(cs), box(v2)))

    # vertical / left per contour
    cs_crot = {}
    for line in load_cs_lines("out_contour_rot.tsv"):
        f = line.split(u"\t")
        cs_crot[int(f[0])] = f
    for i, row in enumerate(contours):
        f = cs_crot[i]
        v2_v = v2_dr.vertical_rotation([row], vertices)
        v2_l = v2_dr.left_facing_rotation([row], vertices)
        ok = (approx(unum(f[1]), v2_v[0]) and
              approx(unum(f[2]), v2_v[1]) and
              approx(unum(f[3]), v2_l[0]) and
              approx(unum(f[4]), v2_l[1]) and
              approx(unum(f[5]), v2_l[2]))
        report.check("vertical_left_contour", "contour[%d]" % i, ok,
                     "handle=%s v=(%.12f,%s) left=(%.12f,%s,%s)" % (
                         row["handle"], float(f[1]), f[2], float(f[3]), f[4], f[5]))

    # labels
    cs_labels = {}
    for line in load_cs_lines("out_labels.tsv"):
        f = line.split(u"\t")
        cs_labels[f[0]] = f
    label_cases = []
    for line in load_fixture_lines("label_cases.tsv"):
        f = line.split(u"\t")
        raw = unb64(f[1])
        label_text = unb64(f[2])
        features = unb64(f[3])
        units = unb64(f[4])
        max_qty = None if f[5] == "N" else int(f[5])
        label_cases.append((f[0], raw, label_text, features, units, max_qty))
        cs = cs_labels[f[0]]
        cs_clean = unb64(cs[1])
        cs_extract = unb64(cs[2])
        cs_qty = int(cs[3])
        cs_sig = unb64(cs[4])
        cs_text = unb64(cs[5])
        v2_clean = v2_lp.clean_label(raw)
        v2_extract = v2_lp.extract_label(raw, features)
        v2_qty = v2_lp.parse_label_quantity(label_text, max_quantity=max_qty, units=units)
        v2_nat = v2_dr.natural_label_key(label_text)
        v2_sig = token_sig(v2_nat[0])
        ok = (cs_clean == v2_clean and cs_extract == v2_extract and
              cs_qty == v2_qty and cs_sig == v2_sig and cs_text == v2_nat[1])
        report.check("labels_natural", f[0], ok,
                     "raw=%r clean=%r extract=%r qty=%d sig=%s text=%r" % (
                         raw, cs_clean, cs_extract, cs_qty, cs_sig, cs_text))

    # robust cases
    cs_robust = {}
    for line in load_cs_lines("out_robust.tsv"):
        f = line.split(u"\t")
        cs_robust[f[0]] = unbox(f[1])
    for line in load_fixture_lines("robust_cases.tsv"):
        f = line.split(u"\t")
        case_id = f[0]
        count = int(f[1])
        boxes = []
        for b in f[2:2 + count]:
            boxes.append(unbox(b))
        v2 = v2_lp.robust_anchor_box(boxes)
        cs = cs_robust.get(case_id)
        ok = box_approx(cs, v2)
        report.check("robust_anchor_box", case_id, ok,
                     "cs=%s v2=%s" % (box(cs), box(v2)))

    # groups
    groups = []
    for line in load_fixture_lines("groups.tsv"):
        f = line.split(u"\t")
        gi = int(f[0])
        text_idx = int(f[1])
        member_indices = [int(v) for v in f[2].split(",") if v != ""]
        groups.append({
            "idx": gi,
            "text": texts[text_idx],
            "members": [contours[mi] for mi in member_indices],
            "rot_point": unpoint(f[3]),
            "rot_angle": unum(f[4]),
            "shape_dx": unum(f[5]),
            "shape_dy": unum(f[6]),
            "item_width": unum(f[7]),
            "item_height": unum(f[8]),
        })
    cs_groups = {}
    for line in load_cs_lines("out_groups.tsv"):
        f = line.split(u"\t")
        cs_groups[int(f[0])] = f
    for group in groups:
        f = cs_groups[group["idx"]]
        members = group["members"]
        text = group["text"]
        v2_group = {"members": members, "text": text}
        v2_bbox = v2_lp.bbox_union([v2_lp.bbox_of(m) for m in members])
        v2_anchor_boxes = v2_lp._group_anchor_boxes([v2_group])
        v2_robust = v2_lp.robust_anchor_box(v2_anchor_boxes)
        v2_points = v2_dr.component_points(members, vertices)
        v2_mar = v2_sg.minimum_area_rectangle(v2_points)
        v2_v = v2_dr.vertical_rotation(members, vertices)
        v2_l = v2_dr.left_facing_rotation(members, vertices)
        if v2_bbox:
            pivot = v2_lp.bbox_center(v2_bbox)
            v2_rot = v2_dr.rotated_bbox(members, vertices, pivot, 0.37)
        else:
            v2_rot = None
        v2_components = v2_dr.split_group_components(v2_group, vertices)
        v2_split_sig = ";".join(
            ",".join(m.get("handle") for m in comp["members"]) + "^" + box(comp["bbox"])
            for comp in v2_components)

        def make_item(w, h, rot_point, rot_angle, sdx, sdy, copies):
            return {
                "members": members,
                "copy_handles": copies,
                "rotation_point": rot_point,
                "rotation_angle": rot_angle,
                "shape_dx": sdx,
                "shape_dy": sdy,
                "width": w,
                "height": h,
            }

        handles = [m.get("handle") for m in members]
        rev_handles = list(reversed(handles))
        bbox_w = (v2_bbox[2] - v2_bbox[0]) if v2_bbox else 0.0
        bbox_h = (v2_bbox[3] - v2_bbox[1]) if v2_bbox else 0.0
        contours_by_handle = dict((c.get("handle"), c) for c in contours)
        item_identity = make_item(bbox_w, bbox_h, None, 0.0, 0.0, 0.0, rev_handles)
        item_layout = make_item(
            group["item_width"], group["item_height"],
            group["rot_point"], group["rot_angle"],
            group["shape_dx"], group["shape_dy"], rev_handles)
        v2_identity = v2_dr.match_copy_handles(item_identity, contours_by_handle, vertices)
        v2_layout = v2_dr.match_copy_handles(item_layout, contours_by_handle, vertices)
        if len(members) >= 2:
            item_greedy = make_item(
                bbox_w, bbox_h, None, 0.0, 0.0, 0.0, [handles[-1]])
            v2_greedy = v2_dr.match_copy_handles(item_greedy, contours_by_handle, vertices)
        else:
            v2_greedy = None

        ok = (box_approx(unbox(f[1]), v2_bbox) and
              box_approx(unbox(f[2]), v2_robust) and
              approx(unum(f[3]), v2_mar[0]) and
              approx(unum(f[4]), v2_mar[1]) and
              approx(unum(f[5]), v2_mar[2]) and
              approx(unum(f[6]), v2_v[0]) and
              approx(unum(f[7]), v2_v[1]) and
              approx(unum(f[8]), v2_l[0]) and
              approx(unum(f[9]), v2_l[1]) and
              approx(unum(f[10]), v2_l[2]) and
              box_approx(unbox(f[11]), v2_rot) and
              f[12] == v2_split_sig and
              match_equal(f[13], v2_identity) and
              match_equal(f[14], v2_layout) and
              (v2_greedy is None and f[15] == "N" or
               (v2_greedy is not None and match_equal(f[15], v2_greedy))))
        report.check("groups", "group[%d] label=%s" % (
            group["idx"], text.get("label")), ok,
            "members=%s vertical=(%s,%s) left=(%s,%s,%s) split=%s" % (
                ",".join(handles), f[6], f[7], f[8], f[9], f[10], f[12]))

    # load_probe
    probe_path = os.path.join(FIXTURE_DIR, "probe_sample.txt")
    vertices_path = os.path.join(FIXTURE_DIR, "vertices_sample.txt")
    v2_texts, v2_contours, v2_blocks, v2_vertices, v2_errors = v2_lp.load_probe(
        probe_path, vertices_path, None)
    meta = load_cs_lines("out_probe_meta.tsv")[0].split(u"\t")
    ok_meta = (int(meta[1]) == len(v2_texts) and
               int(meta[2]) == len(v2_contours) and
               int(meta[3]) == len(v2_blocks) and
               int(meta[4]) == len(v2_vertices) and
               int(meta[5]) == len(v2_errors))
    report.check("load_probe", "meta", ok_meta,
                 "cs=%s v2=(%d,%d,%d,%d,%d)" % (
                     ",".join(meta[1:6]), len(v2_texts), len(v2_contours),
                     len(v2_blocks), len(v2_vertices), len(v2_errors)))
    cs_ptexts = {}
    for line in load_cs_lines("out_probe_texts.tsv"):
        f = line.split(u"\t")
        cs_ptexts[int(f[0])] = f
    for idx, row in enumerate(v2_texts):
        f = cs_ptexts.get(idx)
        ok = f is not None and (
            unb64(f[1]) == row.get("handle") and
            unb64(f[2]) == row.get("etype") and
            unb64(f[3]) == row.get("layer") and
            int(f[4]) == int(row.get("color") or 0) and
            int(f[5]) == int(row.get("effective_color") or 0) and
            unb64(f[6]) == row.get("raw") and
            unb64(f[7]) == row.get("label") and
            point_approx(unpoint(f[8]), row.get("insert")) and
            point_approx(unpoint(f[9]), row.get("raw_insert")) and
            point_approx(unpoint(f[10]), row.get("align_point")) and
            point_approx(unpoint(f[11]), row.get("dir_vec")) and
            approx(unum(f[12]), row.get("rotation")) and
            approx(unum(f[13]), row.get("height")) and
            approx(unum(f[14]), row.get("width")) and
            approx(unum(f[15]), row.get("actual_width")) and
            approx(unum(f[16]), row.get("actual_height")) and
            (None if f[17] == "N" else int(f[17])) == row.get("attachment") and
            point_approx(unpoint(f[18]), row.get("ll")) and
            point_approx(unpoint(f[19]), row.get("ur"))
        )
        report.check("load_probe", "text[%d]" % idx, ok,
                     "handle=%s label=%s anchor=%s" % (
                         row.get("handle"), row.get("label"), point(row.get("insert"))))
    cs_pcontours = {}
    for line in load_cs_lines("out_probe_contours.tsv"):
        f = line.split(u"\t")
        cs_pcontours[int(f[0])] = f
    for idx, row in enumerate(v2_contours):
        f = cs_pcontours.get(idx)
        ok = f is not None and (
            unb64(f[1]) == row.get("handle") and
            unb64(f[2]) == row.get("etype") and
            unb64(f[3]) == row.get("layer") and
            int(f[4]) == int(row.get("color") or 0) and
            int(f[5]) == int(row.get("effective_color") or 0) and
            int(f[6]) == int(row.get("flags") or 0) and
            (f[7] == "1") == bool(row.get("closed")) and
            approx(unum(f[8]), row.get("area")) and
            approx(unum(f[9]), row.get("length")) and
            approx(unum(f[10]), row.get("radius")) and
            point_approx(unpoint(f[11]), row.get("p10")) and
            point_approx(unpoint(f[12]), row.get("ll")) and
            point_approx(unpoint(f[13]), row.get("ur")) and
            unfloat_list(f[14]) == (row.get("bulges") or [])
        )
        report.check("load_probe", "contour[%d]" % idx, ok,
                     "handle=%s etype=%s bulges=%s" % (
                         row.get("handle"), row.get("etype"), row.get("bulges")))
    cs_pblocks = {}
    for line in load_cs_lines("out_probe_blocks.tsv"):
        f = line.split(u"\t")
        cs_pblocks[int(f[0])] = f
    for idx, row in enumerate(v2_blocks):
        f = cs_pblocks.get(idx)
        ok = f is not None and (
            unb64(f[1]) == row.get("handle") and
            unb64(f[2]) == row.get("etype") and
            unb64(f[3]) == row.get("layer") and
            int(f[4]) == int(row.get("color") or 0) and
            int(f[5]) == int(row.get("effective_color") or 0) and
            point_approx(unpoint(f[6]), row.get("insert")) and
            point_approx(unpoint(f[7]), row.get("ll")) and
            point_approx(unpoint(f[8]), row.get("ur"))
        )
        report.check("load_probe", "block[%d]" % idx, ok,
                     "handle=%s" % row.get("handle"))
    cs_pverts = {}
    for line in load_cs_lines("out_probe_vertices.tsv"):
        f = line.split(u"\t")
        cs_pverts[unb64(f[0])] = parse_points(f[1])
    ok_verts = set(cs_pverts.keys()) == set(v2_vertices.keys())
    if ok_verts:
        for handle in v2_vertices:
            if not points_equal(cs_pverts[handle], v2_vertices[handle]):
                ok_verts = False
                break
    report.check("load_probe", "vertices", ok_verts,
                 "cs_handles=%d v2_handles=%d" % (len(cs_pverts), len(v2_vertices)))

    # Summaries and focused sample output.
    report.write(os.path.join(HERE, "compare_report.txt"))
    print("SUMMARY: total=%d failed=%d" % (report.total, report.failed))
    for category in sorted(report.section.keys()):
        total, failed = report.section[category]
        print("  %-24s checked=%d failed=%d" % (category, total, failed))
    if report.failed:
        shown = 0
        for line in report.lines:
            if line.startswith("FAIL"):
                print(line)
                shown += 1
                if shown >= 80:
                    break
        return 1

    print("FOCUSED SAMPLES (from compare_report.txt):")
    shown = 0
    for line in report.lines:
        if ("text[0]" in line or "text[1]" in line or
                "[text_anchor]" in line and ("1FB300" in line or "23A" in line)):
            print(line)
            shown += 1
    for line in report.lines:
        if "[labels_natural] E" in line or "[labels_natural] G0 " in line:
            print(line)
    for line in report.lines:
        if "[robust_anchor_box]" in line:
            print(line)
    for line in report.lines:
        if "[groups]" in line:
            print(line)
    return 0


def find_csc_exe():
    candidates = [
        r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe",
    ]
    windir = os.environ.get("WINDIR") or os.environ.get("SystemRoot")
    if windir:
        candidates.append(
            os.path.join(windir, "Microsoft.NET", "Framework", "v2.0.50727", "csc.exe"))
    for path in candidates:
        if os.path.isfile(path):
            return path
    return None


def collect_cs_sources():
    sources = []
    for rel_dir in (os.path.join("src", "Contracts"),
                    os.path.join("src", "Core", "Align")):
        full_dir = os.path.join(PURECS_ROOT, rel_dir)
        if not os.path.isdir(full_dir):
            raise RuntimeError("Missing C# source directory: %s" % full_dir)
        for name in sorted(os.listdir(full_dir)):
            if name.lower().endswith(".cs"):
                sources.append(os.path.join(full_dir, name))
    mini_json = os.path.join(PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs")
    test_cs = os.path.join(HERE, "AlignPart1Tests.cs")
    for required in (mini_json, test_cs):
        if not os.path.isfile(required):
            raise RuntimeError("Missing C# source file: %s" % required)
    sources.append(mini_json)
    sources.append(test_cs)
    return sources


def clear_out_files():
    ensure_dir(OUT_DIR)
    for name in os.listdir(OUT_DIR):
        if name.startswith("out_") and name.endswith(".tsv"):
            os.remove(os.path.join(OUT_DIR, name))


def run_all():
    build_fixtures()
    csc_exe = find_csc_exe()
    if not csc_exe:
        print("FAIL: .NET 2.0 csc.exe not found")
        return 1
    sources = collect_cs_sources()
    temp_exe = os.path.join(HERE, "_tmp_AlignPart1Tests.exe")
    try:
        clear_out_files()
        cmd = [
            csc_exe,
            "/nologo",
            "/platform:x86",
            "/warn:4",
            "/warnaserror-",
            "/codepage:65001",
            "/r:System.dll",
            "/r:System.Drawing.dll",
            "/out:" + temp_exe,
        ] + sources
        print("COMPILE: %s (%d sources)" % (csc_exe, len(sources)))
        rc_compile = subprocess.call(cmd, cwd=HERE)
        if rc_compile != 0:
            print("FAIL: csc compile failed (exit %d)" % rc_compile)
            return rc_compile
        if not os.path.isfile(temp_exe):
            print("FAIL: compiled exe missing: %s" % temp_exe)
            return 1
        print("RUN: %s" % temp_exe)
        rc_run = subprocess.call([temp_exe], cwd=HERE)
        if rc_run != 0:
            print("FAIL: AlignPart1Tests failed (exit %d)" % rc_run)
            return rc_run
        return verify()
    finally:
        if os.path.isfile(temp_exe):
            try:
                os.remove(temp_exe)
            except OSError as exc:
                print("WARN: failed to remove temp exe %s: %r" % (temp_exe, exc))


if __name__ == "__main__":
    mode = sys.argv[1] if len(sys.argv) > 1 else "all"
    if mode == "all":
        sys.exit(run_all())
    elif mode == "prepare":
        build_fixtures()
    elif mode == "verify":
        sys.exit(verify())
    else:
        print("usage: compare_v2.py [all|prepare|verify]")
        sys.exit(2)
