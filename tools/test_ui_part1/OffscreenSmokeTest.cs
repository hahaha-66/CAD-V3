using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using PureCS.App;
using PureCS.Contracts;
using PureCS.Ui;

namespace PureCS.UiSmokeTest
{
    internal static class OffscreenSmokeTest
    {
        private static int _passed = 0;

        private static void Check(bool cond, string label)
        {
            if (!cond)
            {
                throw new InvalidOperationException("FAIL: " + label);
            }
            _passed++;
            Console.WriteLine("PASS: " + label);
        }

        private static bool HasNonUniformPixels(Bitmap bmp)
        {
            Color first = bmp.GetPixel(0, 0);
            int stepX = Math.Max(1, bmp.Width / 24);
            int stepY = Math.Max(1, bmp.Height / 24);
            for (int y = 0; y < bmp.Height; y += stepY)
            {
                for (int x = 0; x < bmp.Width; x += stepX)
                {
                    if (bmp.GetPixel(x, y).ToArgb() != first.ToArgb())
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        [STAThread]
        private static int Main()
        {
            try
            {
                // 1. ThemePalette checks
                Check(ThemePalette.Light.KeyCount >= 70, "ThemePalette.Light has >= 70 keys (" + ThemePalette.Light.KeyCount + ")");
                Check(ThemePalette.Dark.KeyCount == ThemePalette.Light.KeyCount, "Light and Dark key counts match");
                double lightTextContrast = ThemePalette.ContrastRatio(ThemePalette.Light.Text, ThemePalette.Light.CardBg);
                double lightHintContrast = ThemePalette.ContrastRatio(ThemePalette.Light.Hint, ThemePalette.Light.CardBg);
                double darkTextContrast = ThemePalette.ContrastRatio(ThemePalette.Dark.Text, ThemePalette.Dark.CardBg);
                double darkHintContrast = ThemePalette.ContrastRatio(ThemePalette.Dark.Hint, ThemePalette.Dark.CardBg);
                Check(lightTextContrast >= 4.5, "Light text contrast >= 4.5 (" + lightTextContrast.ToString("F2") + ")");
                Check(lightHintContrast >= 4.5, "Light hint contrast >= 4.5 (" + lightHintContrast.ToString("F2") + ")");
                Check(darkTextContrast >= 4.5, "Dark text contrast >= 4.5 (" + darkTextContrast.ToString("F2") + ")");
                Check(darkHintContrast >= 4.5, "Dark hint contrast >= 4.5 (" + darkHintContrast.ToString("F2") + ")");

                string fontFamily = ThemePalette.ResolveUiFontFamily();
                Check(!string.IsNullOrEmpty(fontFamily), "Resolved UI font family: " + fontFamily);

                // 2. VectorIcons offscreen draw check for all 8 CAD tasks + extras + UI icons
                string[] taskIds = TaskRegistry.DefaultCadTaskOrder();
                Check(taskIds.Length == 8, "TaskRegistry returns 8 CAD tasks");

                foreach (string mode in new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK })
                {
                    ThemePalette pal = ThemePalette.SetActiveMode(mode);
                    for (int i = 0; i < taskIds.Length; i++)
                    {
                        using (Bitmap bmp = new Bitmap(64, 64))
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.Clear(pal.CardBg);
                            VectorIcons.DrawTaskIcon(g, taskIds[i], 10, 10, 44, pal.Accent, pal.AccentSoft, pal);
                            Check(HasNonUniformPixels(bmp), "VectorIcons.DrawTaskIcon " + taskIds[i] + " (" + mode + ")");
                        }
                    }

                    string[] uiKeys = new string[]
                    {
                        "cut", "samecolor", "settings", "log", "grip",
                        "chevron_left", "chevron_right", "chevron_down",
                        "check", "warn", "retry", "crosshair",
                        "theme_light", "theme_dark", "advisor",
                    };
                    for (int i = 0; i < uiKeys.Length; i++)
                    {
                        using (Bitmap bmp = new Bitmap(32, 32))
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.Clear(pal.CardBg);
                            VectorIcons.DrawUiIcon(g, uiKeys[i], 16, 16, 20, pal.Text, pal.CardBg, pal.Accent);
                            Check(HasNonUniformPixels(bmp), "VectorIcons.DrawUiIcon " + uiKeys[i] + " (" + mode + ")");
                        }
                    }

                    using (Bitmap logoBmp = new Bitmap(40, 40))
                    using (Graphics g = Graphics.FromImage(logoBmp))
                    {
                        g.Clear(pal.HeadBg);
                        VectorIcons.DrawBrandLogo(g, new RectangleF(0, 0, 40, 40), pal);
                        Check(HasNonUniformPixels(logoBmp), "VectorIcons.DrawBrandLogo (" + mode + ")");
                    }
                }

                // 3. SideRail instantiation, theme switch, and offscreen paint
                using (SideRail rail = new SideRail())
                {
                    rail.Size = new Size(SideRail.DEFAULT_WIDTH, 560);
                    rail.ActivePage = "cut";
                    using (Bitmap bmp = new Bitmap(rail.Width, rail.Height))
                    {
                        rail.DrawToBitmap(bmp, new Rectangle(0, 0, rail.Width, rail.Height));
                        Check(HasNonUniformPixels(bmp), "SideRail renders in Light mode");
                    }
                    ThemePalette.SetActiveMode(ThemePalette.MODE_DARK);
                    rail.ApplyTheme(ThemePalette.Dark);
                    rail.ActivePage = "samecolor";
                    rail.AdvisorHasAlert = true;
                    using (Bitmap bmp = new Bitmap(rail.Width, rail.Height))
                    {
                        rail.DrawToBitmap(bmp, new Rectangle(0, 0, rail.Width, rail.Height));
                        Check(HasNonUniformPixels(bmp), "SideRail renders in Dark mode with advisor alert");
                    }
                }

                // 4. CadHomeGrid instantiation, 800x600 fit, 8 card bitmaps, states, reorder
                ThemePalette.SetActiveMode(ThemePalette.MODE_LIGHT);
                using (CadHomeGrid grid = new CadHomeGrid())
                {
                    grid.Size = new Size(698, 540);
                    Check(grid.CardCount == 8, "CadHomeGrid has 8 cards");
                    string[] origOrder = grid.CardOrder;
                    Check(origOrder.Length == 8, "CadHomeGrid CardOrder has 8 items");

                    string requestedId = null;
                    grid.TaskRequested += delegate(object sender, TaskCardActionEventArgs e)
                    {
                        requestedId = e.TaskId;
                    };
                    Check(grid.TriggerByDigit(1) && requestedId == origOrder[0], "CadHomeGrid TriggerByDigit(1)");

                    // Render all 8 cards in Light and Dark themes
                    foreach (string mode in new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK })
                    {
                        ThemePalette pal = ThemePalette.SetActiveMode(mode);
                        grid.ApplyTheme(pal);
                        for (int i = 0; i < origOrder.Length; i++)
                        {
                            using (Bitmap bmp = grid.RenderCardToBitmap(origOrder[i], 162, 180))
                            {
                                Check(HasNonUniformPixels(bmp), "CadHomeGrid card " + origOrder[i] + " renders (" + mode + ")");
                            }
                        }
                    }

                    grid.SetTaskRunning("layout", 45, "排版中 45%");
                    Check(grid.RunningTaskId == "layout", "CadHomeGrid SetTaskRunning");
                    using (Bitmap runBmp = grid.RenderCardToBitmap("layout", 162, 180))
                    {
                        Check(HasNonUniformPixels(runBmp), "CadHomeGrid running card renders");
                    }
                    grid.ClearRunning();
                    grid.SetTaskDone("layout", true);
                    using (Bitmap doneBmp = grid.RenderCardToBitmap("layout", 162, 180))
                    {
                        Check(HasNonUniformPixels(doneBmp), "CadHomeGrid done card renders");
                    }
                    grid.SetChipText("inset", "5.0mm · 青色");
                    grid.ExpandInlineEditor("inset");
                    Check(grid.ExpandedInlineTaskId == "inset", "CadHomeGrid expands inline inset editor");
                    grid.ExpandInlineEditor("cut");
                    Check(grid.ExpandedInlineTaskId == "cut", "CadHomeGrid switches inline editor mutually exclusively to cut");
                    grid.ExpandInlineEditor("layout");
                    Check(grid.ExpandedInlineTaskId == "layout", "CadHomeGrid expands inline layout editor");
                    grid.CollapseInlineEditor();
                    Check(grid.ExpandedInlineTaskId == null, "CadHomeGrid collapses inline editor");
                }

                // 5. LogViewerForm instantiation, append, filter, last task extraction, theme switch
                using (LogViewerForm logForm = new LogViewerForm("CAD插件 " + VersionInfo.VERSION))
                {
                    logForm.AppendLine("===== [任务 1] 开始 =====");
                    logForm.AppendLine("处理完成，共 12 件");
                    logForm.AppendLine("[WARN] 跳过 1 条退化短边");
                    logForm.AppendLine("[ERROR] 图元手柄 1A2B 读取失败");
                    logForm.FlushPendingNow();
                    Check(logForm.LineCount == 4, "LogViewerForm flushed 4 lines");
                    logForm.SetLevelFilter("danger");
                    Check(logForm.ActiveLevelFilter == "danger", "LogViewerForm filter danger");
                    logForm.SetLevelFilter("all");
                    string last = logForm.GetLastTaskLog();
                    Check(last.Contains("1A2B"), "LogViewerForm GetLastTaskLog extracts latest task");
                    logForm.ApplyTheme(ThemePalette.Dark);
                    logForm.ApplyTheme(ThemePalette.Light);
                    logForm.ClearLog();
                    Check(logForm.LineCount == 0, "LogViewerForm ClearLog resets history");
                    logForm.AllowRealClose();
                }

                // 6. FaultAdvisorForm instantiation, items/handles, steps, tech detail, theme switch
                FaultAdvice advice = new FaultAdvice();
                advice.Title = "排版对齐诊断";
                advice.Severity = "warning";
                advice.ErrorCode = "LAYOUT_OVERSIZE";
                advice.DrawingName = "demo.dwg";
                advice.TaskName = "排版对齐";
                advice.Reason = "发现 1 件轮廓超出板材宽度，已隔离并完成其余排版。";
                advice.TechnicalDetail = "entity handle=1F4A, bbox=(0,0)-(1500,300)";
                advice.Steps.Add("检查超宽零件尺寸是否需要手动拆板。");
                advice.Steps.Add("点击「CAD定位」跳转至原图位置核对。");
                advice.Items.Add(new FaultAdviceItem("超规零件 #1", "宽度 1500mm > 板宽 1220mm", "请核对原图尺寸", new string[] { "1F4A" }));
                advice.PrimaryActionLabel = "打开设置";

                using (FaultAdvisorForm advForm = new FaultAdvisorForm(advice))
                {
                    Check(!advForm.IsPinned, "FaultAdvisorForm default not pinned");
                    Check(advForm.Advice.Items.Count == 1, "FaultAdvisorForm keeps advice items");
                    advForm.ApplyTheme(ThemePalette.Dark);
                    advForm.ApplyTheme(ThemePalette.Light);
                }

                // 6. Three font scales (standard / large / xlarge) distinct & switchable
                Check(ThemePalette.NormalizeFontScale("xlarge") == ThemePalette.FONT_SCALE_XLARGE, "NormalizeFontScale xlarge");
                Check(ThemePalette.NormalizeFontScale("超大护眼") == ThemePalette.FONT_SCALE_XLARGE, "NormalizeFontScale 超大护眼");
                Check(ThemePalette.NormalizeFontScale("large") == ThemePalette.FONT_SCALE_LARGE, "NormalizeFontScale large");
                Check(ThemePalette.NormalizeFontScale("standard") == ThemePalette.FONT_SCALE_STANDARD, "NormalizeFontScale standard");
                float stdTitle = ThemePalette.GetFontSizePt("card_title", 11.5f, ThemePalette.FONT_SCALE_STANDARD);
                float lrgTitle = ThemePalette.GetFontSizePt("card_title", 11.5f, ThemePalette.FONT_SCALE_LARGE);
                float xlTitle = ThemePalette.GetFontSizePt("card_title", 11.5f, ThemePalette.FONT_SCALE_XLARGE);
                Check(stdTitle < lrgTitle && lrgTitle < xlTitle, "3 font scales increase monotonically (" + stdTitle + "<" + lrgTitle + "<" + xlTitle + ")");
                ThemePalette.SetActiveFontScale(ThemePalette.FONT_SCALE_XLARGE);
                Check(ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_XLARGE, "SetActiveFontScale xlarge");
                ThemePalette.SetActiveFontScale(ThemePalette.FONT_SCALE_STANDARD);
                Check(ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_STANDARD, "SetActiveFontScale standard");
                ThemePalette.SetActiveFontScale(ThemePalette.DEFAULT_FONT_SCALE);

                // 7. ChineseErrorFormatter converts pure English/COM errors to pure Chinese
                string e1 = ChineseErrorFormatter.FormatMessage("", "Retrieving the COM class factory failed: 0x800401E3 (MK_E_UNAVAILABLE)");
                Check(e1 == ChineseErrorFormatter.ERR_ACAD_NOT_RUNNING, "ChineseErrorFormatter 0x800401E3");
                string e2 = ChineseErrorFormatter.FormatMessage("调用失败：", "Call was rejected by callee. (Exception from HRESULT: 0x80010001)");
                Check(e2 == "调用失败：" + ChineseErrorFormatter.ERR_ACAD_BUSY, "ChineseErrorFormatter 0x80010001");
                string e3 = ChineseErrorFormatter.FormatMessage("", "The RPC server is unavailable. (0x800706BA)");
                Check(e3 == ChineseErrorFormatter.ERR_ACAD_DISCONNECTED, "ChineseErrorFormatter 0x800706BA");
                string e4 = ChineseErrorFormatter.FormatMessage("", "Access to the path 'C:\\test.json' is denied.");
                Check(e4 == ChineseErrorFormatter.ERR_ACCESS_DENIED, "ChineseErrorFormatter access denied");
                string e5 = ChineseErrorFormatter.FormatMessage("", "The process cannot access the file because it is being used by another process.");
                Check(e5 == ChineseErrorFormatter.ERR_FILE_IN_USE, "ChineseErrorFormatter file in use");
                string e6 = ChineseErrorFormatter.FormatMessage("前缀：", "Some totally unknown internal exception xyz");
                Check(e6 == "前缀：" + ChineseErrorFormatter.GENERIC_SYSTEM_ERROR, "ChineseErrorFormatter unknown English fallback");
                string e7 = ChineseErrorFormatter.FormatMessage("前缀：", "前缀：内缩距离必须大于 0");
                Check(e7 == "前缀：内缩距离必须大于 0", "ChineseErrorFormatter avoids duplicate Chinese prefix");

                // 8. InlineBanner & ThemedMessageDialog 6-combination (Dark/Light x Standard/Large/XLarge) smoke tests
                RunInlineBannerSmokeMatrix();
                RunThemedMessageDialogSmokeMatrix();

                // 9. Stage 1b controls & palette extensions
                RunStage1bControlsSmokeTests();

                // 10. Stage 4 polish assertions (FaultAdvisorForm / LogViewerForm / InlineBanner / ThemedMessageDialog / QuickParamDialog)
                RunStage4SmokeTests();

                // Reset default theme & font scale
                ThemePalette.SetActiveMode(ThemePalette.MODE_LIGHT);
                ThemePalette.SetActiveFontScale(ThemePalette.DEFAULT_FONT_SCALE);
                Console.WriteLine("ALL SMOKE CHECKS PASSED: " + _passed);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static bool RectInside(Rectangle inner, Rectangle outer)
        {
            return inner.Left >= outer.Left &&
                   inner.Top >= outer.Top &&
                   inner.Right <= outer.Right &&
                   inner.Bottom <= outer.Bottom;
        }

        private static void RunInlineBannerSmokeMatrix()
        {
            string[] modes = new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK };
            string[] scales = new string[]
            {
                ThemePalette.FONT_SCALE_STANDARD,
                ThemePalette.FONT_SCALE_LARGE,
                ThemePalette.FONT_SCALE_XLARGE
            };
            InlineBannerLevel[] levels = new InlineBannerLevel[]
            {
                InlineBannerLevel.Info,
                InlineBannerLevel.Success,
                InlineBannerLevel.Warning,
                InlineBannerLevel.Error
            };
            string longMsg = "导出日志失败：目标目录无写入权限，请确认路径是否被其他程序占用，或切换至桌面/文档目录后重试（原始错误已按纯中文格式化）。";

            using (InlineBanner banner = new InlineBanner())
            {
                int closedCount = 0;
                banner.Closed += delegate { closedCount++; };
                Check(!banner.Visible, "InlineBanner initially hidden");

                banner.Size = new Size(640, 42);
                for (int mi = 0; mi < modes.Length; mi++)
                {
                    ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                    for (int si = 0; si < scales.Length; si++)
                    {
                        ThemePalette.SetActiveFontScale(scales[si]);
                        banner.ApplyTheme(pal);
                        string tag = modes[mi] + "/" + scales[si];
                        for (int li = 0; li < levels.Length; li++)
                        {
                            banner.ShowMessage(levels[li], longMsg);
                            Check(banner.Visible && banner.IsShown, "InlineBanner visible " + tag + " " + levels[li]);
                            Rectangle cr = banner.ClientRectangle;
                            Rectangle iconR = banner.IconBounds;
                            Rectangle textR = banner.TextBounds;
                            Rectangle closeR = banner.CloseButtonBounds;
                            Check(iconR.Width > 0 && iconR.Height > 0 && RectInside(iconR, cr), "InlineBanner icon inside " + tag + " " + levels[li]);
                            Check(textR.Width > 0 && textR.Height > 0 && RectInside(textR, cr), "InlineBanner text inside " + tag + " " + levels[li]);
                            Check(closeR.Width > 0 && closeR.Height > 0 && RectInside(closeR, cr), "InlineBanner close inside " + tag + " " + levels[li]);
                            Check(!iconR.IntersectsWith(textR), "InlineBanner icon/text non-overlap " + tag + " " + levels[li]);
                            Check(!textR.IntersectsWith(closeR), "InlineBanner text/close non-overlap " + tag + " " + levels[li]);
                            Check(!iconR.IntersectsWith(closeR), "InlineBanner icon/close non-overlap " + tag + " " + levels[li]);
                            using (Bitmap bmp = new Bitmap(banner.Width, banner.Height))
                            {
                                banner.DrawToBitmap(bmp, new Rectangle(0, 0, banner.Width, banner.Height));
                                Check(HasNonUniformPixels(bmp), "InlineBanner renders " + tag + " " + levels[li]);
                            }
                        }
                    }
                }

                banner.PerformCloseClick();
                Check(!banner.Visible && closedCount == 1, "InlineBanner PerformCloseClick hides and raises Closed");
                banner.ShowMessage(InlineBannerLevel.Info, "测试消息");
                banner.ClearBanner();
                Check(!banner.Visible && banner.BannerText.Length == 0, "InlineBanner ClearBanner resets state");
            }
        }

