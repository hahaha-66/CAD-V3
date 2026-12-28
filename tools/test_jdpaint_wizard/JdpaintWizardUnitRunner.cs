using System;
using System.Collections.Generic;
using System.IO;
using PureCS.Jdpaint;

namespace PureCS.Tests
{
    internal static class JdpaintWizardUnitRunner
    {
        private static int _passed;
        private static int _failed;

        private static void Check(bool condition, string name, string detail)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("PASS " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL " + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail));
            }
        }

        private static void CheckEqual(object expected, object actual, string name)
        {
            bool ok = object.Equals(expected, actual);
            Check(ok, name, "expected=" + (expected ?? "<null>") + " actual=" + (actual ?? "<null>"));
        }

        private delegate void ThrowingAction();

        private static void CheckThrows<TEx>(ThrowingAction action, string name) where TEx : Exception
        {
            try
            {
                action();
                Check(false, name, "did not throw " + typeof(TEx).Name);
            }
            catch (TEx)
            {
                Check(true, name, "");
            }
            catch (Exception ex)
            {
                Check(false, name, "threw " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static Win32Defs.RECT MakeRect(int l, int t, int r, int b)
        {
            Win32Defs.RECT rect = new Win32Defs.RECT();
            rect.left = l;
            rect.top = t;
            rect.right = r;
            rect.bottom = b;
            return rect;
        }

        private static AccessibleSnapshot MakeRow(string name, string value, Win32Defs.RECT? loc)
        {
            return new AccessibleSnapshot(name, value, 36, 0, loc, new string[] { name }, 0);
        }

        private static ToolLibrary MakeSyntheticLibrary()
        {
            Dictionary<string, double> vals = new Dictionary<string, double>(StringComparer.Ordinal);
            vals["shank_diameter"] = 6.0;
            vals["cutting_diameter"] = 6.0;
            vals["tip_diameter"] = 6.0;
            vals["taper_angle"] = 0.0;
            vals["corner_radius"] = 0.0;
            vals["default_spindle_speed"] = 18000.0;
            vals["default_feed_speed"] = 3000.0;
            Tool tool = new Tool("平底刀", "D6", vals);
            ToolGroup grp = new ToolGroup("平底刀", "test", 0, new Tool[] { tool });
            return new ToolLibrary("synthetic.tlb", new ToolGroup[] { grp });
        }

        private static void TestConstants()
        {
            CheckEqual("设定加工范围", ToolpathWizardConsts.PAGE_CONTOUR, "const.PAGE_CONTOUR");
            CheckEqual("选择加工刀具", ToolpathWizardConsts.PAGE_TOOL, "const.PAGE_TOOL");
            CheckEqual("设定切削用量", ToolpathWizardConsts.PAGE_CUTTING, "const.PAGE_CUTTING");
            CheckEqual("加工路径参数", ToolpathWizardConsts.PAGE_PATH, "const.PAGE_PATH");

            CheckEqual(12324, ToolpathWizardConsts.WIZARD_NEXT_ID, "const.WIZARD_NEXT_ID");
            CheckEqual(12323, ToolpathWizardConsts.WIZARD_BACK_ID, "const.WIZARD_BACK_ID");
            CheckEqual(12325, ToolpathWizardConsts.WIZARD_FINISH_ID, "const.WIZARD_FINISH_ID");
            CheckEqual(2, ToolpathWizardConsts.WIZARD_CANCEL_ID, "const.WIZARD_CANCEL_ID");

            CheckEqual(8055, ToolpathWizardConsts.METHOD_TREE_ID, "const.METHOD_TREE_ID");
            CheckEqual(5048, ToolpathWizardConsts.TOOL_TREE_ID, "const.TOOL_TREE_ID");
            CheckEqual(5048, ToolpathWizardConsts.PARAMETER_TREE_ID, "const.PARAMETER_TREE_ID");

            CheckEqual(8004, ToolpathWizardConsts.RADIUS_COMPENSATION_ID, "const.RADIUS_COMPENSATION_ID");
            CheckEqual(8007, ToolpathWizardConsts.SURFACE_HEIGHT_ID, "const.SURFACE_HEIGHT_ID");
            CheckEqual(8008, ToolpathWizardConsts.MACHINING_DEPTH_ID, "const.MACHINING_DEPTH_ID");
            CheckEqual(8009, ToolpathWizardConsts.SIDE_ANGLE_ID, "const.SIDE_ANGLE_ID");
            CheckEqual(8012, ToolpathWizardConsts.ALLOWANCE_ID, "const.ALLOWANCE_ID");

            CheckEqual(8013, ToolpathWizardConsts.APPROACH_METHOD_ID, "const.APPROACH_METHOD_ID");
            CheckEqual(8014, ToolpathWizardConsts.MACHINING_PRECISION_ID, "const.MACHINING_PRECISION_ID");
            CheckEqual(8015, ToolpathWizardConsts.CUTTING_DIRECTION_ID, "const.CUTTING_DIRECTION_ID");
            CheckEqual(8016, ToolpathWizardConsts.MACHINING_ORDER_ID, "const.MACHINING_ORDER_ID");
            CheckEqual(8178, ToolpathWizardConsts.SELECTED_TOOL_NAME_ID, "const.SELECTED_TOOL_NAME_ID");

            CheckEqual(8012, ToolpathWizardConsts.SPINDLE_SPEED_ID, "const.SPINDLE_SPEED_ID");
            CheckEqual(8013, ToolpathWizardConsts.FEED_SPEED_ID, "const.FEED_SPEED_ID");
            CheckEqual(8014, ToolpathWizardConsts.CUT_DEPTH_ID, "const.CUT_DEPTH_ID");
            CheckEqual(8015, ToolpathWizardConsts.SLOT_DEPTH_ID, "const.SLOT_DEPTH_ID");
            CheckEqual(8016, ToolpathWizardConsts.PATH_SPACING_ID, "const.PATH_SPACING_ID");
            CheckEqual(8009, ToolpathWizardConsts.RAMPING_ANGLE_ID, "const.RAMPING_ANGLE_ID");
            CheckEqual(8010, ToolpathWizardConsts.RAMPING_MODE_ID, "const.RAMPING_MODE_ID");

            CheckEqual(1341, ToolpathWizardConsts.PATH_RADIUS_COMPENSATION_ID, "const.PATH_RADIUS_COMPENSATION_ID");
            CheckEqual(1072, ToolpathWizardConsts.APPROACH_STYLE_ID, "const.APPROACH_STYLE_ID");
            CheckEqual(1194, ToolpathWizardConsts.APPROACH_LINE_LENGTH_ID, "const.APPROACH_LINE_LENGTH_ID");
            CheckEqual(10999, ToolpathWizardConsts.APPROACH_ARC_RADIUS_ID, "const.APPROACH_ARC_RADIUS_ID");
            CheckEqual(1233, ToolpathWizardConsts.APPROACH_ARC_ANGLE_ID, "const.APPROACH_ARC_ANGLE_ID");
            CheckEqual(7013, ToolpathWizardConsts.APPROACH_FAILURE_ID, "const.APPROACH_FAILURE_ID");
            CheckEqual(1073, ToolpathWizardConsts.APPROACH_POSITION_ID, "const.APPROACH_POSITION_ID");
            CheckEqual(1044, ToolpathWizardConsts.DEFINE_COMPENSATION_ID, "const.DEFINE_COMPENSATION_ID");
            CheckEqual(1277, ToolpathWizardConsts.COMPENSATION_VALUE_ID, "const.COMPENSATION_VALUE_ID");
            CheckEqual(1118, ToolpathWizardConsts.RETAIN_CURVE_HEIGHT_ID, "const.RETAIN_CURVE_HEIGHT_ID");
            CheckEqual(7129, ToolpathWizardConsts.CUT_FROM_BOTTOM_ID, "const.CUT_FROM_BOTTOM_ID");

            CheckEqual(15.0, ToolpathWizardConsts.WIZARD_OPEN_TIMEOUT, "const.WIZARD_OPEN_TIMEOUT");
            CheckEqual(20.0, ToolpathWizardConsts.PAGE_SWITCH_TIMEOUT, "const.PAGE_SWITCH_TIMEOUT");
            CheckEqual(240.0, ToolpathWizardConsts.FINISH_TIMEOUT, "const.FINISH_TIMEOUT");
            CheckEqual(3, ToolpathWizardConsts.FIELD_WRITE_ROUNDS, "const.FIELD_WRITE_ROUNDS");
            CheckEqual(3, ToolpathWizardConsts.SESSION_ATTEMPTS, "const.SESSION_ATTEMPTS");
        }

        private static void TestTreeHelpers()
        {
            List<AccessibleSnapshot> methodRows = new List<AccessibleSnapshot>();
            methodRows.Add(MakeRow("区域加工", "0", null));
            methodRows.Add(MakeRow("轮廓切割", "0", null));
            methodRows.Add(MakeRow("曲面精加工", "0", null));
            CheckEqual(1, ToolpathWizardTree.FindContourRowIndex(methodRows), "tree.find_contour_unique");

            List<AccessibleSnapshot> noContour = new List<AccessibleSnapshot>();
            noContour.Add(MakeRow("区域加工", "0", null));
            CheckThrows<ToolpathWizardError>(
                delegate { ToolpathWizardTree.FindContourRowIndex(noContour); },
                "tree.find_contour_missing");

            methodRows.Add(MakeRow("轮廓切割", "1", null));
            CheckThrows<ToolpathWizardError>(
                delegate { ToolpathWizardTree.FindContourRowIndex(methodRows); },
                "tree.find_contour_duplicate");

            List<AccessibleSnapshot> toolRows = new List<AccessibleSnapshot>();
            toolRows.Add(MakeRow("系统刀具库", "0", null));
            toolRows.Add(MakeRow("平底刀", "1", null));
            toolRows.Add(MakeRow("D3", "2", null));
            toolRows.Add(MakeRow("D6", "2", null));
            toolRows.Add(MakeRow("球刀", "1", null));
            toolRows.Add(MakeRow("R2", "2", null));
            toolRows.Add(MakeRow("用户刀具库", "0", null));
            toolRows.Add(MakeRow("平底刀", "1", null));
            toolRows.Add(MakeRow("D6", "2", null));

            ToolRowPath path = ToolpathWizardTree.FindToolRowPathIndexes(toolRows, "平底刀", "D6");
            CheckEqual(1, path.GroupIndex, "tree.tool_path_group");
            CheckEqual(3, path.ToolIndex, "tree.tool_path_tool");
            CheckEqual(3, ToolpathWizardTree.FindToolRowIndex(toolRows, "平底刀", "D6"), "tree.tool_index");

            CheckThrows<ToolpathWizardError>(
                delegate { ToolpathWizardTree.FindToolRowPathIndexes(toolRows, "平底刀", "D99"); },
                "tree.tool_missing");
            CheckThrows<ToolpathWizardError>(
                delegate { ToolpathWizardTree.FindToolRowPathIndexes(toolRows, "不存在组", "D6"); },
                "tree.group_missing");

            toolRows.Insert(4, MakeRow("D6", "2", null));
            CheckThrows<ToolpathWizardError>(
                delegate { ToolpathWizardTree.FindToolRowPathIndexes(toolRows, "平底刀", "D6"); },
                "tree.tool_duplicate");

            Win32Defs.RECT treeRect = MakeRect(100, 100, 300, 400);
            List<RowClickCandidate> cands = ToolpathWizardTree.RowClickCandidates(
                MakeRect(120, 120, 200, 140), treeRect, 1.25);
            Check(cands.Count >= 2, "tree.click_candidates_nonempty", "count=" + cands.Count);
            CheckEqual(1.25, cands[0].Factor, "tree.click_candidates_preferred_first");
            CheckEqual(200, cands[0].X, "tree.click_candidates_x");
            CheckEqual(162, cands[0].Y, "tree.click_candidates_y");
            for (int i = 0; i < cands.Count; i++)
            {
                Check(
                    cands[i].X >= treeRect.left && cands[i].X < treeRect.right &&
                    cands[i].Y >= treeRect.top && cands[i].Y < treeRect.bottom,
                    "tree.click_candidate_in_bounds_" + i,
                    "x=" + cands[i].X + " y=" + cands[i].Y);
            }

            List<RowClickCandidate> emptyCands = ToolpathWizardTree.RowClickCandidates(null, treeRect, 1.0);
            CheckEqual(0, emptyCands.Count, "tree.click_candidates_null");
            List<RowClickCandidate> badCands = ToolpathWizardTree.RowClickCandidates(
                MakeRect(200, 120, 200, 140), treeRect, 1.0);
            CheckEqual(0, badCands.Count, "tree.click_candidates_zero_width");
        }

        private static void TestPagesAndReadbackMapping()
        {
            List<AccessibleSnapshot> paramRows = new List<AccessibleSnapshot>();
            paramRows.Add(MakeRow("轮廓切割", "2", null));
            paramRows.Add(MakeRow("进给设置", "1", null));
            paramRows.Add(MakeRow("进刀方式", "2", null));

            CheckEqual(0, ToolpathWizardPages.ParameterRowIndex(paramRows, "轮廓切割", "2"), "pages.param_row_contour");
            CheckEqual(1, ToolpathWizardPages.ParameterRowIndex(paramRows, "进给设置", "1"), "pages.param_row_parent");
            CheckEqual(2, ToolpathWizardPages.ParameterRowIndex(paramRows, "进刀方式", "2"), "pages.param_row_approach");
            CheckEqual(null, ToolpathWizardPages.ParameterRowIndex(paramRows, "进刀方式", "1"), "pages.param_row_wrong_level");

            paramRows.Add(MakeRow("进刀方式", "2", null));
            CheckThrows<ToolpathWizardError>(
                delegate { ToolpathWizardPages.ParameterRowIndex(paramRows, "进刀方式", "2"); },
                "pages.param_row_duplicate");

            CheckEqual("-", ToolpathWizardPages.FormatWizardFieldText("", " mm"), "pages.format_empty");
            CheckEqual("-", ToolpathWizardPages.FormatWizardFieldText("   ", ""), "pages.format_ws");
            CheckEqual("25 mm", ToolpathWizardPages.FormatWizardFieldText("25.0000", " mm"), "pages.format_num_mm");
            CheckEqual("1.25 度", ToolpathWizardPages.FormatWizardFieldText("1.2500", " 度"), "pages.format_num_deg");
            CheckEqual("向外偏移", ToolpathWizardPages.FormatWizardFieldText("向外偏移", ""), "pages.format_text");
            CheckEqual("自动", ToolpathWizardPages.FormatWizardFieldText("自动", " mm"), "pages.format_non_numeric_with_suffix");

            ToolLibrary lib = MakeSyntheticLibrary();
            ToolMetaResult meta = ToolpathWizardPages.ResolveToolMeta("D6", lib);
            CheckEqual("平底刀", meta.ToolGroup, "pages.resolve_tool_group_fallback");
            CheckEqual("D6", meta.ToolClean, "pages.resolve_tool_clean");
            Check(meta.RealTool != null && meta.RealTool.ShankDiameter == 6.0, "pages.resolve_tool_found", "");

            ToolMetaResult metaBracket = ToolpathWizardPages.ResolveToolMeta("[平底] D99", null);
            CheckEqual("平底刀", metaBracket.ToolGroup, "pages.resolve_tool_bracket_group");
            CheckEqual("[平底] D99", metaBracket.ToolClean, "pages.resolve_tool_bracket_clean");
            Check(metaBracket.RealTool == null, "pages.resolve_tool_null_lib", "");

            ToolMetaResult metaEmpty = ToolpathWizardPages.ResolveToolMeta("", null);
            CheckEqual("-", metaEmpty.ToolGroup, "pages.resolve_tool_empty_group");
            CheckEqual("-", metaEmpty.ToolClean, "pages.resolve_tool_empty_clean");

            List<WizardPageSection> sections = new List<WizardPageSection>();
            List<KeyValuePair<string, string>> r1 = new List<KeyValuePair<string, string>>();
            r1.Add(new KeyValuePair<string, string>("表面高度", "0 mm"));
            sections.Add(new WizardPageSection("1 轮廓切割", r1, 2));
            sections.Add(new WizardPageSection("2 刀具参数", new List<KeyValuePair<string, string>>(), 2));
            sections.Add(new WizardPageSection("3 切削用量", new List<KeyValuePair<string, string>>(), 2));
            sections.Add(new WizardPageSection("4 加工路径", new List<KeyValuePair<string, string>>(), 2));

            Dictionary<string, object> dict = ToolpathWizardPages.ToBridgeDictionary(sections);
            Check(dict.ContainsKey("groups") && dict.ContainsKey("pages"), "pages.bridge_dict_keys", "");
            Check(dict.ContainsKey("1 轮廓切割") && dict.ContainsKey("4 加工路径"), "pages.bridge_dict_page_titles", "");
            List<Dictionary<string, object>> pages = dict["pages"] as List<Dictionary<string, object>>;
            Check(pages != null && pages.Count == 4, "pages.bridge_dict_count", "");
            CheckEqual("1 轮廓切割", pages[0]["title"], "pages.bridge_dict_p1_title");
            CheckEqual(2, pages[0]["columns"], "pages.bridge_dict_p1_columns");
        }

        private static void TestWizardReadingsAndGeometry()
        {
            CheckEqual("向外偏移", ToolpathWizard.Normalized(" 向 外\t偏 移 "), "wizard.normalized");

            List<ControlReading> matchAll = new List<ControlReading>();
            matchAll.Add(new ControlReading("下拉框MSAA", "25.0000"));
            matchAll.Add(new ControlReading("下拉框文本", "25"));
            matchAll.Add(new ControlReading("编辑框MSAA", "<读取失败：x>"));
            matchAll.Add(new ControlReading("编辑框文本", "25.0"));
            Check(ToolpathWizard.ReadingsAllMatch(matchAll, 25.0), "wizard.readings_all_match_true", "");
            ControlReading? hit = ToolpathWizard.MatchingNumberReading(matchAll, 25.0);
            Check(hit.HasValue && hit.Value.Source == "下拉框MSAA", "wizard.matching_number_first", "");

            List<ControlReading> mismatch = new List<ControlReading>();
            mismatch.Add(new ControlReading("下拉框MSAA", "25.0"));
            mismatch.Add(new ControlReading("编辑框文本", "1.0"));
            Check(!ToolpathWizard.ReadingsAllMatch(mismatch, 25.0), "wizard.readings_all_match_false", "");

            List<ControlReading> nonNumeric = new List<ControlReading>();
            nonNumeric.Add(new ControlReading("下拉框文本", "abc"));
            Check(!ToolpathWizard.ReadingsAllMatch(nonNumeric, 25.0), "wizard.readings_all_match_nonnum", "");

            List<ControlReading> textOk = new List<ControlReading>();
            textOk.Add(new ControlReading("下拉框MSAA", "向外 偏移"));
            textOk.Add(new ControlReading("下拉框文本", "向外偏移"));
            Check(ToolpathWizard.ReadingsAllTextMatch(textOk, "向外偏移"), "wizard.readings_all_text_true", "");
            textOk.Add(new ControlReading("编辑框文本", "向内偏移"));
            Check(!ToolpathWizard.ReadingsAllTextMatch(textOk, "向外偏移"), "wizard.readings_all_text_false", "");

            string textOut = ToolpathWizard.ReadingsText(new ControlReading[]
            {
                new ControlReading("A", "12"),
                new ControlReading("B", "")
            });
            CheckEqual("A=“12”、B=空", textOut, "wizard.readings_text");
            CheckEqual("结论\n\n详情", ToolpathWizard.WizardError(" 结论 ", " 详情 "), "wizard.error_two_paragraphs");
            CheckEqual("结论", ToolpathWizard.WizardError(" 结论 ", "  "), "wizard.error_single_paragraph");

            Win32Defs.RECT combo = MakeRect(100, 100, 220, 124);
            Check(ToolpathWizard.IsAdjacentListboxRect(combo, MakeRect(100, 125, 220, 240)), "wizard.listbox_below", "");
            Check(ToolpathWizard.IsAdjacentListboxRect(combo, MakeRect(100, 20, 220, 99)), "wizard.listbox_above", "");
            Check(!ToolpathWizard.IsAdjacentListboxRect(combo, MakeRect(100, 140, 220, 240)), "wizard.listbox_gap_too_big", "");
            Check(!ToolpathWizard.IsAdjacentListboxRect(combo, MakeRect(250, 125, 360, 240)), "wizard.listbox_no_overlap", "");
        }

        private static void TestSessionLedgerAndBridge()
        {
            List<string> traced = new List<string>();
            ToolpathWizardSession.SetTrace(delegate(string msg) { traced.Add(msg); });
            ToolpathWizardSession.Trace("hello-trace");
            Check(traced.Count == 1 && traced[0] == "hello-trace", "session.trace_callback", "");
            ToolpathWizardSession.SetTrace(null);

            ToolpathWizardSession.LedgerReset();
            CheckEqual(0, ToolpathWizardSession.SnapshotLedgerEntries().Count, "session.ledger_reset_empty");
            for (int i = 0; i < 510; i++)
            {
                ToolpathWizardSession.LedgerAddWithControlText(
                    "P" + i, "ComboBox id=1", "10", "10", "窗口消息", true, "tab\tdetail");
            }
            List<WizardLedgerEntry> snap = ToolpathWizardSession.SnapshotLedgerEntries();
            CheckEqual(500, snap.Count, "session.ledger_cap_500");
            CheckEqual("P10", snap[0].Label, "session.ledger_cap_oldest_dropped");
            CheckEqual("通过", snap[499].Result, "session.ledger_ok_text");

            string tempDir = Path.Combine(Path.GetTempPath(), "purecs_wizard_ledger_" + Guid.NewGuid().ToString("N"));
            try
            {
                string flushed = ToolpathWizardSession.FlushLedgerToFolder("成功", tempDir);
                Check(!string.IsNullOrEmpty(flushed) && File.Exists(flushed), "session.ledger_flushed", flushed);
                string content = File.ReadAllText(flushed, System.Text.Encoding.UTF8);
                Check(content.IndexOf("精雕 5.21 参数写入对账表", StringComparison.Ordinal) >= 0, "session.ledger_header", "");
                Check(content.IndexOf("tab detail", StringComparison.Ordinal) >= 0, "session.ledger_tab_sanitized", "");
                Check(content.IndexOf("tab\tdetail", StringComparison.Ordinal) < 0, "session.ledger_no_raw_tab", "");

                for (int i = 0; i < 35; i++)
                {
                    string f = Path.Combine(tempDir, string.Format("精雕参数对账_20260101_{0:D6}.txt", i));
                    File.WriteAllText(f, "x");
                    File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddMinutes(-40 + i));
                }
                ToolpathWizardSession.PruneLedgerFiles(tempDir);
                int remaining = Directory.GetFiles(tempDir, "精雕参数对账_*.txt").Length;
                CheckEqual(ToolpathWizardSession.LEDGER_MAX_FILES, remaining, "session.ledger_prune_max_files");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }

            PathTemplateWizardOps.WizardBridge = null;
            ToolpathWizardBridge.Register();
            Check(PathTemplateWizardOps.WizardBridge != null, "bridge.registered_notnull", "");
            Check(object.ReferenceEquals(PathTemplateWizardOps.WizardBridge, ToolpathWizardBridge.Instance), "bridge.registered_singleton", "");
            CheckEqual(ToolpathWizardConsts.PAGE_CONTOUR, PathTemplateWizardOps.WizardBridge.PageContour, "bridge.page_contour");
            CheckEqual(ToolpathWizardConsts.WIZARD_FINISH_ID, PathTemplateWizardOps.WizardBridge.WizardFinishId, "bridge.wizard_finish_id");

            WindowInfo dummyWin = new WindowInfo(IntPtr.Zero, IntPtr.Zero, "JDPaint 5.21", 0);
            IToolpathWizardSession session = PathTemplateWizardOps.WizardBridge.CreateWizardSession(dummyWin, new IntPtr(12345));
            Check(session is WizardSession, "bridge.create_session_type", "");
            CheckEqual(new IntPtr(12345), session.Dialog, "bridge.session_dialog");
            CheckEqual(false, session.Finished, "bridge.session_finished_init");
            CheckEqual(false, session.FinishClicked, "bridge.session_finish_clicked_init");

            CheckThrows<ToolpathWizardError>(
                delegate { PathTemplateWizardOps.WizardBridge.ApplySchemeUntilConfirmation(new FakeSession(), null, null); },
                "bridge.rejects_foreign_session_apply");
            CheckThrows<ToolpathWizardError>(
                delegate { PathTemplateWizardOps.WizardBridge.ReadAllWizardPages(new FakeSession(), null, 1.0); },
                "bridge.rejects_foreign_session_read");
        }

        private sealed class FakeSession : IToolpathWizardSession
        {
            private bool _finishClicked;
            private bool _finished;
            public IntPtr Dialog { get { return IntPtr.Zero; } }
            public bool FinishClicked { get { return _finishClicked; } set { _finishClicked = value; } }
            public bool Finished { get { return _finished; } set { _finished = value; } }
            public void Cancel() { }
        }

        public static int Main()
        {
            TestConstants();
            TestTreeHelpers();
            TestPagesAndReadbackMapping();
            TestWizardReadingsAndGeometry();
            TestSessionLedgerAndBridge();
            Console.WriteLine(string.Format("SUMMARY passed={0} failed={1}", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }
    }
}
