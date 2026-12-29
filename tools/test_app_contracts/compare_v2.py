# -*- coding: utf-8 -*-
"""Compile Contracts + Infra.Storage + App (zero UI/AutoCAD) and compare 1:1 against V2 Python.

Python 3.4.4 compatible.
"""
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import threading

HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
V2_ROOT = os.path.join(
    os.path.dirname(PURECS_ROOT),
    u"CAD\u63d2\u4ef6_V1.7.16_T3\u4ea4\u63a5\u72ec\u7acb\u7248",
)
CSC_EXE = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"

sys.path.insert(0, os.path.join(V2_ROOT, "src"))
from contracts import types as v2_types
from contracts import settings_schema as v2_schema
from app import registry as v2_registry
from app import settings_service as v2_settings_svc
from app import state as v2_state


def _call_or_err(fn):
    try:
        return {"ok": True, "value": fn()}
    except Exception as exc:
        return {"ok": False, "error": u"%s" % exc}


def _collect_v2_types():
    ec = v2_types.ErrorCode
    d = {"k": "v"}
    m = {"n": 3}
    spec = v2_types.TaskSpec(
        "demo", 99, u"Demo", "cad", u"Ctrl+D",
        ("L1", "L2"), u"2.9", None, None, False, 99, u"D", u"desc",
    )
    return {
        "error_codes": {
            "OK": ec.OK,
            "PARTIAL": ec.PARTIAL,
            "FAILED": ec.FAILED,
            "CANCELLED": ec.CANCELLED,
            "CAD_NOT_CONNECTED": ec.CAD_NOT_CONNECTED,
            "CAD_TIMEOUT": ec.CAD_TIMEOUT,
            "CAD_BUSY": ec.CAD_BUSY,
            "INVALID_CONFIG": ec.INVALID_CONFIG,
            "LISP_ERROR": ec.LISP_ERROR,
            "JDPAINT_NOT_FOUND": ec.JDPAINT_NOT_FOUND,
        },
        "ok": v2_types.TaskResult.ok(u"done", d, m).to_dict(),
        "partial": v2_types.TaskResult.partial(u"part", d, m, ec.CAD_TIMEOUT, u"t/o").to_dict(),
        "failed": v2_types.TaskResult.failed(u"fail", ec.LISP_ERROR, u"bad lisp", d, m).to_dict(),
        "cancelled": v2_types.TaskResult.cancelled_result(u"stop", d, m).to_dict(),
        "spec": spec.to_dict(),
    }


