using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using PureCS.App;
using PureCS.Contracts;
using PureCS.Infra.Storage;

namespace PureCS.Tests.AppContractsUnit
{
    internal static class AppContractsUnitRunner
    {
        private static int _passed;
        private static int _failed;

        private delegate void ActionDelegate();

        private static int Main()
        {
            string tempDir = Path.Combine(
                Path.GetTempPath(),
                "purecs_app_contracts_unit_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                Run("DefaultsAndLayerHelpers", delegate { TestDefaultsAndLayerHelpers(); });
                Run("VersionInfo", delegate { TestVersionInfo(); });
                Run("TypesAndTaskResult", delegate { TestTypesAndTaskResult(); });
                Run("ChineseErrorFormatter", delegate { TestChineseErrorFormatter(); });
                Run("MiniJsonRoundtripAndTypes", delegate { TestMiniJsonRoundtripAndTypes(); });
                Run("MiniJsonErrorHandling", delegate { TestMiniJsonErrorHandling(); });
                Run("AtomicJsonWriteReadAndBackup", delegate { TestAtomicJsonWriteReadAndBackup(tempDir); });
                Run("AtomicJsonMigration", delegate { TestAtomicJsonMigration(); });
                Run("SettingsSchemaNormalizers", delegate { TestSettingsSchemaNormalizers(); });
                Run("SettingsSchemaLayoutMeta", delegate { TestSettingsSchemaLayoutMeta(); });
                Run("SettingsSchemaValidators", delegate { TestSettingsSchemaValidators(); });
                Run("SettingsSchemaMetaFileIo", delegate { TestSettingsSchemaMetaFileIo(tempDir); });
                Run("TaskRegistry", delegate { TestTaskRegistry(); });
                Run("SettingsServiceAndLock", delegate { TestSettingsServiceAndLock(tempDir); });
                Run("AppStateMachine", delegate { TestAppStateMachine(); });
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("CLEANUP_WARN: " + ex.Message);
                }
            }

