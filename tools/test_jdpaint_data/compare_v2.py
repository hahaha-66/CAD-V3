# -*- coding: utf-8 -*-
"""Compile PureCS src/Jdpaint data/library layer and compare 1:1 against V2 Python.

Python 3.4.4 compatible. Zero UI / AutoCAD / JDPaint launch.
"""
import io
import json
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
V2_ROOT = os.path.join(
    os.path.dirname(PURECS_ROOT),
    u"CAD\u63d2\u4ef6_V1.7.16_T3\u4ea4\u63a5\u72ec\u7acb\u7248",
)
CSC_EXE = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"

sys.path.insert(0, os.path.join(V2_ROOT, "src"))
from jdpaint_samecolor import parameters as v2_params
from jdpaint_samecolor import tool_library as v2_tl
from jdpaint_samecolor import scheme_store as v2_ss
from jdpaint_samecolor import method_library as v2_ml


def _call_or_err(fn):
    try:
        return {"ok": True, "value": fn()}
    except Exception as exc:
        return {"ok": False, "error": u"%s" % exc}


def _pack_fixed_gbk(text, size):
    buf = bytearray(size)
    raw = text.encode("gbk")
    if len(raw) >= size:
        raw = raw[:size - 1]
    buf[:len(raw)] = raw
    return bytes(buf)


def _build_tool_record(name, vals):
    # First tool ends at TOOL_RECORD_SIZE (0x198); last tool may end at TOOL_DATA_SIZE (0x80)
    rec = bytearray(v2_tl.TOOL_RECORD_SIZE)
    nb = name.encode("gbk")
    rec[:len(nb)] = nb
    for key, off in v2_tl.TOOL_DOUBLE_FIELDS:
        struct.pack_into("<d", rec, off, float(vals.get(key, 0.0)))
    return bytes(rec)


def _build_tool_lib(groups, trim_last_tool=False):
    header = bytearray(v2_tl.FIRST_GROUP_OFFSET)
    header[:len(v2_tl.MAGIC)] = v2_tl.MAGIC
    struct.pack_into("<I", header, v2_tl.GROUP_COUNT_OFFSET, len(groups))
    parts = [bytes(header)]
    for g_idx, (gname, gdesc, tools) in enumerate(groups):
        if not tools:
            ghdr = bytearray(0x240 - v2_tl.TOOL_RECORD_SIZE)
            gb = gname.encode("gbk")
            ghdr[:len(gb)] = gb
            db = gdesc.encode("gbk")
            ghdr[v2_tl.GROUP_DESCRIPTION_OFFSET:v2_tl.GROUP_DESCRIPTION_OFFSET + len(db)] = db
            struct.pack_into("<I", ghdr, v2_tl.GROUP_TOOL_COUNT_OFFSET, 0)
            parts.append(bytes(ghdr))
            continue
        ghdr = bytearray(v2_tl.FIRST_TOOL_OFFSET)
        gb = gname.encode("gbk")
        ghdr[:len(gb)] = gb
        db = gdesc.encode("gbk")
        ghdr[v2_tl.GROUP_DESCRIPTION_OFFSET:v2_tl.GROUP_DESCRIPTION_OFFSET + len(db)] = db
        struct.pack_into("<I", ghdr, v2_tl.GROUP_TOOL_COUNT_OFFSET, len(tools))
        parts.append(bytes(ghdr))
        for t_idx, (tname, vals) in enumerate(tools):
            trec = _build_tool_record(tname, vals)
            if t_idx == len(tools) - 1:
                if trim_last_tool and g_idx == len(groups) - 1:
                    trec = trec[:v2_tl.TOOL_DATA_SIZE]
                else:
                    # Real WizardToolLib.tst stride to next group is 0x240 + (tool_count - 1) * 0x198
                    trec = trec[:(0x240 - v2_tl.FIRST_TOOL_OFFSET)]
            parts.append(trec)
    return b"".join(parts)