def _collect_v2_schema(temp_dir):
    s = v2_schema
    raw_counts = {
        u"川博": 3,
        u"众屹": "5",
        u"bad": "x",
        u"zero": 0,
        u"neg": -2,
        u"（不显示）": 9,
    }
    sort_items = [u"众屹", u"川博", u"川博", u"公然", u"大川"]
    sample_txt = (
        u"前言忽略\n"
        u"客户：\n"
        u"1、川博\n"
        u"2. 公然\n"
        u"3、川博\n"
        u"材质:\n"
        u"1、PP/1.8\n"
        u"11、 A/1.2\n"
        u"数量\n"
        u"1到15\n"
        u"20\n"
    )
    parsed = s.parse_layout_meta_txt(sample_txt)

    meta_utf8 = os.path.join(temp_dir, "v2_meta_utf8.txt")
    s.save_layout_meta_file(
        meta_utf8, parsed["customers"], parsed["materials"],
        [u"%d" % i for i in range(1, 13)],
    )
    reloaded_utf8 = s.load_layout_meta_file(meta_utf8)

    meta_gbk = os.path.join(temp_dir, "v2_meta_gbk.txt")
    with io.open(meta_gbk, "wb") as fh:
        fh.write(u"客户\r\n1、川博\r\n材质\r\n1、奶白2.5\r\n数量\r\n1到5\r\n".encode("gbk"))
    reloaded_gbk = s.load_layout_meta_file(meta_gbk)

    meta_bad = os.path.join(temp_dir, "v2_meta_bad.txt")
    with io.open(meta_bad, "w", encoding="utf-8") as fh:
        fh.write(u"just random text\n")

    meta_bom = os.path.join(temp_dir, "v2_meta_bom.txt")
    with io.open(meta_bom, "wb") as fh:
        fh.write(u"客户\r\n1、创博\r\n".encode("utf-8-sig"))
    reloaded_bom = s.load_layout_meta_file(meta_bom)

    return {
        "defaults": s._default_gui_settings(),
        "default_customers": list(s.LAYOUT_DEFAULT_CUSTOMERS),
        "default_materials": list(s.LAYOUT_DEFAULT_MATERIALS),
        "default_quantities": list(s.LAYOUT_DEFAULT_QUANTITIES),
        "default_task_card_order": list(s.DEFAULT_TASK_CARD_ORDER),
        "layer_setting_specs": [list(t) for t in s.LAYER_SETTING_SPECS],
        "align_params": [list(t) for t in s.ALIGN_PARAMS],
        "layout_params": [list(t) for t in s.LAYOUT_PARAMS],
        "norms": {
            "inset_scope_1": s.normalize_inset_scope("all_same_color"),
            "inset_scope_2": s.normalize_inset_scope(None),
            "bh_scope_1": s.normalize_bh_scope(u"模型空间全部图元"),
            "bh_scope_2": s.normalize_bh_scope(None),
            "pick_hl_color_1": s.normalize_pick_highlight_color_label(u"黄色（ACI 2，默认）"),
            "pick_hl_color_2": s.normalize_pick_highlight_color_label(4),
            "pick_hl_color_3": s.normalize_pick_highlight_color_label("30"),
            "pick_hl_color_4": s.normalize_pick_highlight_color_label("invalid"),
            "pick_hl_color_5": s.normalize_pick_highlight_color_label(None),
            "pick_hl_color_6": s.normalize_pick_highlight_color_label(2.9),
            "pick_hl_aci_1": s.pick_highlight_color_aci(u"绿色（ACI 3）"),
            "pick_hl_aci_2": s.pick_highlight_color_aci("bogus"),
            "pick_hl_mode_1": s.normalize_pick_highlight_mode("dash_color"),
            "pick_hl_mode_2": s.normalize_pick_highlight_mode(u"虚线 + 临时变色（自动防撞色）"),
            "pick_hl_mode_3": s.normalize_pick_highlight_mode(u"原生虚线（默认，保留原色零撞色）"),
            "pick_hl_mode_4": s.normalize_pick_highlight_mode(" DASH_COLOR "),
            "pick_hl_mode_5": s.normalize_pick_highlight_mode("unknown"),
            "pick_hl_mode_label_1": s.pick_highlight_mode_label("dash_color"),
            "pick_hl_mode_label_2": s.pick_highlight_mode_label("bad"),
            "align_unlabeled_1": s.normalize_align_unlabeled_mode("keep_unlabeled"),
            "align_unlabeled_2": s.normalize_align_unlabeled_mode(" AUTO_NUMBER "),
            "align_unlabeled_3": s.normalize_align_unlabeled_mode("bad"),
            "align_unlabeled_4": s.normalize_align_unlabeled_mode(None),
            "align_color_1": s.normalize_align_auto_label_color_label(u"红色（ACI 1）"),
            "align_color_2": s.normalize_align_auto_label_color_label(5),
            "align_color_3": s.normalize_align_auto_label_color_label("30"),
            "align_color_4": s.normalize_align_auto_label_color_label("999"),
            "align_color_5": s.normalize_align_auto_label_color_label("abc"),
            "align_units_1": s.normalize_align_quantity_units(None),
            "align_units_2": s.normalize_align_quantity_units(u"ge, 个，GE; pcs|套\"\\"),
            "align_units_3": s.normalize_align_quantity_units(u"  "),
            "align_prefix_1": s.normalize_align_auto_label_prefix(None),
            "align_prefix_2": s.normalize_align_auto_label_prefix(u"   "),
            "align_prefix_3": s.normalize_align_auto_label_prefix(u"A|B\"\\C\nD"),
            "align_prefix_4": s.normalize_align_auto_label_prefix(u"ABCDEFGHIJKLMNOPQRSTUVWX"),
            "clean_color_1": s.normalize_clean_color_label(u"深灰（ACI 250）"),
            "clean_color_2": s.normalize_clean_color_label(9),
            "clean_color_3": s.normalize_clean_color_label("1"),
            "clean_color_4": s.normalize_clean_color_label("nope"),
            "hotkey_1": s.normalize_clean_impurity_hotkey(None),
            "hotkey_2": s.normalize_clean_impurity_hotkey(u"Alt+0"),
            "hotkey_3": s.normalize_clean_impurity_hotkey(u" alt + 0 "),
            "hotkey_4": s.normalize_clean_impurity_hotkey(u""),
            "hotkey_5": s.normalize_clean_impurity_hotkey(u"Ctrl+Shift+C"),
            "prompt_del_1": s.normalize_clean_prompt_delete(None),
            "prompt_del_2": s.normalize_clean_prompt_delete(False),
            "prompt_del_3": s.normalize_clean_prompt_delete(0),
            "prompt_del_4": s.normalize_clean_prompt_delete(1),
            "prompt_del_5": s.normalize_clean_prompt_delete(""),
            "prompt_del_6": s.normalize_clean_prompt_delete("yes"),
            "clean_mode_1": s.normalize_clean_mode("DELETE"),
            "clean_mode_2": s.normalize_clean_mode("bogus"),
            "clean_mode_3": s.normalize_clean_mode(None),
            "clean_scope_1": s.normalize_clean_scope("region"),
            "clean_scope_2": s.normalize_clean_scope("all"),
            "pack_mode_1": s.normalize_layout_pack_mode("compact"),
            "pack_mode_2": s.normalize_layout_pack_mode("TAIL_REORDER"),
            "pack_mode_3": s.normalize_layout_pack_mode("invalid"),
            "pack_mode_4": s.normalize_layout_pack_mode(None),
            "pian_1": s.normalize_layout_pian_features(None),
            "pian_2": s.normalize_layout_pian_features(u"P, p，片/A|B"),
            "pian_3": s.normalize_layout_pian_features([u"P", u"x, p", u"Y"]),
            "pian_4": s.normalize_layout_pian_features(u"  "),
            "card_order_1": s.normalize_task_card_order(["layout", "bh", "bad", "bh"]),
            "card_order_2": s.normalize_task_card_order("not-a-list"),
            "card_order_3": s.normalize_task_card_order(None),
            "meta_val_1": s.normalize_layout_meta_value(None),
            "meta_val_2": s.normalize_layout_meta_value(u"（不显示）"),
            "meta_val_3": s.normalize_layout_meta_value(u"(不显示)"),
            "meta_val_4": s.normalize_layout_meta_value(u"  川博\r\n一厂  "),
            "meta_counts": s.normalize_layout_meta_counts(raw_counts),
            "meta_usage_1": s.record_layout_meta_usage(raw_counts, u"川博"),
            "meta_usage_2": s.record_layout_meta_usage(raw_counts, u"新客"),
            "meta_usage_3": s.record_layout_meta_usage(raw_counts, u"（不显示）"),
            "sort_1": s.sort_layout_meta_options(sort_items, raw_counts, u"", True),
            "sort_2": s.sort_layout_meta_options(sort_items, raw_counts, u"", False),
            "sort_3": s.sort_layout_meta_options(sort_items, raw_counts, u"川", True),
            "merge_1": s.merge_layout_meta_lists([u"A", u"B"], [u"B", u"C", u"（不显示）"]),
            "meta_list_fb": s.normalize_layout_meta_list([u"", u"（不显示）"], [u"X", u"Y", u"X"]),
        },
        "validators": {
            "layer_ok": _call_or_err(lambda: s.normalize_layer_name(u"  自定义层  ", u"", u"测试层")),
            "layer_empty": _call_or_err(lambda: s.normalize_layer_name(u"   ", u"", u"测试层")),
            "layer_badchar": _call_or_err(lambda: s.normalize_layer_name(u"A/B:C", u"", u"测试层")),
            "layer_long": _call_or_err(lambda: s.normalize_layer_name(u"X" * 256, u"", u"测试层")),
            "cut_pos": _call_or_err(lambda: s.normalize_cut_over_mm("3.5")),
            "cut_zero": _call_or_err(lambda: s.normalize_cut_over_mm("0")),
            "cut_neg": _call_or_err(lambda: s.normalize_cut_over_mm("-1.5")),
            "cut_empty": _call_or_err(lambda: s.normalize_cut_over_mm("")),
            "cut_bad": _call_or_err(lambda: s.normalize_cut_over_mm("abc")),
            "cut_nan": _call_or_err(lambda: s.normalize_cut_over_mm("nan")),
            "cut_inf": _call_or_err(lambda: s.normalize_cut_over_mm("1e309")),
            "inset_ok": _call_or_err(lambda: s.normalize_inset_mm("3.5")),
            "inset_zero": _call_or_err(lambda: s.normalize_inset_mm("0")),
            "inset_neg": _call_or_err(lambda: s.normalize_inset_mm("-2")),
            "inset_over": _call_or_err(lambda: s.normalize_inset_mm("1000.1")),
            "inset_max": _call_or_err(lambda: s.normalize_inset_mm("1000")),
            "inset_nan": _call_or_err(lambda: s.normalize_inset_mm("NaN")),
            "inset_inf": _call_or_err(lambda: s.normalize_inset_mm("inf")),
            "inset_empty": _call_or_err(lambda: s.normalize_inset_mm(None)),
            "dim_mode_1": s.normalize_dimension_mode("plain"),
            "dim_mode_2": s.normalize_dimension_mode(u"无切割尺寸标注（长/宽/直径）"),
            "dim_mode_3": s.normalize_dimension_mode("bogus"),
            "dim_dec_ok": _call_or_err(lambda: s.normalize_dimension_decimals("2")),
            "dim_dec_bad": _call_or_err(lambda: s.normalize_dimension_decimals("4")),
            "dim_off_ok": _call_or_err(lambda: s.normalize_dimension_offset_mm("12.5")),
            "dim_off_zero": _call_or_err(lambda: s.normalize_dimension_offset_mm("0")),
            "dim_off_over": _call_or_err(lambda: s.normalize_dimension_offset_mm("1001")),
            "dim_opt_ok": _call_or_err(lambda: s.normalize_dimension_options(u"黄色（ACI 2）", "125", "plain", "1", "15")),
            "dim_opt_numcolor": _call_or_err(lambda: s.normalize_dimension_options("30.0", "100", None, None, None)),
            "dim_opt_badcolor": _call_or_err(lambda: s.normalize_dimension_options("0", "100", "plain", "0", "10")),
            "dim_opt_badcolor2": _call_or_err(lambda: s.normalize_dimension_options("256", "100", "plain", "0", "10")),
            "dim_opt_badh_low": _call_or_err(lambda: s.normalize_dimension_options("2", "0.05", "plain", "0", "10")),
            "dim_opt_badh_high": _call_or_err(lambda: s.normalize_dimension_options("2", "1001", "plain", "0", "10")),
            "align_ok": _call_or_err(lambda: s.normalize_align_options({"align_top_offset": "12.5", "align_bottom_offset": ""})),
            "align_neg": _call_or_err(lambda: s.normalize_align_options({"align_left_offset": "-1"})),
            "align_over": _call_or_err(lambda: s.normalize_align_options({"align_right_offset": "100001"})),
            "align_bad": _call_or_err(lambda: s.normalize_align_options({"align_top_offset": "abc"})),
        },
        "layout_meta": {
            "parsed_customers": parsed["customers"],
            "parsed_materials": parsed["materials"],
            "parsed_quantities": parsed["quantities"],
            "formatted_range": s.format_layout_meta_txt([u"川博", u"公然"], [u"PP/1.8"], s.LAYOUT_DEFAULT_QUANTITIES),
            "formatted_nonrange": s.format_layout_meta_txt([u"川博"], [u"A/1.2"], [u"1", u"2", u"5"]),
            "reloaded_utf8_customers": reloaded_utf8["customers"],
            "reloaded_utf8_quantities_len": len(reloaded_utf8["quantities"]),
            "reloaded_gbk_customers": reloaded_gbk["customers"],
            "reloaded_gbk_materials": reloaded_gbk["materials"],
            "reloaded_gbk_quantities": reloaded_gbk["quantities"],
            "load_bad_file": _call_or_err(lambda: s.load_layout_meta_file(meta_bad)),
            "reloaded_bom_customers": reloaded_bom["customers"],
        },
    }


