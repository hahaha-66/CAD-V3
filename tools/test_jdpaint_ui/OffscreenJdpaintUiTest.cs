using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using PureCS.Jdpaint;
using PureCS.Ui;
using PureCS.Ui.Jdpaint;

namespace PureCS.Tests
{
    public static class OffscreenJdpaintUiTest
    {
        private static int _passed = 0;

        private static void AssertTrue(bool cond, string message)
        {
            if (!cond)
            {
                throw new InvalidOperationException("ASSERT FAILED: " + message);
            }
            _passed++;
        }

        private static void AssertEqual(object expected, object actual, string message)
        {
            string e = expected == null ? "<null>" : expected.ToString();
            string a = actual == null ? "<null>" : actual.ToString();
            if (e != a)
            {
                throw new InvalidOperationException("ASSERT FAILED: " + message + " (expected=" + e + ", actual=" + a + ")");
            }
            _passed++;
        }

        [STAThread]
        public static int Main()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "purecs_jd_ui_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            ToolLibraryReader.SettingsFolderOverride = delegate { return tempDir; };

            try
            {
                string schemePath = Path.Combine(tempDir, "schemes.json");
                string cfgPath = Path.Combine(tempDir, "path_template_cfg.json");

                // 1. Controller initialization (startMonitors=false: zero hooks, zero JDPaint launch)
                PathTemplateWizardOps.WizardBridge = null;
                using (JdpaintWorkspaceController ctrl = new JdpaintWorkspaceController(schemePath, cfgPath, null))
                {
                    AssertTrue(PathTemplateWizardOps.WizardBridge != null, "WizardBridge auto-registered after controller construction");
                    List<string> logs = new List<string>();
                    ctrl.LogMessage += delegate(object s, JdpaintLogEventArgs e)
                    {
                        logs.Add(e.Message);
                    };

                    ctrl.Initialize(false);
                    AssertTrue(!ctrl.IsBusy, "Controller initially idle");
                    AssertTrue(ctrl.FloatingBarEnabled, "Floating bar default enabled");
                    AssertTrue(ctrl.ClickStartpointEnabled, "Click startpoint default enabled");
                    AssertEqual("Alt", ctrl.EffectiveTriggerKey, "Default trigger key Alt");

                    // 2. SchemeStore CRUD + .bak verification
                    Scheme s1 = new Scheme(
                        "亚克力切割_3mm",
                        new ContourParameters("向外偏移", 0.0, 3.0, 0.0, 0.0),
                        new ToolParameters("直刀", "D3.0", "圆弧", 0.01, "逆铣优先", "区域优先"),
                        new CuttingParameters(18000, 12.0, 1.5, 0.0, 0.5, 0.5, "关闭"),
                        new PathParameters("向外偏移", false, 0.0, false, false, "直线相切", 2.0, 3.0, 90.0, "缩短进刀长度", "轮廓起点"),
                        JdpaintParameters.EXECUTION_NATIVE,
                        "亚克力_3mm");
                    ctrl.SaveScheme(s1);
                    AssertTrue(File.Exists(schemePath), "schemes.json created");
                    AssertEqual(1, ctrl.Schemes.Count, "1 scheme saved");

                    Scheme s2 = new Scheme(
                        "铝塑板开槽_4mm",
                        new ContourParameters("关闭", 0.0, 4.0, 0.0, 0.0),
                        new ToolParameters("V刀", "V90", "直线", 0.01, "顺铣优先", "区域优先"),
                        new CuttingParameters(16000, 10.0, 2.0, 0.0, 0.5, 0.5, "关闭"),
                        new PathParameters("关闭", false, 0.0, false, false, "关闭", 2.0, 3.0, 90.0, "缩短进刀长度", "轮廓起点"),
                        JdpaintParameters.EXECUTION_NATIVE,
                        "铝塑板_4mm");
                    ctrl.SaveScheme(s2);
                    AssertTrue(File.Exists(schemePath + ".bak"), "schemes.json.bak created on second save");
                    AssertEqual(2, ctrl.Schemes.Count, "2 schemes saved");

                    // Cross-field validation: CutDepth > MachiningDepth
                    bool caughtDepth = false;
                    try
                    {
                        Scheme bad = new Scheme(
                            "坏方案",
                            new ContourParameters("向外偏移", 0.0, 2.0, 0.0, 0.0),
                            new ToolParameters("直刀", "D3.0"),
                            new CuttingParameters(16000, 6.0, 5.0, 0.0, 0.5, 0.5, "关闭"),
                            new PathParameters());
                        ctrl.SaveScheme(bad);
                    }
                    catch (ParameterError)
                    {
                        caughtDepth = true;
                    }
                    AssertTrue(caughtDepth, "CutDepth > MachiningDepth rejected");

                    // Delete scheme
                    ctrl.DeleteScheme("铝塑板开槽_4mm");
                    AssertEqual(1, ctrl.Schemes.Count, "1 scheme left after delete");

                    // Reload in a fresh store to prove disk persistence
                    List<SchemeIssue> issues;
                    List<Scheme> reloaded = new SchemeStore(schemePath).Load(out issues);
                    AssertEqual(1, reloaded.Count, "Reloaded 1 scheme from disk");
                    AssertEqual(0, issues.Count, "0 store issues");
                    AssertEqual("亚克力切割_3mm", reloaded[0].Name, "Reloaded scheme name matches");

                    // Template list & selection
                    ctrl.SetNativeChoiceValues(new string[] { "模板A", "模板B", "模板C" }, "模板B");
                    AssertEqual(3, ctrl.NativeTemplateLabels.Count, "3 templates loaded");
                    AssertEqual("模板B", ctrl.SelectedTemplate, "Preferred template selected");
                    ctrl.SetSelectedTemplate("模板C", true);
                    AssertEqual("模板C", ctrl.SelectedTemplate, "Switched to 模板C");

                    // Verify preview builds 4 groups from scheme
                    JdpaintTemplatePreviewSnapshot preview =
                        JdpaintWorkspaceController.BuildPreviewFromScheme(s1, null, s1.Name);
                    AssertEqual(4, preview.Groups.Count, "Preview has 4 wizard groups");
                    AssertEqual("1 轮廓切割", preview.Groups[0].Section, "Group 1 title");
                    AssertEqual("4 加工路径", preview.Groups[3].Section, "Group 4 title");

                    // 3. Test JdpaintFloatingBarForm (offscreen, never calling Show!)
                    using (JdpaintFloatingBarForm bar = new JdpaintFloatingBarForm(100, 120))
                    {
                        float barDpi = Win32WindowHelper.GetSystemDpiScale();
                        int expBarW = Win32WindowHelper.ScalePx(JdpaintFloatingBarForm.GetTierCardWidth(), barDpi);
                        int expExpH = Win32WindowHelper.ScalePx(JdpaintFloatingBarForm.GetTierExpandedHeight(), barDpi);
                        int expColH = Win32WindowHelper.ScalePx(JdpaintFloatingBarForm.GetTierCollapsedHeight(), barDpi);
                        AssertEqual(expBarW, bar.Width, "Floating bar adaptive tier width");
                        AssertEqual(FormBorderStyle.None, bar.FormBorderStyle, "Floating bar borderless");
                        AssertTrue(bar.TopMost, "Floating bar TopMost");
                        AssertTrue(!bar.ShowInTaskbar, "Floating bar hidden from taskbar");

                        bar.SetChoices(ctrl.NativeTemplateLabels, "模板A");
                        AssertEqual("模板A", bar.SelectedTemplate, "Bar initial template A");
                        // Repeated identical SetChoices must be idempotent
                        bar.SetChoices(ctrl.NativeTemplateLabels, "模板A");
                        AssertEqual("模板A", bar.SelectedTemplate, "Bar repeated identical SetChoices keeps A");
                        AssertEqual(3, bar.Choices.Count, "Bar repeated identical SetChoices keeps count 3");
                        bool stepped = bar.StepChoice(1);
                        AssertTrue(stepped, "Bar StepChoice(+1) succeeded");
                        AssertEqual("模板B", bar.SelectedTemplate, "Bar stepped to B");
                        bar.StepChoice(-2);
                        AssertEqual("模板C", bar.SelectedTemplate, "Bar wrapped to C");

                        bar.SetCollapsed(true);
                        AssertTrue(bar.IsCollapsed, "Bar collapsed");
                        AssertEqual(expColH, bar.Height, "Bar collapsed height");
                        bar.StepChoice(1);
                        AssertEqual("模板A", bar.SelectedTemplate, "Collapsed StepChoice updated template to A");
                        List<Control> badgeHits = new List<Control>();
                        CollectControlsByText(bar, new string[] { "模板A" }, badgeHits);
                        AssertTrue(badgeHits.Count >= 1, "Collapsed badge label updated to 模板A after StepChoice");
                        bar.StepChoice(-1);
                        AssertEqual("模板C", bar.SelectedTemplate, "Collapsed StepChoice restored template to C");
                        bar.SetCollapsed(false);
                        AssertTrue(!bar.IsCollapsed, "Bar expanded");
                        AssertEqual(expExpH, bar.Height, "Bar expanded height");

                        bar.SetTriggerStatus(true, true, "Q");
                        AssertTrue(bar.TriggerPaused, "Bar trigger paused");
                        AssertEqual("Q", bar.TriggerKey, "Bar trigger key Q");

                        // Direct-click toggle button, no legacy Apply button, zero size bounce across modes/themes/scales
                        List<Button> legacyApplyBtns = new List<Button>();
                        CollectStripButtons(bar, new string[] { "一键应用至精雕" }, legacyApplyBtns);
                        AssertEqual(0, legacyApplyBtns.Count, "Floating bar must not contain legacy Apply button");

                        List<Button> directBtns = new List<Button>();
                        CollectStripButtons(bar, new string[] { "开启左键直点 (免Q)" }, directBtns);
                        AssertEqual(1, directBtns.Count, "Floating bar contains direct-click toggle button following trigger key Q");
                        Button directBtn = directBtns[0];

                        int toggleRaised = 0;
                        bar.DirectClickToggleRequested += delegate { toggleRaised++; };
                        bar.SetTriggerStatus(true, false, "Alt");
                        AssertEqual("开启左键直点 (免Alt)", directBtn.Text, "Direct button text updates to Alt");
                        AssertTrue(directBtn.Enabled, "Direct button enabled when template set and trigger active");
                        Size beforeBtnSize = directBtn.Size;
                        Point beforeBtnLoc = directBtn.Location;
                        Size beforeBarSize = bar.Size;

                        System.Reflection.MethodInfo onClickMi = typeof(Button).GetMethod(
                            "OnClick",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                        AssertTrue(onClickMi != null, "Located Button.OnClick for offscreen click simulation");
                        onClickMi.Invoke(directBtn, new object[] { EventArgs.Empty });
                        AssertEqual(1, toggleRaised, "Direct button click raises DirectClickToggleRequested");

                        bar.SetDirectClickMode(true);
                        AssertTrue(bar.DirectClickActive, "Bar direct click mode active");
                        AssertEqual("直点中 · 点此关闭 (Esc)", directBtn.Text, "Direct button text in active state");
                        AssertEqual(beforeBtnSize, directBtn.Size, "Direct button size unchanged when active");
                        AssertEqual(beforeBtnLoc, directBtn.Location, "Direct button location unchanged when active");
                        AssertEqual(beforeBarSize, bar.Size, "Floating bar size unchanged when active");

                        bar.SetDirectClickMode(false);
                        AssertTrue(!bar.DirectClickActive, "Bar direct click mode inactive");
                        AssertEqual("开启左键直点 (免Alt)", directBtn.Text, "Direct button text restored when inactive");
                        AssertEqual(beforeBtnSize, directBtn.Size, "Direct button size unchanged when inactive");
                        AssertEqual(beforeBarSize, bar.Size, "Floating bar size unchanged when inactive");

                        // Dropdown initially closed
                        AssertTrue(!bar.IsTemplateDropDownOpen, "Template dropdown initially closed");

                        // Verify custom trigger key updates direct-click button text dynamically
                        bar.SetTriggerStatus(true, false, "Ctrl");
                        AssertEqual("开启左键直点 (免Ctrl)", directBtn.Text, "Direct button text follows custom trigger key Ctrl");
                        bar.SetDirectClickMode(true);
                        AssertEqual("直点中 · 点此关闭 (Esc)", directBtn.Text, "Direct button active text unchanged for Ctrl");
                        bar.SetDirectClickMode(false);
                        AssertEqual("开启左键直点 (免Ctrl)", directBtn.Text, "Direct button text restored to Ctrl when inactive");

                        // Verify paused/disabled disables direct button
                        bar.SetTriggerStatus(true, true, "Alt");
                        AssertEqual("开启左键直点 (免Alt)", directBtn.Text, "Direct button text follows Alt when paused");
                        AssertTrue(!directBtn.Enabled, "Direct button disabled when trigger paused");
                        bar.SetTriggerStatus(false, false, "Alt");
                        AssertTrue(!directBtn.Enabled, "Direct button disabled when trigger disabled");
                        bar.SetTriggerStatus(true, false, "Alt");
                        AssertTrue(directBtn.Enabled, "Direct button re-enabled when trigger restored");

                        Rectangle wa = new Rectangle(0, 0, 1024, 728);
                        Point snapped = JdpaintFloatingBarForm.SnapToNearestEdge(8, 100, expBarW, expExpH, wa, 16);
                        AssertEqual(0, snapped.X, "Snapped to left edge");
                        Point clamped = bar.ClampToWorkArea(2000, -50, wa);
                        AssertEqual(1024 - expBarW, clamped.X, "Clamped X inside work area");
                        AssertEqual(0, clamped.Y, "Clamped Y inside work area");

                        // Dual theme and 3 font-scale tiers on floating bar (direct active & inactive)
                        string savedScale = ThemePalette.ActiveFontScale;
                        try
                        {
                            string[] tiers = new string[] { ThemePalette.FONT_SCALE_STANDARD, ThemePalette.FONT_SCALE_LARGE, ThemePalette.FONT_SCALE_XLARGE };
                            for (int ti = 0; ti < tiers.Length; ti++)
                            {
                                ThemePalette.SetActiveFontScale(tiers[ti]);
                                bar.SetDirectClickMode(false);
                                bar.ApplyTheme(ThemePalette.Dark);
                                Size sDarkOff = bar.Size;
                                bar.SetDirectClickMode(true);
                                bar.ApplyTheme(ThemePalette.Dark);
                                AssertEqual(sDarkOff, bar.Size, "Bar size stable in Dark tier " + tiers[ti]);
                                bar.ApplyTheme(ThemePalette.Light);
                                AssertEqual(sDarkOff, bar.Size, "Bar size stable in Light tier " + tiers[ti]);
                            }
                            bar.SetDirectClickMode(false);
                        }
                        finally
                        {
                            ThemePalette.SetActiveFontScale(savedScale);
                            bar.ApplyTheme(ThemePalette.Light);
                        }
                    }

                    // 4. Test JdpaintSchemeEditorForm (offscreen)
                    using (JdpaintSchemeEditorForm editor = new JdpaintSchemeEditorForm(ctrl))
                    {
                        AssertEqual(5, editor.WizardTabs.TabPages.Count, "Scheme editor has 5 tabs");
                        editor.ApplySchemeToForm(s1);
                        AssertEqual("亚克力切割_3mm", editor.CurrentSchemeName, "Editor loaded s1 name");
                        Scheme built = editor.BuildSchemeFromForm(null);
                        AssertEqual(3.0, built.Contour.MachiningDepth, "Built depth matches");
                        AssertEqual("轮廓起点", built.Path.ApproachPosition, "Built approach position matches");
                        editor.RefreshVerifyPreview();
                        editor.ApplyTheme(ThemePalette.Dark);
                        editor.ApplyTheme(ThemePalette.Light);

                        // Stage 3b assertions: all 5 wizard tabs use SurfaceCard containers and render across 6 theme/font combos
                        AssertTrue(editor.KeyPreview, "Scheme editor enables KeyPreview for shortcuts");
                        for (int ti = 0; ti < editor.WizardTabs.TabPages.Count; ti++)
                        {
                            TabPage tp = editor.WizardTabs.TabPages[ti];
                            int cardCount = CountSurfaceCards(tp);
                            AssertTrue(cardCount >= 1, "Scheme editor tab " + ti + " (" + tp.Text + ") contains at least one SurfaceCard");
                        }

                        string edOrigMode = ThemePalette.ActiveMode;
                        string edOrigScale = ThemePalette.ActiveFontScale;
                        editor.StartPosition = FormStartPosition.Manual;
                        editor.Location = new Point(-3200, -3200);
                        try
                        {
                            string[] edModes = new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK };
                            string[] edTiers = new string[] { ThemePalette.FONT_SCALE_STANDARD, ThemePalette.FONT_SCALE_LARGE, ThemePalette.FONT_SCALE_XLARGE };
                            editor.Show();
                            Application.DoEvents();
                            for (int mi = 0; mi < edModes.Length; mi++)
                            {
                                ThemePalette pal = ThemePalette.SetActiveMode(edModes[mi]);
                                for (int fi = 0; fi < edTiers.Length; fi++)
                                {
                                    ThemePalette.SetActiveFontScale(edTiers[fi]);
                                    editor.ApplyTheme(pal);
                                    for (int ti = 0; ti < editor.WizardTabs.TabPages.Count; ti++)
                                    {
                                        editor.WizardTabs.SelectedIndex = ti;
                                        Application.DoEvents();
                                        TabPage tp = editor.WizardTabs.TabPages[ti];
                                        AssertBitmapNonBlank(tp, "SchemeEditorTab" + ti + "@" + edModes[mi] + "/" + edTiers[fi]);
                                    }
                                }
                            }
                        }
                        finally
                        {
                            editor.Hide();
                            ThemePalette.SetActiveMode(edOrigMode);
                            ThemePalette.SetActiveFontScale(edOrigScale);
                            editor.ApplyTheme(ThemePalette.Current);
                        }

                        editor.AllowRealClose();
                    }

                    // 5. Test JdpaintHomePanel mounted into MainForm (offscreen)
                    using (MainForm main = new MainForm())
                    using (JdpaintHomePanel home = new JdpaintHomePanel(ctrl))
                    {
                        main.SetJdpaintHomeControl(home);
                        home.AttachHostMainForm(main);
                        main.SwitchPage(MainForm.PAGE_SAMECOLOR);
                        AssertEqual(MainForm.PAGE_SAMECOLOR, main.ActivePage, "MainForm switched to samecolor page");

                        home.SyncFromController();
                        AssertTrue(home.GenerateCardChipText.IndexOf("模板C", StringComparison.Ordinal) >= 0, "Card 01 chip shows active template");
                        AssertEqual("已开启", home.FloatingBarCardBadgeText, "Card 02 badge initially 已开启");

                        bool toggledOff = home.ToggleFloatingBar(false);
                        AssertTrue(!toggledOff, "Floating bar toggled off");
                        AssertEqual("已关闭", home.FloatingBarCardBadgeText, "Card 02 badge updated to 已关闭");
                        bool toggledOn = home.ToggleFloatingBar(false);
                        AssertTrue(toggledOn, "Floating bar toggled back on");
                        AssertEqual("已开启", home.FloatingBarCardBadgeText, "Card 02 badge updated back to 已开启");

                        // Verify offscreen EnsureFloatingBar + EnsureSchemeEditor + theme & font switches
                        JdpaintFloatingBarForm mountedBar = home.EnsureFloatingBar();
                        AssertTrue(mountedBar != null, "EnsureFloatingBar returned instance");
                        JdpaintSchemeEditorForm mountedEditor = home.EnsureSchemeEditor();
                        AssertTrue(mountedEditor != null, "EnsureSchemeEditor returned instance");

                        ThemePalette.SetActiveMode(ThemePalette.MODE_DARK);
                        home.ApplyTheme(ThemePalette.Dark);
                        ThemePalette.SetActiveFontScale(ThemePalette.FONT_SCALE_STANDARD);
                        home.ApplyTheme(ThemePalette.Dark);
                        ThemePalette.SetActiveMode(ThemePalette.MODE_LIGHT);
                        ThemePalette.SetActiveFontScale(ThemePalette.FONT_SCALE_LARGE);
                        home.ApplyTheme(ThemePalette.Light);

                        // Verify log forwarding reached controller subscribers
                        ctrl.EmitLog("离屏日志测试消息");
                        AssertTrue(logs.Count > 0, "Log events forwarded");

                        // Verify SchemeStore survives floating bar config save
                        ctrl.SaveFloatingBarPosition(320, 180);
                        AssertEqual(320, ctrl.Config.FloatingBarX.Value, "Saved floating bar X");
                        AssertEqual(180, ctrl.Config.FloatingBarY.Value, "Saved floating bar Y");
                    }

                    // 5b. Verify T3 grouped 2-task-card + inline template dropdown fits cleanly at 300px and 284px widths
                    int[] testWidths = new int[] { 300, 284 };
                    int[] testHeights = new int[] { 560, 490 };
                    for (int wi = 0; wi < testWidths.Length; wi++)
                    {
                        using (JdpaintHomePanel narrowHome = new JdpaintHomePanel(ctrl))
                        {
                            narrowHome.CreateControl();
                            narrowHome.Size = new Size(testWidths[wi], testHeights[wi]);
                            narrowHome.PerformLayout();
                            string widthTag = testWidths[wi] + "x" + testHeights[wi];

                            string[] expectedCardTexts = new string[]
                            {
                                "设起点并生成刀路", "模板悬浮窗", "模板"
                            };
                            List<Control> cardHits = new List<Control>();
                            CollectControlsByText(narrowHome, expectedCardTexts, cardHits);
                            AssertEqual(expectedCardTexts.Length, cardHits.Count, "Found 2 task cards + template label at " + widthTag);
                            for (int ci = 0; ci < cardHits.Count; ci++)
                            {
                                Control c = cardHits[ci];
                                AssertTrue(c.Visible, "Control visible at " + widthTag + ": " + c.Text);
                                AssertTrue(c.Parent != null, "Control parent exists at " + widthTag + ": " + c.Text);
                                AssertTrue(c.Left >= 0 && c.Top >= 0, "Control Left/Top >= 0 at " + widthTag + ": " + c.Text);
                                AssertTrue(c.Right <= c.Parent.ClientSize.Width, "Control Right <= parent width at " + widthTag + ": " + c.Text + " (" + c.Right + ">" + c.Parent.ClientSize.Width + ")");
                                AssertTrue(c.Bottom <= c.Parent.ClientSize.Height, "Control Bottom <= parent height at " + widthTag + ": " + c.Text + " (" + c.Bottom + ">" + c.Parent.ClientSize.Height + ")");
                            }

                            List<ModernComboBox> combos = new List<ModernComboBox>();
                            CollectComboBoxes(narrowHome, combos);
                            AssertEqual(1, combos.Count, "Found inline template ModernComboBox at " + widthTag);
                            ModernComboBox tplCb = combos[0];
                            AssertTrue(tplCb.Visible, "Template combo visible at " + widthTag);
                            AssertTrue(tplCb.Left >= 0 && tplCb.Top >= 0, "Template combo Left/Top >= 0 at " + widthTag);
                            AssertTrue(tplCb.Right <= tplCb.Parent.ClientSize.Width, "Template combo Right <= parent width at " + widthTag);
                            AssertTrue(tplCb.Bottom <= tplCb.Parent.ClientSize.Height, "Template combo Bottom <= parent height at " + widthTag);

                            // Verify group header starts directly at top (no removed top status bar) and card widths match
                            List<Control> grpHits = new List<Control>();
                            CollectControlsByText(narrowHome, new string[] { "精雕任务" }, grpHits);
                            AssertEqual(1, grpHits.Count, "Found 精雕任务 group header at " + widthTag);
                            Control grpLbl = grpHits[0];
                            AssertTrue(grpLbl.Parent != null, "Group header has parent at " + widthTag);
                            AssertEqual(2, grpLbl.Parent.Controls.Count, "Content host contains only group header and task card at " + widthTag);
                            int expTopPad = Win32WindowHelper.ScalePx(8, Win32WindowHelper.GetSystemDpiScale());
                            AssertEqual(expTopPad, grpLbl.Top, "Group header starts directly at top padY at " + widthTag);

                            Control genRow = cardHits[0].Text == "设起点并生成刀路" ? cardHits[0]
                                : (cardHits[1].Text == "设起点并生成刀路" ? cardHits[1] : cardHits[2]);
                            Control fltRow = cardHits[0].Text == "模板悬浮窗" ? cardHits[0]
                                : (cardHits[1].Text == "模板悬浮窗" ? cardHits[1] : cardHits[2]);
                            Control tplRow = tplCb.Parent;
                            AssertEqual(genRow.Width, tplRow.Width, "Generate row and template row share exact width at " + widthTag);
                            AssertEqual(genRow.Width, fltRow.Width, "Generate row and floating row share exact width at " + widthTag);
                            AssertEqual(genRow.Left, tplRow.Left, "Generate row and template row share exact Left at " + widthTag);
                            AssertEqual(genRow.Left, fltRow.Left, "Generate row and floating row share exact Left at " + widthTag);

                            // Verify zero sibling overlap inside content host, task card and template row
                            AssertNoSiblingOverlap(grpLbl.Parent, "ContentHost@" + widthTag);
                            AssertNoSiblingOverlap(tplRow, "TemplateRow@" + widthTag);
                            AssertNoSiblingOverlap(tplRow.Parent, "TaskCard@" + widthTag);

                            // Verify removed home buttons, top status bar, and legacy controls do not exist
                            string[] removedTexts = new string[]
                            {
                                "未检测到窗口", "Alt+左键",
                                "暂停触发", "恢复触发", "刷新模板", "精雕设置",
                                "核对精雕", "方案编辑", "加工深度", "半径补偿"
                            };
                            List<Control> removedHits = new List<Control>();
                            CollectControlsByText(narrowHome, removedTexts, removedHits);
                            AssertEqual(0, removedHits.Count, "Removed home panel controls must not exist at " + widthTag);
                        }
                    }
                    // 6. Verify GenerateToolpaths never auto-pops FaultAdvisor dialog
                    // 6a. Empty template path
                    string emptySchemePath = Path.Combine(tempDir, "empty_schemes.json");
                    string emptyCfgPath = Path.Combine(tempDir, "empty_cfg.json");
                    using (JdpaintWorkspaceController emptyCtrl = new JdpaintWorkspaceController(
                        emptySchemePath, emptyCfgPath, delegate(MethodInvoker action) { action(); }))
                    {
                        List<JdpaintFaultAdviceEventArgs> emptyFaults = new List<JdpaintFaultAdviceEventArgs>();
                        emptyCtrl.FaultAdviceRaised += delegate(object s, JdpaintFaultAdviceEventArgs e)
                        {
                            emptyFaults.Add(e);
                        };
                        emptyCtrl.GenerateToolpaths("card");
                        AssertEqual(1, emptyFaults.Count, "Empty template raises fault advice once");
                        AssertTrue(!emptyFaults[0].ShowDialog, "Empty template must not auto-show FaultAdvisor dialog");
                        AssertEqual(JdpaintWorkspaceController.STATUS_DANGER, emptyCtrl.RunStatusLevel, "Empty template sets danger status");
                    }

                    // 6b. Missing JDPaint main window path (only when JDPaint is not currently running)
                    WindowInfo liveJd = null;
                    try
                    {
                        liveJd = Win32Input.FindMainWindow(0);
                    }
                    catch (WindowError)
                    {
                        liveJd = null;
                    }
                    if (liveJd == null || !Win32Defs.IsWindow(liveJd.Main))
                    {
                        List<JdpaintFaultAdviceEventArgs> raisedFaults = new List<JdpaintFaultAdviceEventArgs>();
                        System.Threading.ManualResetEvent faultEvent = new System.Threading.ManualResetEvent(false);
                        try
                        {
                            ctrl.SetUiInvoker(delegate(MethodInvoker action) { action(); });
                            ctrl.FaultAdviceRaised += delegate(object s, JdpaintFaultAdviceEventArgs e)
                            {
                                raisedFaults.Add(e);
                                faultEvent.Set();
                            };
                            ctrl.SetSelectedTemplate("测试模板_不存在窗口", false);
                            ctrl.GenerateToolpaths("card");
                            AssertTrue(faultEvent.WaitOne(5000, false), "Missing JDPaint window raises fault advice within 5s");
                            AssertEqual(1, raisedFaults.Count, "Missing JDPaint window raises fault advice once");
                            AssertTrue(!raisedFaults[0].ShowDialog, "Missing JDPaint window must not auto-show FaultAdvisor dialog");
                            AssertEqual(JdpaintWorkspaceController.STATUS_DANGER, ctrl.RunStatusLevel, "Missing JDPaint window sets danger status");
                            AssertTrue(raisedFaults[0].Advice != null && raisedFaults[0].Advice.Reason.IndexOf("JDPaint", StringComparison.Ordinal) >= 0,
                                "Missing JDPaint advice mentions JDPaint");
                        }
                        finally
                        {
                            faultEvent.Close();
                        }
                    }
                    else
                    {
                        Console.WriteLine("  [SKIP] Live JDPaint window detected; skipped 6b missing-window execution test.");
                    }
                    // 7. Phase 2b assertions: BarVisualState snapshot diff, collapsed+expanded rendering & 6-combo stability
                    using (JdpaintFloatingBarForm diffBar = new JdpaintFloatingBarForm(100, 120))
                    {
                        int c0 = diffBar.VisualApplyCount;
                        AssertEqual(0, c0, "Fresh floating bar starts with VisualApplyCount=0");

                        // Identical initial default trigger status must be a no-op
                        diffBar.SetTriggerStatus(true, false, "Alt");
                        AssertEqual(0, diffBar.VisualApplyCount, "Identical default SetTriggerStatus intercepted");

                        // Distinct trigger status increments once; repeats stay intercepted
                        diffBar.SetTriggerStatus(true, true, "Q");
                        AssertEqual(1, diffBar.VisualApplyCount, "Changed SetTriggerStatus increments VisualApplyCount to 1");
                        diffBar.SetTriggerStatus(true, true, "Q");
                        diffBar.SetTriggerStatus(true, true, " Q ");
                        AssertEqual(1, diffBar.VisualApplyCount, "Repeated identical SetTriggerStatus intercepted");

                        // Choices diff
                        string[] listA = new string[] { "模板A", "模板B" };
                        diffBar.SetChoices(listA, "模板A");
                        AssertEqual(2, diffBar.VisualApplyCount, "Changed SetChoices increments VisualApplyCount to 2");
                        diffBar.SetChoices(listA, "模板A");
                        diffBar.SetChoices(new string[] { "模板A", "模板B" }, "模板A");
                        AssertEqual(2, diffBar.VisualApplyCount, "Repeated identical SetChoices intercepted");

                        // DirectClickMode diff
                        diffBar.SetTriggerStatus(true, false, "Alt");
                        AssertEqual(3, diffBar.VisualApplyCount, "Restored SetTriggerStatus increments VisualApplyCount to 3");
                        diffBar.SetDirectClickMode(true);
                        AssertEqual(4, diffBar.VisualApplyCount, "Changed SetDirectClickMode(true) increments VisualApplyCount to 4");
                        diffBar.SetDirectClickMode(true);
                        AssertEqual(4, diffBar.VisualApplyCount, "Repeated SetDirectClickMode(true) intercepted");
                        diffBar.SetDirectClickMode(false);
                        AssertEqual(5, diffBar.VisualApplyCount, "Changed SetDirectClickMode(false) increments VisualApplyCount to 5");
                        diffBar.SetDirectClickMode(false);
                        AssertEqual(5, diffBar.VisualApplyCount, "Repeated SetDirectClickMode(false) intercepted");

                        // Verify Light/Dark x 3 font scales for both expanded and collapsed states: exact sizes & non-blank bitmaps
                        float testDpi = Win32WindowHelper.GetSystemDpiScale();
                        string origMode = ThemePalette.ActiveMode;
                        string origScale = ThemePalette.ActiveFontScale;
                        try
                        {
                            string[] modes = new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK };
                            string[] tiers = new string[] { ThemePalette.FONT_SCALE_STANDARD, ThemePalette.FONT_SCALE_LARGE, ThemePalette.FONT_SCALE_XLARGE };
                            for (int mi = 0; mi < modes.Length; mi++)
                            {
                                ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                                for (int ti = 0; ti < tiers.Length; ti++)
                                {
                                    ThemePalette.SetActiveFontScale(tiers[ti]);
                                    int wantW = Win32WindowHelper.ScalePx(JdpaintFloatingBarForm.GetTierCardWidth(), testDpi);
                                    int wantExpH = Win32WindowHelper.ScalePx(JdpaintFloatingBarForm.GetTierExpandedHeight(), testDpi);
                                    int wantColH = Win32WindowHelper.ScalePx(JdpaintFloatingBarForm.GetTierCollapsedHeight(), testDpi);
                                    string comboTag = modes[mi] + "/" + tiers[ti];

                                    diffBar.SetCollapsed(false);
                                    diffBar.ApplyTheme(pal);
                                    diffBar.CreateControl();
                                    AssertEqual(wantW, diffBar.Width, "Expanded bar width at " + comboTag);
                                    AssertEqual(wantExpH, diffBar.Height, "Expanded bar height at " + comboTag);
                                    AssertBitmapNonBlank(diffBar, "FloatingBarExpanded@" + comboTag);

                                    diffBar.SetCollapsed(true);
                                    diffBar.ApplyTheme(pal);
                                    AssertEqual(wantW, diffBar.Width, "Collapsed bar width at " + comboTag);
                                    AssertEqual(wantColH, diffBar.Height, "Collapsed bar height at " + comboTag);
                                    AssertBitmapNonBlank(diffBar, "FloatingBarCollapsed@" + comboTag);
                                }
                            }
                        }
                        finally
                        {
                            ThemePalette.SetActiveMode(origMode);
                            ThemePalette.SetActiveFontScale(origScale);
                        }
                    }

                    // 7b. Verify JdpaintHomePanel across all 6 (Light/Dark x 3 font scales) with idempotent SyncFromController
                    string homeOrigMode = ThemePalette.ActiveMode;
                    string homeOrigScale = ThemePalette.ActiveFontScale;
                    try
                    {
                        using (JdpaintHomePanel phase2Home = new JdpaintHomePanel(ctrl))
                        {
                            phase2Home.CreateControl();
                            phase2Home.Size = new Size(300, 480);
                            phase2Home.PerformLayout();
                            string[] modes = new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK };
                            string[] tiers = new string[] { ThemePalette.FONT_SCALE_STANDARD, ThemePalette.FONT_SCALE_LARGE, ThemePalette.FONT_SCALE_XLARGE };
                            for (int mi = 0; mi < modes.Length; mi++)
                            {
                                ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                                for (int ti = 0; ti < tiers.Length; ti++)
                                {
                                    ThemePalette.SetActiveFontScale(tiers[ti]);
                                    phase2Home.ApplyTheme(pal);
                                    phase2Home.SyncFromController();
                                    string chip1 = phase2Home.GenerateCardChipText;
                                    string badge1 = phase2Home.FloatingBarCardBadgeText;
                                    Size sz1 = phase2Home.Size;
                                    // Repeated idempotent syncs must be stable and zero-exception
                                    phase2Home.SyncFromController();
                                    phase2Home.SyncFromController();
                                    string comboTag = modes[mi] + "/" + tiers[ti];
                                    AssertEqual(chip1, phase2Home.GenerateCardChipText, "Idempotent chip text at " + comboTag);
                                    AssertEqual(badge1, phase2Home.FloatingBarCardBadgeText, "Idempotent badge text at " + comboTag);
                                    AssertEqual(sz1, phase2Home.Size, "Idempotent size at " + comboTag);
                                    AssertBitmapNonBlank(phase2Home, "JdpaintHomePanel@" + comboTag);
                                }
                            }
                        }
                    }
                    finally
                    {
                        ThemePalette.SetActiveMode(homeOrigMode);
                        ThemePalette.SetActiveFontScale(homeOrigScale);
                    }
                }