def _make_method_rec(**kw):
    rec = bytearray(v2_ml.MTH_METHOD_SIZE)
    cat = kw.get("cat", u"轮廓切割: 边界斜切路径").encode("gbk")
    rec[60:60 + len(cat)] = cat
    tool = kw.get("tool", u"[平底]JD-4.00").encode("gbk")
    rec[160:160 + len(tool)] = tool
    struct.pack_into("<d", rec, 232, kw.get("shank", 20.0))
    struct.pack_into("<d", rec, 240, kw.get("cut_d", 4.0))
    struct.pack_into("<d", rec, 248, kw.get("tip_d", 0.0))
    struct.pack_into("<d", rec, 256, kw.get("taper_a", 0.0))
    struct.pack_into("<d", rec, 264, kw.get("corner_r", 0.0))
    struct.pack_into("<d", rec, 312, kw.get("surface_height", 0.02))
    struct.pack_into("<d", rec, 320, kw.get("depth", 25.02))
    struct.pack_into("<d", rec, 336, kw.get("allowance", 0.25))
    struct.pack_into("<d", rec, 352, kw.get("side_angle", 15.0))
    struct.pack_into("<i", rec, 460, kw.get("spindle", 16000))
    struct.pack_into("<d", rec, 464, kw.get("feed", 6.0))
    struct.pack_into("<d", rec, 544, kw.get("spacing_fb", 0.0))
    struct.pack_into("<d", rec, 560, kw.get("precision", 0.01))
    struct.pack_into("<i", rec, 576, kw.get("approx", 1))
    struct.pack_into("<i", rec, 632, kw.get("mill_dir", 0))
    struct.pack_into("<i", rec, 640, kw.get("layer_order", 0))
    struct.pack_into("<d", rec, 744, kw.get("cut_depth", 25.0))
    struct.pack_into("<d", rec, 784, kw.get("slot_depth", 1.5))
    struct.pack_into("<i", rec, 808, kw.get("approach_style", 3))
    struct.pack_into("<d", rec, 816, kw.get("line_len", 2.0))
    struct.pack_into("<d", rec, 824, kw.get("arc_rad", 3.0))
    struct.pack_into("<d", rec, 832, kw.get("arc_ang", 90.0))
    struct.pack_into("<i", rec, 840, kw.get("approach_pos", 3))
    struct.pack_into("<i", rec, 872, kw.get("approach_fail", 2))
    struct.pack_into("<d", rec, 912, kw.get("ramp_angle", 28.0))
    struct.pack_into("<d", rec, 976, kw.get("path_spacing", 0.35))
    struct.pack_into("<i", rec, 1080, kw.get("method_type", 3))
    struct.pack_into("<i", rec, 1088, kw.get("contour_flags", 0))
    struct.pack_into("<i", rec, 1092, kw.get("radius_comp", 0))
    struct.pack_into("<d", rec, 1096, kw.get("comp_value", 0.0))
    struct.pack_into("<d", rec, 1136, kw.get("surf_ang", 0.0))
    return bytes(rec)


def _pack_mth(groups):
    head = bytearray(v2_ml.MTH_DATA_START)
    head[:len(v2_ml.MAGIC)] = v2_ml.MAGIC
    struct.pack_into("<i", head, 188, len(groups))
    parts = [bytes(head)]
    for gname, methods in groups:
        ghdr = bytearray(v2_ml.MTH_GROUP_SIZE)
        gb = gname.encode("gbk", "ignore")[:59]
        ghdr[:len(gb)] = gb
        struct.pack_into("<i", ghdr, 160, len(methods))
        parts.append(bytes(ghdr))
        for mname, mrec in methods:
            buf = bytearray(mrec)
            mb = mname.encode("gbk", "ignore")[:59]
            buf[:len(mb)] = mb
            buf[len(mb)] = 0
            parts.append(bytes(buf))
    parts.append(b"\x00" * 260)
    return b"".join(parts)


def _write_bytes(path, data):
    with open(path, "wb") as fh:
        fh.write(data)