            Console.WriteLine("SUMMARY: PASSED=" + _passed + " FAILED=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, ActionDelegate test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("FAIL " + name + ": " + ex.Message);
            }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond)
            {
                throw new InvalidOperationException(msg);
            }
        }

        private static void AssertEqual(object expected, object actual, string msg)
        {
            if (!object.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    msg + " (expected=" + (expected ?? "<null>") + ", actual=" + (actual ?? "<null>") + ")");
            }
        }

        private static void AssertThrows(ActionDelegate fn, string msg)
        {
            bool threw = false;
            try
            {
                fn();
            }
            catch (Exception)
            {
                threw = true;
            }
            if (!threw)
            {
                throw new InvalidOperationException("Expected exception: " + msg);
            }
        }

        private static void TestDefaultsAndLayerHelpers()
        {
            Assert(!string.IsNullOrEmpty(Defaults.INSET_DEFAULT_LAYER), "INSET_DEFAULT_LAYER non-empty");
            Assert(!string.IsNullOrEmpty(Defaults.CUT_DEFAULT_LAYER), "CUT_DEFAULT_LAYER non-empty");
            Assert(!string.IsNullOrEmpty(Defaults.ALIGN_DEFAULT_LAYER), "ALIGN_DEFAULT_LAYER non-empty");
            Assert(!string.IsNullOrEmpty(Defaults.LAYOUT_DEFAULT_LAYER), "LAYOUT_DEFAULT_LAYER non-empty");
            Assert(!string.IsNullOrEmpty(Defaults.FRAME_DEFAULT_LAYER), "FRAME_DEFAULT_LAYER non-empty");
            Assert(!string.IsNullOrEmpty(Defaults.DIMENSION_DEFAULT_LAYER), "DIMENSION_DEFAULT_LAYER non-empty");
            Assert(!string.IsNullOrEmpty(Defaults.CLEAN_DEFAULT_LAYER), "CLEAN_DEFAULT_LAYER non-empty");
            Assert(!string.IsNullOrEmpty(Defaults.CLEAN_OUTPUT_DEFAULT_LAYER), "CLEAN_OUTPUT_DEFAULT_LAYER non-empty");

            Assert(Defaults.BH_DEFAULT_COLOR >= 1 && Defaults.BH_DEFAULT_COLOR <= 255, "BH color ACI range");
            Assert(Defaults.INSET_DEFAULT_COLOR >= 1 && Defaults.INSET_DEFAULT_COLOR <= 255, "INSET color ACI range");
            Assert(Defaults.ALIGN_AUTO_LABEL_DEFAULT_COLOR >= 1 && Defaults.ALIGN_AUTO_LABEL_DEFAULT_COLOR <= 255, "ALIGN color ACI range");
            Assert(Defaults.DIMENSION_DEFAULT_COLOR >= 1 && Defaults.DIMENSION_DEFAULT_COLOR <= 255, "DIMENSION color ACI range");
            Assert(Defaults.CLEAN_DEFAULT_COLOR >= 1 && Defaults.CLEAN_DEFAULT_COLOR <= 255, "CLEAN color ACI range");
            Assert(Defaults.PICK_HIGHLIGHT_DEFAULT_COLOR >= 1 && Defaults.PICK_HIGHLIGHT_DEFAULT_COLOR <= 255, "PICK_HL color ACI range");

            AssertEqual("Alt+Q", Defaults.CLEAN_IMPURITY_DEFAULT_HOTKEY, "default clean hotkey");
            Assert(Defaults.CLEAN_IMPURITY_LEGACY_HOTKEYS.Length >= 1, "legacy hotkey list non-empty");
            AssertEqual("dash", Defaults.PICK_HIGHLIGHT_DEFAULT_MODE, "default pick highlight mode");

            AssertEqual("", Defaults.NormalizeLayerName(null), "null layer name -> empty");
            AssertEqual("fallback", Defaults.NormalizeLayerName("   ", "fallback"), "whitespace -> fallback");
            AssertEqual("Layer1", Defaults.NormalizeLayerName("  Layer1  ", "fallback"), "trimmed layer name");

            Assert(Defaults.IsSameLayer(" cut ", "CUT"), "IsSameLayer trims and ignores case");
            Assert(!Defaults.IsSameLayer("", ""), "IsSameLayer empty is false");
            Assert(!Defaults.IsSameLayer(null, null), "IsSameLayer null is false");
            Assert(!Defaults.IsSameLayer("A", "B"), "IsSameLayer different");
        }

        private static void TestVersionInfo()
        {
            Assert(VersionInfo.VERSION.StartsWith("V", StringComparison.Ordinal), "VERSION starts with V");
            AssertEqual("V" + VersionInfo.PRODUCT_VERSION, VersionInfo.VERSION, "VERSION matches V+PRODUCT_VERSION");
            Assert(VersionInfo.EXECUTABLE_VERSION.StartsWith(VersionInfo.PRODUCT_VERSION + ".", StringComparison.Ordinal),
                "EXECUTABLE_VERSION starts with PRODUCT_VERSION.");

            AssertEqual("", VersionInfo.ResolveChannelLabelFromPath(null), "null path channel");
            AssertEqual("", VersionInfo.ResolveChannelLabelFromPath(""), "empty path channel");
            AssertEqual("", VersionInfo.ResolveChannelLabelFromPath(@"C:\bin\CAD插件.exe"), "plain exe channel");
            AssertEqual("正式版", VersionInfo.ResolveChannelLabelFromPath(@"C:\bin\CAD插件_正式版.exe"), "formal channel");
            AssertEqual("测试版", VersionInfo.ResolveChannelLabelFromPath(@"C:\bin\CAD插件_测试版.exe"), "test channel");

            string baseTitle = VersionInfo.FormatDisplayTitle(@"C:\bin\CAD插件.exe");
            AssertEqual("CAD插件 " + VersionInfo.VERSION, baseTitle, "base display title");
            string formalTitle = VersionInfo.FormatDisplayTitle(@"C:\bin\CAD插件_正式版.exe");
            AssertEqual("CAD插件 " + VersionInfo.VERSION + " 正式版", formalTitle, "formal display title");
        }

        private static void TestTypesAndTaskResult()
        {
            AssertEqual(0, ErrorCode.OK, "ErrorCode.OK");
            AssertEqual(1, ErrorCode.PARTIAL, "ErrorCode.PARTIAL");
            AssertEqual(2, ErrorCode.FAILED, "ErrorCode.FAILED");
            AssertEqual(3, ErrorCode.CANCELLED, "ErrorCode.CANCELLED");
            AssertEqual("CAD_TIMEOUT", ErrorCode.CAD_TIMEOUT, "ErrorCode.CAD_TIMEOUT");
            AssertEqual("LISP_ERROR", ErrorCode.LISP_ERROR, "ErrorCode.LISP_ERROR");

            Dictionary<string, object> d = new Dictionary<string, object>(StringComparer.Ordinal);
            d["k"] = "v";
            Dictionary<string, object> m = new Dictionary<string, object>(StringComparer.Ordinal);
            m["n"] = 3;

            Dictionary<string, object> ok = TaskResult.Ok("done", d, m).ToDict();
            AssertEqual(0, ok["rc"], "ok.rc");
            AssertEqual("done", ok["summary"], "ok.summary");

            Dictionary<string, object> part = TaskResult.Partial("part", d, m, ErrorCode.CAD_TIMEOUT, "t/o").ToDict();
            AssertEqual(1, part["rc"], "partial.rc");
            AssertEqual(ErrorCode.CAD_TIMEOUT, part["error_code"], "partial.error_code");

            Dictionary<string, object> fail = TaskResult.Failed("fail", ErrorCode.LISP_ERROR, "bad lisp", d, m).ToDict();
            AssertEqual(2, fail["rc"], "fail.rc");
            AssertEqual("LISP_ERROR", fail["error_code"], "fail.error_code");

            Dictionary<string, object> cancel = TaskResult.CancelledResult("stop", d, m).ToDict();
            AssertEqual(3, cancel["rc"], "cancel.rc");
            AssertEqual(true, cancel["cancelled"], "cancel.cancelled");

            TaskSpec spec = new TaskSpec(
                "demo", 99, "Demo", "cad", "Ctrl+D",
                new string[] { "L1", "L2" }, "2.9",
                null, null, false, 99, "D", "desc");
            Dictionary<string, object> sd = spec.ToDict();
            AssertEqual("demo", sd["task_id"], "spec.task_id");
            AssertEqual("Ctrl+D", sd["hotkey"], "spec.hotkey");
        }

        private static void TestChineseErrorFormatter()
        {
            AssertEqual(ChineseErrorFormatter.GENERIC_SYSTEM_ERROR, ChineseErrorFormatter.Format("", null), "null ex");
            AssertEqual("前置：" + ChineseErrorFormatter.ERR_ACCESS_DENIED,
                ChineseErrorFormatter.Format("前置：", new UnauthorizedAccessException("denied")), "UnauthorizedAccessException");
            AssertEqual("前置：" + ChineseErrorFormatter.ERR_TIMEOUT,
                ChineseErrorFormatter.Format("前置：", new TimeoutException("timed out")), "TimeoutException");

            AssertEqual(ChineseErrorFormatter.ERR_ACAD_NOT_RUNNING,
                ChineseErrorFormatter.Format("", new COMException("x", unchecked((int)0x800401E3))), "MK_E_UNAVAILABLE");
            AssertEqual(ChineseErrorFormatter.ERR_ACAD_BUSY,
                ChineseErrorFormatter.Format("", new COMException("x", unchecked((int)0x80010001))), "RPC_E_CALL_REJECTED");
            AssertEqual(ChineseErrorFormatter.ERR_ACAD_BUSY,
                ChineseErrorFormatter.Format("", new COMException("x", unchecked((int)0x8001010A))), "RPC_E_SERVERCALL_RETRYLATER");
            AssertEqual(ChineseErrorFormatter.ERR_ACAD_DISCONNECTED,
                ChineseErrorFormatter.Format("", new COMException("x", unchecked((int)0x800706BA))), "RPC_S_SERVER_UNAVAILABLE");
            AssertEqual(ChineseErrorFormatter.ERR_ACAD_DISCONNECTED,
                ChineseErrorFormatter.Format("", new COMException("x", unchecked((int)0x80010108))), "RPC_E_DISCONNECTED");
            AssertEqual(ChineseErrorFormatter.ERR_ACAD_DISCONNECTED,
                ChineseErrorFormatter.Format("", new COMException("x", unchecked((int)0x800401FD))), "CO_E_OBJNOTCONNECTED");

            AssertEqual(ChineseErrorFormatter.ERR_FILE_IN_USE,
                ChineseErrorFormatter.FormatMessage("", "The process cannot access the file because it is being used by another process."), "file in use");
            AssertEqual(ChineseErrorFormatter.ERR_FILE_NOT_FOUND,
                ChineseErrorFormatter.FormatMessage("", "Could not find file 'a.txt'."), "file not found");
            AssertEqual(ChineseErrorFormatter.ERR_DIR_NOT_FOUND,
                ChineseErrorFormatter.FormatMessage("", "Could not find a part of the path 'c:\\x'."), "dir not found");
            AssertEqual(ChineseErrorFormatter.ERR_DISK_FULL,
                ChineseErrorFormatter.FormatMessage("", "There is not enough space on the disk."), "disk full");
            AssertEqual(ChineseErrorFormatter.GENERIC_SYSTEM_ERROR,
                ChineseErrorFormatter.FormatMessage("", "Some completely unknown english failure"), "unknown english fallback");

            AssertEqual("提示：自定义中文错误",
                ChineseErrorFormatter.FormatMessage("提示：", "提示：自定义中文错误"), "no duplicate Chinese prefix");
            AssertEqual("提示：自定义中文错误",
                ChineseErrorFormatter.FormatMessage("提示：", "自定义中文错误"), "adds prefix to Chinese msg");
            Assert(ChineseErrorFormatter.ContainsChinese("abc中文123"), "ContainsChinese true");
            Assert(!ChineseErrorFormatter.ContainsChinese("abc123"), "ContainsChinese false");
            Assert(!ChineseErrorFormatter.ContainsChinese(null), "ContainsChinese null");
        }

        private static void TestMiniJsonRoundtripAndTypes()
        {
            Dictionary<string, object> obj = new Dictionary<string, object>(StringComparer.Ordinal);
            obj["b"] = true;
            obj["a"] = 42L;
            obj["negzero"] = -0.0;
            obj["nan"] = double.NaN;
            obj["inf"] = double.PositiveInfinity;
            obj["ninf"] = double.NegativeInfinity;
            obj["nullv"] = null;
            obj["text"] = "你好\n\"\\/\b\f\r\t";
            obj["arr"] = new List<object>(new object[] { 1L, "x", false });

            string ascii = MiniJson.Serialize(obj, true, true, 2);
            Assert(ascii.IndexOf("\\u4f60\\u597d", StringComparison.OrdinalIgnoreCase) >= 0, "ensureAscii escapes CJK");
            Assert(ascii.IndexOf("\"a\": 42", StringComparison.Ordinal) < ascii.IndexOf("\"b\": true", StringComparison.Ordinal),
                "sortKeys orders keys");

            string utf8Text = MiniJson.Serialize(obj, false, false, -1);
            Assert(utf8Text.IndexOf("你好", StringComparison.Ordinal) >= 0, "ensureAscii=false preserves CJK");

            Dictionary<string, object> parsed = MiniJson.AsDictionary(MiniJson.Parse(ascii));
            Assert(parsed != null, "parsed dict non-null");
            AssertEqual(42L, parsed["a"], "long roundtrip");
            AssertEqual(true, parsed["b"], "bool roundtrip");
            Assert(parsed["nullv"] == null, "null roundtrip");
            Assert(double.IsNaN((double)parsed["nan"]), "NaN roundtrip");
            Assert(double.IsPositiveInfinity((double)parsed["inf"]), "+Infinity roundtrip");
            Assert(double.IsNegativeInfinity((double)parsed["ninf"]), "-Infinity roundtrip");
            Assert(ascii.IndexOf("\"negzero\": -0.0", StringComparison.Ordinal) >= 0, "serialize preserves -0.0 token");
            AssertEqual(0.0, (double)parsed["negzero"], "-0.0 numeric value equals 0.0");
            AssertEqual("你好\n\"\\/\b\f\r\t", parsed["text"], "escape roundtrip");
            AssertEqual("42", MiniJson.GetString(parsed, "a", "x"), "GetString int");
            AssertEqual("x", MiniJson.GetString(parsed, "missing", "x"), "GetString default");
            AssertEqual(3, MiniJson.AsList(parsed["arr"]).Count, "AsList count");

            byte[] bomBytes = new UTF8Encoding(true).GetBytes("{\"k\":\"值\"}");
            byte[] withBom = new byte[bomBytes.Length + 3];
            withBom[0] = 0xEF; withBom[1] = 0xBB; withBom[2] = 0xBF;
            Array.Copy(bomBytes, 0, withBom, 3, bomBytes.Length);
            Dictionary<string, object> bomParsed = MiniJson.AsDictionary(MiniJson.Parse(withBom));
            AssertEqual("值", bomParsed["k"], "UTF-8 BOM bytes parse");
        }

        private static void TestMiniJsonErrorHandling()
        {
            AssertThrows(delegate { MiniJson.Parse((string)null); }, "null string");
            AssertThrows(delegate { MiniJson.Parse("   "); }, "empty doc");
            AssertThrows(delegate { MiniJson.Parse("1 2"); }, "trailing content");
            AssertThrows(delegate { MiniJson.Parse("01"); }, "leading zero");
            AssertThrows(delegate { MiniJson.Parse("\"abc"); }, "unterminated string");
            AssertThrows(delegate { MiniJson.Parse("{\"a\":1"); }, "unterminated object");
            AssertThrows(delegate { MiniJson.Parse("[1,2"); }, "unterminated array");
            AssertThrows(delegate { MiniJson.Parse("\"\\x\""); }, "invalid escape");
            AssertThrows(delegate { MiniJson.Parse("\"\n\""); }, "unescaped control char");
            AssertThrows(delegate { MiniJson.Parse(new byte[] { 0xFF, 0xFE, 0xFD }); }, "invalid utf-8");

            StringBuilder deep = new StringBuilder();
            for (int i = 0; i < MiniJson.MaxDepth + 5; i++) deep.Append('[');
            for (int i = 0; i < MiniJson.MaxDepth + 5; i++) deep.Append(']');
            AssertThrows(delegate { MiniJson.Parse(deep.ToString()); }, "exceed max depth");
        }

        private static void TestAtomicJsonWriteReadAndBackup(string tempDir)
        {
            string dir = Path.Combine(tempDir, "atomic");
            string main = Path.Combine(dir, "cfg.json");
            string bak = main + ".bak";

            Dictionary<string, object> d1 = new Dictionary<string, object>(StringComparer.Ordinal);
            d1["k"] = "一";
            AtomicJson.WriteJsonAtomically(main, d1, bak, 1, true, false, 3, 0.01);
            Assert(File.Exists(main), "main written");
            Assert(!File.Exists(bak), "no bak on first create");

            Dictionary<string, object> d2 = new Dictionary<string, object>(StringComparer.Ordinal);
            d2["k"] = "二";
            AtomicJson.WriteJsonAtomically(main, d2, bak, 1, true, false, 3, 0.01);
            Assert(File.Exists(bak), "bak created on overwrite");
            AssertEqual("一", AtomicJson.ReadJsonDict(bak)["k"], "bak holds previous version");
            AssertEqual("二", AtomicJson.ReadJsonDict(main)["k"], "main holds new version");

            // GBK fallback decoding
            string gbkPath = Path.Combine(dir, "gbk.json");
            File.WriteAllBytes(gbkPath, Encoding.GetEncoding(936).GetBytes("{\"名\":\"川博\"}"));
            AssertEqual("川博", AtomicJson.ReadJsonDict(gbkPath)["名"], "GBK fallback read");

            // Root array must throw FormatException
            string arrPath = Path.Combine(dir, "arr.json");
            File.WriteAllText(arrPath, "[1,2,3]", Encoding.UTF8);
            AssertThrows(delegate { AtomicJson.ReadJsonDict(arrPath); }, "root array rejected");

            // Corrupt main must NOT overwrite valid backup
            File.WriteAllText(main, "{corrupt", Encoding.UTF8);
            Dictionary<string, object> d3 = new Dictionary<string, object>(StringComparer.Ordinal);
            d3["k"] = "三";
            List<string> warnings = new List<string>();
            Dictionary<string, object> rec = AtomicJson.LoadJsonWithBackup(main, bak, warnings, true, false);
            AssertEqual("一", rec["k"], "recovered from bak");
            Assert(warnings.Count >= 2, "warnings emitted on fallback");
            AssertEqual("一", AtomicJson.ReadJsonDict(main)["k"], "main self-healed from bak");
        }

        private static void TestAtomicJsonMigration()
        {
            Dictionary<string, object> emptyMig = AtomicJson.MigrateGuiSettingsPayload(null);
            AssertEqual(0, emptyMig.Count, "null migrate -> empty dict");

            Dictionary<string, object> v1 = new Dictionary<string, object>(StringComparer.Ordinal);
            v1["schema_version"] = 1;
            v1["clean_impurity_hotkey"] = "  Alt+0  ";
            v1["other"] = "keep";
            Dictionary<string, object> migrated = AtomicJson.MigrateGuiSettingsPayload(v1);
            AssertEqual(Defaults.CLEAN_IMPURITY_DEFAULT_HOTKEY, migrated["clean_impurity_hotkey"], "legacy hotkey migrated");
            AssertEqual((long)AtomicJson.CURRENT_SETTINGS_SCHEMA_VERSION, migrated["schema_version"], "schema version upgraded");
            AssertEqual("keep", migrated["other"], "unrelated key preserved");

            Dictionary<string, object> boolSchema = new Dictionary<string, object>(StringComparer.Ordinal);
            boolSchema["schema_version"] = true;
            AssertEqual((long)AtomicJson.CURRENT_SETTINGS_SCHEMA_VERSION,
                AtomicJson.MigrateGuiSettingsPayload(boolSchema)["schema_version"], "bool schema migrated");

            Dictionary<string, object> future = new Dictionary<string, object>(StringComparer.Ordinal);
            future["schema_version"] = 99L;
            AssertEqual(99L, AtomicJson.MigrateGuiSettingsPayload(future)["schema_version"], "future schema preserved");
        }

        private static void TestSettingsSchemaNormalizers()
        {
            Dictionary<string, object> defs = SettingsSchema.DefaultGuiSettings();
            Assert(defs != null && defs.Count > 10, "default gui settings populated");
            Assert(SettingsSchema.LAYER_SETTING_SPECS.Length > 0, "layer specs populated");
            Assert(SettingsSchema.ALIGN_PARAMS.Length > 0, "align params populated");
            Assert(SettingsSchema.LAYOUT_PARAMS.Length > 0, "layout params populated");

            AssertEqual(SettingsSchema.INSET_SCOPE_SELECTED, SettingsSchema.NormalizeInsetScope("all_same_color"), "inset scope normalized to selected");
            AssertEqual("黄色（ACI 2）", SettingsSchema.NormalizePickHighlightColorLabel("黄色（ACI 2，默认）"), "pick hl color label");
            AssertEqual(3, SettingsSchema.PickHighlightColorAci("绿色（ACI 3）"), "pick hl aci 3");
            AssertEqual("dash_color", SettingsSchema.NormalizePickHighlightMode("虚线 + 临时变色（自动防撞色）"), "pick hl mode dash_color");
            AssertEqual("dash", SettingsSchema.NormalizePickHighlightMode("unknown"), "pick hl mode fallback dash");
            AssertEqual("keep_unlabeled", SettingsSchema.NormalizeAlignUnlabeledMode("keep_unlabeled"), "align unlabeled keep");
            AssertEqual("auto_number", SettingsSchema.NormalizeAlignUnlabeledMode(" AUTO_NUMBER "), "align unlabeled trim/lower");
            Assert(SettingsSchema.NormalizeAlignAutoLabelPrefix("ABCDEFGHIJKLMNOPQRSTUVWX").Length < 24, "prefix truncated");
            AssertEqual(Defaults.CLEAN_IMPURITY_DEFAULT_HOTKEY, SettingsSchema.NormalizeCleanImpurityHotkey("Alt+0"), "hotkey legacy migrated");
            AssertEqual("Ctrl+Shift+C", SettingsSchema.NormalizeCleanImpurityHotkey("Ctrl+Shift+C"), "custom hotkey preserved");
            AssertEqual("delete", SettingsSchema.NormalizeCleanMode("DELETE"), "clean mode delete");
            AssertEqual("region", SettingsSchema.NormalizeCleanScope("region"), "clean scope region");
            AssertEqual("compact", SettingsSchema.NormalizeLayoutPackMode("compact"), "pack mode compact");
            AssertEqual("tail_reorder", SettingsSchema.NormalizeLayoutPackMode("TAIL_REORDER"), "pack mode tail_reorder");

            List<string> order = SettingsSchema.NormalizeTaskCardOrder(new string[] { "layout", "bh", "bad", "bh" });
            AssertEqual("layout", order[0], "order[0]=layout");
            AssertEqual("bh", order[1], "order[1]=bh");
            Assert(order.IndexOf("bad") < 0, "invalid task dropped");
            int bhCount = 0;
            for (int i = 0; i < order.Count; i++) if (order[i] == "bh") bhCount++;
            AssertEqual(1, bhCount, "order deduped");
        }

        private static void TestSettingsSchemaLayoutMeta()
        {
            AssertEqual("", SettingsSchema.NormalizeLayoutMetaValue(null), "null meta value");
            AssertEqual("", SettingsSchema.NormalizeLayoutMetaValue("（不显示）"), "hidden meta value");
            AssertEqual("川博  一厂", SettingsSchema.NormalizeLayoutMetaValue("  川博\r\n一厂  "), "trimmed meta value (CRLF -> two spaces)");

            Dictionary<string, object> rawCounts = new Dictionary<string, object>(StringComparer.Ordinal);
            rawCounts["川博"] = 3;
            rawCounts["众屹"] = "5";
            rawCounts["bad"] = "x";
            rawCounts["zero"] = 0;
            rawCounts["neg"] = -2;
            rawCounts["（不显示）"] = 9;
            Dictionary<string, int> counts = SettingsSchema.NormalizeLayoutMetaCounts(rawCounts);
            AssertEqual(3, counts["川博"], "count 川博");
            AssertEqual(5, counts["众屹"], "count 众屹 parsed from string");
            Assert(!counts.ContainsKey("bad") && !counts.ContainsKey("zero") && !counts.ContainsKey("neg"), "invalid counts excluded");

            Dictionary<string, int> updated = SettingsSchema.RecordLayoutMetaUsage(rawCounts, "川博");
            AssertEqual(4, updated["川博"], "usage incremented");

            string[] sortItems = new string[] { "众屹", "川博", "川博", "公然", "大川" };
            List<string> byFreq = SettingsSchema.SortLayoutMetaOptions(sortItems, rawCounts, "", true);
            AssertEqual("（不显示）", byFreq[0], "includeNone prepends none item");
            AssertEqual("众屹", byFreq[1], "highest usage first after none");
            List<string> byFreqNoNone = SettingsSchema.SortLayoutMetaOptions(sortItems, rawCounts, "", false);
            AssertEqual("众屹", byFreqNoNone[0], "highest usage first without none");
            List<string> filtered = SettingsSchema.SortLayoutMetaOptions(sortItems, rawCounts, "川", true);
            AssertEqual(2, filtered.Count, "filtered matches 川博 and 大川");

            List<string> merged = SettingsSchema.MergeLayoutMetaLists(
                new string[] { "A", "B" },
                new string[] { "B", "C", "（不显示）" });
            AssertEqual(3, merged.Count, "merged deduped without hidden token");
        }

        private static void TestSettingsSchemaValidators()
        {
            AssertEqual("自定义层", SettingsSchema.NormalizeLayerName("  自定义层  ", "", "测试层"), "layer ok");
            AssertThrows(delegate { SettingsSchema.NormalizeLayerName("   ", "", "测试层"); }, "empty layer");
            AssertThrows(delegate { SettingsSchema.NormalizeLayerName("A/B:C", "", "测试层"); }, "bad char layer");
            AssertThrows(delegate { SettingsSchema.NormalizeLayerName(new string('X', 256), "", "测试层"); }, "too long layer");

            AssertEqual(3.5, SettingsSchema.NormalizeCutOverMm("3.5"), "cut over ok");
            AssertEqual(-1.5, SettingsSchema.NormalizeCutOverMm("-1.5"), "cut over neg allowed");
            AssertThrows(delegate { SettingsSchema.NormalizeCutOverMm("abc"); }, "cut over non-numeric");
            AssertThrows(delegate { SettingsSchema.NormalizeCutOverMm("nan"); }, "cut over nan");
            AssertThrows(delegate { SettingsSchema.NormalizeCutOverMm("1e309"); }, "cut over inf");

            AssertEqual(1000.0, SettingsSchema.NormalizeInsetMm("1000"), "inset max ok");
            AssertThrows(delegate { SettingsSchema.NormalizeInsetMm("0"); }, "inset zero");
            AssertThrows(delegate { SettingsSchema.NormalizeInsetMm("1000.1"); }, "inset over max");
            AssertThrows(delegate { SettingsSchema.NormalizeInsetMm("inf"); }, "inset inf");

            AssertEqual(2, SettingsSchema.NormalizeDimensionDecimals("2"), "dim dec ok");
            AssertThrows(delegate { SettingsSchema.NormalizeDimensionDecimals("4"); }, "dim dec bad");
            AssertEqual(12.5, SettingsSchema.NormalizeDimensionOffsetMm("12.5"), "dim offset ok");
            AssertThrows(delegate { SettingsSchema.NormalizeDimensionOffsetMm("0"); }, "dim offset zero");
            AssertThrows(delegate { SettingsSchema.NormalizeDimensionOffsetMm("1001"); }, "dim offset over");

            Assert(SettingsSchema.NormalizeDimensionOptions("黄色（ACI 2）", "125", "plain", "1", "15") != null, "dim opt ok");
            AssertThrows(delegate { SettingsSchema.NormalizeDimensionOptions("0", "100", "plain", "0", "10"); }, "dim bad color 0");
            AssertThrows(delegate { SettingsSchema.NormalizeDimensionOptions("256", "100", "plain", "0", "10"); }, "dim bad color 256");
            AssertThrows(delegate { SettingsSchema.NormalizeDimensionOptions("2", "0.05", "plain", "0", "10"); }, "dim bad h low");
            AssertThrows(delegate { SettingsSchema.NormalizeDimensionOptions("2", "1001", "plain", "0", "10"); }, "dim bad h high");

            Dictionary<string, object> alignOk = new Dictionary<string, object>(StringComparer.Ordinal);
            alignOk["align_top_offset"] = "12.5";
            alignOk["align_bottom_offset"] = "";
            Assert(SettingsSchema.NormalizeAlignOptions(alignOk) != null, "align ok");

            Dictionary<string, object> alignNeg = new Dictionary<string, object>(StringComparer.Ordinal);
            alignNeg["align_left_offset"] = "-1";
            AssertThrows(delegate { SettingsSchema.NormalizeAlignOptions(alignNeg); }, "align negative");
        }

        private static void TestSettingsSchemaMetaFileIo(string tempDir)
        {
            string sampleTxt =
                "前言忽略\n客户：\n1、川博\n2. 公然\n3、川博\n材质:\n1、PP/1.8\n11、 A/1.2\n数量\n1到5\n20\n";
            Dictionary<string, List<string>> parsed = SettingsSchema.ParseLayoutMetaTxt(sampleTxt);
            AssertEqual(2, parsed["customers"].Count, "parsed customers dedup");
            AssertEqual(2, parsed["materials"].Count, "parsed materials");
            AssertEqual(6, parsed["quantities"].Count, "parsed quantities 1..5 + 20");

            string formatted = SettingsSchema.FormatLayoutMetaTxt(
                new string[] { "川博", "公然" },
                new string[] { "PP/1.8" },
                new string[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12" });
            Assert(formatted.IndexOf("1到12", StringComparison.Ordinal) >= 0, "contiguous range (>=10) formatted as 1到12");
            string shortFmt = SettingsSchema.FormatLayoutMetaTxt(
                new string[] { "川博" },
                new string[] { "PP/1.8" },
                new string[] { "1", "2", "5" });
            Assert(shortFmt.IndexOf("到", StringComparison.Ordinal) < 0, "non-range formatted as items");

            string utf8Path = Path.Combine(tempDir, "meta_utf8.txt");
            SettingsSchema.SaveLayoutMetaFile(utf8Path, parsed["customers"], parsed["materials"], parsed["quantities"]);
            Dictionary<string, List<string>> reloaded = SettingsSchema.LoadLayoutMetaFile(utf8Path);
            AssertEqual(2, reloaded["customers"].Count, "utf8 reload customers");

            string gbkPath = Path.Combine(tempDir, "meta_gbk.txt");
            File.WriteAllBytes(gbkPath, Encoding.GetEncoding(936).GetBytes("客户\r\n1、川博\r\n材质\r\n1、奶白2.5\r\n数量\r\n1到3\r\n"));
            Dictionary<string, List<string>> gbkReloaded = SettingsSchema.LoadLayoutMetaFile(gbkPath);
            AssertEqual("奶白2.5", gbkReloaded["materials"][0], "gbk reload material");

            string badPath = Path.Combine(tempDir, "meta_bad.txt");
            File.WriteAllText(badPath, "just random text\n", Encoding.UTF8);
            AssertThrows(delegate { SettingsSchema.LoadLayoutMetaFile(badPath); }, "invalid meta txt");
        }

        private static void TestTaskRegistry()
        {
            Assert(TaskRegistry.ALL_TASK_SPECS.Length ==
                TaskRegistry.CAD_TASK_SPECS.Length + TaskRegistry.JDPAINT_TASK_SPECS.Length,
                "ALL_TASK_SPECS equals CAD + JDPAINT");
            Assert(TaskRegistry.DefaultCadTaskOrder().Length >= 8, "at least 8 CAD tasks");
            Assert(TaskRegistry.GetTaskSpec("bh") != null, "bh spec exists");
            Assert(TaskRegistry.GetTaskSpec("no_such") == null, "missing spec is null");
            Assert(TaskRegistry.CadSettingsTabTitles().Count >= 1, "tab titles non-empty");

            TaskPage1Tuple[] page1 = TaskRegistry.CadPage1TaskTuples(
                new string[] { "clean_impurity", "layout", "missing", "layout" });
            Assert(page1.Length >= 2, "page1 tuples built");
            AssertEqual("clean_impurity", page1[0].TaskId, "custom order first item");
            AssertEqual("layout", page1[1].TaskId, "custom order second item");

            AssertThrows(delegate
            {
                TaskRegistry reg = new TaskRegistry();
                TaskSpec s1 = new TaskSpec("a", 1, "A", "cad", "", null, "", null, null, true, 1, "A", "");
                reg.Register(s1);
                reg.Register(s1);
            }, "duplicate register throws");

            AssertThrows(delegate
            {
                TaskRegistry reg = new TaskRegistry();
                TaskSpec s1 = new TaskSpec("", 1, "A", "cad", "", null, "", null, null, true, 1, "A", "");
                reg.Register(s1);
            }, "empty id register throws");
        }

        private static void TestSettingsServiceAndLock(string tempDir)
        {
            string cfgDir = Path.Combine(tempDir, "svc_cfg");
            Directory.CreateDirectory(cfgDir);
            string mainPath = Path.Combine(cfgDir, "settings.json");
            string bakPath = mainPath + ".bak";

            AssertEqual(bakPath, SettingsService.ResolveBackupPath(mainPath, null), "default bak path");
            AssertEqual("custom.bak", SettingsService.ResolveBackupPath(mainPath, "custom.bak"), "explicit bak path");

            SettingsService svc = new SettingsService(mainPath);
            Assert(svc.Load() == null, "missing settings -> null");

            Dictionary<string, object> v1 = new Dictionary<string, object>(StringComparer.Ordinal);
            v1["schema_version"] = 1;
            v1["clean_impurity_hotkey"] = "Alt+0";
            v1["inset_dist"] = "4.5";
            Assert(svc.Save(v1), "save v1 ok");
            Assert(svc.LastSaveError == null, "no save error");

            Dictionary<string, object> migrated = svc.Load(true, true);
            AssertEqual(Defaults.CLEAN_IMPURITY_DEFAULT_HOTKEY, migrated["clean_impurity_hotkey"], "migrated hotkey");
            Dictionary<string, object> raw = svc.Load(true, false);
            AssertEqual("Alt+0", raw["clean_impurity_hotkey"], "raw hotkey preserved");

            Dictionary<string, object> v2 = new Dictionary<string, object>(StringComparer.Ordinal);
            v2["schema_version"] = 2;
            v2["inset_dist"] = "8.0";
            Assert(svc.Save(v2), "save v2 ok");
            Assert(File.Exists(bakPath), "backup exists after save v2");

            File.WriteAllText(mainPath, "{corrupt json!!!", Encoding.UTF8);
            Assert(!svc.Backup(), "Backup() returns false on corrupt main");
            Dictionary<string, object> recovered = svc.Load(true, true);
            AssertEqual("4.5", recovered["inset_dist"], "recovered v1 inset_dist from bak");
            Assert(svc.Warnings.Count > 0, "warnings populated");
            AssertEqual("4.5", svc.ReadRaw()["inset_dist"], "main self-healed");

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
            try
            {
                Assert(!SettingsService.AcquireLock(heldLock, 0.1), "AcquireLock fails when held");
            }
            finally
            {
                releaseEvent.Set();
                holder.Join(5000);
            }
            Assert(SettingsService.AcquireLock(heldLock, 0.1), "AcquireLock succeeds when unlocked");
            Monitor.Exit(heldLock);
        }

        private static void TestAppStateMachine()
        {
            AppStateMachine sm = new AppStateMachine("cad");
            List<string> events = new List<string>();
            StateChangeListener listener = delegate(string ev, Dictionary<string, object> snap)
            {
                events.Add(ev + ":" + Convert.ToString(snap["cad_phase"], CultureInfo.InvariantCulture));
            };
            StateChangeListener badListener = delegate(string ev, Dictionary<string, object> snap)
            {
                throw new InvalidOperationException("listener boom");
            };
            sm.AddListener(badListener);
            sm.AddListener(listener);

            string reason;
            Assert(sm.CanStartCadTask(out reason), "can start initially");
            AssertThrows(delegate { sm.FinishCadTask("done"); }, "finish from idle throws");
            Assert(!sm.RequestCancel(), "cancel from idle is false");

            sm.StartCadTask("bh", 100.5);
            AssertThrows(delegate { sm.StartCadTask("inset", 101.0); }, "double start throws");
            AssertThrows(delegate { sm.SetActivePage("settings", false); }, "page switch while running throws");
            Assert(!sm.CanSwitchPage("settings", out reason), "CanSwitchPage false while running");

            Assert(sm.RequestCancel(), "first cancel returns true");
            Assert(sm.RequestCancel(), "second cancel while cancelling returns true (idempotent)");
            sm.FinishCadTask("cancelled");
            AssertThrows(delegate { sm.FinishCadTask("weird"); }, "unknown outcome throws");

            sm.StartCadTask("layout", 200.0);
            sm.FinishCadTask("error", "boom");
            sm.StartCadTask("cut", 300.0);
            sm.FinishCadTask("done");

            Assert(sm.SetActivePage("settings", false), "switch page when idle");
            Assert(!sm.SetActivePage("settings", false), "switch to same page is noop");
            AssertThrows(delegate { sm.SetActivePage("   ", false); }, "blank page throws");

            Assert(sm.SetSamecolorBusy(true), "set samecolor busy");
            Assert(!sm.SetSamecolorBusy(true), "samecolor busy noop");
            AssertThrows(delegate { sm.StartCadTask("bh", 400.0); }, "start blocked while samecolor busy");
            Assert(sm.SetActivePage("jdpaint", true), "force page switch while samecolor busy");
            Assert(sm.SetSamecolorBusy(false), "clear samecolor busy");

            sm.SetCadBusyCompat(true, "inset");
            sm.SetCadBusyCompat(false, null);

            sm.Reset();
            int countAfterReset = events.Count;
            sm.Reset();
            AssertEqual(countAfterReset, events.Count, "second reset emits no event");
            Assert(sm.RemoveListener(listener), "remove listener true");
            Assert(!sm.RemoveListener(listener), "remove listener again false");
            Assert(events.Count >= 6, "listener received state transitions despite bad listener");
        }
    }
}
