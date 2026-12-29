using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using PureCS.App;
using PureCS.Contracts;
using PureCS.Ui;

namespace PureCS.UiPart2Test
{
    internal static class Program
    {
        private static int _passed = 0;

        private static void Assert(bool cond, string msg)
        {
            if (!cond)
            {
                throw new InvalidOperationException("ASSERT FAILED: " + msg);
            }
            _passed++;
        }

        [STAThread]
        private static int Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string tempSettings = Path.Combine(
                Path.GetTempPath(),
                "purecs_ui_part2_test_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                TestVersionInfoChannelTitle();
                TestQuickParamDialog();
                TestSettingsForm13PagesAndRoundTrip();
                TestMainFormIntegration(tempSettings);
                TestStage2aCadHomeGridKeyboardAndVisuals(tempSettings);
                TestStage3aSettingsAndModernCheckBox();
                TestUiSmokeAuditorNegativeCases();
                Console.WriteLine("ALL OFFSCREEN TESTS PASSED: " + _passed + " assertions.");
                return 0;
            }
            finally
            {
                TryDelete(tempSettings);
                TryDelete(tempSettings + ".bak");
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException ex)
            {
                Console.WriteLine("Temp cleanup warning: " + ex.Message);
            }
        }

        private static void TestVersionInfoChannelTitle()
        {
            string ver = VersionInfo.VERSION;
            string betaPath = @"C:\app\dist\CAD插件_" + ver + "_测试版_20261229.exe";
            Assert(VersionInfo.ResolveChannelLabelFromPath(betaPath) == "测试版", "Beta path channel label");
            Assert(VersionInfo.FormatDisplayTitle(betaPath) == "CAD插件 " + ver + " 测试版", "Beta path display title");

            string formalPath = @"C:\release\CAD插件_" + ver + "_正式版_20261229.exe";
            Assert(VersionInfo.ResolveChannelLabelFromPath(formalPath) == "正式版", "Formal path channel label");
            Assert(VersionInfo.FormatDisplayTitle(formalPath) == "CAD插件 " + ver + " 正式版", "Formal path display title");

            string plainPath = @"C:\app\CAD插件.exe";
            Assert(VersionInfo.ResolveChannelLabelFromPath(plainPath) == string.Empty, "Plain path channel label");
            Assert(VersionInfo.FormatDisplayTitle(plainPath) == "CAD插件 " + ver, "Plain path display title");

            Assert(VersionInfo.ResolveChannelLabelFromPath(string.Empty) == string.Empty, "Empty path channel label");
            Assert(VersionInfo.FormatDisplayTitle(string.Empty) == "CAD插件 " + ver, "Empty path display title");
            Assert(VersionInfo.ResolveChannelLabelFromPath(null) == string.Empty, "Null path channel label");
            Assert(VersionInfo.FormatDisplayTitle(null) == "CAD插件 " + ver, "Null path display title");

            Console.WriteLine("  [OK] VersionInfo channel label & display title (beta / formal / plain / empty / null)");
        }