def _create_fixtures(fixture_dir):
    # Good ToolLib.tst: empty group + flat tools + taper tool
    good_tst = _build_tool_lib([
        (u"空组", u"无刀具说明", []),
        (u"平底刀", u"常用平底", [
            (u"[平底]JD-4.00", {
                "shank_diameter": 6.0, "cutting_diameter": 4.0, "tip_diameter": 0.0,
                "taper_angle": 0.0, "corner_radius": 0.0,
                "default_spindle_speed": 16000.0, "default_feed_speed": 6.5,
            }),
            (u"[平底]JD-6.00", {
                "shank_diameter": 6.0, "cutting_diameter": 6.0, "tip_diameter": 0.0,
                "taper_angle": 0.0, "corner_radius": 0.0,
                "default_spindle_speed": 14000.0, "default_feed_speed": 8.0,
            }),
        ]),
        (u"锥度平底刀", u"斜切", [
            (u"[锥度平底]JD-15-0.4", {
                "shank_diameter": 4.0, "cutting_diameter": 4.0, "tip_diameter": 0.4,
                "taper_angle": 15.0, "corner_radius": 0.25,
                "default_spindle_speed": 18000.0, "default_feed_speed": 5.0,
            }),
        ]),
    ], trim_last_tool=False)
    _write_bytes(os.path.join(fixture_dir, "good_ToolLib.tst"), good_tst)

    # Bad ToolLib fixtures
    _write_bytes(os.path.join(fixture_dir, "bad_short.tst"), b"WizardTool")
    _write_bytes(os.path.join(fixture_dir, "bad_magic.tst"), b"X" * 200)
    _write_bytes(os.path.join(fixture_dir, "bad_groups_zero.tst"), _build_tool_lib([]))

    no_nul = bytearray(good_tst)
    no_nul[v2_tl.FIRST_GROUP_OFFSET:v2_tl.FIRST_GROUP_OFFSET + v2_tl.GROUP_NAME_LIMIT] = b"A" * v2_tl.GROUP_NAME_LIMIT
    _write_bytes(os.path.join(fixture_dir, "bad_no_nul.tst"), bytes(no_nul))

    bad_gbk = bytearray(good_tst)
    bad_gbk[v2_tl.FIRST_GROUP_OFFSET:v2_tl.FIRST_GROUP_OFFSET + 3] = b"\xff\xfe\x00"
    _write_bytes(os.path.join(fixture_dir, "bad_gbk.tst"), bytes(bad_gbk))

    bad_nan = _build_tool_lib([(u"平底刀", u"", [(u"T1", {"shank_diameter": float("nan")})])])
    _write_bytes(os.path.join(fixture_dir, "bad_nan.tst"), bad_nan)

    bad_dup_g = _build_tool_lib([
        (u"平底刀", u"", [(u"T1", {})]),
        (u"平底刀", u"", [(u"T2", {})]),
    ])
    _write_bytes(os.path.join(fixture_dir, "bad_dup_group.tst"), bad_dup_g)

    bad_dup_t = _build_tool_lib([(u"平底刀", u"", [(u"T1", {}), (u"T1", {})])])
    _write_bytes(os.path.join(fixture_dir, "bad_dup_tool.tst"), bad_dup_t)

    bad_all_empty = _build_tool_lib([(u"空组", u"", [])])
    _write_bytes(os.path.join(fixture_dir, "bad_all_empty.tst"), bad_all_empty)

    # Mixed V2 schemes.json with valid + corrupt + dup + non-string name
    mixed = {
        "version": 1,
        "schemes": [
            v2_params.default_scheme(u"方案甲").to_dict(),
            {"name": u"坏参数", "contour": "bad"},
            v2_params.default_scheme(u"方案甲").to_dict(),
            {"name": 12345, "contour": None},
        ],
    }
    with io.open(os.path.join(fixture_dir, "v2_mixed_schemes.json"), "w", encoding="utf-8") as fh:
        fh.write(json.dumps(mixed, ensure_ascii=False, indent=2, sort_keys=True))

    # Method.mth fixtures
    rec_ccw = _make_method_rec(
        approx=1, mill_dir=0, layer_order=0,
        surface_height=0.02, depth=25.02, allowance=0.25, side_angle=15.0,
        cut_depth=25.0, slot_depth=1.5, path_spacing=0.35, ramp_angle=28.0,
        approach_style=3, approach_pos=3, approach_fail=2,
        method_type=3, contour_flags=(0x01 | 0x10 | 0x20),
        radius_comp=0, comp_value=0.5,
    )
    rec_cw = _make_method_rec(
        approx=1, mill_dir=1, layer_order=1,
        approach_style=2, approach_pos=2, approach_fail=0,
        method_type=3, contour_flags=0, radius_comp=1, comp_value=0.0,
    )
    rec_noncontour = _make_method_rec(
        cat=u"轮廓加工", method_type=1, radius_comp=2, contour_flags=0x01, comp_value=1.2,
    )
    rec_surface = _make_method_rec(
        cat=u"曲面精加工: 精修曲面模型",
        tool=u"[锥度平底]JD-15-0.4",
        tip_d=0.4, taper_a=15.0, path_spacing=0.0, spacing_fb=0.18,
        surf_ang=45.0, method_type=5,
    )
    rec_no_dia = _make_method_rec(
        tool=u"[锥度平底]JD-15-0.4", shank=0.0, cut_d=0.0, tip_d=0.0, taper_a=0.0, corner_r=0.0,
    )
    sample_mth = _pack_mth([
        (u"路径模板", [
            (u"默认轮廓切割", rec_ccw),
            (u"逆铣模板", rec_ccw),
            (u"顺铣模板", rec_cw),
        ]),
        (u"独立组", [
            (u"非轮廓模板", rec_noncontour),
        ]),
        (u"双项组", [
            (u"曲面精加工模板", rec_surface),
            (u"无直径模板", rec_no_dia),
        ]),
    ])
    _write_bytes(os.path.join(fixture_dir, "sample.mth"), sample_mth)
    _write_bytes(os.path.join(fixture_dir, "bad.mth"), b"NOT_A_MTH_FILE" + b"\x00" * 2048)
    _write_bytes(os.path.join(fixture_dir, "empty.mth"), b"")

    # Zero-value mth (matches V2 AuditJDPaintTests.test_method_library_zero_values_and_calibration_cache)
    hdr = bytearray(192)
    hdr[:14] = b"WizardGraphLib"
    struct.pack_into("<i", hdr, 188, 1)
    grp_hdr = bytearray(168)
    gname = u"路径".encode("gbk")
    grp_hdr[:len(gname)] = gname
    struct.pack_into("<i", grp_hdr, 160, 1)
    rec_z = bytearray(1400)
    mname = u"零值模板".encode("gbk")
    rec_z[:len(mname)] = mname
    struct.pack_into("<d", rec_z, 280, 25.0)
    struct.pack_into("<d", rec_z, 320, 0.0)
    struct.pack_into("<i", rec_z, 460, 0)
    struct.pack_into("<d", rec_z, 464, 0.0)
    struct.pack_into("<d", rec_z, 744, 0.0)
    struct.pack_into("<d", rec_z, 784, 0.0)
    struct.pack_into("<i", rec_z, 1080, 3)
    _write_bytes(os.path.join(fixture_dir, "zero.mth"), bytes(hdr) + bytes(grp_hdr) + bytes(rec_z))

    # Short header fixture (from AuditJDPaintTests)
    hdr_s = bytearray(0x60)
    hdr_s[0:14] = b"WizardGraphLib"
    struct.pack_into("<I", hdr_s, 0x54, 1)
    grp_s = bytearray(0xA8)
    grp_s[0:6] = b"TestGp"
    struct.pack_into("<I", grp_s, 0xA4, 1)
    rec_s = bytearray(1400)
    rec_s[0:7] = b"2026-01"
    _write_bytes(os.path.join(fixture_dir, "short_hdr.mth"), bytes(hdr_s) + bytes(grp_s) + bytes(rec_s))

    # VirtualStore newer preference fixtures
    vs_dir = os.path.join(fixture_dir, "vs_test")
    install_dir = os.path.join(vs_dir, "Program Files (x86)")
    virt_dir = os.path.join(vs_dir, "VirtualStore")
    os.makedirs(install_dir)
    os.makedirs(virt_dir)
    old_mth = os.path.join(install_dir, "Method.mth")
    new_mth = os.path.join(virt_dir, "Method.mth")
    _write_bytes(old_mth, b"old")
    _write_bytes(new_mth, b"new")
    now = time.time()
    os.utime(old_mth, (now - 3600, now - 3600))
    os.utime(new_mth, (now, now))


