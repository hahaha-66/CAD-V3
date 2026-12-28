using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using PureCS.App;
using PureCS.Contracts;
using PureCS.Infra.Storage;

namespace PureCS.Tests
{
    internal static class AppContractsCompareRunner
    {
        private static int Main(string[] args)
        {
            if (args.Length != 1)
            {
                Console.Error.WriteLine("Usage: AppContractsCompareRunner.exe <temp_dir>");
                return 2;
            }
            string tempDir = args[0];
            try
            {
                Dictionary<string, object> result = RunAll(tempDir);
                string json = MiniJson.Serialize(result, true, true, 1);
                Console.WriteLine(json);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("RUNNER_FATAL: " + ex.ToString());
                return 1;
            }
        }

        private static Dictionary<string, object> RunAll(string tempDir)
        {
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            root["types"] = CollectTypes();
            root["schema"] = CollectSchema(tempDir);
            root["registry"] = CollectRegistry();
            root["settings_service"] = CollectSettingsService(tempDir);
            root["state_machine"] = CollectStateMachine();
            return root;
        }

        private static Dictionary<string, object> CollectTypes()
        {
            Dictionary<string, object> outDict = new Dictionary<string, object>(StringComparer.Ordinal);
            Dictionary<string, object> codes = new Dictionary<string, object>(StringComparer.Ordinal);
            codes["OK"] = ErrorCode.OK;
            codes["PARTIAL"] = ErrorCode.PARTIAL;
            codes["FAILED"] = ErrorCode.FAILED;
            codes["CANCELLED"] = ErrorCode.CANCELLED;
            codes["CAD_NOT_CONNECTED"] = ErrorCode.CAD_NOT_CONNECTED;
            codes["CAD_TIMEOUT"] = ErrorCode.CAD_TIMEOUT;
            codes["CAD_BUSY"] = ErrorCode.CAD_BUSY;
            codes["INVALID_CONFIG"] = ErrorCode.INVALID_CONFIG;
            codes["LISP_ERROR"] = ErrorCode.LISP_ERROR;
            codes["JDPAINT_NOT_FOUND"] = ErrorCode.JDPAINT_NOT_FOUND;
            outDict["error_codes"] = codes;

            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            d["k"] = "v";
            Dictionary<string, object> m = new Dictionary<string, object>(StringComparer.Ordinal);
            m["n"] = 3;

            outDict["ok"] = TaskResult.Ok("done", d, m).ToDict();
            outDict["partial"] = TaskResult.Partial("part", d, m, ErrorCode.CAD_TIMEOUT, "t/o").ToDict();
            outDict["failed"] = TaskResult.Failed("fail", ErrorCode.LISP_ERROR, "bad lisp", d, m).ToDict();
            outDict["cancelled"] = TaskResult.CancelledResult("stop", d, m).ToDict();

            TaskSpec spec = new TaskSpec(
                "demo", 99, "Demo", "cad", "Ctrl+D",
                new string[] { "L1", "L2" }, "2.9",
                null, null, false, 99, "D", "desc");
            outDict["spec"] = spec.ToDict();
            return outDict;
        }

        private static object CallOrError(StringAction fn)
        {
            Dictionary<string, object> r = new Dictionary<string, object>(StringComparer.Ordinal);
            try
            {
                r["ok"] = true;
                r["value"] = fn();
            }
            catch (Exception ex)
            {
                r["ok"] = false;
                r["error"] = ex.Message;
            }
            return r;
        }

        private delegate object StringAction();