        private static void VerifyDialogLayout(ThemedMessageDialog dlg, string tag)
        {
            Check(dlg.AutoScaleMode == AutoScaleMode.None, "ThemedMessageDialog AutoScaleMode.None " + tag);
            Check(dlg.AcceptButton != null && dlg.CancelButton != null, "ThemedMessageDialog accept/cancel wired " + tag);
            Check(dlg.Width <= 800 && dlg.Height <= 600, "ThemedMessageDialog fits 800x600 " + tag + " (" + dlg.Width + "x" + dlg.Height + ")");

            Rectangle clientR = new Rectangle(0, 0, dlg.ClientSize.Width, dlg.ClientSize.Height);
            Check(RectInside(dlg.BodyHost.Bounds, clientR), "ThemedMessageDialog body inside client " + tag);
            Check(RectInside(dlg.FooterPanel.Bounds, clientR), "ThemedMessageDialog footer inside client " + tag);
            Check(!dlg.BodyHost.Bounds.IntersectsWith(dlg.FooterPanel.Bounds), "ThemedMessageDialog body/footer non-overlap " + tag);

            Rectangle bodyR = dlg.BodyHost.ClientRectangle;
            Check(RectInside(dlg.IconPanel.Bounds, bodyR), "ThemedMessageDialog icon inside body " + tag);
            Check(RectInside(dlg.TextScrollPanel.Bounds, bodyR), "ThemedMessageDialog text panel inside body " + tag);
            Check(!dlg.IconPanel.Bounds.IntersectsWith(dlg.TextScrollPanel.Bounds), "ThemedMessageDialog icon/text non-overlap " + tag);

            Check(!dlg.TitleLabel.Bounds.IntersectsWith(dlg.MessageLabel.Bounds), "ThemedMessageDialog title/message non-overlap " + tag);
            Check(dlg.TitleLabel.Bottom <= dlg.MessageLabel.Top, "ThemedMessageDialog title above message " + tag);

            Rectangle footerR = dlg.FooterPanel.ClientRectangle;
            RoundedButton prim = dlg.PrimaryButton;
            Check(prim != null && RectInside(prim.Bounds, footerR), "ThemedMessageDialog primary btn inside footer " + tag);
            Size primNeed = TextRenderer.MeasureText(prim.Text, prim.Font, new Size(400, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            Check(prim.Width >= primNeed.Width + 16, "ThemedMessageDialog primary btn fits text " + tag);

            RoundedButton sec = dlg.SecondaryButton;
            if (sec != null)
            {
                Check(RectInside(sec.Bounds, footerR), "ThemedMessageDialog secondary btn inside footer " + tag);
                Check(!sec.Bounds.IntersectsWith(prim.Bounds), "ThemedMessageDialog buttons non-overlap " + tag);
                Size secNeed = TextRenderer.MeasureText(sec.Text, sec.Font, new Size(400, 100), TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                Check(sec.Width >= secNeed.Width + 16, "ThemedMessageDialog secondary btn fits text " + tag);
            }

            if (!dlg.TextScrollPanel.VerticalScroll.Visible)
            {
                Check(dlg.MessageLabel.Bottom <= dlg.TextScrollPanel.ClientSize.Height + 2, "ThemedMessageDialog message not clipped " + tag);
            }

            using (Bitmap bmp = new Bitmap(Math.Max(1, dlg.Width), Math.Max(1, dlg.Height)))
            {
                dlg.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                Check(HasNonUniformPixels(bmp), "ThemedMessageDialog renders " + tag);
            }
        }

        private static void RunThemedMessageDialogSmokeMatrix()
        {
            string[] modes = new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK };
            string[] scales = new string[]
            {
                ThemePalette.FONT_SCALE_STANDARD,
                ThemePalette.FONT_SCALE_LARGE,
                ThemePalette.FONT_SCALE_XLARGE
            };
            string longChinese =
                "确定将全部轮廓切割参数与精雕触发键恢复为默认值吗？\n" +
                "（不影响界面主题、字号与手动指定的精雕库路径）\n" +
                "提示：本操作仅更新内存中的当前配置草稿，点击“保存设置”后才会写入本地配置文件，不会修改任何 AutoCAD 图纸。";

            for (int mi = 0; mi < modes.Length; mi++)
            {
                ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                for (int si = 0; si < scales.Length; si++)
                {
                    ThemePalette.SetActiveFontScale(scales[si]);
                    string tag = modes[mi] + "/" + scales[si];

                    using (ThemedMessageDialog confirmDlg = ThemedMessageDialog.CreateForPreview(
                        ThemedMessageKind.Confirm, "恢复全部默认参数", longChinese, "恢复全部默认", "取消", true))
                    {
                        confirmDlg.ApplyTheme(pal);
                        Check(confirmDlg.Destructive && confirmDlg.PrimaryButton.Variant == UiButtonVariant.Danger,
                            "ThemedMessageDialog destructive danger variant " + tag);
                        VerifyDialogLayout(confirmDlg, tag + "/confirm_destructive");
                    }

                    using (ThemedMessageDialog infoDlg = ThemedMessageDialog.CreateForPreview(
                        ThemedMessageKind.Info, "精雕刀具库说明", longChinese, "确定", null, false))
                    {
                        infoDlg.ApplyTheme(pal);
                        Check(infoDlg.SecondaryButton == null, "ThemedMessageDialog info single button " + tag);
                        VerifyDialogLayout(infoDlg, tag + "/info");
                    }

                    using (ThemedMessageDialog warnDlg = ThemedMessageDialog.CreateForPreview(
                        ThemedMessageKind.Warning, "参数提示", "请先检查输入参数范围后重试。", "确定", null, false))
                    {
                        warnDlg.ApplyTheme(pal);
                        VerifyDialogLayout(warnDlg, tag + "/warning");
                    }
                }
            }
        }

        private static void RunStage1bControlsSmokeTests()
        {
            string[] newKeys = new string[]
            {
                "focus_ring", "focus_ring_soft",
                "keycap_bg", "keycap_border", "keycap_fg",
                "toggle_off_bg", "toggle_off_border", "toggle_knob"
            };
            Check(ThemePalette.Light.KeyCount >= 92, "ThemePalette.Light has >= 92 keys (" + ThemePalette.Light.KeyCount + ")");
            for (int i = 0; i < newKeys.Length; i++)
            {
                Check(ThemePalette.Light.HasKey(newKeys[i]), "ThemePalette.Light has key " + newKeys[i]);
                Check(ThemePalette.Dark.HasKey(newKeys[i]), "ThemePalette.Dark has key " + newKeys[i]);
            }
            double lightKeyCapContrast = ThemePalette.ContrastRatio(ThemePalette.Light.KeyCapFg, ThemePalette.Light.KeyCapBg);
            double darkKeyCapContrast = ThemePalette.ContrastRatio(ThemePalette.Dark.KeyCapFg, ThemePalette.Dark.KeyCapBg);
            Check(lightKeyCapContrast >= 4.5, "Light keycap contrast >= 4.5 (" + lightKeyCapContrast.ToString("F2") + ")");
            Check(darkKeyCapContrast >= 4.5, "Dark keycap contrast >= 4.5 (" + darkKeyCapContrast.ToString("F2") + ")");

            string[] modes = new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK };
            string[] scales = new string[]
            {
                ThemePalette.FONT_SCALE_STANDARD,
                ThemePalette.FONT_SCALE_LARGE,
                ThemePalette.FONT_SCALE_XLARGE
            };

            // UiDrawHelper.DrawFocusRing / MeasureKeyCap / DrawKeyCap / DrawActiveLeftIndicator
            for (int mi = 0; mi < modes.Length; mi++)
            {
                ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                using (Bitmap bmp = new Bitmap(80, 40))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(pal.CardBg);
                    UiDrawHelper.DrawFocusRing(g, new Rectangle(4, 4, 71, 31), 6, pal);
                    Check(HasNonUniformPixels(bmp), "UiDrawHelper.DrawFocusRing margin (" + modes[mi] + ")");
                }
                using (Bitmap bmp = new Bitmap(80, 40))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(pal.CardBg);
                    UiDrawHelper.DrawFocusRing(g, new Rectangle(0, 0, 79, 39), 6, pal);
                    Check(HasNonUniformPixels(bmp), "UiDrawHelper.DrawFocusRing tight (" + modes[mi] + ")");
                }
                using (Bitmap bmp = new Bitmap(80, 32))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(pal.CardBg);
                    Font kf = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
                    Size kcSize = UiDrawHelper.MeasureKeyCap(g, "Ctrl+K", kf, 6, 18);
                    Check(kcSize.Width > 18 && kcSize.Height >= 18, "UiDrawHelper.MeasureKeyCap valid (" + modes[mi] + ")");
                    UiDrawHelper.DrawKeyCap(g, "Ctrl+K", kf, new Rectangle(4, 4, Math.Min(70, kcSize.Width), Math.Min(24, kcSize.Height)), pal);
                    Check(HasNonUniformPixels(bmp), "UiDrawHelper.DrawKeyCap renders (" + modes[mi] + ")");
                }
                using (Bitmap bmp = new Bitmap(32, 36))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(pal.CardBg);
                    UiDrawHelper.DrawActiveLeftIndicator(g, new Rectangle(2, 2, 24, 32), pal.BrandBlue);
                    Check(HasNonUniformPixels(bmp), "UiDrawHelper.DrawActiveLeftIndicator renders (" + modes[mi] + ")");
                }
            }

            // ModernToggleSwitch: 6 combinations + CheckedChanged event + track sizes + rendering
            Size szStd = ModernToggleSwitch.GetTrackSizeForScale(ThemePalette.FONT_SCALE_STANDARD);
            Size szLrg = ModernToggleSwitch.GetTrackSizeForScale(ThemePalette.FONT_SCALE_LARGE);
            Size szXl = ModernToggleSwitch.GetTrackSizeForScale(ThemePalette.FONT_SCALE_XLARGE);
            Check(szStd.Width == 36 && szStd.Height == 20, "ModernToggleSwitch standard track 36x20");
            Check(szLrg.Width == 40 && szLrg.Height == 22, "ModernToggleSwitch large track 40x22");
            Check(szXl.Width == 44 && szXl.Height == 24, "ModernToggleSwitch xlarge track 44x24");

            using (ModernToggleSwitch sw = new ModernToggleSwitch())
            {
                int changedCount = 0;
                sw.CheckedChanged += delegate { changedCount++; };
                Check(!sw.Checked, "ModernToggleSwitch defaults unchecked");
                sw.Checked = true;
                Check(sw.Checked && changedCount == 1, "ModernToggleSwitch Checked=true fires CheckedChanged");
                sw.Checked = true;
                Check(changedCount == 1, "ModernToggleSwitch redundant Checked=true does not re-fire");
                sw.Checked = false;
                Check(!sw.Checked && changedCount == 2, "ModernToggleSwitch Checked=false fires CheckedChanged");

                for (int mi = 0; mi < modes.Length; mi++)
                {
                    ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                    for (int si = 0; si < scales.Length; si++)
                    {
                        ThemePalette.SetActiveFontScale(scales[si]);
                        sw.ApplyTheme(pal);
                        sw.OnText = "开启";
                        sw.OffText = "关闭";
                        Size pref = sw.GetPreferredSize(Size.Empty);
                        sw.Size = new Size(Math.Max(92, pref.Width), Math.Max(30, pref.Height));
                        string tag = modes[mi] + "/" + scales[si];

                        sw.Checked = false;
                        using (Bitmap bmp = new Bitmap(sw.Width, sw.Height))
                        {
                            sw.DrawToBitmap(bmp, new Rectangle(0, 0, sw.Width, sw.Height));
                            Check(HasNonUniformPixels(bmp), "ModernToggleSwitch off renders " + tag);
                        }
                        sw.Checked = true;
                        using (Bitmap bmp = new Bitmap(sw.Width, sw.Height))
                        {
                            sw.DrawToBitmap(bmp, new Rectangle(0, 0, sw.Width, sw.Height));
                            Check(HasNonUniformPixels(bmp), "ModernToggleSwitch on renders " + tag);
                        }
                    }
                }
            }

            // ModernTextBoxHost hover / error / theme state switching + offscreen render
            using (ModernTextBoxHost host = new ModernTextBoxHost())
            {
                host.Size = new Size(180, 32);
                host.UnitText = "mm";
                host.Text = "5.0";
                System.Reflection.MethodInfo onEnter = typeof(Control).GetMethod(
                    "OnMouseEnter",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                System.Reflection.MethodInfo onLeave = typeof(Control).GetMethod(
                    "OnMouseLeave",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Check(onEnter != null && onLeave != null, "Located Control.OnMouseEnter/OnMouseLeave");

                for (int mi = 0; mi < modes.Length; mi++)
                {
                    ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                    host.ApplyTheme(pal);
                    onEnter.Invoke(host, new object[] { EventArgs.Empty });
                    using (Bitmap bmp = new Bitmap(host.Width, host.Height))
                    {
                        host.DrawToBitmap(bmp, new Rectangle(0, 0, host.Width, host.Height));
                        Check(HasNonUniformPixels(bmp), "ModernTextBoxHost hovered renders (" + modes[mi] + ")");
                    }
                    host.HasError = true;
                    using (Bitmap bmp = new Bitmap(host.Width, host.Height))
                    {
                        host.DrawToBitmap(bmp, new Rectangle(0, 0, host.Width, host.Height));
                        Check(HasNonUniformPixels(bmp), "ModernTextBoxHost error renders (" + modes[mi] + ")");
                    }
                    host.HasError = false;
                    onLeave.Invoke(host, new object[] { EventArgs.Empty });
                }
            }

            // SurfaceCard InteractiveHover state switching + offscreen render
            using (SurfaceCard card = new SurfaceCard())
            {
                card.Size = new Size(160, 80);
                Check(!card.InteractiveHover, "SurfaceCard InteractiveHover defaults false");
                card.InteractiveHover = true;
                Check(card.InteractiveHover, "SurfaceCard InteractiveHover set true");
                System.Reflection.MethodInfo onEnter = typeof(Control).GetMethod(
                    "OnMouseEnter",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                System.Reflection.MethodInfo onLeave = typeof(Control).GetMethod(
                    "OnMouseLeave",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

                for (int mi = 0; mi < modes.Length; mi++)
                {
                    ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                    card.ApplyTheme(pal);
                    onEnter.Invoke(card, new object[] { EventArgs.Empty });
                    using (Bitmap bmp = new Bitmap(card.Width, card.Height))
                    {
                        card.DrawToBitmap(bmp, new Rectangle(0, 0, card.Width, card.Height));
                        Check(HasNonUniformPixels(bmp), "SurfaceCard InteractiveHover renders (" + modes[mi] + ")");
                    }
                    onLeave.Invoke(card, new object[] { EventArgs.Empty });
                }
            }

            // RoundedButton Ghost/Secondary + ModernTabControl sanity render
            using (RoundedButton btn = new RoundedButton())
            {
                btn.Size = new Size(96, 30);
                btn.Text = "确定";
                btn.Variant = UiButtonVariant.Ghost;
                btn.ApplyTheme(ThemePalette.Light);
                using (Bitmap bmp = new Bitmap(btn.Width, btn.Height))
                {
                    btn.DrawToBitmap(bmp, new Rectangle(0, 0, btn.Width, btn.Height));
                    Check(HasNonUniformPixels(bmp), "RoundedButton Ghost renders");
                }
            }
            using (ModernTabControl tabs = new ModernTabControl())
            {
                tabs.Size = new Size(260, 120);
                tabs.TabPages.Add("常规");
                tabs.TabPages.Add("高级");
                tabs.ApplyTheme(ThemePalette.Dark);
                using (Bitmap bmp = new Bitmap(tabs.Width, tabs.Height))
                {
                    tabs.DrawToBitmap(bmp, new Rectangle(0, 0, tabs.Width, tabs.Height));
                    Check(HasNonUniformPixels(bmp), "ModernTabControl pill bar renders");
                }
            }
        }

        private static void CollectTaggedCards(Control root, string tag, List<SurfaceCard> list)
        {
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                if (c is SurfaceCard && (c.Tag as string) == tag)
                {
                    list.Add((SurfaceCard)c);
                }
                if (c.HasChildren)
                {
                    CollectTaggedCards(c, tag, list);
                }
            }
        }

        private static void RunStage4SmokeTests()
        {
            string[] modes = new string[] { ThemePalette.MODE_LIGHT, ThemePalette.MODE_DARK };
            string[] scales = new string[]
            {
                ThemePalette.FONT_SCALE_STANDARD,
                ThemePalette.FONT_SCALE_LARGE,
                ThemePalette.FONT_SCALE_XLARGE
            };
            string[] severities = new string[] { "danger", "warning", "info" };

            // FaultAdvisorForm: 3 severities x Light/Dark x 3 font scales
            for (int si = 0; si < severities.Length; si++)
            {
                string sev = severities[si];
                FaultAdvice adv = new FaultAdvice();
                adv.Title = "阶段4诊断-" + sev;
                adv.Severity = sev;
                adv.ErrorCode = "ERR_" + sev.ToUpperInvariant();
                adv.DrawingName = "stage4.dwg";
                adv.TaskName = "排版对齐";
                adv.Reason = "模拟严重度 " + sev + " 的原因说明文本。";
                adv.TechnicalDetail = "handle=A1B2; severity=" + sev;
                adv.Steps.Add("检查异常图元状态。");
                adv.Items.Add(new FaultAdviceItem("异常项 #1", "详情说明", "修复建议", new string[] { "A1B2" }));
                adv.Items.Add(new FaultAdviceItem("异常项 #2", "详情说明二", "修复建议二", new string[] { "C3D4" }));
                adv.PrimaryActionLabel = "打开设置";

                using (FaultAdvisorForm advForm = new FaultAdvisorForm(adv))
                {
                    for (int mi = 0; mi < modes.Length; mi++)
                    {
                        ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                        for (int fi = 0; fi < scales.Length; fi++)
                        {
                            ThemePalette.SetActiveFontScale(scales[fi]);
                            advForm.ApplyTheme(pal);
                            advForm.RefreshFonts();
                            string tag = sev + "/" + modes[mi] + "/" + scales[fi];
                            List<SurfaceCard> itemCards = new List<SurfaceCard>();
                            CollectTaggedCards(advForm, "item_row", itemCards);
                            Check(itemCards.Count == 2, "FaultAdvisorForm has 2 item cards " + tag);
                            for (int ci = 0; ci < itemCards.Count; ci++)
                            {
                                Color stripe = itemCards[ci].AccentStripeColor;
                                Check(!stripe.IsEmpty && stripe.A > 0, "FaultAdvisorForm item card AccentStripeColor set " + tag + " #" + ci);
                            }
                            using (Bitmap bmp = new Bitmap(Math.Max(1, advForm.Width), Math.Max(1, advForm.Height)))
                            {
                                advForm.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                Check(HasNonUniformPixels(bmp), "FaultAdvisorForm renders non-uniform " + tag);
                            }
                        }
                    }
                }
            }

            // LogViewerForm: Light/Dark x 3 font scales
            using (LogViewerForm logForm = new LogViewerForm("CAD插件 " + VersionInfo.VERSION))
            {
                logForm.AppendLine("===== [阶段4测试] 开始 =====");
                logForm.AppendLine("常规日志行");
                logForm.AppendLine("[WARN] 警告日志行");
                logForm.AppendLine("[ERROR] 错误日志行");
                logForm.FlushPendingNow();
                for (int mi = 0; mi < modes.Length; mi++)
                {
                    ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                    for (int fi = 0; fi < scales.Length; fi++)
                    {
                        ThemePalette.SetActiveFontScale(scales[fi]);
                        logForm.ApplyTheme(pal);
                        logForm.RefreshFonts();
                        string tag = modes[mi] + "/" + scales[fi];
                        using (Bitmap bmp = new Bitmap(Math.Max(1, logForm.Width), Math.Max(1, logForm.Height)))
                        {
                            logForm.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                            Check(HasNonUniformPixels(bmp), "LogViewerForm renders non-uniform " + tag);
                        }
                    }
                }
                logForm.AllowRealClose();
            }

            // InlineBanner: left accent stripe & clearance across Light/Dark x 3 font scales
            using (InlineBanner banner = new InlineBanner())
            {
                banner.Size = new Size(640, 44);
                for (int mi = 0; mi < modes.Length; mi++)
                {
                    ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                    for (int fi = 0; fi < scales.Length; fi++)
                    {
                        ThemePalette.SetActiveFontScale(scales[fi]);
                        banner.ApplyTheme(pal);
                        banner.ShowMessage(InlineBannerLevel.Warning, "左侧强调竖条与间距验证文案。");
                        string tag = modes[mi] + "/" + scales[fi];
                        Rectangle cardR = banner.CardBounds;
                        Rectangle iconR = banner.IconBounds;
                        Rectangle textR = banner.TextBounds;
                        Rectangle closeR = banner.CloseButtonBounds;
                        Check(RectInside(iconR, cardR) && RectInside(textR, cardR) && RectInside(closeR, cardR),
                            "InlineBanner stage4 bounds inside CardBounds " + tag);
                        Check(iconR.Left >= cardR.Left + 3 + 8,
                            "InlineBanner stage4 icon clears left accent stripe " + tag);
                        Check(!iconR.IntersectsWith(textR) && !textR.IntersectsWith(closeR) && !iconR.IntersectsWith(closeR),
                            "InlineBanner stage4 non-overlap " + tag);
                        using (Bitmap bmp = new Bitmap(banner.Width, banner.Height))
                        {
                            banner.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                            Check(HasNonUniformPixels(bmp), "InlineBanner stage4 renders " + tag);
                            int sy = cardR.Top + cardR.Height / 2;
                            Color stripePx = bmp.GetPixel(cardR.Left + 1, sy);
                            Color cardPx = bmp.GetPixel(iconR.Left - 3, sy);
                            Check(stripePx.ToArgb() != cardPx.ToArgb(),
                                "InlineBanner stage4 left stripe distinct from fill " + tag);
                        }
                    }
                }
            }

            // ThemedMessageDialog: top 2px accent bar + geometry across Light/Dark x 3 font scales
            ThemedMessageKind[] dlgKinds = new ThemedMessageKind[]
            {
                ThemedMessageKind.Error,
                ThemedMessageKind.Warning,
                ThemedMessageKind.Info,
                ThemedMessageKind.Confirm
            };
            for (int mi = 0; mi < modes.Length; mi++)
            {
                ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                for (int fi = 0; fi < scales.Length; fi++)
                {
                    ThemePalette.SetActiveFontScale(scales[fi]);
                    for (int ki = 0; ki < dlgKinds.Length; ki++)
                    {
                        ThemedMessageKind k = dlgKinds[ki];
                        bool destructive = (k == ThemedMessageKind.Confirm);
                        Color expectedAccent = (k == ThemedMessageKind.Error || destructive)
                            ? pal.Danger
                            : (k == ThemedMessageKind.Warning ? pal.Warning : pal.BrandBlue);
                        string tag = k + "/" + modes[mi] + "/" + scales[fi];
                        using (ThemedMessageDialog dlg = ThemedMessageDialog.CreateForPreview(
                            k, "阶段4弹窗-" + k, "验证顶部语义强调条与布局完整性。", "确定", destructive ? "取消" : null, destructive))
                        {
                            dlg.ApplyTheme(pal);
                            VerifyDialogLayout(dlg, "stage4/" + tag);
                            using (Bitmap bodyBmp = new Bitmap(Math.Max(1, dlg.BodyHost.Width), Math.Max(1, dlg.BodyHost.Height)))
                            {
                                dlg.BodyHost.DrawToBitmap(bodyBmp, new Rectangle(0, 0, bodyBmp.Width, bodyBmp.Height));
                                Color topPx = bodyBmp.GetPixel(bodyBmp.Width / 2, 1);
                                Check(topPx.ToArgb() == expectedAccent.ToArgb(),
                                    "ThemedMessageDialog stage4 top accent color " + tag);
                            }
                        }
                    }
                }
            }

            // QuickParamDialog: inset / cut / layout across Light/Dark x 3 font scales
            Dictionary<string, object> qSettings = SettingsSchema.DefaultGuiSettings();
            string[] qTasks = new string[] { "inset", "cut", "layout" };
            for (int mi = 0; mi < modes.Length; mi++)
            {
                ThemePalette pal = ThemePalette.SetActiveMode(modes[mi]);
                for (int fi = 0; fi < scales.Length; fi++)
                {
                    ThemePalette.SetActiveFontScale(scales[fi]);
                    for (int ti = 0; ti < qTasks.Length; ti++)
                    {
                        using (QuickParamDialog qd = new QuickParamDialog(qTasks[ti], qSettings, Rectangle.Empty))
                        {
                            qd.ApplyTheme(pal);
                            Check(qd.AutoScaleMode == AutoScaleMode.None, "QuickParamDialog AutoScaleMode.None " + qTasks[ti] + "/" + modes[mi] + "/" + scales[fi]);
                            using (Bitmap bmp = new Bitmap(Math.Max(1, qd.Width), Math.Max(1, qd.Height)))
                            {
                                qd.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                Check(HasNonUniformPixels(bmp), "QuickParamDialog renders " + qTasks[ti] + "/" + modes[mi] + "/" + scales[fi]);
                            }
                        }
                    }
                }
            }
        }
    }
}