def _detail_to_json(res):
    groups, matched_path, matched_mtime, source_kind, cal_at = res
    return {
        "groups": [[sec, [[k, v] for k, v in rows], int(cols)] for sec, rows, cols in groups],
        "matched_path_name": os.path.basename(matched_path) if matched_path else "",
        "has_mtime": bool(matched_mtime and matched_mtime > 0.0),
        "source_kind": source_kind,
        "has_cal_at": bool(cal_at),
    }


def _collect_v2_parameters():
    p = v2_params
    fmt_samples = [0.0, -0.0, -0.0000000005, 16000.0, 25.0, 0.02, 1.23456789, 3.140000]
    def_s = p.default_scheme()
    legacy_path = {
        "radius_compensation": u"向内偏移",
        "define_compensation": 1,
        "compensation_value": 0.25,
        "retain_curve_height": 0,
        "cut_from_bottom": True,
    }
    null_path = dict(legacy_path)
    null_path["approach_style"] = None
    return {
        "format_samples": [p.format_number(x) for x in fmt_samples],
        "choices": {
            "radius_comp": _call_or_err(lambda: p.RadiusCompensation.coerce(u" 向 外 偏 移 ", u"半径补偿")),
            "approach_method": _call_or_err(lambda: p.ApproachMethod.coerce(u"圆弧", u"逼近方式")),
            "cutting_dir": _call_or_err(lambda: p.CuttingDirection.coerce(u"顺铣优先", u"走刀方向")),
            "order": _call_or_err(lambda: p.MachiningOrder.coerce(u"高度优先", u"加工顺序")),
            "ramping": _call_or_err(lambda: p.RampingMode.coerce(u"圆弧相切", u"进刀方式")),
            "approach_style": _call_or_err(lambda: p.ApproachStyle.coerce(u"直线相切", u"进刀方式")),
            "approach_fail": _call_or_err(lambda: p.ApproachFailure.coerce(u"忽略进刀", u"计算失败时")),
            "approach_pos": _call_or_err(lambda: p.ApproachPosition.coerce(u"左上角", u"进刀位置")),
            "invalid_choice": _call_or_err(lambda: p.ApproachMethod.coerce(u"螺旋", u"逼近方式")),
        },
        "numbers": {
            "ok_str": _call_or_err(lambda: p._number(u" 12.5 ", u"深度", 0.0, 100.0, True)),
            "ok_sci": _call_or_err(lambda: p._number(u"1.5e2", u"深度", 0.0, 200.0, True)),
            "ok_dot": _call_or_err(lambda: p._number(u".25", u"深度", 0.0, 10.0, True)),
            "ok_int": _call_or_err(lambda: p._number(u"16000.0", u"转速", 0.0, 200000.0, True, integer=True)),
            "err_null": _call_or_err(lambda: p._number(None, u"深度", 0.0, 100.0, True)),
            "err_bool": _call_or_err(lambda: p._number(True, u"深度", 0.0, 100.0, True)),
            "err_str": _call_or_err(lambda: p._number(u"12abc", u"深度", 0.0, 100.0, True)),
            "err_nan": _call_or_err(lambda: p._number(float("nan"), u"深度", None, None, True)),
            "err_inf": _call_or_err(lambda: p._number(float("inf"), u"深度", None, None, True)),
            "err_min": _call_or_err(lambda: p._number(-1.0, u"余量", 0.0, 100.0, True)),
            "err_max": _call_or_err(lambda: p._number(101.0, u"余量", 0.0, 100.0, True)),
            "err_zero": _call_or_err(lambda: p._number(0.0, u"余量", None, None, False)),
            "err_nonint": _call_or_err(lambda: p._number(1.5, u"转速", 0.0, 200000.0, True, integer=True)),
        },
        "booleans": {
            "b_true": _call_or_err(lambda: p._boolean(True, u"开关")),
            "b_false": _call_or_err(lambda: p._boolean(False, u"开关")),
            "b_one": _call_or_err(lambda: p._boolean(1, u"开关")),
            "b_zero": _call_or_err(lambda: p._boolean(0, u"开关")),
            "err_str": _call_or_err(lambda: p._boolean(u"true", u"开关")),
            "err_two": _call_or_err(lambda: p._boolean(2, u"开关")),
        },
        "names": {
            "clean_ctrl": _call_or_err(lambda: p._clean_text(u"a\nb", u"字段")),
            "tpl_empty": _call_or_err(lambda: p.validate_native_template(u"  ")),
            "tpl_ok": _call_or_err(lambda: p.validate_native_template(u" 15-40-0.15(45度) ")),
            "tpl_bad": _call_or_err(lambda: p.validate_native_template(u"a/b")),
            "tpl_long": _call_or_err(lambda: p.validate_native_template(u"A" * 81)),
            "scheme_dot": _call_or_err(lambda: p.validate_scheme_name(u".")),
            "scheme_ddot": _call_or_err(lambda: p.validate_scheme_name(u"..")),
            "scheme_bad": _call_or_err(lambda: p.validate_scheme_name(u"x:y")),
        },
        "default_scheme": def_s.to_dict(),
        "roundtrip_scheme": p.Scheme.from_dict(def_s.to_dict()).to_dict(),
        "legacy_path": p.PathParameters.from_dict(legacy_path).to_dict(),
        "null_optional_path": _call_or_err(lambda: p.PathParameters.from_dict(null_path).to_dict()),
    }