def _strip_runner_flags(spec_dict):
    """Compare all metadata fields; PureCS L4 TaskRegistry intentionally leaves runner_factory null."""
    d = dict(spec_dict)
    d.pop("has_runner_factory", None)
    return d


def _collect_v2_registry():
    custom_order = ["clean_impurity", "layout", "missing", "layout"]

    def _dup():
        reg = v2_registry.TaskRegistry()
        s1 = v2_types.TaskSpec("a", 1, u"A", "cad")
        reg.register(s1)
        reg.register(s1)

    def _empty():
        reg = v2_registry.TaskRegistry()
        reg.register(v2_types.TaskSpec("", 1, u"A", "cad"))

    return {
        "default_cad_order": list(v2_registry.default_cad_task_order()),
        "all_specs": [_strip_runner_flags(x.to_dict()) for x in v2_registry.ALL_TASK_SPECS],
        "cad_specs": [_strip_runner_flags(x.to_dict()) for x in v2_registry.CAD_TASK_SPECS],
        "jd_specs": [_strip_runner_flags(x.to_dict()) for x in v2_registry.JDPAINT_TASK_SPECS],
        "page1_custom": [list(t) for t in v2_registry.cad_page1_task_tuples(custom_order)],
        "tab_titles": v2_registry.cad_settings_tab_titles(),
        "get_bh_exists": v2_registry.get_task_spec("bh") is not None,
        "get_missing_null": v2_registry.get_task_spec("no_such") is None,
        "dup_register": _call_or_err(_dup),
        "empty_register": _call_or_err(_empty),
    }