        private static List<object> ToObjList(IList items)
        {
            List<object> list = new List<object>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++) list.Add(items[i]);
            }
            return list;
        }

        private static Dictionary<string, object> ToObjDict(Dictionary<string, int> src)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> kv in src) d[kv.Key] = kv.Value;
            return d;
        }

        private static Dictionary<string, object> CollectSchema(string tempDir)
        {
            Dictionary<string, object> s = new Dictionary<string, object>(StringComparer.Ordinal);

            s["defaults"] = SettingsSchema.DefaultGuiSettings();
            s["default_customers"] = ToObjList(SettingsSchema.LAYOUT_DEFAULT_CUSTOMERS);
            s["default_materials"] = ToObjList(SettingsSchema.LAYOUT_DEFAULT_MATERIALS);
            s["default_quantities"] = ToObjList(SettingsSchema.LAYOUT_DEFAULT_QUANTITIES);
            s["default_task_card_order"] = ToObjList(SettingsSchema.DEFAULT_TASK_CARD_ORDER);

            List<object> layerSpecs = new List<object>();
            for (int i = 0; i < SettingsSchema.LAYER_SETTING_SPECS.Length; i++)
            {
                SettingSpecTriple t = SettingsSchema.LAYER_SETTING_SPECS[i];
                layerSpecs.Add(new List<object>(new object[] { t.Key, t.Label, t.DefaultValue }));
            }
            s["layer_setting_specs"] = layerSpecs;

            List<object> alignParams = new List<object>();
            for (int i = 0; i < SettingsSchema.ALIGN_PARAMS.Length; i++)
            {
                SettingSpecTriple t = SettingsSchema.ALIGN_PARAMS[i];
                alignParams.Add(new List<object>(new object[] { t.Key, t.Label, t.DefaultValue }));
            }
            s["align_params"] = alignParams;

            List<object> layoutParams = new List<object>();
            for (int i = 0; i < SettingsSchema.LAYOUT_PARAMS.Length; i++)
            {
                SettingSpecTriple t = SettingsSchema.LAYOUT_PARAMS[i];
                layoutParams.Add(new List<object>(new object[] { t.Key, t.Label, t.DefaultValue }));
            }
            s["layout_params"] = layoutParams;

            // Simple normalizers
            Dictionary<string, object> norms = new Dictionary<string, object>(StringComparer.Ordinal);
            norms["inset_scope_1"] = SettingsSchema.NormalizeInsetScope("all_same_color");
            norms["inset_scope_2"] = SettingsSchema.NormalizeInsetScope(null);
            norms["bh_scope_1"] = SettingsSchema.NormalizeBhScope("模型空间全部图元");
            norms["bh_scope_2"] = SettingsSchema.NormalizeBhScope(null);

            norms["pick_hl_color_1"] = SettingsSchema.NormalizePickHighlightColorLabel("黄色（ACI 2，默认）");
            norms["pick_hl_color_2"] = SettingsSchema.NormalizePickHighlightColorLabel(4);
            norms["pick_hl_color_3"] = SettingsSchema.NormalizePickHighlightColorLabel("30");
            norms["pick_hl_color_4"] = SettingsSchema.NormalizePickHighlightColorLabel("invalid");
            norms["pick_hl_color_5"] = SettingsSchema.NormalizePickHighlightColorLabel(null);
            norms["pick_hl_color_6"] = SettingsSchema.NormalizePickHighlightColorLabel(2.9);
            norms["pick_hl_aci_1"] = SettingsSchema.PickHighlightColorAci("绿色（ACI 3）");
            norms["pick_hl_aci_2"] = SettingsSchema.PickHighlightColorAci("bogus");

            norms["pick_hl_mode_1"] = SettingsSchema.NormalizePickHighlightMode("dash_color");
            norms["pick_hl_mode_2"] = SettingsSchema.NormalizePickHighlightMode("虚线 + 临时变色（自动防撞色）");
            norms["pick_hl_mode_3"] = SettingsSchema.NormalizePickHighlightMode("原生虚线（默认，保留原色零撞色）");
            norms["pick_hl_mode_4"] = SettingsSchema.NormalizePickHighlightMode(" DASH_COLOR ");
            norms["pick_hl_mode_5"] = SettingsSchema.NormalizePickHighlightMode("unknown");
            norms["pick_hl_mode_label_1"] = SettingsSchema.PickHighlightModeLabel("dash_color");
            norms["pick_hl_mode_label_2"] = SettingsSchema.PickHighlightModeLabel("bad");

            norms["align_unlabeled_1"] = SettingsSchema.NormalizeAlignUnlabeledMode("keep_unlabeled");
            norms["align_unlabeled_2"] = SettingsSchema.NormalizeAlignUnlabeledMode(" AUTO_NUMBER ");
            norms["align_unlabeled_3"] = SettingsSchema.NormalizeAlignUnlabeledMode("bad");
            norms["align_unlabeled_4"] = SettingsSchema.NormalizeAlignUnlabeledMode(null);

            norms["align_color_1"] = SettingsSchema.NormalizeAlignAutoLabelColorLabel("红色（ACI 1）");
            norms["align_color_2"] = SettingsSchema.NormalizeAlignAutoLabelColorLabel(5);
            norms["align_color_3"] = SettingsSchema.NormalizeAlignAutoLabelColorLabel("30");
            norms["align_color_4"] = SettingsSchema.NormalizeAlignAutoLabelColorLabel("999");
            norms["align_color_5"] = SettingsSchema.NormalizeAlignAutoLabelColorLabel("abc");

            norms["align_units_1"] = SettingsSchema.NormalizeAlignQuantityUnits(null);
            norms["align_units_2"] = SettingsSchema.NormalizeAlignQuantityUnits("ge, 个，GE; pcs|套\"\\");
            norms["align_units_3"] = SettingsSchema.NormalizeAlignQuantityUnits("  ");

            norms["align_prefix_1"] = SettingsSchema.NormalizeAlignAutoLabelPrefix(null);
            norms["align_prefix_2"] = SettingsSchema.NormalizeAlignAutoLabelPrefix("   ");
            norms["align_prefix_3"] = SettingsSchema.NormalizeAlignAutoLabelPrefix("A|B\"\\C\nD");
            norms["align_prefix_4"] = SettingsSchema.NormalizeAlignAutoLabelPrefix("ABCDEFGHIJKLMNOPQRSTUVWX");

            norms["clean_color_1"] = SettingsSchema.NormalizeCleanColorLabel("深灰（ACI 250）");
            norms["clean_color_2"] = SettingsSchema.NormalizeCleanColorLabel(9);
            norms["clean_color_3"] = SettingsSchema.NormalizeCleanColorLabel("1");
            norms["clean_color_4"] = SettingsSchema.NormalizeCleanColorLabel("nope");

            norms["hotkey_1"] = SettingsSchema.NormalizeCleanImpurityHotkey(null);
            norms["hotkey_2"] = SettingsSchema.NormalizeCleanImpurityHotkey("Alt+0");
            norms["hotkey_3"] = SettingsSchema.NormalizeCleanImpurityHotkey(" alt + 0 ");
            norms["hotkey_4"] = SettingsSchema.NormalizeCleanImpurityHotkey("");
            norms["hotkey_5"] = SettingsSchema.NormalizeCleanImpurityHotkey("Ctrl+Shift+C");

            norms["prompt_del_1"] = SettingsSchema.NormalizeCleanPromptDelete(null);
            norms["prompt_del_2"] = SettingsSchema.NormalizeCleanPromptDelete(false);
            norms["prompt_del_3"] = SettingsSchema.NormalizeCleanPromptDelete(0);
            norms["prompt_del_4"] = SettingsSchema.NormalizeCleanPromptDelete(1);
            norms["prompt_del_5"] = SettingsSchema.NormalizeCleanPromptDelete("");
            norms["prompt_del_6"] = SettingsSchema.NormalizeCleanPromptDelete("yes");

            norms["clean_mode_1"] = SettingsSchema.NormalizeCleanMode("DELETE");
            norms["clean_mode_2"] = SettingsSchema.NormalizeCleanMode("bogus");
            norms["clean_mode_3"] = SettingsSchema.NormalizeCleanMode(null);
            norms["clean_scope_1"] = SettingsSchema.NormalizeCleanScope("region");
            norms["clean_scope_2"] = SettingsSchema.NormalizeCleanScope("all");

            norms["pack_mode_1"] = SettingsSchema.NormalizeLayoutPackMode("compact");
            norms["pack_mode_2"] = SettingsSchema.NormalizeLayoutPackMode("TAIL_REORDER");
            norms["pack_mode_3"] = SettingsSchema.NormalizeLayoutPackMode("invalid");
            norms["pack_mode_4"] = SettingsSchema.NormalizeLayoutPackMode(null);

            norms["pian_1"] = SettingsSchema.NormalizeLayoutPianFeatures(null);
            norms["pian_2"] = SettingsSchema.NormalizeLayoutPianFeatures("P, p，片/A|B");
            norms["pian_3"] = SettingsSchema.NormalizeLayoutPianFeatures(new string[] { "P", "x, p", "Y" });
            norms["pian_4"] = SettingsSchema.NormalizeLayoutPianFeatures("  ");

            norms["card_order_1"] = ToObjList(SettingsSchema.NormalizeTaskCardOrder(new string[] { "layout", "bh", "bad", "bh" }));
            norms["card_order_2"] = ToObjList(SettingsSchema.NormalizeTaskCardOrder("not-a-list"));
            norms["card_order_3"] = ToObjList(SettingsSchema.NormalizeTaskCardOrder(null));

            norms["meta_val_1"] = SettingsSchema.NormalizeLayoutMetaValue(null);
            norms["meta_val_2"] = SettingsSchema.NormalizeLayoutMetaValue("（不显示）");
            norms["meta_val_3"] = SettingsSchema.NormalizeLayoutMetaValue("(不显示)");
            norms["meta_val_4"] = SettingsSchema.NormalizeLayoutMetaValue("  川博\r\n一厂  ");

            Dictionary<string, object> rawCounts = new Dictionary<string, object>(StringComparer.Ordinal);
            rawCounts["川博"] = 3;
            rawCounts["众屹"] = "5";
            rawCounts["bad"] = "x";
            rawCounts["zero"] = 0;
            rawCounts["neg"] = -2;
            rawCounts["（不显示）"] = 9;
            norms["meta_counts"] = ToObjDict(SettingsSchema.NormalizeLayoutMetaCounts(rawCounts));
            norms["meta_usage_1"] = ToObjDict(SettingsSchema.RecordLayoutMetaUsage(rawCounts, "川博"));
            norms["meta_usage_2"] = ToObjDict(SettingsSchema.RecordLayoutMetaUsage(rawCounts, "新客"));
            norms["meta_usage_3"] = ToObjDict(SettingsSchema.RecordLayoutMetaUsage(rawCounts, "（不显示）"));

            string[] sortItems = new string[] { "众屹", "川博", "川博", "公然", "大川" };
            norms["sort_1"] = ToObjList(SettingsSchema.SortLayoutMetaOptions(sortItems, rawCounts, "", true));
            norms["sort_2"] = ToObjList(SettingsSchema.SortLayoutMetaOptions(sortItems, rawCounts, "", false));
            norms["sort_3"] = ToObjList(SettingsSchema.SortLayoutMetaOptions(sortItems, rawCounts, "川", true));
            norms["merge_1"] = ToObjList(SettingsSchema.MergeLayoutMetaLists(new string[] { "A", "B" }, new string[] { "B", "C", "（不显示）" }));
            norms["meta_list_fb"] = ToObjList(SettingsSchema.NormalizeLayoutMetaList(new string[] { "", "（不显示）" }, new string[] { "X", "Y", "X" }));

            s["norms"] = norms;

            // Validators (valid + invalid)
            Dictionary<string, object> vals = new Dictionary<string, object>(StringComparer.Ordinal);
            vals["layer_ok"] = CallOrError(delegate { return SettingsSchema.NormalizeLayerName("  自定义层  ", "", "测试层"); });
            vals["layer_empty"] = CallOrError(delegate { return SettingsSchema.NormalizeLayerName("   ", "", "测试层"); });
            vals["layer_badchar"] = CallOrError(delegate { return SettingsSchema.NormalizeLayerName("A/B:C", "", "测试层"); });
            vals["layer_long"] = CallOrError(delegate { return SettingsSchema.NormalizeLayerName(new string('X', 256), "", "测试层"); });

            vals["cut_pos"] = CallOrError(delegate { return SettingsSchema.NormalizeCutOverMm("3.5"); });
            vals["cut_zero"] = CallOrError(delegate { return SettingsSchema.NormalizeCutOverMm("0"); });
            vals["cut_neg"] = CallOrError(delegate { return SettingsSchema.NormalizeCutOverMm("-1.5"); });
            vals["cut_empty"] = CallOrError(delegate { return SettingsSchema.NormalizeCutOverMm(""); });
            vals["cut_bad"] = CallOrError(delegate { return SettingsSchema.NormalizeCutOverMm("abc"); });
            vals["cut_nan"] = CallOrError(delegate { return SettingsSchema.NormalizeCutOverMm("nan"); });
            vals["cut_inf"] = CallOrError(delegate { return SettingsSchema.NormalizeCutOverMm("1e309"); });

            vals["inset_ok"] = CallOrError(delegate { return SettingsSchema.NormalizeInsetMm("3.5"); });
            vals["inset_zero"] = CallOrError(delegate { return SettingsSchema.NormalizeInsetMm("0"); });
            vals["inset_neg"] = CallOrError(delegate { return SettingsSchema.NormalizeInsetMm("-2"); });
            vals["inset_over"] = CallOrError(delegate { return SettingsSchema.NormalizeInsetMm("1000.1"); });
            vals["inset_max"] = CallOrError(delegate { return SettingsSchema.NormalizeInsetMm("1000"); });
            vals["inset_nan"] = CallOrError(delegate { return SettingsSchema.NormalizeInsetMm("NaN"); });
            vals["inset_inf"] = CallOrError(delegate { return SettingsSchema.NormalizeInsetMm("inf"); });
            vals["inset_empty"] = CallOrError(delegate { return SettingsSchema.NormalizeInsetMm(null); });

            vals["dim_mode_1"] = SettingsSchema.NormalizeDimensionMode("plain");
            vals["dim_mode_2"] = SettingsSchema.NormalizeDimensionMode("无切割尺寸标注（长/宽/直径）");
            vals["dim_mode_3"] = SettingsSchema.NormalizeDimensionMode("bogus");

            vals["dim_dec_ok"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionDecimals("2"); });
            vals["dim_dec_bad"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionDecimals("4"); });

            vals["dim_off_ok"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionOffsetMm("12.5"); });
            vals["dim_off_zero"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionOffsetMm("0"); });
            vals["dim_off_over"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionOffsetMm("1001"); });

            vals["dim_opt_ok"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionOptions("黄色（ACI 2）", "125", "plain", "1", "15"); });
            vals["dim_opt_numcolor"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionOptions("30.0", "100", null, null, null); });
            vals["dim_opt_badcolor"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionOptions("0", "100", "plain", "0", "10"); });
            vals["dim_opt_badcolor2"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionOptions("256", "100", "plain", "0", "10"); });
            vals["dim_opt_badh_low"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionOptions("2", "0.05", "plain", "0", "10"); });
            vals["dim_opt_badh_high"] = CallOrError(delegate { return SettingsSchema.NormalizeDimensionOptions("2", "1001", "plain", "0", "10"); });

            Dictionary<string, object> alignIn1 = new Dictionary<string, object>(StringComparer.Ordinal);
            alignIn1["align_top_offset"] = "12.5";
            alignIn1["align_bottom_offset"] = "";
            vals["align_ok"] = CallOrError(delegate { return SettingsSchema.NormalizeAlignOptions(alignIn1); });
            Dictionary<string, object> alignIn2 = new Dictionary<string, object>(StringComparer.Ordinal);
            alignIn2["align_left_offset"] = "-1";
            vals["align_neg"] = CallOrError(delegate { return SettingsSchema.NormalizeAlignOptions(alignIn2); });
            Dictionary<string, object> alignIn3 = new Dictionary<string, object>(StringComparer.Ordinal);
            alignIn3["align_right_offset"] = "100001";
            vals["align_over"] = CallOrError(delegate { return SettingsSchema.NormalizeAlignOptions(alignIn3); });
            Dictionary<string, object> alignIn4 = new Dictionary<string, object>(StringComparer.Ordinal);
            alignIn4["align_top_offset"] = "abc";
            vals["align_bad"] = CallOrError(delegate { return SettingsSchema.NormalizeAlignOptions(alignIn4); });

            s["validators"] = vals;

            // Layout meta parse/format/save/load
            string sampleTxt =
                "前言忽略\n" +
                "客户：\n" +
                "1、川博\n" +
                "2. 公然\n" +
                "3、川博\n" +
                "材质:\n" +
                "1、PP/1.8\n" +
                "11、 A/1.2\n" +
                "数量\n" +
                "1到15\n" +
                "20\n";
            Dictionary<string, List<string>> parsed = SettingsSchema.ParseLayoutMetaTxt(sampleTxt);
            Dictionary<string, object> metaOut = new Dictionary<string, object>(StringComparer.Ordinal);
            metaOut["parsed_customers"] = ToObjList(parsed["customers"]);
            metaOut["parsed_materials"] = ToObjList(parsed["materials"]);
            metaOut["parsed_quantities"] = ToObjList(parsed["quantities"]);

            metaOut["formatted_range"] = SettingsSchema.FormatLayoutMetaTxt(
                new string[] { "川博", "公然" },
                new string[] { "PP/1.8" },
                SettingsSchema.LAYOUT_DEFAULT_QUANTITIES);
            metaOut["formatted_nonrange"] = SettingsSchema.FormatLayoutMetaTxt(
                new string[] { "川博" },
                new string[] { "A/1.2" },
                new string[] { "1", "2", "5" });

            string metaUtf8Path = Path.Combine(tempDir, "meta_utf8.txt");
            SettingsSchema.SaveLayoutMetaFile(metaUtf8Path, parsed["customers"], parsed["materials"], new string[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12" });
            Dictionary<string, List<string>> reloadedUtf8 = SettingsSchema.LoadLayoutMetaFile(metaUtf8Path);
            metaOut["reloaded_utf8_customers"] = ToObjList(reloadedUtf8["customers"]);
            metaOut["reloaded_utf8_quantities_len"] = reloadedUtf8["quantities"].Count;

            string metaGbkPath = Path.Combine(tempDir, "meta_gbk.txt");
            File.WriteAllBytes(metaGbkPath, Encoding.GetEncoding(936).GetBytes("客户\r\n1、川博\r\n材质\r\n1、奶白2.5\r\n数量\r\n1到5\r\n"));
            Dictionary<string, List<string>> reloadedGbk = SettingsSchema.LoadLayoutMetaFile(metaGbkPath);
            metaOut["reloaded_gbk_customers"] = ToObjList(reloadedGbk["customers"]);
            metaOut["reloaded_gbk_materials"] = ToObjList(reloadedGbk["materials"]);
            metaOut["reloaded_gbk_quantities"] = ToObjList(reloadedGbk["quantities"]);

            string metaBadPath = Path.Combine(tempDir, "meta_bad.txt");
            File.WriteAllText(metaBadPath, "just random text\n", Encoding.UTF8);
            metaOut["load_bad_file"] = CallOrError(delegate { return SettingsSchema.LoadLayoutMetaFile(metaBadPath); });

            string metaBomPath = Path.Combine(tempDir, "meta_bom.txt");
            File.WriteAllText(metaBomPath, "客户\r\n1、创博\r\n", new UTF8Encoding(true));
            Dictionary<string, List<string>> reloadedBom = SettingsSchema.LoadLayoutMetaFile(metaBomPath);
            metaOut["reloaded_bom_customers"] = ToObjList(reloadedBom["customers"]);

            s["layout_meta"] = metaOut;
            return s;
        }

        private static Dictionary<string, object> CollectRegistry()
        {
            Dictionary<string, object> r = new Dictionary<string, object>(StringComparer.Ordinal);
            r["default_cad_order"] = ToObjList(TaskRegistry.DefaultCadTaskOrder());

            List<object> allSpecs = new List<object>();
            for (int i = 0; i < TaskRegistry.ALL_TASK_SPECS.Length; i++)
            {
                allSpecs.Add(TaskRegistry.ALL_TASK_SPECS[i].ToDict());
            }
            r["all_specs"] = allSpecs;

            List<object> cadSpecs = new List<object>();
            for (int i = 0; i < TaskRegistry.CAD_TASK_SPECS.Length; i++)
            {
                cadSpecs.Add(TaskRegistry.CAD_TASK_SPECS[i].ToDict());
            }
            r["cad_specs"] = cadSpecs;

            List<object> jdSpecs = new List<object>();
            for (int i = 0; i < TaskRegistry.JDPAINT_TASK_SPECS.Length; i++)
            {
                jdSpecs.Add(TaskRegistry.JDPAINT_TASK_SPECS[i].ToDict());
            }
            r["jd_specs"] = jdSpecs;

            string[] customOrder = new string[] { "clean_impurity", "layout", "missing", "layout" };
            TaskPage1Tuple[] page1 = TaskRegistry.CadPage1TaskTuples(customOrder);
            List<object> p1List = new List<object>();
            for (int i = 0; i < page1.Length; i++)
            {
                p1List.Add(new List<object>(new object[] { page1[i].TaskId, page1[i].Number, page1[i].Title, page1[i].Description }));
            }
            r["page1_custom"] = p1List;

            Dictionary<string, object> tabTitles = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> kv in TaskRegistry.CadSettingsTabTitles())
            {
                tabTitles[kv.Key] = kv.Value;
            }
            r["tab_titles"] = tabTitles;

            r["get_bh_exists"] = TaskRegistry.GetTaskSpec("bh") != null;
            r["get_missing_null"] = TaskRegistry.GetTaskSpec("no_such") == null;

            r["dup_register"] = CallOrError(delegate
            {
                TaskRegistry reg = new TaskRegistry();
                TaskSpec s1 = new TaskSpec("a", 1, "A", "cad", "", null, "", null, null, true, 1, "A", "");
                reg.Register(s1);
                reg.Register(s1);
                return "unexpected";
            });
            r["empty_register"] = CallOrError(delegate
            {
                TaskRegistry reg = new TaskRegistry();
                TaskSpec s1 = new TaskSpec("", 1, "A", "cad", "", null, "", null, null, true, 1, "A", "");
                reg.Register(s1);
                return "unexpected";
            });
            return r;
        }

        private static Dictionary<string, object> CollectSettingsService(string tempDir)
        {
            Dictionary<string, object> r = new Dictionary<string, object>(StringComparer.Ordinal);
            string cfgDir = Path.Combine(tempDir, "cfg");
            Directory.CreateDirectory(cfgDir);
            string mainPath = Path.Combine(cfgDir, "settings.json");
            string bakPath = mainPath + ".bak";

            r["resolve_default"] = SettingsService.ResolveBackupPath(mainPath, null);
            r["resolve_explicit"] = SettingsService.ResolveBackupPath(mainPath, "custom.bak");
            r["resolve_empty"] = SettingsService.ResolveBackupPath("", null);

            SettingsService svc = new SettingsService(mainPath);
            // Missing both files -> null
            r["load_missing_is_null"] = (svc.Load() == null);

            // Write v1 settings with legacy hotkey Alt+0
            Dictionary<string, object> v1 = new Dictionary<string, object>(StringComparer.Ordinal);
            v1["schema_version"] = 1;
            v1["clean_impurity_hotkey"] = "Alt+0";
            v1["inset_dist"] = "4.5";
            bool saved1 = svc.Save(v1);
            r["save1_ok"] = saved1;
            r["save1_err_null"] = (svc.LastSaveError == null);

            // Load with migrate=true
            Dictionary<string, object> loadedMigrated = svc.Load(true, true);
            r["loaded_migrated"] = loadedMigrated;

            // Load with migrate=false (raw)
            Dictionary<string, object> loadedRaw = svc.Load(true, false);
            r["loaded_raw"] = loadedRaw;

            // Save v2 -> creates backup of v1
            Dictionary<string, object> v2 = new Dictionary<string, object>(StringComparer.Ordinal);
            v2["schema_version"] = 2;
            v2["inset_dist"] = "8.0";
            bool saved2 = svc.Save(v2);
            r["save2_ok"] = saved2;
            r["bak_exists_after_save2"] = File.Exists(bakPath);

            // Corrupt main file -> CopySettingsBackup must return false and NOT overwrite valid .bak
            File.WriteAllText(mainPath, "{corrupt json!!!", Encoding.UTF8);
            r["backup_corrupt_returns_false"] = svc.Backup();

            // Load must fall back to .bak, emit warnings, self-heal main, and migrate Alt+0 -> Alt+Q
            Dictionary<string, object> recovered = svc.Load(true, true);
            r["recovered"] = recovered;
            r["recovered_warning_count"] = svc.Warnings.Count;
            Dictionary<string, object> healedMain = svc.ReadRaw();
            r["healed_main_inset_dist"] = healedMain["inset_dist"];

            // Lock timeout test (hold lock on background thread)
            object heldLock = new object();
            ManualResetEvent lockedEvent = new ManualResetEvent(false);
            ManualResetEvent releaseEvent = new ManualResetEvent(false);
            Thread holder = new Thread(delegate()
            {
                lock (heldLock)
                {
                    lockedEvent.Set();
                    releaseEvent.WaitOne(10000);
                }
            });
            holder.Start();
            lockedEvent.WaitOne(5000);
            bool acquired = SettingsService.AcquireLock(heldLock, 0.1);
            r["acquire_locked_returns_false"] = !acquired;
            releaseEvent.Set();
            holder.Join(5000);

            r["acquire_unlocked_returns_true"] = SettingsService.AcquireLock(heldLock, 0.1);
            Monitor.Exit(heldLock);
            return r;
        }

        private static Dictionary<string, object> CollectStateMachine()
        {
            Dictionary<string, object> r = new Dictionary<string, object>(StringComparer.Ordinal);
            AppStateMachine sm = new AppStateMachine("cad");

            List<object> events = new List<object>();
            StateChangeListener listener = delegate(string ev, Dictionary<string, object> snap)
            {
                events.Add(ev + ":" + Convert.ToString(snap["cad_phase"], CultureInfo.InvariantCulture) + ":" + Convert.ToString(snap["active_page"], CultureInfo.InvariantCulture));
            };
            StateChangeListener badListener = delegate(string ev, Dictionary<string, object> snap)
            {
                throw new InvalidOperationException("listener boom");
            };
            sm.AddListener(badListener);
            sm.AddListener(listener);

            r["initial"] = sm.Snapshot();
            string reason;
            r["can_start_initial"] = sm.CanStartCadTask(out reason);
            r["finish_from_idle_err"] = CallOrError(delegate { return sm.FinishCadTask("done"); });
            r["cancel_from_idle"] = sm.RequestCancel();

            r["after_start_bh"] = sm.StartCadTask("bh", 100.5);
            r["start_while_running_err"] = CallOrError(delegate { return sm.StartCadTask("inset", 101.0); });
            r["switch_page_while_running_err"] = CallOrError(delegate { return sm.SetActivePage("settings", false); });
            r["can_switch_while_running"] = sm.CanSwitchPage("settings", out reason);

            r["req_cancel_1"] = sm.RequestCancel();
            r["phase_after_cancel_req"] = sm.CadPhase;
            r["req_cancel_2"] = sm.RequestCancel();
            r["after_finish_cancelled"] = sm.FinishCadTask("cancelled");
            r["unknown_outcome_err"] = CallOrError(delegate { return sm.FinishCadTask("weird"); });

            sm.StartCadTask("layout", 200.0);
            r["after_finish_error"] = sm.FinishCadTask("error", "boom msg");
            sm.StartCadTask("cut", 300.0);
            r["after_finish_done"] = sm.FinishCadTask("done");

            r["switch_page_idle_changed"] = sm.SetActivePage("settings", false);
            r["switch_page_same_noop"] = sm.SetActivePage("settings", false);
            r["switch_page_blank_err"] = CallOrError(delegate { return sm.SetActivePage("   ", false); });

            r["samecolor_set_true"] = sm.SetSamecolorBusy(true);
            r["samecolor_set_same_noop"] = sm.SetSamecolorBusy(true);
            r["start_while_samecolor_err"] = CallOrError(delegate { return sm.StartCadTask("bh", 400.0); });
            r["force_page_while_samecolor"] = sm.SetActivePage("jdpaint", true);
            r["samecolor_set_false"] = sm.SetSamecolorBusy(false);

            r["compat_busy_true"] = sm.SetCadBusyCompat(true, "inset");
            r["compat_busy_false"] = sm.SetCadBusyCompat(false, null);

            r["compat_cancel_true"] = sm.SetCadBusyCompat(true, "bh");
            sm.RequestCancel();
            r["compat_cancel_false"] = sm.SetCadBusyCompat(false, null);

            r["after_reset"] = sm.Reset();
            int countAfterReset = events.Count;
            sm.Reset();
            r["reset_noop_no_event"] = (events.Count == countAfterReset);
            r["events"] = events;
            r["remove_listener_ok"] = sm.RemoveListener(listener);
            r["remove_listener_again"] = sm.RemoveListener(listener);
            return r;
        }
    }
}