def _collect_v2_tool_library(fixture_dir):
    tl = v2_tl
    good_tst = os.path.join(fixture_dir, "good_ToolLib.tst")
    lib = tl.parse_tool_library(good_tst)
    t = lib.get_tool(u"平底刀", u"[平底]JD-4.00")
    direct, r1 = tl.find_tool_in_library(lib, u"平底刀", u"[平底]JD-4.00")
    fallback, r2 = tl.find_tool_in_library(lib, u"不存在组", u"[锥度平底]JD-15-0.4")
    missing, _r3 = tl.find_tool_in_library(lib, u"平底刀", u"NO_SUCH")
    bad_files = [
        "bad_short.tst", "bad_magic.tst", "bad_groups_zero.tst", "bad_no_nul.tst",
        "bad_gbk.tst", "bad_nan.tst", "bad_dup_group.tst", "bad_dup_tool.tst", "bad_all_empty.tst",
    ]
    bad_res = {}
    for bf in bad_files:
        fp = os.path.join(fixture_dir, bf)
        bad_res[bf] = _call_or_err(lambda p=fp: tl.parse_tool_library(p).tool_count)

    cfg_dir = os.path.join(fixture_dir, "v2_tool_cfg")
    os.makedirs(cfg_dir)
    orig_sf = tl.settings_folder
    tl.settings_folder = lambda: cfg_dir
    try:
        out = {
            "magic": tl.MAGIC.decode("ascii"),
            "fmt_6": [tl._format_number(x) for x in (0.0, 4.0, 1.2345678, -0.0000004)],
            "tool_count": lib.tool_count,
            "group_names": lib.group_names(),
            "tool_type": t.tool_type,
            "display_values": [[k, v] for k, v in t.display_values()],
            "find_direct": [direct.name if direct else u"", r1],
            "find_fallback": [fallback.name if fallback else u"", r2],
            "find_missing": missing is None,
            "err_missing_group": _call_or_err(lambda: lib.get_tool(u"空组2", u"x").name),
            "err_missing_tool": _call_or_err(lambda: lib.get_tool(u"平底刀", u"no_tool").name),
            "bad_files": bad_res,
            "saved_tool_initial": tl.load_saved_path(),
            "saved_tool_after_save": os.path.basename(tl.save_library_path(good_tst)),
            "saved_tool_loaded": os.path.basename(tl.load_saved_path()),
            "clear_tool_1": tl.clear_saved_path(),
            "clear_tool_2": tl.clear_saved_path(),
            "saved_tool_after_clear": tl.load_saved_path(),
            "saved_mth_initial": tl.load_saved_mth_path(),
            "saved_mth_after_save": os.path.basename(tl.save_mth_path(os.path.join(fixture_dir, "sample.mth"))),
            "saved_mth_loaded": os.path.basename(tl.load_saved_mth_path()),
            "clear_mth_1": tl.clear_saved_mth_path(),
            "clear_mth_2": tl.clear_saved_mth_path(),
            "saved_mth_after_clear": tl.load_saved_mth_path(),
        }
        with io.open(tl.settings_path(), "w", encoding="utf-8") as fh:
            fh.write(u"{bad")
        out["saved_tool_corrupt"] = tl.load_saved_path()
        return out
    finally:
        tl.settings_folder = orig_sf