def _collect_v2_settings_service(temp_dir):
    cfg_dir = os.path.join(temp_dir, "v2_cfg")
    os.makedirs(cfg_dir)
    main_path = os.path.join(cfg_dir, "settings.json")
    bak_path = main_path + ".bak"
    svc = v2_settings_svc.SettingsService(main_path)

    load_missing_is_null = svc.load() is None
    v1 = {"schema_version": 1, "clean_impurity_hotkey": "Alt+0", "inset_dist": "4.5"}
    save1_ok = svc.save(v1)
    save1_err_null = svc.last_save_error is None
    loaded_migrated = svc.load(True, True)
    loaded_raw = svc.load(True, False)

    v2 = {"schema_version": 2, "inset_dist": "8.0"}
    save2_ok = svc.save(v2)
    bak_exists = os.path.isfile(bak_path)

    with io.open(main_path, "w", encoding="utf-8") as fh:
        fh.write(u"{corrupt json!!!")
    backup_corrupt = svc.backup()
    recovered = svc.load(True, True)
    warn_count = len(svc.warnings)
    healed = svc.read_raw()

    lk = threading.Lock()
    lk.acquire()
    acquire_locked = not v2_settings_svc.acquire_lock(lk, 0.1)
    lk.release()
    acquire_unlocked = v2_settings_svc.acquire_lock(lk, 0.1)
    lk.release()

    return {
        "resolve_default": v2_settings_svc._resolve_backup_path(main_path, None),
        "resolve_explicit": v2_settings_svc._resolve_backup_path(main_path, "custom.bak"),
        "resolve_empty": v2_settings_svc._resolve_backup_path("", None),
        "load_missing_is_null": load_missing_is_null,
        "save1_ok": save1_ok,
        "save1_err_null": save1_err_null,
        "loaded_migrated": loaded_migrated,
        "loaded_raw": loaded_raw,
        "save2_ok": save2_ok,
        "bak_exists_after_save2": bak_exists,
        "backup_corrupt_returns_false": backup_corrupt,
        "recovered": recovered,
        "recovered_warning_count": warn_count,
        "healed_main_inset_dist": healed["inset_dist"],
        "acquire_locked_returns_false": acquire_locked,
        "acquire_unlocked_returns_true": acquire_unlocked,
    }


