using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using PureCS.App;
using PureCS.Contracts;
using PureCS.Jdpaint;
using PureCS.Ui;
using PureCS.Ui.Jdpaint;

namespace PureCS.Tests
{
    public static class UiMatrixAuditTest
    {
        private static readonly Point OFFSCREEN_ORIGIN = new Point(-3200, -3200);

        [STAThread]
        public static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string baselinePath = ParseArg(args, "--baseline");
            if (string.IsNullOrEmpty(baselinePath))
            {
                string localPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ui_layout_baseline.tsv");
                if (File.Exists(localPath))
                {
                    baselinePath = localPath;
                }
            }
            bool printRaw = HasFlag(args, "--print-raw");

            string tempDir = Path.Combine(Path.GetTempPath(), "purecs_ui_matrix_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            string origMode = ThemePalette.ActiveMode;
            string origScale = ThemePalette.ActiveFontScale;
            ToolLibraryReader.SettingsFolderOverride = delegate { return tempDir; };

            try
            {
                // 1. Negative self-test: auditor MUST detect intentional sibling overlap.
                bool negPassed = RunNegativeOverlapSelfTest();
                if (!negPassed)
                {
                    Console.WriteLine("FAIL: Negative overlap self-test did not capture OVERLAP failure.");
                    return 1;
                }
                Console.WriteLine("[PASS] Negative self-test: UiSmokeAuditor captured intentional OVERLAP.");

                // 2. Full matrix audit + extra secondary windows audit in isolated temp config dir.
                string settingsPath = Path.Combine(tempDir, "gui_settings.json");
                string schemePath = Path.Combine(tempDir, "schemes.json");
                string cfgPath = Path.Combine(tempDir, "path_template_cfg.json");

                SettingsService settingsService = new SettingsService(settingsPath);
                Dictionary<string, object> initialSettings = SettingsSchema.DefaultGuiSettings();
                initialSettings["ui_theme"] = ThemePalette.MODE_LIGHT;
                initialSettings["ui_font_scale"] = ThemePalette.FONT_SCALE_STANDARD;
                initialSettings["last_page"] = MainForm.PAGE_CUT;

                UiAuditResult matrixResult = new UiAuditResult();
                UiAuditResult extraResult = new UiAuditResult();

                PathTemplateWizardOps.WizardBridge = null;
                using (JdpaintWorkspaceController ctrl = new JdpaintWorkspaceController(schemePath, cfgPath, null))
                {
                    ctrl.Initialize(false);
                    SeedRepresentativeJdpaintState(ctrl);

                    using (MainForm main = new MainForm(settingsService, initialSettings))
                    using (JdpaintHomePanel jdHome = new JdpaintHomePanel(ctrl))
                    {
                        jdHome.SetUiSmokeMode(true);
                        main.SetJdpaintHomeControl(jdHome);
                        jdHome.AttachHostMainForm(main);
                        jdHome.SyncFromController();

                        main.StartPosition = FormStartPosition.Manual;
                        main.Location = OFFSCREEN_ORIGIN;
                        main.Show();
                        PumpFrames();

                        UiMatrixAuditCallbacks jdCallbacks = new UiMatrixAuditCallbacks();
                        jdCallbacks.JdHomeControl = jdHome;
                        jdCallbacks.OpenSchemeEditor = delegate
                        {
                            JdpaintSchemeEditorForm ed = jdHome.EnsureSchemeEditor();
                            ed.StartPosition = FormStartPosition.Manual;
                            ed.Location = OFFSCREEN_ORIGIN;
                            ed.RefreshSchemeList("");
                            ed.RefreshVerifyPreview();
                            if (!ed.Visible)
                            {
                                ed.Show();
                            }
                            return ed;
                        };
                        jdCallbacks.GetSchemeWizardTabs = delegate(Form form)
                        {
                            JdpaintSchemeEditorForm ed = form as JdpaintSchemeEditorForm;
                            return ed != null ? ed.WizardTabs : null;
                        };
                        jdCallbacks.CloseSchemeEditor = delegate(Form form)
                        {
                            if (form != null && !form.IsDisposed)
                            {
                                form.Hide();
                            }
                        };
                        jdCallbacks.ShowFloatingBar = delegate
                        {
                            JdpaintFloatingBarForm bar = jdHome.EnsureFloatingBar();
                            bar.SetCollapsed(false);
                            bar.SetChoices(ctrl.NativeTemplateLabels, ctrl.SelectedTemplate);
                            bar.SetTriggerStatus(true, false, ctrl.EffectiveTriggerKey);
                            bar.Location = OFFSCREEN_ORIGIN;
                            if (!bar.Visible)
                            {
                                bar.Show();
                            }
                            return bar;
                        };
                        jdCallbacks.HideFloatingBar = delegate(Form form)
                        {
                            if (form != null && !form.IsDisposed)
                            {
                                form.Hide();
                            }
                        };

                        matrixResult = UiSmokeAuditor.RunMatrixAudit(main, jdCallbacks, PumpFrames);

                        // 3. Extra secondary forms audit across all 2 themes x 3 font scales.
                        RunExtraFormsMatrixAudit(ctrl, jdHome, initialSettings, extraResult);

                        // Explicit cleanup for cached child forms before disposing parent controls.
                        if (jdHome.SchemeEditor != null && !jdHome.SchemeEditor.IsDisposed)
                        {
                            jdHome.SchemeEditor.AllowRealClose();
                            jdHome.SchemeEditor.Close();
                        }
                        if (jdHome.FloatingBar != null && !jdHome.FloatingBar.IsDisposed)
                        {
                            jdHome.FloatingBar.Close();
                        }
                        main.Close();
                        PumpFrames();
                    }
                }

                List<string> allFailures = new List<string>(matrixResult.Failures.Count + extraResult.Failures.Count);
                for (int i = 0; i < matrixResult.Failures.Count; i++)
                {
                    allFailures.Add(matrixResult.Failures[i]);
                }
                for (int i = 0; i < extraResult.Failures.Count; i++)
                {
                    allFailures.Add(extraResult.Failures[i]);
                }

                int totalViews = matrixResult.ViewsChecked + extraResult.ViewsChecked;
                int totalGeom = matrixResult.GeometryChecks + extraResult.GeometryChecks;
                int totalPixel = matrixResult.PixelChecks + extraResult.PixelChecks;

                Console.WriteLine("=== UI Matrix Audit Summary ===");
                Console.WriteLine(
                    "MATRIX: CombosChecked=" + matrixResult.CombosChecked.ToString(CultureInfo.InvariantCulture) +
                    " ViewsChecked=" + matrixResult.ViewsChecked.ToString(CultureInfo.InvariantCulture) +
                    " GeometryChecks=" + matrixResult.GeometryChecks.ToString(CultureInfo.InvariantCulture) +
                    " PixelChecks=" + matrixResult.PixelChecks.ToString(CultureInfo.InvariantCulture) +
                    " Failures=" + matrixResult.Failures.Count.ToString(CultureInfo.InvariantCulture));
                Console.WriteLine(
                    "EXTRA:  CombosChecked=" + extraResult.CombosChecked.ToString(CultureInfo.InvariantCulture) +
                    " ViewsChecked=" + extraResult.ViewsChecked.ToString(CultureInfo.InvariantCulture) +
                    " GeometryChecks=" + extraResult.GeometryChecks.ToString(CultureInfo.InvariantCulture) +
                    " PixelChecks=" + extraResult.PixelChecks.ToString(CultureInfo.InvariantCulture) +
                    " Failures=" + extraResult.Failures.Count.ToString(CultureInfo.InvariantCulture));
                Console.WriteLine(
                    "TOTAL:  CombosChecked=" + matrixResult.CombosChecked.ToString(CultureInfo.InvariantCulture) +
                    " ViewsChecked=" + totalViews.ToString(CultureInfo.InvariantCulture) +
                    " GeometryChecks=" + totalGeom.ToString(CultureInfo.InvariantCulture) +
                    " PixelChecks=" + totalPixel.ToString(CultureInfo.InvariantCulture) +
                    " Failures=" + allFailures.Count.ToString(CultureInfo.InvariantCulture));

                if (printRaw)
                {
                    Console.WriteLine("=== RAW FAILURES BEGIN (" + allFailures.Count.ToString(CultureInfo.InvariantCulture) + ") ===");
                    for (int i = 0; i < allFailures.Count; i++)
                    {
                        Console.WriteLine(NormalizeSignature(allFailures[i]));
                    }
                    Console.WriteLine("=== RAW FAILURES END ===");
                }

                // 4. Ratchet baseline comparison
                return EvaluateBaseline(allFailures, baselinePath);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("UNHANDLED ERROR: " + ex);
                return 1;
            }
            finally
            {
                ThemePalette.SetActiveMode(origMode);
                ThemePalette.SetActiveFontScale(origScale);
                ToolLibraryReader.SettingsFolderOverride = null;
                PathTemplateWizardOps.WizardBridge = null;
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

        private static bool RunNegativeOverlapSelfTest()
        {
            UiAuditResult negResult = new UiAuditResult();
            using (Form host = new Form())
            {
                host.AutoScaleMode = AutoScaleMode.None;
                host.FormBorderStyle = FormBorderStyle.None;
                host.StartPosition = FormStartPosition.Manual;
                host.Location = OFFSCREEN_ORIGIN;
                host.ShowInTaskbar = false;
                host.Size = new Size(320, 180);

                Panel container = new Panel();
                container.Dock = DockStyle.Fill;

                Panel a = new Panel();
                a.Name = "negOverlapA";
                a.SetBounds(10, 10, 120, 40);

                Panel b = new Panel();
                b.Name = "negOverlapB";
                b.SetBounds(60, 20, 120, 40);

                container.Controls.Add(a);
                container.Controls.Add(b);
                host.Controls.Add(container);

                host.Show();
                PumpFrames();

                UiSmokeAuditor.AuditControlTree(host, "SelfTest/NegativeOverlap", negResult);
                host.Close();
            }

            bool foundOverlap = false;
            for (int i = 0; i < negResult.Failures.Count; i++)
            {
                if (negResult.Failures[i].IndexOf("OVERLAP", StringComparison.Ordinal) >= 0)
                {
                    foundOverlap = true;
                    Console.WriteLine("  Negative self-test hit: " + negResult.Failures[i]);
                    break;
                }
            }
            return foundOverlap;
        }

        private static void SeedRepresentativeJdpaintState(JdpaintWorkspaceController ctrl)
        {
            Scheme s1 = new Scheme(
                "亚克力切割_3mm",
                new ContourParameters("向外偏移", 0.0, 3.0, 0.0, 0.0),
                new ToolParameters("直刀", "D3.0", "圆弧", 0.01, "逆铣优先", "区域优先"),
                new CuttingParameters(18000, 12.0, 1.5, 0.0, 0.5, 0.5, "关闭"),
                new PathParameters("向外偏移", false, 0.0, false, false, "直线相切", 2.0, 3.0, 90.0, "缩短进刀长度", "轮廓起点"),
                JdpaintParameters.EXECUTION_NATIVE,
                "亚克力_3mm");
            ctrl.SaveScheme(s1);
            ctrl.SetNativeChoiceValues(new string[] { "模板A", "模板B", "模板C" }, "模板B");
        }

        private static void RunExtraFormsMatrixAudit(
            JdpaintWorkspaceController ctrl,
            JdpaintHomePanel jdHome,
            Dictionary<string, object> settings,
            UiAuditResult result)
        {
            string[] modes = new string[]
            {
                ThemePalette.MODE_LIGHT,
                ThemePalette.MODE_DARK
            };
            string[] scales = new string[]
            {
                ThemePalette.FONT_SCALE_STANDARD,
                ThemePalette.FONT_SCALE_LARGE,
                ThemePalette.FONT_SCALE_XLARGE
            };

            string origMode = ThemePalette.ActiveMode;
            string origScale = ThemePalette.ActiveFontScale;
            try
            {
                for (int mi = 0; mi < modes.Length; mi++)
                {
                    for (int si = 0; si < scales.Length; si++)
                    {
                        string mode = modes[mi];
                        string scale = scales[si];
                        string comboTag = mode + "/" + scale;

                        ThemePalette pal = ThemePalette.SetActiveMode(mode);
                        ThemePalette.SetActiveFontScale(scale);
                        PumpFrames();
                        result.CombosChecked++;

                        // A. LogViewerForm
                        using (LogViewerForm logForm = new LogViewerForm("PureCS Audit"))
                        {
                            logForm.StartPosition = FormStartPosition.Manual;
                            logForm.Location = OFFSCREEN_ORIGIN;
                            logForm.AppendLine("===== [任务] 轮廓切割 (测试) =====");
                            logForm.AppendLine("正常：已完成 12 条轮廓检查。");
                            logForm.AppendLine("[WARN] 发现 1 处微细段已自动跳过。");
                            logForm.AppendLine("[ERROR] 示例错误日志条目用于检查截断与换行。");
                            logForm.FlushPendingNow();
                            logForm.ApplyTheme(pal);
                            logForm.Show();
                            PumpFrames();
                            result.ViewsChecked++;
                            UiSmokeAuditor.AuditControlTree(logForm, comboTag + "/LogViewerForm", result);
                            logForm.AllowRealClose();
                            logForm.Close();
                        }

                        // B. FaultAdvisorForm
                        FaultAdvice advice = BuildRepresentativeAdvice();
                        using (FaultAdvisorForm faultForm = new FaultAdvisorForm(advice))
                        {
                            faultForm.StartPosition = FormStartPosition.Manual;
                            faultForm.Location = OFFSCREEN_ORIGIN;
                            faultForm.ApplyTheme(pal);
                            faultForm.Show();
                            PumpFrames();
                            result.ViewsChecked++;
                            UiSmokeAuditor.AuditControlTree(faultForm, comboTag + "/FaultAdvisorForm", result);
                            faultForm.Close();
                        }

                        // C. QuickParamDialog (inset & layout)
                        string[] quickTasks = new string[] { "inset", "layout" };
                        for (int qi = 0; qi < quickTasks.Length; qi++)
                        {
                            string qt = quickTasks[qi];
                            using (QuickParamDialog qdlg = new QuickParamDialog(qt, settings, new Rectangle(OFFSCREEN_ORIGIN.X, OFFSCREEN_ORIGIN.Y, 120, 30)))
                            {
                                qdlg.ApplyTheme(pal);
                                qdlg.Location = OFFSCREEN_ORIGIN;
                                qdlg.Show();
                                PumpFrames();
                                if (!qdlg.IsDisposed && qdlg.Visible)
                                {
                                    result.ViewsChecked++;
                                    UiSmokeAuditor.AuditControlTree(qdlg, comboTag + "/QuickParamDialog:" + qt, result);
                                    qdlg.Close();
                                }
                                else
                                {
                                    result.AddFailure("[" + comboTag + "/QuickParamDialog:" + qt + "] OPEN_FAILED dialog not visible after Show().");
                                }
                            }
                        }

                        // D. ThemedMessageDialog (Confirm destructive with long text)
                        string msgBody =
                            "确定将全部轮廓切割参数与精雕触发键恢复为默认值吗？\n" +
                            "（不影响界面主题、字号与手动指定的精雕库路径）\n" +
                            "提示：本操作仅更新内存中的当前配置草稿，点击“保存设置”后才会写入本地配置文件。";
                        using (ThemedMessageDialog msgDlg = ThemedMessageDialog.CreateForPreview(
                            ThemedMessageKind.Confirm,
                            "恢复全部默认参数",
                            msgBody,
                            "恢复全部默认",
                            "取消",
                            true))
                        {
                            msgDlg.StartPosition = FormStartPosition.Manual;
                            msgDlg.Location = OFFSCREEN_ORIGIN;
                            msgDlg.ApplyTheme(pal);
                            msgDlg.Show();
                            PumpFrames();
                            result.ViewsChecked++;
                            UiSmokeAuditor.AuditControlTree(msgDlg, comboTag + "/ThemedMessageDialog:Confirm", result);
                            msgDlg.Close();
                        }

                        // E. JdpaintFloatingBarForm expanded state (and restore state after audit)
                        JdpaintFloatingBarForm bar = jdHome.EnsureFloatingBar();
                        bool prevCollapsed = bar.IsCollapsed;
                        try
                        {
                            bar.SetChoices(ctrl.NativeTemplateLabels, ctrl.SelectedTemplate);
                            bar.SetTriggerStatus(true, false, ctrl.EffectiveTriggerKey);
                            bar.SetCollapsed(false);
                            bar.ApplyTheme(pal);
                            bar.Location = OFFSCREEN_ORIGIN;
                            if (!bar.Visible)
                            {
                                bar.Show();
                            }
                            PumpFrames();
                            result.ViewsChecked++;
                            UiSmokeAuditor.AuditControlTree(bar, comboTag + "/FloatingBar:Expanded", result);
                        }
                        finally
                        {
                            bar.SetCollapsed(prevCollapsed);
                            if (!bar.IsDisposed && bar.Visible)
                            {
                                bar.Hide();
                            }
                            PumpFrames();
                        }
                    }
                }
            }
            finally
            {
                ThemePalette.SetActiveMode(origMode);
                ThemePalette.SetActiveFontScale(origScale);
                PumpFrames();
            }
        }

        private static FaultAdvice BuildRepresentativeAdvice()
        {
            FaultAdvice advice = new FaultAdvice();
            advice.Title = "异常排查示例";
            advice.Severity = "warning";
            advice.ErrorCode = "E_CHECK_01";
            advice.DrawingName = "demo_sheet.dwg";
            advice.TaskName = "内缩轮廓";
            advice.Reason = "发现 2 条未闭合轮廓，已跳过问题项并继续完成其余图形。";
            advice.PrimaryActionLabel = "打开设置";
            advice.TechnicalDetail = "Handle=1A2B, 3C4D; gap=0.032mm > tol=0.010mm.";
            advice.Steps.Add("点击右侧 CAD定位 按钮选中异常对象。");
            advice.Steps.Add("检查端点是否未闭合或存在重复微细线段。");
            advice.Items.Add(new FaultAdviceItem(
                "未闭合多段线 #1",
                "端点间距 0.032mm",
                "建议闭合或修剪端点",
                new string[] { "1A2B" }));
            advice.Items.Add(new FaultAdviceItem(
                "自交轮廓 #2",
                "检测到局部回折",
                "请删除重叠节点",
                new string[] { "3C4D" }));
            return advice;
        }

        private static int EvaluateBaseline(List<string> allFailures, string baselinePath)
        {
            Dictionary<string, int> baselineCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            int totalBaselineEntries = 0;
            bool hasBaselineFile = !string.IsNullOrEmpty(baselinePath) && File.Exists(baselinePath);

            if (hasBaselineFile)
            {
                string[] lines = File.ReadAllLines(baselinePath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string raw = lines[i];
                    if (raw == null) continue;
                    string trimmed = raw.Trim();
                    if (trimmed.Length == 0 || trimmed.StartsWith("#")) continue;
                    int tabIdx = trimmed.IndexOf('\t');
                    string sig = tabIdx >= 0 ? trimmed.Substring(0, tabIdx).Trim() : trimmed;
                    if (sig.Length == 0) continue;
                    int cnt;
                    baselineCounts.TryGetValue(sig, out cnt);
                    baselineCounts[sig] = cnt + 1;
                    totalBaselineEntries++;
                }
            }

            Dictionary<string, int> actualCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            List<string> unexpectedFailures = new List<string>();
            for (int i = 0; i < allFailures.Count; i++)
            {
                string sig = NormalizeSignature(allFailures[i]);
                int cnt;
                actualCounts.TryGetValue(sig, out cnt);
                cnt++;
                actualCounts[sig] = cnt;

                int allowed;
                baselineCounts.TryGetValue(sig, out allowed);
                if (cnt > allowed)
                {
                    unexpectedFailures.Add(sig);
                }
            }

            if (unexpectedFailures.Count > 0)
            {
                Console.WriteLine("FAIL: " + unexpectedFailures.Count.ToString(CultureInfo.InvariantCulture) + " new UI layout failure(s) not in baseline:");
                for (int i = 0; i < unexpectedFailures.Count; i++)
                {
                    Console.WriteLine("  [NEW] " + unexpectedFailures[i]);
                }
                return 1;
            }

            if (totalBaselineEntries > 0)
            {
                if (allFailures.Count < totalBaselineEntries)
                {
                    Console.WriteLine(
                        "[INFO] baseline can be tightened (actual=" +
                        allFailures.Count.ToString(CultureInfo.InvariantCulture) +
                        " < baseline=" +
                        totalBaselineEntries.ToString(CultureInfo.InvariantCulture) + ").");
                }
                Console.WriteLine(
                    "PASS: UiMatrixAuditTest passed against baseline (known=" +
                    allFailures.Count.ToString(CultureInfo.InvariantCulture) +
                    ", baseline=" +
                    totalBaselineEntries.ToString(CultureInfo.InvariantCulture) +
                    ", new=0).");
            }
            else
            {
                Console.WriteLine("PASS: UiMatrixAuditTest completed with 0 UI layout failures across full matrix.");
            }
            return 0;
        }

        private static string NormalizeSignature(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return "";
            }
            return raw.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
        }

        private static void PumpFrames()
        {
            Application.DoEvents();
            Application.DoEvents();
        }

        private static string ParseArg(string[] args, string key)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    return args[i + 1];
                }
            }
            return null;
        }

        private static bool HasFlag(string[] args, string flag)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