def _collect_v2_scheme_store(fixture_dir):
    cfg_dir = os.path.join(fixture_dir, "v2_scheme_cfg")
    os.makedirs(cfg_dir)
    orig_sf = v2_tl.settings_folder
    v2_tl.settings_folder = lambda: cfg_dir
    try:
        path = os.path.join(cfg_dir, "schemes.json")
        store = v2_ss.SchemeStore(path)
        e_schemes, e_issues = store.load()
        s1 = v2_params.default_scheme(u"方案甲")
        store.save(s1, [])
        bak_after_first = os.path.isfile(path + u".bak")
        s2 = v2_params.Scheme(
            u"方案乙",
            v2_params.ContourParameters(u"向内偏移", 0.5, 18.0, 10.0, 0.2),
            v2_params.ToolParameters(u"平底刀", u"[平底]JD-4.00", u"直线", 0.02, u"顺铣优先", u"高度优先"),
            v2_params.CuttingParameters(18000, 8.5, 2.0, 1.0, 0.4, 15.0, u"圆弧相切"),
            v2_params.PathParameters(u"向内偏移", True, 0.3, True, True, u"直线相切", 3.0, 4.0, 60.0, u"忽略进刀", u"左下角"),
            execution_mode=v2_params.EXECUTION_NATIVE,
            native_template=u"逆铣模板",
        )
        saved = store.save(s2, [s1])
        bak_after_second = os.path.isfile(path + u".bak")

        _write_bytes(path, b"{ this is not json")
        rec1, iss1 = store.load()
        _write_bytes(path, b"[]")
        rec2, iss2 = store.load()

        v2_mixed = os.path.join(fixture_dir, "v2_mixed_schemes.json")
        mixed_store = v2_ss.SchemeStore(v2_mixed)
        mixed_schemes, mixed_issues = mixed_store.load()

        mixed_copy = os.path.join(cfg_dir, "mixed_copy.json")
        shutil.copy2(v2_mixed, mixed_copy)
        ps = v2_ss.SchemeStore(mixed_copy)
        ps_loaded, _ = ps.load()
        ps.save(v2_params.default_scheme(u"方案丙"), ps_loaded)
        with io.open(mixed_copy, "r", encoding="utf-8") as fh:
            reloaded_raw = json.load(fh)

        lib = v2_tl.parse_tool_library(os.path.join(fixture_dir, "good_ToolLib.tst"))
        exact_ok = v2_params.Scheme(
            u"精准",
            v2_params.ContourParameters(),
            v2_params.ToolParameters(u"平底刀", u"[平底]JD-4.00"),
            v2_params.CuttingParameters(),
            v2_params.PathParameters(),
        )
        return {
            "schema_version": v2_ss.SCHEMA_VERSION,
            "default_path_matches_settings": os.path.normcase(os.path.dirname(v2_ss.default_store_path())) == os.path.normcase(v2_tl.settings_folder()),
            "empty_load_counts": [len(e_schemes), len(e_issues)],
            "bak_after_first": bak_after_first,
            "saved_names": [x.name for x in saved],
            "bak_after_second": bak_after_second,
            "recover_corrupt_json": [len(iss1), rec1[0].name if rec1 else u""],
            "recover_root_array": [len(iss2), rec2[0].name if rec2 else u""],
            "mixed_names": [x.name for x in mixed_schemes],
            "mixed_issues": [x.display() for x in mixed_issues],
            "preserved_entry_count": len(reloaded_raw["schemes"]),
            "delete_ok": len(ps.delete(u"方案丙", [v2_params.default_scheme(u"方案甲"), v2_params.default_scheme(u"方案丙")])),
            "delete_missing": _call_or_err(lambda: len(ps.delete(u"不存在", []))),
            "require_exact_ok": v2_ss.require_exact_tool(lib, exact_ok).name,
            "require_exact_fail": _call_or_err(lambda: v2_ss.require_exact_tool(lib, v2_params.default_scheme(u"缺刀")).name),
        }
    finally:
        v2_tl.settings_folder = orig_sf