                Console.WriteLine("PASS: OffscreenJdpaintUiTest completed (" + _passed + " assertions passed).");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL: " + ex.GetType().Name + ": " + ex.Message);
                return 1;
            }
            finally
            {
                ToolLibraryReader.SettingsFolderOverride = null;
                if (Directory.Exists(tempDir))
                {
                    try
                    {
                        Directory.Delete(tempDir, true);
                    }
                    catch (IOException ex)
                    {
                        Console.Error.WriteLine("Temp cleanup warning: " + ex.Message);
                    }
                }
            }
        }

        private static void CollectStripButtons(Control root, string[] targetTexts, List<Button> results)
        {
            if (root == null) return;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control child = root.Controls[i];
                Button btn = child as Button;
                if (btn != null)
                {
                    for (int t = 0; t < targetTexts.Length; t++)
                    {
                        if (btn.Text == targetTexts[t] && !results.Contains(btn))
                        {
                            results.Add(btn);
                            break;
                        }
                    }
                }
                if (child.Controls.Count > 0)
                {
                    CollectStripButtons(child, targetTexts, results);
                }
            }
        }

        private static void CollectControlsByText(Control root, string[] targetTexts, List<Control> results)
        {
            if (root == null) return;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control child = root.Controls[i];
                for (int t = 0; t < targetTexts.Length; t++)
                {
                    if (child.Text == targetTexts[t] && !results.Contains(child))
                    {
                        results.Add(child);
                        break;
                    }
                }
                if (child.Controls.Count > 0)
                {
                    CollectControlsByText(child, targetTexts, results);
                }
            }
        }

        private static void CollectComboBoxes(Control root, List<ModernComboBox> results)
        {
            if (root == null) return;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control child = root.Controls[i];
                ModernComboBox cb = child as ModernComboBox;
                if (cb != null && !results.Contains(cb))
                {
                    results.Add(cb);
                }
                if (child.Controls.Count > 0)
                {
                    CollectComboBoxes(child, results);
                }
            }
        }

        private static int CountSurfaceCards(Control root)
        {
            if (root == null) return 0;
            int count = 0;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control child = root.Controls[i];
                if (child is SurfaceCard)
                {
                    count++;
                }
                if (child.Controls.Count > 0)
                {
                    count += CountSurfaceCards(child);
                }
            }
            return count;
        }

        private static void AssertBitmapNonBlank(Control ctrl, string scopeTag)
        {
            AssertTrue(ctrl != null && ctrl.Width > 0 && ctrl.Height > 0, scopeTag + " has positive bounds");
            using (Bitmap bmp = new Bitmap(ctrl.Width, ctrl.Height))
            {
                ctrl.DrawToBitmap(bmp, new Rectangle(0, 0, ctrl.Width, ctrl.Height));
                Color first = bmp.GetPixel(0, 0);
                int diffCount = 0;
                int stepX = Math.Max(1, bmp.Width / 24);
                int stepY = Math.Max(1, bmp.Height / 16);
                for (int y = 0; y < bmp.Height; y += stepY)
                {
                    for (int x = 0; x < bmp.Width; x += stepX)
                    {
                        Color c = bmp.GetPixel(x, y);
                        if (c.ToArgb() != first.ToArgb())
                        {
                            diffCount++;
                        }
                    }
                }
                AssertTrue(diffCount >= 3, scopeTag + " rendered non-blank bitmap (diffPixels=" + diffCount + ")");
            }
        }

        private static void AssertNoSiblingOverlap(Control parent, string scopeTag)
        {
            if (parent == null) return;
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control a = parent.Controls[i];
                if (!a.Visible) continue;
                for (int j = i + 1; j < parent.Controls.Count; j++)
                {
                    Control b = parent.Controls[j];
                    if (!b.Visible) continue;
                    AssertTrue(!a.Bounds.IntersectsWith(b.Bounds),
                        scopeTag + " siblings overlap: " + a.GetType().Name + "(" + a.Text + ") vs " + b.GetType().Name + "(" + b.Text + ")");
                }
            }
        }
    }
}