def _collect_v2_state_machine():
    sm = v2_state.AppStateMachine("cad")
    events = []

    def listener(ev, snap):
        events.append("%s:%s:%s" % (ev, snap["cad_phase"], snap["active_page"]))

    def bad_listener(ev, snap):
        raise RuntimeError("listener boom")

    sm.add_listener(bad_listener)
    sm.add_listener(listener)

    res = {}
    res["initial"] = sm.snapshot()
    res["can_start_initial"] = sm.can_start_cad_task()[0]
    res["finish_from_idle_err"] = _call_or_err(lambda: sm.finish_cad_task("done"))
    res["cancel_from_idle"] = sm.request_cancel()

    res["after_start_bh"] = sm.start_cad_task("bh", 100.5)
    res["start_while_running_err"] = _call_or_err(lambda: sm.start_cad_task("inset", 101.0))
    res["switch_page_while_running_err"] = _call_or_err(lambda: sm.set_active_page("settings", False))
    res["can_switch_while_running"] = sm.can_switch_page("settings")[0]

    res["req_cancel_1"] = sm.request_cancel()
    res["phase_after_cancel_req"] = sm.cad_phase
    res["req_cancel_2"] = sm.request_cancel()
    res["after_finish_cancelled"] = sm.finish_cad_task("cancelled")
    res["unknown_outcome_err"] = _call_or_err(lambda: sm.finish_cad_task("weird"))

    sm.start_cad_task("layout", 200.0)
    res["after_finish_error"] = sm.finish_cad_task("error", u"boom msg")
    sm.start_cad_task("cut", 300.0)
    res["after_finish_done"] = sm.finish_cad_task("done")

    res["switch_page_idle_changed"] = sm.set_active_page("settings", False)
    res["switch_page_same_noop"] = sm.set_active_page("settings", False)
    res["switch_page_blank_err"] = _call_or_err(lambda: sm.set_active_page("   ", False))

    res["samecolor_set_true"] = sm.set_samecolor_busy(True)
    res["samecolor_set_same_noop"] = sm.set_samecolor_busy(True)
    res["start_while_samecolor_err"] = _call_or_err(lambda: sm.start_cad_task("bh", 400.0))
    res["force_page_while_samecolor"] = sm.set_active_page("jdpaint", True)
    res["samecolor_set_false"] = sm.set_samecolor_busy(False)

    res["compat_busy_true"] = sm.set_cad_busy_compat(True, "inset")
    res["compat_busy_false"] = sm.set_cad_busy_compat(False, None)

    res["compat_cancel_true"] = sm.set_cad_busy_compat(True, "bh")
    sm.request_cancel()
    res["compat_cancel_false"] = sm.set_cad_busy_compat(False, None)

    res["after_reset"] = sm.reset()
    count_after = len(events)
    sm.reset()
    res["reset_noop_no_event"] = (len(events) == count_after)
    res["events"] = events
    res["remove_listener_ok"] = sm.remove_listener(listener)
    res["remove_listener_again"] = sm.remove_listener(listener)
    return res