def _collect_v2_method_library(fixture_dir):
    ml = v2_ml
    sample_mth = os.path.join(fixture_dir, "sample.mth")
    bad_mth = os.path.join(fixture_dir, "bad.mth")
    zero_mth = os.path.join(fixture_dir, "zero.mth")
    empty_mth = os.path.join(fixture_dir, "empty.mth")
    gbk_sample = b"\xc2\xb7\xbe\xb6\x81 \x00AB"
    bad_g = ml.MAGIC.ljust(ml.MTH_DATA_START, b"\x00")
    bad_g = bad_g[:188] + struct.pack("<i", 999) + bad_g[192:]
    with open(sample_mth, "rb") as fh:
        sample_bytes = fh.read()
    choices, hit_path = ml.read_mth_template_choices_with_path([sample_mth])
    lib = v2_tl.parse_tool_library(os.path.join(fixture_dir, "good_ToolLib.tst"))
    cands = [sample_mth]

    cal_dir = os.path.join(fixture_dir, "v2_cal_cfg")
    os.makedirs(cal_dir)
    cal_mth = os.path.join(cal_dir, "Method.mth")
    shutil.copy2(zero_mth, cal_mth)
    orig_sf = ml.tool_library.settings_folder
    ml.tool_library.settings_folder = lambda: cal_dir
    try:
        cal_groups = [(u"1 轮廓切割", [(u"加工深度", u"12.5 mm")], 2)]
        cal_save_ok = ml.save_calibrated_template_details(u"零值模板", cal_groups, mth_path=cal_mth)
        cal_hit = _detail_to_json(ml.parse_native_template_details_with_source(u"零值模板", [cal_mth]))
        with open(cal_mth, "ab") as fh:
            fh.write(b"\x00\x00")
        cal_inv = _detail_to_json(ml.parse_native_template_details_with_source(u"零值模板", [cal_mth]))

        cal_corrupt_dir = os.path.join(fixture_dir, "v2_cal_corrupt")
        os.makedirs(cal_corrupt_dir)
        ml.tool_library.settings_folder = lambda: cal_corrupt_dir
        cal_path = ml._calibration_cache_path()
        with io.open(cal_path, "w", encoding="utf-8") as fh:
            fh.write(u"{bad-json")
        corrupt_empty = (ml._read_calibration_store() == {})
        ml._write_calibration_store({"ok": {}})
        corrupt_bak = os.path.isfile(cal_path + u".corrupt")
    finally:
        ml.tool_library.settings_folder = orig_sf

    vs_dir = os.path.join(fixture_dir, "vs_test")
    old_tst = os.path.join(vs_dir, "Program Files (x86)", "ToolLib.tst")
    new_mth = os.path.join(vs_dir, "VirtualStore", "Method.mth")
    orig_saved = v2_tl.load_saved_mth_path
    orig_expand = os.path.expandvars
    try:
        v2_tl.load_saved_mth_path = lambda: u""
        os.path.expandvars = lambda p: new_mth if "VirtualStore" in p else p
        fake_lib = type("FakeLib", (object,), {"path": old_tst})()
        got_cands = ml.get_mth_candidates(fake_lib)
        vs_first = bool(got_cands) and (os.path.normcase(os.path.abspath(got_cands[0])) == os.path.normcase(os.path.abspath(new_mth)))
    finally:
        v2_tl.load_saved_mth_path = orig_saved
        os.path.expandvars = orig_expand

    return {
        "magic": ml.MAGIC.decode("ascii"),
        "generic_groups": list(ml.GENERIC_GROUPS),
        "cal_file_name": ml.CALIBRATION_CACHE_FILE_NAME,
        "decode_gbk_z": ml.decode_gbk_z(gbk_sample),
        "trunc_empty": ml._is_mth_truncated(b""),
        "trunc_bad_groups": ml._is_mth_truncated(bad_g),
        "validate_good": ml.validate_mth_file(sample_mth),
        "validate_bad": ml.validate_mth_file(bad_mth),
        "read_empty_err": _call_or_err(lambda: len(ml.read_mth_cached(empty_mth))),
        "trunc_sample": ml._is_mth_truncated(sample_bytes),
        "iter_bad_magic_count": len(ml.iter_mth_methods(b"NOPE")),
        "choices": choices,
        "choices_hit": os.path.basename(hit_path),
        "detail_ccw": _detail_to_json(ml.parse_native_template_details_with_source(u"逆铣模板", cands, prefer_calibrated=False)),
        "detail_cw": _detail_to_json(ml.parse_native_template_details_with_source(u"顺铣模板", cands, prefer_calibrated=False)),
        "detail_noncontour": _detail_to_json(ml.parse_native_template_details_with_source(u"非轮廓模板", cands, prefer_calibrated=False)),
        "detail_surface": _detail_to_json(ml.parse_native_template_details_with_source(u"曲面精加工模板", cands, prefer_calibrated=False)),
        "detail_with_lib": _detail_to_json(ml.parse_native_template_details_with_source(u"无直径模板", cands, library=lib, prefer_calibrated=False)),
        "detail_zero": _detail_to_json(ml.parse_native_template_details_with_source(u"零值模板", [zero_mth], prefer_calibrated=False)),
        "detail_heuristic": _detail_to_json(ml.parse_native_template_details_with_source(u"15-40-0.15(45度)", [], prefer_calibrated=False)),
        "detail_heuristic_digits": _detail_to_json(ml.parse_native_template_details_with_source(u"15", [], prefer_calibrated=False)),
        "detail_heuristic_date": _detail_to_json(ml.parse_native_template_details_with_source(u"2026-01", [os.path.join(fixture_dir, "short_hdr.mth")], prefer_calibrated=False)),
        "detail_scheme_fallback": _detail_to_json(ml.parse_native_template_details_with_source(u"不在库模板", [], scheme=v2_params.default_scheme(u"兜底"), prefer_calibrated=False)),
        "cal_save_ok": cal_save_ok,
        "cal_hit": cal_hit,
        "cal_invalidated": cal_inv,
        "corrupt_cal_read_empty": corrupt_empty,
        "corrupt_cal_bak_exists": corrupt_bak,
        "mth_vs_first": vs_first,
    }