        private static void TestQuickParamDialog()
        {
            Dictionary<string, object> defaults = SettingsSchema.DefaultGuiSettings();
            Rectangle anchor = new Rectangle(120, 300, 180, 26);

            // 1. Inset mode
            using (QuickParamDialog dlg = new QuickParamDialog("inset", defaults, anchor))
            {
                Assert(dlg.TaskId == "inset", "QuickParamDialog inset taskId");
                Dictionary<string, object> vals;
                string err;
                bool ok = dlg.TryValidateAndBuildValues(out vals, out err);
                Assert(ok && vals.ContainsKey("inset_dist"), "QuickParamDialog inset default valid: " + err);
                dlg.ApplyTheme(ThemePalette.Dark);
                dlg.ApplyTheme(ThemePalette.Light);
            }

            // 2. Cut mode
            using (QuickParamDialog dlg = new QuickParamDialog("cut", defaults, anchor))
            {
                Assert(dlg.TaskId == "cut", "QuickParamDialog cut taskId");
                Dictionary<string, object> vals;
                string err;
                bool ok = dlg.TryValidateAndBuildValues(out vals, out err);
                Assert(ok && vals.ContainsKey("cut_over_mm"), "QuickParamDialog cut default valid: " + err);
                dlg.ApplyTheme(ThemePalette.Dark);
                dlg.ApplyTheme(ThemePalette.Light);
            }

            // 3. Layout mode: only material / quantity / customer
            defaults["board_w"] = "1500";
            defaults["board_h"] = "3000";
            defaults["piece_gap"] = "22";
            defaults["layout_pack_mode"] = SettingsSchema.LAYOUT_PACK_MODE_COMPACT;
            defaults["layout_pian_features"] = "PX";
            defaults["layout_materials_list"] = new List<object>(new object[] { "亚克力3mm" });
            defaults["layout_quantities_list"] = new List<object>(new object[] { "5" });
            defaults["layout_customers_list"] = new List<object>(new object[] { "测试客户A" });
            defaults["layout_material"] = "亚克力3mm";
            defaults["layout_quantity"] = "5";
            defaults["layout_customer"] = "测试客户A";

            using (QuickParamDialog dlg = new QuickParamDialog("layout", defaults, anchor))
            {
                Assert(dlg.TaskId == "layout", "QuickParamDialog layout taskId");
                Dictionary<string, object> vals;
                string err;
                bool ok = dlg.TryValidateAndBuildValues(out vals, out err);
                Assert(ok, "QuickParamDialog layout default valid: " + err);
                Assert(vals.Count == 3, "QuickParamDialog layout must return exactly 3 keys, got " + vals.Count);
                Assert(vals.ContainsKey("layout_material"), "QuickParamDialog layout has layout_material");
                Assert(vals.ContainsKey("layout_quantity"), "QuickParamDialog layout has layout_quantity");
                Assert(vals.ContainsKey("layout_customer"), "QuickParamDialog layout has layout_customer");
                Assert(!vals.ContainsKey("board_w"), "QuickParamDialog layout omits board_w");
                Assert(!vals.ContainsKey("board_h"), "QuickParamDialog layout omits board_h");
                Assert(!vals.ContainsKey("left_margin"), "QuickParamDialog layout omits left_margin");
                Assert(!vals.ContainsKey("right_margin"), "QuickParamDialog layout omits right_margin");
                Assert(!vals.ContainsKey("top_margin"), "QuickParamDialog layout omits top_margin");
                Assert(!vals.ContainsKey("bottom_margin"), "QuickParamDialog layout omits bottom_margin");
                Assert(!vals.ContainsKey("piece_gap"), "QuickParamDialog layout omits piece_gap");
                Assert(!vals.ContainsKey("layout_pack_mode"), "QuickParamDialog layout omits layout_pack_mode");
                Assert(!vals.ContainsKey("layout_pian_features"), "QuickParamDialog layout omits layout_pian_features");

                // Ensure saving layout quick options only touches the 3 meta keys
                Dictionary<string, object> merged = SettingsForm.CloneSettingsDict(defaults);
                dlg.ParamsSaved += delegate(object s, QuickParamSavedEventArgs saved)
                {
                    foreach (KeyValuePair<string, object> kv in saved.UpdatedValues)
                    {
                        merged[kv.Key] = kv.Value;
                    }
                };
                Assert(dlg.CommitAndClose(), "QuickParamDialog layout CommitAndClose succeeds");
                Assert(Convert.ToString(merged["layout_material"]) == "亚克力3mm", "layout_material saved");
                Assert(Convert.ToString(merged["layout_quantity"]) == "5", "layout_quantity saved");
                Assert(Convert.ToString(merged["layout_customer"]) == "测试客户A", "layout_customer saved");
                Assert(Convert.ToString(merged["board_w"]) == "1500", "board_w untouched");
                Assert(Convert.ToString(merged["board_h"]) == "3000", "board_h untouched");
                Assert(Convert.ToString(merged["piece_gap"]) == "22", "piece_gap untouched");
                Assert(Convert.ToString(merged["layout_pack_mode"]) == SettingsSchema.LAYOUT_PACK_MODE_COMPACT, "layout_pack_mode untouched");
                Assert(Convert.ToString(merged["layout_pian_features"]) == "PX", "layout_pian_features untouched");
            }

            // 4. Layout dual theme check
            using (QuickParamDialog dlg = new QuickParamDialog("layout", defaults, anchor))
            {
                dlg.ApplyTheme(ThemePalette.Dark);
                dlg.ApplyTheme(ThemePalette.Light);
            }

            // 5. Deactivate auto-dismiss (guarded before OnShown, cancels after OnShown)
            using (QuickParamDialog dlg = new QuickParamDialog("layout", defaults, anchor))
            {
                System.Reflection.MethodInfo onDeactivate = typeof(Form).GetMethod(
                    "OnDeactivate",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                System.Reflection.MethodInfo onShown = typeof(Form).GetMethod(
                    "OnShown",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert(onDeactivate != null && onShown != null, "Reflection located Form.OnDeactivate/OnShown");

                onDeactivate.Invoke(dlg, new object[] { EventArgs.Empty });
                Assert(!dlg.DismissedByDeactivate, "Deactivate before OnShown must not dismiss");
                Assert(!dlg.IsDisposed, "Dialog remains alive before OnShown");

                onShown.Invoke(dlg, new object[] { EventArgs.Empty });
                Assert(dlg.ReadyForDeactivate, "ReadyForDeactivate true after OnShown");
                onDeactivate.Invoke(dlg, new object[] { EventArgs.Empty });
                Assert(dlg.DismissedByDeactivate, "Deactivate after OnShown marks DismissedByDeactivate");
                Assert(dlg.DialogResult == DialogResult.Cancel, "Deactivate sets DialogResult.Cancel");
            }

            Console.WriteLine("  [OK] QuickParamDialog (inset / cut / layout 3-field / deactivate dismiss + dual theme)");
        }

        private static void TestSettingsForm13PagesAndRoundTrip()
        {
            Dictionary<string, object> defaults = SettingsSchema.DefaultGuiSettings();
            defaults["custom_preserve_key"] = "keep_me_lossless";
            defaults["inset_dist"] = "2.5";
            defaults["cut_over_mm"] = "-1.5";
            defaults["layout_pack_mode"] = SettingsSchema.LAYOUT_PACK_MODE_COMPACT;

            using (SettingsForm form = new SettingsForm(defaults))
            {
                Assert(form.PageCount == 13, "SettingsForm must have exactly 13 pages");
                float sDpi = Win32WindowHelper.GetDpiScale(form);
                int maxMinW = Win32WindowHelper.ScalePx(ThemePalette.SETTINGS_WIN_MIN_W, sDpi);
                int maxMinH = Win32WindowHelper.ScalePx(ThemePalette.SETTINGS_WIN_MIN_H, sDpi);
                Assert(form.MinimumSize.Width <= maxMinW && form.MinimumSize.Height <= maxMinH,
                    "SettingsForm min size <= " + maxMinW + "x" + maxMinH + " (got " + form.MinimumSize.Width + "x" + form.MinimumSize.Height + ")");

                // Switch through ALL 13 pages to force lazy build of every page
                string[] expectedKeys = new string[]
                {
                    "general.pick", "general.font", "general.theme",
                    "bh", "inset", "cut", "align", "layout",
                    "dimension", "overlap", "clean_impurity",
                    "jdp.hotkey", "jdp.method",
                };
                for (int i = 0; i < 13; i++)
                {
                    form.SelectPage(i);
                    Assert(form.CurrentPageIndex == i, "Selected page index " + i);
                    Assert(form.PageKeys[i] == expectedKeys[i], "Page key match at " + i);
                }

                // Verify legacy "general" key maps to "general.pick" (index 0)
                Assert(form.SelectPageByKey("general") && form.CurrentPageIndex == 0,
                    "Legacy general key maps to general.pick (index 0)");

                // Populate JDPaint method list
                form.SetJdpaintMethodLibraryInfo(
                    @"C:\JDPaint\Method.mth",
                    "已加载 2 个模板",
                    new string[] { "亚克力外切", "亚克力内切" },
                    "亚克力内切");

                // Dual theme switching across all 13 built pages
                form.ApplyTheme(ThemePalette.Dark);
                form.ApplyTheme(ThemePalette.Light);
                form.RefreshFonts();

                // Round-trip collect & validate
                string saveErr;
                bool saved = form.ApplyAndSave(out saveErr);
                Assert(saved, "SettingsForm ApplyAndSave failed: " + saveErr);

                // Verify real-time auto-save event fires immediately on control change (checkbox/combo)
                int autoSaveEvents = 0;
                Dictionary<string, object> lastAutoSaved = null;
                EventHandler<SettingsSavedEventArgs> autoHandler = delegate(object s, SettingsSavedEventArgs ev)
                {
                    autoSaveEvents++;
                    lastAutoSaved = ev.Settings;
                };
                form.SettingsSaved += autoHandler;
                form.SelectPage(1);
                // Find the "超大护眼" button on page 1 (1.2 界面字号) and trigger its Click handler (PerformClick is a no-op on hidden Forms)
                Button xlBtn = FindButtonByText(form, "超大护眼");
                Assert(xlBtn != null, "SettingsForm page 1 has 超大护眼 font scale button");
                InvokeButtonClick(xlBtn);
                Assert(autoSaveEvents >= 1, "Clicking font scale button triggers immediate auto-save");
                Assert(lastAutoSaved != null && Convert.ToString(lastAutoSaved["ui_font_scale"]) == ThemePalette.FONT_SCALE_XLARGE,
                    "Auto-saved ui_font_scale is xlarge");
                Assert(ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_XLARGE, "ActiveFontScale switched to xlarge");

                // Restore large & verify no duplicate 1.1 通用参数 nav item + sequential 1.1/1.2/1.3 headers across pages 0/1/2
                Button lgBtn = FindButtonByText(form, "舒适大字");
                Assert(lgBtn != null, "SettingsForm page 1 has 舒适大字 font scale button");
                InvokeButtonClick(lgBtn);
                Assert(FindLabelByTextContains(form, "通用参数") == null, "Duplicate 1.1 通用参数 nav item removed");
                form.SelectPage(0);
                Assert(FindLabelByTextContains(form, "1.1 选图反馈与临时变色") != null, "Section 1.1 header present on page 0");
                form.SelectPage(1);
                Assert(FindLabelByTextContains(form, "1.2 界面字号") != null, "Section 1.2 header present on page 1");
                form.SelectPage(2);
                Assert(FindLabelByTextContains(form, "1.3 界面主题") != null, "Section 1.3 header present on page 2");

                // Toggle checkbox on overlap page to verify immediate auto-save
                int prevCount = autoSaveEvents;
                form.SelectPageByKey("overlap");
                CheckBox ovCheck = FindCheckBoxByTextContains(form, "安全确认弹窗");
                Assert(ovCheck != null, "Overlap page has confirmation checkbox");
                ModernCheckBox ovModern = ovCheck as ModernCheckBox;
                Assert(ovModern != null && ovModern.ToggleStyle, "Overlap checkbox is ModernCheckBox with ToggleStyle enabled");
                bool oldChecked = ovCheck.Checked;
                ovCheck.Checked = !oldChecked;
                Assert(autoSaveEvents > prevCount, "Toggling overlap checkbox triggers immediate auto-save");
                Assert(lastAutoSaved != null && Convert.ToBoolean(lastAutoSaved["overlap_confirm"]) == !oldChecked,
                    "Auto-saved overlap_confirm reflects toggled checkbox");
                ovCheck.Checked = oldChecked;
                form.SettingsSaved -= autoHandler;
                form.SelectPage(0);

                Dictionary<string, object> collected = form.CollectSettings();
                foreach (KeyValuePair<string, object> kv in SettingsSchema.DefaultGuiSettings())
                {
                    Assert(collected.ContainsKey(kv.Key), "Round-trip missing default key: " + kv.Key);
                }
                Assert(Convert.ToString(collected["custom_preserve_key"]) == "keep_me_lossless", "Custom extra key preserved");
                Assert(Convert.ToString(collected["inset_dist"]) == "2.5", "inset_dist preserved");
                Assert(Convert.ToString(collected["cut_over_mm"]) == "-1.5", "cut_over_mm preserved");
                Assert(Convert.ToString(collected["layout_pack_mode"]) == SettingsSchema.LAYOUT_PACK_MODE_COMPACT, "layout_pack_mode preserved");
                Assert(Convert.ToString(collected["jdpaint_selected_method"]) == "亚克力内切", "jdpaint_selected_method preserved");

                // Invalid value validation
                Dictionary<string, object> bad = SettingsForm.CloneSettingsDict(collected);
                bad["inset_dist"] = "-5";
                string errTab;
                string errMsg;
                bool valid = form.ValidateSettings(bad, out errTab, out errMsg);
                Assert(!valid && errTab == "inset", "Invalid inset_dist must fail validation on inset tab");

                // Reload test
                form.LoadFromSettings(SettingsSchema.DefaultGuiSettings());
                Dictionary<string, object> reloaded = form.CollectSettings();
                Assert(Convert.ToString(reloaded["inset_dist"]) == SettingsSchema.INSET_DEFAULT_MM, "Reload restores inset_dist default");

                form.AllowRealClose();
            }

            Console.WriteLine("  [OK] SettingsForm (13 pages, round-trip lossless, validation, JDPaint lists, dual theme)");
        }

        private static void TestMainFormIntegration(string settingsPath)
        {
            SettingsService svc = new SettingsService(settingsPath);
            Dictionary<string, object> init = SettingsSchema.DefaultGuiSettings();
            init["ui_theme"] = ThemePalette.MODE_LIGHT;
            init["ui_font_scale"] = ThemePalette.FONT_SCALE_LARGE;

            using (MainForm main = new MainForm(svc, init))
            {
                Rectangle wa = Win32WindowHelper.GetWorkArea(main);
                float dpi = Win32WindowHelper.GetSystemDpiScale();
                int expectedMinW = Math.Min((int)Math.Round(310 * dpi), Math.Max(260, wa.Width - (int)Math.Round(16 * dpi)));
                int expectedMinH = Math.Min((int)Math.Round(520 * dpi), Math.Max(360, wa.Height - (int)Math.Round(16 * dpi)));
                Assert(main.MinimumSize.Width == expectedMinW && main.MinimumSize.Height == expectedMinH,
                    "MainForm adaptive min size for large scale: got " + main.MinimumSize.Width + "x" + main.MinimumSize.Height +
                    " expected " + expectedMinW + "x" + expectedMinH);
                Assert(main.CadGrid != null && main.CadGrid.CardCount == 8, "MainForm CadGrid has 8 cards");
                Assert(main.Rail == null, "MainForm no longer mounts SideRail in narrow shell");

                // Verify adaptive min size shrinks for standard scale and grows for xlarge scale
                Dictionary<string, object> stdSet = main.GetCurrentSettingsSnapshot();
                stdSet["ui_font_scale"] = ThemePalette.FONT_SCALE_STANDARD;
                main.ApplySettings(stdSet, false);
                int expectedStdW = Math.Min((int)Math.Round(284 * dpi), Math.Max(260, wa.Width - (int)Math.Round(16 * dpi)));
                int expectedStdH = Math.Min((int)Math.Round(490 * dpi), Math.Max(360, wa.Height - (int)Math.Round(16 * dpi)));
                Assert(main.MinimumSize.Width == expectedStdW && main.MinimumSize.Height == expectedStdH,
                    "MainForm adaptive min size for standard scale");
                stdSet["ui_font_scale"] = ThemePalette.FONT_SCALE_XLARGE;
                main.ApplySettings(stdSet, false);
                int expectedXlW = Math.Min((int)Math.Round(340 * dpi), Math.Max(260, wa.Width - (int)Math.Round(16 * dpi)));
                int expectedXlH = Math.Min((int)Math.Round(550 * dpi), Math.Max(360, wa.Height - (int)Math.Round(16 * dpi)));
                Assert(ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_XLARGE, "MainForm applied xlarge scale");
                Assert(main.MinimumSize.Width == expectedXlW && main.MinimumSize.Height == expectedXlH,
                    "MainForm adaptive min size for xlarge scale");

                // Verify all 8 card chips refresh dynamically (1:1 V2)
                Dictionary<string, object> chipSet = main.GetCurrentSettingsSnapshot();
                chipSet["bh_closed_color"] = "红色（ACI 1）";
                chipSet["inset_dist"] = "2.5";
                chipSet["inset_color"] = "黄色（ACI 2）";
                chipSet["cut_over_mm"] = "5";
                chipSet["align_unlabeled_mode"] = SettingsSchema.ALIGN_UNLABELED_MODE_KEEP;
                chipSet["layout_material"] = "亚克力3mm";
                chipSet["layout_quantity"] = "8";
                chipSet["layout_customer"] = "李老板";
                chipSet["dimension_mode"] = SettingsSchema.DIMENSION_MODE_CUTLINE;
                chipSet["dimension_decimals"] = "0";
                chipSet["overlap_confirm"] = false;
                chipSet["clean_prompt_delete"] = false;
                chipSet["clean_impurity_hotkey"] = "";
                main.ApplySettings(chipSet, false);

                Assert(main.CadGrid.GetChipText("bh") == "同色匹配 · 8mm", "Card 1 chip must stay 同色匹配 · 8mm");
                Assert(main.CadGrid.GetChipText("inset") == "2.5mm · 黄色", "Card 2 chip dynamic refresh");
                Assert(main.CadGrid.GetChipText("cut") == "切割留量 5mm", "Card 3 chip dynamic refresh");
                Assert(main.CadGrid.GetChipText("align") == "无号不补 · 排末尾", "Card 4 chip dynamic refresh (skip)");
                Assert(main.CadGrid.GetChipText("layout") == "亚克力3mm · ×8 · 李老板", "Card 5 chip dynamic refresh (3 meta)");
                Assert(main.CadGrid.GetChipText("dimension") == "切线分段 · 整数", "Card 6 chip dynamic refresh (整数)");
                Assert(main.CadGrid.GetChipText("overlap") == "同层同色 · 免确认", "Card 7 chip dynamic refresh (免确认)");
                Assert(main.CadGrid.GetChipText("clean_impurity") == "仅变灰锁定 · 无热键", "Card 8 chip dynamic refresh (仅变灰锁定 · 无热键)");

                // Second chip variation
                chipSet["align_unlabeled_mode"] = SettingsSchema.ALIGN_UNLABELED_MODE_AUTO;
                chipSet["align_auto_label_prefix"] = "A";
                chipSet["layout_material"] = "";
                chipSet["layout_quantity"] = "";
                chipSet["layout_customer"] = "";
                chipSet["dimension_mode"] = SettingsSchema.DIMENSION_MODE_PLAIN;
                chipSet["dimension_decimals"] = "2";
                chipSet["overlap_confirm"] = true;
                chipSet["clean_prompt_delete"] = true;
                chipSet["clean_impurity_hotkey"] = "Alt+Q";
                main.ApplySettings(chipSet, false);
                Assert(main.CadGrid.GetChipText("align") == "无号补 A · 保原图", "Card 4 chip dynamic refresh (auto prefix)");
                Assert(main.CadGrid.GetChipText("layout") == "未设置", "Card 5 chip empty fallback 未设置");
                Assert(main.CadGrid.GetChipText("dimension") == "长宽直径 · 2位小数", "Card 6 chip dynamic refresh (2位小数)");
                Assert(main.CadGrid.GetChipText("overlap") == "同层同色 · 删前确认", "Card 7 chip dynamic refresh (删前确认)");
                Assert(main.CadGrid.GetChipText("clean_impurity") == "隔离后询问 · Alt+Q", "Card 8 chip dynamic refresh (隔离后询问 · Alt+Q)");

                // Qty-only layout fallback
                chipSet["layout_quantity"] = "3";
                main.ApplySettings(chipSet, false);
                Assert(main.CadGrid.GetChipText("layout") == "未选材质 · ×3", "Card 5 chip qty-only fallback");

                // Mount dummy JDPaint home control & switch pages
                Panel dummyJd = new Panel();
                dummyJd.Name = "DummyJdpaintHome";
                main.SetJdpaintHomeControl(dummyJd);
                Assert(main.JdpaintHostPanel.Controls.Contains(dummyJd), "JDPaint host control mounted");

                main.SwitchPage(MainForm.PAGE_SAMECOLOR);
                Assert(main.ActivePage == MainForm.PAGE_SAMECOLOR, "Switched to JDPaint page");
                main.SwitchPage(MainForm.PAGE_CUT);
                Assert(main.ActivePage == MainForm.PAGE_CUT, "Switched back to CAD page");

                // Running state, status strip, log append
                main.SetCadConnected(true, "测试图纸.dwg");
                main.SetTaskRunning("inset", 42, "测试内缩中...");
                Assert(main.IsBusy, "MainForm busy when task running");
                main.ClearTaskRunning();
                Assert(!main.IsBusy, "MainForm idle after clear");
                main.SetStatus("测试完成", MainForm.STATUS_SUCCESS);
                main.AppendLog("测试日志行");
                Assert(main.LogWindow != null, "LogViewerForm created on AppendLog");

                // Dual theme switch & 800x600 size fit
                main.Size = new Size(800, 600);
                main.ApplyTheme(ThemePalette.Dark);
                main.ApplyTheme(ThemePalette.Light);

                // Settings persistence round-trip
                Dictionary<string, object> updated = main.GetCurrentSettingsSnapshot();
                updated["inset_dist"] = "4.0";
                main.ApplySettings(updated, true);
                Assert(File.Exists(settingsPath), "SettingsService persisted settings JSON");
                Dictionary<string, object> fromDisk = svc.Load();
                Assert(Convert.ToString(fromDisk["inset_dist"]) == "4.0", "Disk settings match saved inset_dist");
            }

            Console.WriteLine("  [OK] MainForm (SideRail + CadHomeGrid + JDPaint slot + StatusStrip + LogViewer + Persistence + 800x600 + DualTheme)");
        }

        private static void TestStage2aCadHomeGridKeyboardAndVisuals(string settingsPath)
        {
            string prevMode = ThemePalette.ActiveMode;
            string prevScale = ThemePalette.ActiveFontScale;
            try
            {
                SettingsService svc = new SettingsService(settingsPath);
                Dictionary<string, object> init = SettingsSchema.DefaultGuiSettings();
                init["ui_theme"] = ThemePalette.MODE_LIGHT;
                init["ui_font_scale"] = ThemePalette.FONT_SCALE_LARGE;

                using (MainForm main = new MainForm(svc, init))
                {
                    CadHomeGrid grid = main.CadGrid;
                    Assert(grid != null && grid.CardCount == 8, "Stage 2a grid has 8 cards");
                    Assert(grid.SelectedIndex == -1, "Stage 2a initial SelectedIndex == -1");
                    Assert(grid.SelectedTaskId == "", "Stage 2a initial SelectedTaskId empty");
                    Assert(!grid.HasExpandedInlineEditor, "Stage 2a initial HasExpandedInlineEditor false");

                    // MoveSelection(+1) from -1 enters index 0
                    grid.MoveSelection(1);
                    Assert(grid.SelectedIndex == 0, "MoveSelection(+1) from -1 selects index 0");
                    Assert(grid.SelectedTaskId == grid.CardOrder[0], "SelectedTaskId matches CardOrder[0]");

                    // MoveSelection(-1) at index 0 clamps at 0
                    grid.MoveSelection(-1);
                    Assert(grid.SelectedIndex == 0, "MoveSelection(-1) clamps at index 0");

                    // Advance through all 8 cards and clamp at end
                    for (int i = 1; i < grid.CardCount; i++)
                    {
                        grid.MoveSelection(1);
                        Assert(grid.SelectedIndex == i, "MoveSelection(+1) reaches index " + i);
                        Assert(grid.SelectedTaskId == grid.CardOrder[i], "SelectedTaskId matches CardOrder[" + i + "]");
                    }
                    grid.MoveSelection(1);
                    Assert(grid.SelectedIndex == grid.CardCount - 1, "MoveSelection(+1) clamps at last index");

                    // Step back by 1
                    grid.MoveSelection(-1);
                    Assert(grid.SelectedIndex == grid.CardCount - 2, "MoveSelection(-1) steps back from last index");

                    // ClearSelection resets cleanly
                    grid.ClearSelection();
                    Assert(grid.SelectedIndex == -1, "ClearSelection resets SelectedIndex to -1");
                    Assert(grid.SelectedTaskId == "", "ClearSelection resets SelectedTaskId to empty");

                    // MoveSelection(-1) from -1 enters last card
                    grid.MoveSelection(-1);
                    Assert(grid.SelectedIndex == grid.CardCount - 1, "MoveSelection(-1) from -1 selects last card");

                    // Non-editable row ("bh") ignores ToggleSelectedInlineEditor
                    grid.SelectIndex(0);
                    Assert(grid.SelectedTaskId == "bh", "SelectIndex(0) selects bh");
                    Assert(!grid.ToggleSelectedInlineEditor(), "bh ToggleSelectedInlineEditor returns false");
                    Assert(!grid.HasExpandedInlineEditor, "bh stays collapsed");

                    // Editable row ("inset") toggles inline editor open and closed
                    grid.SelectIndex(1);
                    Assert(grid.SelectedTaskId == "inset", "SelectIndex(1) selects inset");
                    Assert(grid.ToggleSelectedInlineEditor(), "inset ToggleSelectedInlineEditor opens");
                    Assert(grid.HasExpandedInlineEditor && grid.ExpandedInlineTaskId == "inset", "inset inline editor expanded");
                    Assert(grid.ToggleSelectedInlineEditor(), "inset ToggleSelectedInlineEditor closes");
                    Assert(!grid.HasExpandedInlineEditor && string.IsNullOrEmpty(grid.ExpandedInlineTaskId), "inset inline editor collapsed");

                    // TriggerSelectedTask fires event with selected task id
                    string triggeredTask = null;
                    grid.TaskRequested += delegate(object s, TaskCardActionEventArgs ev)
                    {
                        triggeredTask = ev.TaskId;
                    };
                    Assert(grid.TriggerSelectedTask(), "TriggerSelectedTask returns true when selected");
                    Assert(triggeredTask == "inset", "TriggerSelectedTask raised inset");

                    // Render check across Light/Dark x standard/large/xlarge with selected row & expanded accordion
                    string[] modes = new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK };
                    string[] scales = new string[]
                    {
                        ThemePalette.FONT_SCALE_STANDARD,
                        ThemePalette.FONT_SCALE_LARGE,
                        ThemePalette.FONT_SCALE_XLARGE
                    };
                    for (int mi = 0; mi < modes.Length; mi++)
                    {
                        for (int si = 0; si < scales.Length; si++)
                        {
                            Dictionary<string, object> cfg = main.GetCurrentSettingsSnapshot();
                            cfg["ui_theme"] = modes[mi];
                            cfg["ui_font_scale"] = scales[si];
                            main.ApplySettings(cfg, false);
                            main.ApplyTheme(ThemePalette.GetPalette(modes[mi]));

                            grid.SelectIndex(1);
                            grid.ExpandInlineEditor("inset");
                            Assert(grid.HasExpandedInlineEditor, "Stage 2a render inset expanded " + modes[mi] + "/" + scales[si]);
                            using (Bitmap bmp = new Bitmap(Math.Max(280, main.Width), Math.Max(480, main.Height)))
                            {
                                main.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                Assert(bmp.Width > 0 && bmp.Height > 0, "MainForm rendered " + modes[mi] + "/" + scales[si]);
                            }
                            using (Bitmap cardBmp = grid.RenderCardToBitmap("inset", 300, 44))
                            {
                                Assert(cardBmp.Width >= 200 && cardBmp.Height >= 44, "Selected card rendered " + modes[mi] + "/" + scales[si]);
                            }

                            grid.SelectIndex(4);
                            grid.ExpandInlineEditor("layout");
                            Assert(grid.HasExpandedInlineEditor && grid.ExpandedInlineTaskId == "layout",
                                "Stage 2a render layout expanded " + modes[mi] + "/" + scales[si]);
                            using (Bitmap gridBmp = new Bitmap(Math.Max(260, grid.Width), Math.Max(400, grid.Height)))
                            {
                                grid.DrawToBitmap(gridBmp, new Rectangle(0, 0, gridBmp.Width, gridBmp.Height));
                                Assert(gridBmp.Width > 0 && gridBmp.Height > 0, "CadHomeGrid layout rendered " + modes[mi] + "/" + scales[si]);
                            }
                        }
                    }

                    grid.CollapseInlineEditor();
                    grid.ClearSelection();
                }

                Console.WriteLine("  [OK] Stage 2a CadHomeGrid keyboard selection, inline focus/accordion, keycap & 6-mode rendering");
            }
            finally
            {
                ThemePalette.SetActiveMode(prevMode);
                ThemePalette.SetActiveFontScale(prevScale);
            }
        }

        private static void TestStage3aSettingsAndModernCheckBox()
        {
            string prevMode = ThemePalette.ActiveMode;
            string prevScale = ThemePalette.ActiveFontScale;
            try
            {
                // 1. ModernCheckBox ToggleStyle rendering across Light/Dark x 3 font scales (both Checked states)
                string[] modes = new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK };
                string[] scales = new string[]
                {
                    ThemePalette.FONT_SCALE_STANDARD,
                    ThemePalette.FONT_SCALE_LARGE,
                    ThemePalette.FONT_SCALE_XLARGE
                };
                for (int mi = 0; mi < modes.Length; mi++)
                {
                    ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                    for (int si = 0; si < scales.Length; si++)
                    {
                        ThemePalette.SetActiveFontScale(scales[si]);
                        using (Form host = new Form())
                        using (ModernCheckBox cb = new ModernCheckBox())
                        {
                            host.BackColor = pal.CardBg;
                            host.Size = new Size(320, 60);
                            host.ShowInTaskbar = false;
                            cb.ToggleStyle = true;
                            cb.Text = "开启测试开关";
                            cb.Font = ThemePalette.CreateFont("small", 8.9f, FontStyle.Regular, null);
                            cb.Bounds = new Rectangle(8, 12, 260, 26);
                            cb.ApplyTheme(pal);
                            host.Controls.Add(cb);

                            cb.Checked = true;
                            using (Bitmap bmp = new Bitmap(cb.Width, cb.Height))
                            {
                                cb.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                Assert(HasNonUniformPixels(bmp), "ModernCheckBox ToggleStyle ON non-blank " + modes[mi] + "/" + scales[si]);
                            }
                            cb.Checked = false;
                            using (Bitmap bmp = new Bitmap(cb.Width, cb.Height))
                            {
                                cb.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                Assert(HasNonUniformPixels(bmp), "ModernCheckBox ToggleStyle OFF non-blank " + modes[mi] + "/" + scales[si]);
                            }
                        }
                    }
                }

                // 2. SettingsForm search empty state & recovery of all 13 pages
                using (SettingsForm form = new SettingsForm(SettingsSchema.DefaultGuiSettings()))
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(40, 40);
                    form.Show();
                    Application.DoEvents();

                    TextBox searchBox = FindNavSearchTextBox(form);
                    Assert(searchBox != null, "SettingsForm nav search TextBox located");

                    searchBox.Text = "__nonexistent_xyz_999__";
                    Application.DoEvents();
                    Label emptyLbl = FindLabelByTextContains(form, "未找到匹配的设置项");
                    Assert(emptyLbl != null && emptyLbl.Visible, "SettingsForm empty state label visible for unmatched query");
                    Assert(CountVisibleNavPageRows(form) == 0, "Zero nav page rows visible for unmatched query");

                    searchBox.Text = "";
                    Application.DoEvents();
                    Assert(emptyLbl == null || !emptyLbl.Visible, "Empty state label hidden after clearing search");
                    Assert(CountVisibleNavPageRows(form) == 13, "All 13 nav page rows restored after clearing search");
                    form.AllowRealClose();
                    form.Close();
                }

                Console.WriteLine("  [OK] Stage 3a ModernCheckBox ToggleStyle 6-mode render & SettingsForm search empty/restore");
            }
            finally
            {
                ThemePalette.SetActiveMode(prevMode);
                ThemePalette.SetActiveFontScale(prevScale);
            }
        }

        private static bool HasNonUniformPixels(Bitmap bmp)
        {
            if (bmp == null || bmp.Width == 0 || bmp.Height == 0) return false;
            int first = bmp.GetPixel(0, 0).ToArgb();
            for (int y = 0; y < bmp.Height; y++)
            {
                for (int x = 0; x < bmp.Width; x++)
                {
                    if (bmp.GetPixel(x, y).ToArgb() != first) return true;
                }
            }
            return false;
        }

        private static TextBox FindNavSearchTextBox(Control root)
        {
            if (root == null) return null;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                ModernTextBoxHost host = c as ModernTextBoxHost;
                if (host != null && host.Dock == DockStyle.Top)
                {
                    return host.InnerTextBox;
                }
                TextBox found = FindNavSearchTextBox(c);
                if (found != null) return found;
            }
            return null;
        }

        private static int CountVisibleNavPageRows(Control root)
        {
            int count = 0;
            CountVisibleNavPageRowsRec(root, ref count);
            return count;
        }

        private static void CountVisibleNavPageRowsRec(Control root, ref int count)
        {
            if (root == null) return;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                if (c.GetType().Name == "NavRowPanel" && c.Visible)
                {
                    bool hasSelectableCursor = (c.Cursor == Cursors.Hand);
                    if (hasSelectableCursor) count++;
                    continue;
                }
                CountVisibleNavPageRowsRec(c, ref count);
            }
        }

        private static bool HasFailureContaining(UiAuditResult res, string token)
        {
            for (int i = 0; i < res.Failures.Count; i++)
            {
                if (res.Failures[i].IndexOf(token, StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static void TestUiSmokeAuditorNegativeCases()
        {
            // 1. Deliberate sibling overlap
            using (Form host = new Form())
            {
                host.Size = new Size(300, 200);
                host.ShowInTaskbar = false;
                Panel p = new Panel();
                p.Bounds = new Rectangle(10, 10, 240, 120);
                Label a = new Label();
                a.Name = "OverlapA";
                a.Bounds = new Rectangle(10, 10, 80, 24);
                Label b = new Label();
                b.Name = "OverlapB";
                b.Bounds = new Rectangle(60, 16, 80, 24);
                p.Controls.Add(a);
                p.Controls.Add(b);
                host.Controls.Add(p);
                host.Show();
                Application.DoEvents();

                UiAuditResult res = new UiAuditResult();
                UiSmokeAuditor.AuditControlTree(p, "neg/overlap", res);
                Assert(!res.Passed && HasFailureContaining(res, "OVERLAP"),
                    "UiSmokeAuditor must detect overlapping siblings");
                host.Close();
            }

            // 2. Deliberate parent clipping (out of bounds)
            using (Form host = new Form())
            {
                host.Size = new Size(300, 200);
                host.ShowInTaskbar = false;
                Panel p = new Panel();
                p.Bounds = new Rectangle(10, 10, 150, 80);
                Button btn = new Button();
                btn.Name = "ClippedBtn";
                btn.Text = "OK";
                btn.Bounds = new Rectangle(110, 10, 80, 24);
                p.Controls.Add(btn);
                host.Controls.Add(p);
                host.Show();
                Application.DoEvents();

                UiAuditResult res = new UiAuditResult();
                UiSmokeAuditor.AuditControlTree(p, "neg/clip", res);
                Assert(!res.Passed && HasFailureContaining(res, "CLIP"),
                    "UiSmokeAuditor must detect child clipped beyond parent bounds");
                host.Close();
            }

            // 3. Deliberate single-line text truncation
            using (Form host = new Form())
            {
                host.Size = new Size(300, 200);
                host.ShowInTaskbar = false;
                Panel p = new Panel();
                p.Bounds = new Rectangle(10, 10, 240, 80);
                Label lbl = new Label();
                lbl.Name = "TruncLabel";
                lbl.AutoSize = false;
                lbl.AutoEllipsis = false;
                lbl.Font = ThemePalette.CreateSizedFont(10.0f, FontStyle.Regular);
                lbl.Text = "这是一段故意超长用于验证单行文字截断拦截的测试文本内容";
                lbl.Bounds = new Rectangle(8, 8, 60, 20);
                p.Controls.Add(lbl);
                host.Controls.Add(p);
                host.Show();
                Application.DoEvents();

                UiAuditResult res = new UiAuditResult();
                UiSmokeAuditor.AuditControlTree(p, "neg/truncate", res);
                Assert(!res.Passed && HasFailureContaining(res, "TRUNCATE"),
                    "UiSmokeAuditor must detect single-line text truncation");
                host.Close();
            }

            // 4. Deliberate blank owner-drawn Panel
            using (Form host = new Form())
            {
                host.Size = new Size(200, 120);
                host.ShowInTaskbar = false;
                Panel blank = new Panel();
                blank.Name = "BlankOwnerDraw";
                blank.BackColor = Color.White;
                blank.Bounds = new Rectangle(10, 10, 100, 30);
                host.Controls.Add(blank);
                host.Show();
                Application.DoEvents();

                UiAuditResult res = new UiAuditResult();
                UiSmokeAuditor.AuditControlNotBlank(blank, "neg/blank", "BlankOwnerDraw", 1, res);
                Assert(!res.Passed && HasFailureContaining(res, "BLANK_CTRL"),
                    "UiSmokeAuditor must detect blank owner-drawn control");
                host.Close();
            }

            // 5. Deliberate uniform solid-color PNG file
            string tempPng = Path.Combine(
                Path.GetTempPath(),
                "purecs_ui_uniform_" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                using (Bitmap bmp = new Bitmap(64, 48))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(240, 240, 240));
                    bmp.Save(tempPng, System.Drawing.Imaging.ImageFormat.Png);
                }
                string reason;
                bool ok = UiSmokeAuditor.AuditImageFileNotUniform(tempPng, out reason);
                Assert(!ok && reason.IndexOf("IMAGE_UNIFORM", StringComparison.Ordinal) >= 0,
                    "UiSmokeAuditor must reject uniform solid-color screenshot PNG");
            }
            finally
            {
                TryDelete(tempPng);
            }

            Console.WriteLine("  [OK] UiSmokeAuditor negative interception (overlap / clip / truncate / blank / uniform PNG)");
        }

        private static Button FindButtonByText(Control root, string text)
        {
            if (root == null) return null;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                Button b = c as Button;
                if (b != null && b.Text == text) return b;
                Button found = FindButtonByText(c, text);
                if (found != null) return found;
            }
            return null;
        }

        private static Label FindLabelByTextContains(Control root, string needle)
        {
            if (root == null) return null;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                Label l = c as Label;
                if (l != null && l.Text != null && l.Text.IndexOf(needle, StringComparison.Ordinal) >= 0) return l;
                Label found = FindLabelByTextContains(c, needle);
                if (found != null) return found;
            }
            return null;
        }

        private static void InvokeButtonClick(Button btn)
        {
            System.Reflection.MethodInfo onClick = typeof(Button).GetMethod(
                "OnClick",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (onClick == null)
            {
                throw new InvalidOperationException("Could not locate Button.OnClick");
            }
            onClick.Invoke(btn, new object[] { EventArgs.Empty });
        }

        private static CheckBox FindCheckBoxByTextContains(Control root, string needle)
        {
            if (root == null) return null;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                CheckBox cb = c as CheckBox;
                if (cb != null && cb.Text != null && cb.Text.IndexOf(needle, StringComparison.Ordinal) >= 0) return cb;
                CheckBox found = FindCheckBoxByTextContains(c, needle);
                if (found != null) return found;
            }
            return null;
        }
    }
}