def _compare(label, v2_val, cs_val, diffs, passed_box):
    if label.endswith(".task_started_at") and isinstance(v2_val, float) and isinstance(cs_val, float):
        if abs(v2_val - cs_val) < 60.0:
            passed_box[0] += 1
            return
    if label.endswith(".error") and isinstance(v2_val, str) and isinstance(cs_val, str):
        if v2_val == cs_val or (v2_val and cs_val and v2_val.replace("'", "") == cs_val.replace("'", "")):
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
    temp_dir = tempfile.mkdtemp(prefix="purecs_app_contracts_")
    exe_path = os.path.join(HERE, "_tmp_AppContractsCompareRunner.exe")
    try:
        sources = [
            os.path.join(PURECS_ROOT, "src", "Contracts", "Defaults.cs"),
            os.path.join(PURECS_ROOT, "src", "Contracts", "Version.cs"),
            os.path.join(PURECS_ROOT, "src", "Contracts", "Types.cs"),
            os.path.join(PURECS_ROOT, "src", "Contracts", "SettingsSchema.cs"),
            os.path.join(PURECS_ROOT, "src", "Contracts", "SettingsSchema.Part2.cs"),
            os.path.join(PURECS_ROOT, "src", "Infra", "Storage", "MiniJson.cs"),
            os.path.join(PURECS_ROOT, "src", "Infra", "Storage", "AtomicJson.cs"),
            os.path.join(PURECS_ROOT, "src", "App", "TaskRegistry.cs"),
            os.path.join(PURECS_ROOT, "src", "App", "SettingsService.cs"),
            os.path.join(PURECS_ROOT, "src", "App", "AppStateMachine.cs"),
            os.path.join(HERE, "AppContractsCompareRunner.cs"),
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

        run_proc = subprocess.Popen([exe_path, temp_dir], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        run_out_b, run_err_b = run_proc.communicate()
        run_out = run_out_b.decode("utf-8", "replace")
        run_err = run_err_b.decode("utf-8", "replace").strip()
        if run_proc.returncode != 0:
            print("RUNNER_EXIT=%d\nSTDERR:\n%s" % (run_proc.returncode, run_err))
            return 1
        cs_data = json.loads(run_out)

        # Strip has_runner_factory from CS registry specs for metadata parity check
        for grp in ("all_specs", "cad_specs", "jd_specs"):
            for item in cs_data["registry"][grp]:
                item.pop("has_runner_factory", None)

        # PureCS-only UI dock default key (not present in read-only V2 Python baseline)
        cs_defaults = cs_data["schema"]["defaults"]
        dock_default = cs_defaults.pop("ui_window_dock", None)
        if dock_default != "right":
            print("FAIL: PureCS ui_window_dock default mismatch: %r" % (dock_default,))
            return 1

        # Normalize path comparison strings for resolve_* (case-sensitive match on same temp_dir)
        v2_data = {
            "types": _collect_v2_types(),
            "schema": _collect_v2_schema(temp_dir),
            "registry": _collect_v2_registry(),
            "settings_service": _collect_v2_settings_service(temp_dir),
            "state_machine": _collect_v2_state_machine(),
        }
        # Normalize temp subdir prefix in resolve_default so cfg vs v2_cfg compares cleanly
        v2_data["settings_service"]["resolve_default"] = os.path.basename(v2_data["settings_service"]["resolve_default"])
        cs_data["settings_service"]["resolve_default"] = os.path.basename(cs_data["settings_service"]["resolve_default"])

        diffs = []
        passed_box = [0]
        _compare("root", v2_data, cs_data, diffs, passed_box)
        if diffs:
            for d in diffs:
                print("FAIL: " + d)
        print("RESULT: passed=%d failed=%d" % (passed_box[0], len(diffs)))
        return 0 if not diffs else 1
    finally:
        if os.path.isfile(exe_path):
            os.remove(exe_path)
        if os.path.isdir(temp_dir):
            shutil.rmtree(temp_dir, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
