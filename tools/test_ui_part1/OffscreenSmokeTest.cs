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

                // Reset default theme
                ThemePalette.SetActiveMode(ThemePalette.MODE_LIGHT);
                Console.WriteLine("ALL SMOKE CHECKS PASSED: " + _passed);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }
    }
}
