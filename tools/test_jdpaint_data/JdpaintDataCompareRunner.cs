using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Infra.Storage;
using PureCS.Jdpaint;

namespace PureCS.Jdpaint.Tests
{
    internal static class JdpaintDataCompareRunner
    {
        private delegate object ValueFunc();

        private static Dictionary<string, object> CallOrErr(ValueFunc fn)
        {
            Dictionary<string, object> res = new Dictionary<string, object>(StringComparer.Ordinal);
            try
            {
                res["ok"] = true;
                res["value"] = fn();
            }
            catch (Exception ex)
            {
                res["ok"] = false;
                res["error"] = ex.Message;
            }
            return res;
        }

        private static List<object> GroupsToJson(IList<TemplateDetailGroup> groups)
        {
            List<object> list = new List<object>();
            if (groups == null)
            {
                return list;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                TemplateDetailGroup g = groups[i];
                List<object> rows = new List<object>();
                for (int r = 0; r < g.Rows.Length; r++)
                {
                    List<object> pair = new List<object>(2);
                    pair.Add(g.Rows[r].Key);
                    pair.Add(g.Rows[r].Value);
                    rows.Add(pair);
                }
                List<object> entry = new List<object>(3);
                entry.Add(g.Section);
                entry.Add(rows);
                entry.Add((long)g.Columns);
                list.Add(entry);
            }
            return list;
        }

        private static Dictionary<string, object> DetailResultToJson(TemplateDetailResult r)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            d["groups"] = GroupsToJson(r.Groups);
            d["matched_path_name"] = string.IsNullOrEmpty(r.MatchedMthPath) ? "" : Path.GetFileName(r.MatchedMthPath);
            d["has_mtime"] = r.MatchedMthMtime > 0.0;
            d["source_kind"] = r.SourceKind;
            d["has_cal_at"] = !string.IsNullOrEmpty(r.CalibratedAt);
            return d;
        }

        private static Dictionary<string, object> CollectParameters()
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            double[] fmtSamples = new double[] { 0.0, -0.0, -0.0000000005, 16000.0, 25.0, 0.02, 1.23456789, 3.140000 };
            List<object> fmtOut = new List<object>();
            for (int i = 0; i < fmtSamples.Length; i++)
            {
                fmtOut.Add(JdpaintParameters.FormatNumber(fmtSamples[i]));
            }
            d["format_samples"] = fmtOut;

            Dictionary<string, object> choices = new Dictionary<string, object>(StringComparer.Ordinal);
            choices["radius_comp"] = CallOrErr(delegate { return RadiusCompensation.Coerce(" 向 外 偏 移 ", "半径补偿"); });
            choices["approach_method"] = CallOrErr(delegate { return ApproachMethod.Coerce("圆弧", "逼近方式"); });
            choices["cutting_dir"] = CallOrErr(delegate { return CuttingDirection.Coerce("顺铣优先", "走刀方向"); });
            choices["order"] = CallOrErr(delegate { return MachiningOrder.Coerce("高度优先", "加工顺序"); });
            choices["ramping"] = CallOrErr(delegate { return RampingMode.Coerce("圆弧相切", "进刀方式"); });
            choices["approach_style"] = CallOrErr(delegate { return ApproachStyle.Coerce("直线相切", "进刀方式"); });
            choices["approach_fail"] = CallOrErr(delegate { return ApproachFailure.Coerce("忽略进刀", "计算失败时"); });
            choices["approach_pos"] = CallOrErr(delegate { return ApproachPosition.Coerce("左上角", "进刀位置"); });
            choices["invalid_choice"] = CallOrErr(delegate { return ApproachMethod.Coerce("螺旋", "逼近方式"); });
            d["choices"] = choices;