def _compare(label, v2_val, cs_val, diffs, passed_box):
    if label.endswith(".error") and isinstance(v2_val, str) and isinstance(cs_val, str):
        if v2_val == cs_val or (v2_val and cs_val and v2_val.split(u"：")[0] == cs_val.split(u"：")[0]):
            passed_box[0] += 1
            return
    if isinstance(v2_val, dict) and isinstance(cs_val, dict):
        v2_keys = set(v2_val.keys())
        cs_keys = set(cs_val.keys())
        if v2_keys != cs_keys:
            diffs.append("%s: KEY MISMATCH v2_only=%s cs_only=%s" % (
                label, sorted(v2_keys - cs_keys), sorted(cs_keys - v2_keys)))
            return
        for k in sorted(v2_keys):
            _compare("%s.%s" % (label, k), v2_val[k], cs_val[k], diffs, passed_box)
        return
    if isinstance(v2_val, list) and isinstance(cs_val, list):
        if len(v2_val) != len(cs_val):
            diffs.append("%s: LEN MISMATCH v2=%d cs=%d" % (label, len(v2_val), len(cs_val)))
            return
        for idx in range(len(v2_val)):
            _compare("%s[%d]" % (label, idx), v2_val[idx], cs_val[idx], diffs, passed_box)
        return
    if isinstance(v2_val, bool) != isinstance(cs_val, bool):
        diffs.append("%s: BOOL TYPE MISMATCH v2=%r cs=%r" % (label, v2_val, cs_val))
        return
    if isinstance(v2_val, (int, float)) and isinstance(cs_val, (int, float)):
        if abs(float(v2_val) - float(cs_val)) <= 1e-9:
            passed_box[0] += 1
            return
        diffs.append("%s: NUM MISMATCH v2=%r cs=%r" % (label, v2_val, cs_val))
        return
    if v2_val == cs_val:
        passed_box[0] += 1
    else:
        diffs.append("%s: MISMATCH v2=%r cs=%r" % (label, v2_val, cs_val))


def main():
    fixture_dir = tempfile.mkdtemp(prefix="purecs_jdpaint_data_")
    exe_path = os.path.join(HERE, "_tmp_JdpaintDataCompareRunner.exe")
    try:
        _create_fixtures(fixture_dir)
        sources = [
            os.path.join(PURECS_ROOT, "src", "Contracts", "Defaults.cs"),
            os.path.join(PURECS_ROOT, "src", "Contracts", "Version.cs"),
            os.path.join(PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs"),
            os.path.join(PURECS_ROOT, "src", "Infra", "Storage", "AtomicJson.cs"),
            os.path.join(PURECS_ROOT, "src", "Jdpaint", "JdpaintParameters.cs"),
            os.path.join(PURECS_ROOT, "src", "Jdpaint", "ToolLibrary.cs"),
            os.path.join(PURECS_ROOT, "src", "Jdpaint", "SchemeStore.cs"),
            os.path.join(PURECS_ROOT, "src", "Jdpaint", "MethodLibrary.cs"),
            os.path.join(PURECS_ROOT, "src", "Jdpaint", "MethodLibrary.Part2.cs"),
            os.path.join(HERE, "JdpaintDataCompareRunner.cs"),
        ]
        cmd = [
            CSC_EXE,
            "/nologo",
            "/target:exe",
            "/platform:x86",
            "/warn:4",
            "/warnaserror+",
            "/optimize+",
            "/codepage:65001",
            "/r:System.dll",
            "/out:" + exe_path,
        ] + sources
        proc = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        stdout_b, stderr_b = proc.communicate()
        out_txt = stdout_b.decode("utf-8", "replace").strip()
        err_txt = stderr_b.decode("utf-8", "replace").strip()
        print("CSC_EXIT=%d" % proc.returncode)
        if out_txt:
            print("CSC_STDOUT:\n" + out_txt)
        if err_txt:
            print("CSC_STDERR:\n" + err_txt)
        if proc.returncode != 0:
            return 1

        run_proc = subprocess.Popen([exe_path, fixture_dir], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        run_out_b, run_err_b = run_proc.communicate()
        run_out = run_out_b.decode("utf-8", "replace")
        run_err = run_err_b.decode("utf-8", "replace").strip()
        if run_proc.returncode != 0:
            print("RUNNER_EXIT=%d\nSTDERR:\n%s" % (run_proc.returncode, run_err))
            return 1
        cs_data = json.loads(run_out)

        # Cross-engine check: V2 reads C#-written schemes.json directly
        cs_schemes_path = os.path.join(fixture_dir, "cs_written_schemes.json")
        v2_cross_schemes, v2_cross_issues = v2_ss.SchemeStore(cs_schemes_path).load()

        v2_data = {
            "parameters": _collect_v2_parameters(),
            "tool_library": _collect_v2_tool_library(fixture_dir),
            "scheme_store": _collect_v2_scheme_store(fixture_dir),
            "method_library": _collect_v2_method_library(fixture_dir),
        }

        diffs = []
        passed_box = [0]
        _compare("root", v2_data, cs_data, diffs, passed_box)

        # Extra cross-engine check assertions
        if len(v2_cross_issues) == 0 and [s.name for s in v2_cross_schemes] == [u"方案甲", u"方案乙"]:
            passed_box[0] += 1
        else:
            diffs.append("cross_engine_cs_to_v2_schemes: names=%r issues=%r" % (
                [s.name for s in v2_cross_schemes], [i.display() for i in v2_cross_issues]))

        if diffs:
            for d in diffs:
                print("FAIL: " + d)
        print("RESULT: passed=%d failed=%d" % (passed_box[0], len(diffs)))
        return 0 if not diffs else 1
    finally:
        if os.path.isfile(exe_path):
            os.remove(exe_path)
        if os.path.isdir(fixture_dir):
            shutil.rmtree(fixture_dir, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