            Dictionary<string, object> nums = new Dictionary<string, object>(StringComparer.Ordinal);
            nums["ok_str"] = CallOrErr(delegate { return JdpaintParameters.Number(" 12.5 ", "深度", 0.0, 100.0, true); });
            nums["ok_sci"] = CallOrErr(delegate { return JdpaintParameters.Number("1.5e2", "深度", 0.0, 200.0, true); });
            nums["ok_dot"] = CallOrErr(delegate { return JdpaintParameters.Number(".25", "深度", 0.0, 10.0, true); });
            nums["ok_int"] = CallOrErr(delegate { return (long)JdpaintParameters.NumberInt("16000.0", "转速", 0.0, 200000.0, true); });
            nums["err_null"] = CallOrErr(delegate { return JdpaintParameters.Number(null, "深度", 0.0, 100.0, true); });
            nums["err_bool"] = CallOrErr(delegate { return JdpaintParameters.Number(true, "深度", 0.0, 100.0, true); });
            nums["err_str"] = CallOrErr(delegate { return JdpaintParameters.Number("12abc", "深度", 0.0, 100.0, true); });
            nums["err_nan"] = CallOrErr(delegate { return JdpaintParameters.Number(double.NaN, "深度", null, null, true); });
            nums["err_inf"] = CallOrErr(delegate { return JdpaintParameters.Number(double.PositiveInfinity, "深度", null, null, true); });
            nums["err_min"] = CallOrErr(delegate { return JdpaintParameters.Number(-1.0, "余量", 0.0, 100.0, true); });
            nums["err_max"] = CallOrErr(delegate { return JdpaintParameters.Number(101.0, "余量", 0.0, 100.0, true); });
            nums["err_zero"] = CallOrErr(delegate { return JdpaintParameters.Number(0.0, "余量", null, null, false); });
            nums["err_nonint"] = CallOrErr(delegate { return (long)JdpaintParameters.NumberInt(1.5, "转速", 0.0, 200000.0, true); });
            d["numbers"] = nums;

            Dictionary<string, object> bools = new Dictionary<string, object>(StringComparer.Ordinal);
            bools["b_true"] = CallOrErr(delegate { return JdpaintParameters.Boolean(true, "开关"); });
            bools["b_false"] = CallOrErr(delegate { return JdpaintParameters.Boolean(false, "开关"); });
            bools["b_one"] = CallOrErr(delegate { return JdpaintParameters.Boolean(1L, "开关"); });
            bools["b_zero"] = CallOrErr(delegate { return JdpaintParameters.Boolean(0L, "开关"); });
            bools["err_str"] = CallOrErr(delegate { return JdpaintParameters.Boolean("true", "开关"); });
            bools["err_two"] = CallOrErr(delegate { return JdpaintParameters.Boolean(2L, "开关"); });
            d["booleans"] = bools;

            Dictionary<string, object> names = new Dictionary<string, object>(StringComparer.Ordinal);
            names["clean_ctrl"] = CallOrErr(delegate { return JdpaintParameters.CleanText("a\nb", "字段"); });
            names["tpl_empty"] = CallOrErr(delegate { return JdpaintParameters.ValidateNativeTemplate("  "); });
            names["tpl_ok"] = CallOrErr(delegate { return JdpaintParameters.ValidateNativeTemplate(" 15-40-0.15(45度) "); });
            names["tpl_bad"] = CallOrErr(delegate { return JdpaintParameters.ValidateNativeTemplate("a/b"); });
            names["tpl_long"] = CallOrErr(delegate { return JdpaintParameters.ValidateNativeTemplate(new string('A', 81)); });
            names["scheme_dot"] = CallOrErr(delegate { return JdpaintParameters.ValidateSchemeName("."); });
            names["scheme_ddot"] = CallOrErr(delegate { return JdpaintParameters.ValidateSchemeName(".."); });
            names["scheme_bad"] = CallOrErr(delegate { return JdpaintParameters.ValidateSchemeName("x:y"); });
            d["names"] = names;

            Scheme def = JdpaintParameters.DefaultScheme();
            d["default_scheme"] = def.ToDict();
            d["roundtrip_scheme"] = Scheme.FromDict(def.ToDict()).ToDict();

            // Legacy path dict missing optional keys -> defaults apply
            Dictionary<string, object> legacyPath = new Dictionary<string, object>(StringComparer.Ordinal);
            legacyPath["radius_compensation"] = "向内偏移";
            legacyPath["define_compensation"] = 1L;
            legacyPath["compensation_value"] = 0.25;
            legacyPath["retain_curve_height"] = 0L;
            legacyPath["cut_from_bottom"] = true;
            d["legacy_path"] = PathParameters.FromDict(legacyPath).ToDict();

            // Explicit null optional key must fail just like Python dict.get(k, default)
            Dictionary<string, object> nullPath = new Dictionary<string, object>(legacyPath, StringComparer.Ordinal);
            nullPath["approach_style"] = null;
            d["null_optional_path"] = CallOrErr(delegate { return PathParameters.FromDict(nullPath).ToDict(); });
            return d;
        }

        private static Dictionary<string, object> CollectToolLibrary(string fixtureDir)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            d["magic"] = Encoding.ASCII.GetString(ToolLibraryReader.MAGIC);
            d["fmt_6"] = new List<object>(new object[]
            {
                ToolLibraryReader.FormatNumber(0.0),
                ToolLibraryReader.FormatNumber(4.0),
                ToolLibraryReader.FormatNumber(1.2345678),
                ToolLibraryReader.FormatNumber(-0.0000004)
            });

            string goodTst = Path.Combine(fixtureDir, "good_ToolLib.tst");
            ToolLibrary lib = ToolLibraryReader.ParseToolLibrary(goodTst);
            d["tool_count"] = (long)lib.ToolCount;
            d["group_names"] = lib.GroupNames();
            Tool t = lib.GetTool("平底刀", "[平底]JD-4.00");
            d["tool_type"] = t.ToolType;
            List<object> disp = new List<object>();
            KeyValuePair<string, string>[] dv = t.DisplayValues();
            for (int i = 0; i < dv.Length; i++)
            {
                disp.Add(new List<object>(new object[] { dv[i].Key, dv[i].Value }));
            }
            d["display_values"] = disp;

            string resolved;
            Tool direct = ToolLibraryReader.FindToolInLibrary(lib, "平底刀", "[平底]JD-4.00", null, out resolved);
            d["find_direct"] = new List<object>(new object[] { direct != null ? direct.Name : "", resolved ?? "" });
            Tool fallback = ToolLibraryReader.FindToolInLibrary(lib, "不存在组", "[锥度平底]JD-15-0.4", null, out resolved);
            d["find_fallback"] = new List<object>(new object[] { fallback != null ? fallback.Name : "", resolved ?? "" });
            Tool missing = ToolLibraryReader.FindToolInLibrary(lib, "平底刀", "NO_SUCH", null, out resolved);
            d["find_missing"] = missing == null;

            d["err_missing_group"] = CallOrErr(delegate { return lib.GetTool("空组2", "x").Name; });
            d["err_missing_tool"] = CallOrErr(delegate { return lib.GetTool("平底刀", "no_tool").Name; });

            string[] badFiles = new string[]
            {
                "bad_short.tst",
                "bad_magic.tst",
                "bad_groups_zero.tst",
                "bad_no_nul.tst",
                "bad_gbk.tst",
                "bad_nan.tst",
                "bad_dup_group.tst",
                "bad_dup_tool.tst",
                "bad_all_empty.tst"
            };
            Dictionary<string, object> badRes = new Dictionary<string, object>(StringComparer.Ordinal);
            for (int i = 0; i < badFiles.Length; i++)
            {
                string fpath = Path.Combine(fixtureDir, badFiles[i]);
                badRes[badFiles[i]] = CallOrErr(delegate { return ToolLibraryReader.ParseToolLibrary(fpath).ToolCount; });
            }
            d["bad_files"] = badRes;

            // Settings path save/load/clear
            string cfgDir = Path.Combine(fixtureDir, "cs_tool_cfg");
            Directory.CreateDirectory(cfgDir);
            ToolLibraryReader.SettingsFolderOverride = delegate { return cfgDir; };
            try
            {
                d["saved_tool_initial"] = ToolLibraryReader.LoadSavedPath();
                string savedTool = ToolLibraryReader.SaveLibraryPath(goodTst);
                d["saved_tool_after_save"] = Path.GetFileName(savedTool);
                d["saved_tool_loaded"] = Path.GetFileName(ToolLibraryReader.LoadSavedPath());
                d["clear_tool_1"] = ToolLibraryReader.ClearSavedPath();
                d["clear_tool_2"] = ToolLibraryReader.ClearSavedPath();
                d["saved_tool_after_clear"] = ToolLibraryReader.LoadSavedPath();

                string mthPath = Path.Combine(fixtureDir, "sample.mth");
                d["saved_mth_initial"] = ToolLibraryReader.LoadSavedMthPath();
                string savedMth = ToolLibraryReader.SaveMthPath(mthPath);
                d["saved_mth_after_save"] = Path.GetFileName(savedMth);
                d["saved_mth_loaded"] = Path.GetFileName(ToolLibraryReader.LoadSavedMthPath());
                d["clear_mth_1"] = ToolLibraryReader.ClearSavedMthPath();
                d["clear_mth_2"] = ToolLibraryReader.ClearSavedMthPath();
                d["saved_mth_after_clear"] = ToolLibraryReader.LoadSavedMthPath();

                // Corrupt settings JSON returns empty string
                File.WriteAllText(ToolLibraryReader.SettingsPath(), "{bad", Encoding.UTF8);
                d["saved_tool_corrupt"] = ToolLibraryReader.LoadSavedPath();
            }
            finally
            {
                ToolLibraryReader.SettingsFolderOverride = null;
            }
            return d;
        }

        private static Dictionary<string, object> CollectSchemeStore(string fixtureDir)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            d["schema_version"] = (long)SchemeStore.SCHEMA_VERSION;
            string cfgDir = Path.Combine(fixtureDir, "cs_scheme_cfg");
            Directory.CreateDirectory(cfgDir);
            ToolLibraryReader.SettingsFolderOverride = delegate { return cfgDir; };
            try
            {
                d["default_path_matches_settings"] = string.Equals(
                    Path.GetDirectoryName(SchemeStore.DefaultStorePath()),
                    ToolLibraryReader.SettingsFolder(),
                    StringComparison.OrdinalIgnoreCase);

                string storePath = Path.Combine(cfgDir, "schemes.json");
                SchemeStore store = new SchemeStore(storePath);
                List<SchemeIssue> issues;
                List<Scheme> emptyLoad = store.Load(out issues);
                d["empty_load_counts"] = new List<object>(new object[] { (long)emptyLoad.Count, (long)issues.Count });

                Scheme s1 = JdpaintParameters.DefaultScheme("方案甲");
                store.Save(s1, new List<Scheme>());
                d["bak_after_first"] = File.Exists(storePath + ".bak");

                Scheme s2 = new Scheme(
                    "方案乙",
                    new ContourParameters("向内偏移", 0.5, 18.0, 10.0, 0.2),
                    new ToolParameters("平底刀", "[平底]JD-4.00", "直线", 0.02, "顺铣优先", "高度优先"),
                    new CuttingParameters(18000, 8.5, 2.0, 1.0, 0.4, 15.0, "圆弧相切"),
                    new PathParameters("向内偏移", true, 0.3, true, true, "直线相切", 3.0, 4.0, 60.0, "忽略进刀", "左下角"),
                    JdpaintParameters.EXECUTION_NATIVE,
                    "逆铣模板");
                List<Scheme> saved = store.Save(s2, new List<Scheme>(new Scheme[] { s1 }));
                d["saved_names"] = new List<object>(new object[] { saved[0].Name, saved[1].Name });
                d["bak_after_second"] = File.Exists(storePath + ".bak");

                // Save cross-check file for Python to read back
                File.Copy(storePath, Path.Combine(fixtureDir, "cs_written_schemes.json"), true);

                // Corrupt main JSON -> recover from .bak
                File.WriteAllBytes(storePath, Encoding.UTF8.GetBytes("{ this is not json"));
                List<Scheme> rec1 = store.Load(out issues);
                d["recover_corrupt_json"] = new List<object>(new object[] { (long)issues.Count, rec1.Count > 0 ? rec1[0].Name : "" });

                // Root array -> recover from .bak
                File.WriteAllBytes(storePath, Encoding.UTF8.GetBytes("[]"));
                List<Scheme> rec2 = store.Load(out issues);
                d["recover_root_array"] = new List<object>(new object[] { (long)issues.Count, rec2.Count > 0 ? rec2[0].Name : "" });

                // Read V2-written file with corrupt entry + duplicate name + non-string name
                string v2MixedPath = Path.Combine(fixtureDir, "v2_mixed_schemes.json");
                SchemeStore mixedStore = new SchemeStore(v2MixedPath);
                List<Scheme> mixedSchemes = mixedStore.Load(out issues);
                List<object> mixedNames = new List<object>();
                for (int i = 0; i < mixedSchemes.Count; i++) mixedNames.Add(mixedSchemes[i].Name);
                List<object> mixedIssues = new List<object>();
                for (int i = 0; i < issues.Count; i++) mixedIssues.Add(issues[i].Display());
                d["mixed_names"] = mixedNames;
                d["mixed_issues"] = mixedIssues;

                // Preserve corrupt entries when saving into copy
                string mixedCopy = Path.Combine(cfgDir, "mixed_copy.json");
                File.Copy(v2MixedPath, mixedCopy, true);
                SchemeStore preserveStore = new SchemeStore(mixedCopy);
                List<Scheme> psLoaded = preserveStore.Load(out issues);
                preserveStore.Save(JdpaintParameters.DefaultScheme("方案丙"), psLoaded);
                Dictionary<string, object> reloadedRaw = MiniJson.Parse(File.ReadAllText(mixedCopy, Encoding.UTF8)) as Dictionary<string, object>;
                List<object> reloadedEntries = reloadedRaw["schemes"] as List<object>;
                d["preserved_entry_count"] = (long)reloadedEntries.Count;

                // Delete existing & missing
                d["delete_ok"] = preserveStore.Delete("方案丙", new List<Scheme>(new Scheme[] { JdpaintParameters.DefaultScheme("方案甲"), JdpaintParameters.DefaultScheme("方案丙") })).Count;
                d["delete_missing"] = CallOrErr(delegate { return preserveStore.Delete("不存在", new List<Scheme>()).Count; });

                // RequireExactTool
                ToolLibrary lib = ToolLibraryReader.ParseToolLibrary(Path.Combine(fixtureDir, "good_ToolLib.tst"));
                Scheme exactOk = new Scheme(
                    "精准",
                    new ContourParameters(),
                    new ToolParameters("平底刀", "[平底]JD-4.00"),
                    new CuttingParameters(),
                    new PathParameters());
                d["require_exact_ok"] = SchemeStore.RequireExactTool(lib, exactOk).Name;
                d["require_exact_fail"] = CallOrErr(delegate { return SchemeStore.RequireExactTool(lib, JdpaintParameters.DefaultScheme("缺刀")).Name; });
            }
            finally
            {
                ToolLibraryReader.SettingsFolderOverride = null;
            }
            return d;
        }

        private static Dictionary<string, object> CollectMethodLibrary(string fixtureDir)
        {
            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            d["magic"] = Encoding.ASCII.GetString(MethodLibrary.MAGIC);
            d["generic_groups"] = new List<string>(MethodLibrary.GENERIC_GROUPS);
            d["cal_file_name"] = MethodLibrary.CALIBRATION_CACHE_FILE_NAME;

            // Truncated invalid GBK byte sequence with ignore semantics
            byte[] gbkSample = new byte[] { 0xC2, 0xB7, 0xBE, 0xB6, 0x81, 0x20, 0x00, 0x41, 0x42 };
            d["decode_gbk_z"] = MethodLibrary.DecodeGbkZ(gbkSample);

            d["trunc_empty"] = MethodLibrary.IsMthTruncated(new byte[0]);
            byte[] badG = new byte[MethodLibrary.MTH_DATA_START];
            Array.Copy(MethodLibrary.MAGIC, 0, badG, 0, MethodLibrary.MAGIC.Length);
            Array.Copy(BitConverter.GetBytes(999), 0, badG, 188, 4);
            d["trunc_bad_groups"] = MethodLibrary.IsMthTruncated(badG);

            string sampleMth = Path.Combine(fixtureDir, "sample.mth");
            string badMth = Path.Combine(fixtureDir, "bad.mth");
            string zeroMth = Path.Combine(fixtureDir, "zero.mth");
            string emptyMth = Path.Combine(fixtureDir, "empty.mth");

            d["validate_good"] = MethodLibrary.ValidateMthFile(sampleMth);
            d["validate_bad"] = MethodLibrary.ValidateMthFile(badMth);
            d["read_empty_err"] = CallOrErr(delegate { return MethodLibrary.ReadMthCached(emptyMth).Length; });

            byte[] sampleBytes = File.ReadAllBytes(sampleMth);
            d["trunc_sample"] = MethodLibrary.IsMthTruncated(sampleBytes);
            d["iter_bad_magic_count"] = (long)MethodLibrary.IterMthMethods(Encoding.ASCII.GetBytes("NOPE")).Count;

            MthChoicesResult choicesRes = MethodLibrary.ReadMthTemplateChoicesWithPath(new string[] { sampleMth }, null);
            List<object> choiceDicts = new List<object>();
            for (int i = 0; i < choicesRes.Choices.Count; i++)
            {
                choiceDicts.Add(choicesRes.Choices[i].ToDict());
            }
            d["choices"] = choiceDicts;
            d["choices_hit"] = Path.GetFileName(choicesRes.HitPath);

            ToolLibrary lib = ToolLibraryReader.ParseToolLibrary(Path.Combine(fixtureDir, "good_ToolLib.tst"));
            string[] cands = new string[] { sampleMth };

            d["detail_ccw"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("逆铣模板", cands, null, null, null, false));
            d["detail_cw"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("顺铣模板", cands, null, null, null, false));
            d["detail_noncontour"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("非轮廓模板", cands, null, null, null, false));
            d["detail_surface"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("曲面精加工模板", cands, null, null, null, false));
            d["detail_with_lib"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("无直径模板", cands, lib, null, null, false));
            d["detail_zero"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("零值模板", new string[] { zeroMth }, null, null, null, false));
            d["detail_heuristic"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("15-40-0.15(45度)", new string[0], null, null, null, false));
            d["detail_heuristic_digits"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("15", new string[0], null, null, null, false));
            d["detail_heuristic_date"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("2026-01", new string[] { Path.Combine(fixtureDir, "short_hdr.mth") }, null, null, null, false));
            d["detail_scheme_fallback"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("不在库模板", new string[0], null, JdpaintParameters.DefaultScheme("兜底"), null, false));

            // Calibration cache & corrupt backup
            string calDir = Path.Combine(fixtureDir, "cs_cal_cfg");
            Directory.CreateDirectory(calDir);
            string calMthCopy = Path.Combine(calDir, "Method.mth");
            File.Copy(zeroMth, calMthCopy, true);
            ToolLibraryReader.SettingsFolderOverride = delegate { return calDir; };
            try
            {
                List<TemplateDetailGroup> calGroups = new List<TemplateDetailGroup>();
                calGroups.Add(new TemplateDetailGroup("1 轮廓切割", new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>("加工深度", "12.5 mm")
                }, 2));
                d["cal_save_ok"] = MethodLibrary.SaveCalibratedTemplateDetails("零值模板", calGroups, calMthCopy);
                d["cal_hit"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("零值模板", new string[] { calMthCopy }, null, null, null, true));

                // Modify file size -> stamp invalidates cache
                using (FileStream fs = new FileStream(calMthCopy, FileMode.Append, FileAccess.Write))
                {
                    fs.WriteByte(0);
                    fs.WriteByte(0);
                }
                MethodLibrary.ClearMthCache();
                d["cal_invalidated"] = DetailResultToJson(MethodLibrary.ParseNativeTemplateDetailsWithSource("零值模板", new string[] { calMthCopy }, null, null, null, true));

                // Corrupt calibration cache backup
                string calCorruptDir = Path.Combine(fixtureDir, "cs_cal_corrupt");
                Directory.CreateDirectory(calCorruptDir);
                ToolLibraryReader.SettingsFolderOverride = delegate { return calCorruptDir; };
                string calPath = MethodLibrary.CalibrationCachePath();
                File.WriteAllText(calPath, "{bad-json", Encoding.UTF8);
                d["corrupt_cal_read_empty"] = MethodLibrary.ReadCalibrationStore().Count == 0;
                Dictionary<string, object> okData = new Dictionary<string, object>(StringComparer.Ordinal);
                okData["ok"] = new Dictionary<string, object>(StringComparer.Ordinal);
                MethodLibrary.WriteCalibrationStore(okData);
                d["corrupt_cal_bak_exists"] = File.Exists(calPath + ".corrupt");
            }
            finally
            {
                ToolLibraryReader.SettingsFolderOverride = null;
            }

            // VirtualStore newer preference
            string vsDir = Path.Combine(fixtureDir, "vs_test");
            string oldInstallMth = Path.Combine(Path.Combine(vsDir, "Program Files (x86)"), "Method.mth");
            string newVsMth = Path.Combine(Path.Combine(vsDir, "VirtualStore"), "Method.mth");
            string oldTst = Path.Combine(Path.Combine(vsDir, "Program Files (x86)"), "ToolLib.tst");
            ToolLibraryReader.SavedMthPathOverride = delegate { return ""; };
            MethodLibrary.ExpandVarsOverride = delegate(string tmpl)
            {
                return tmpl.IndexOf("VirtualStore", StringComparison.Ordinal) >= 0 ? newVsMth : tmpl;
            };
            try
            {
                ToolLibrary fakeLib = new ToolLibrary(oldTst, new ToolGroup[0]);
                List<string> gotCands = MethodLibrary.GetMthCandidates(fakeLib);
                d["mth_vs_first"] = gotCands.Count > 0 && string.Equals(
                    Path.GetFullPath(gotCands[0]),
                    Path.GetFullPath(newVsMth),
                    StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                ToolLibraryReader.SavedMthPathOverride = null;
                MethodLibrary.ExpandVarsOverride = null;
            }

            return d;
        }

        public static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.Error.WriteLine("Usage: JdpaintDataCompareRunner <fixtureDir>");
                return 2;
            }
            try
            {
                string fixtureDir = args[0];
                Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
                root["parameters"] = CollectParameters();
                root["tool_library"] = CollectToolLibrary(fixtureDir);
                root["scheme_store"] = CollectSchemeStore(fixtureDir);
                root["method_library"] = CollectMethodLibrary(fixtureDir);

                string json = MiniJson.Serialize(root, true, true, -1);
                Console.OutputEncoding = Encoding.UTF8;
                Console.WriteLine(json);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("EX_TYPE=" + ex.GetType().FullName);
                Console.Error.WriteLine("EX_MSG=" + ex.Message);
                if (ex.InnerException != null)
                {
                    Console.Error.WriteLine("INNER=" + ex.InnerException.GetType().FullName + ": " + ex.InnerException.Message);
                }
                Console.Error.WriteLine("STACK=" + ex.StackTrace);
                return 3;
            }
        }
    }
}
