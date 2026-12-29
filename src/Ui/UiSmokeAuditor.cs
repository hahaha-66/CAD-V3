using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace PureCS.Ui
{
    public delegate Form UiAuditFormProvider();
    public delegate TabControl UiAuditTabProvider(Form form);
    public delegate void UiAuditFormAction(Form form);
    public delegate string UiAuditTextProvider();

    public sealed class UiMatrixAuditCallbacks
    {
        public Control JdHomeControl;
        public Control ConnTextControl;
        public Control ConnDotControl;
        public Control TriggerBadgeControl;
        public UiAuditTextProvider ConnTextGetter;
        public UiAuditFormProvider OpenSchemeEditor;
        public UiAuditTabProvider GetSchemeWizardTabs;
        public UiAuditFormAction CloseSchemeEditor;
        public UiAuditFormProvider ShowFloatingBar;
        public UiAuditFormAction HideFloatingBar;
    }

    public sealed class UiAuditResult
    {
        public int CombosChecked;
        public int ViewsChecked;
        public int GeometryChecks;
        public int PixelChecks;
        public readonly List<string> Failures = new List<string>();

        public bool Passed
        {
            get { return Failures.Count == 0; }
        }

        public void AddFailure(string reason)
        {
            if (!string.IsNullOrEmpty(reason))
            {
                Failures.Add(reason);
            }
        }
    }

    /// <summary>
    /// Deterministic UI geometry, truncation, and owner-drawn pixel smoke auditor.
    /// Zero AutoCAD / Infra.Cad / Tasks / Jdpaint dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public static class UiSmokeAuditor
    {
        private const int MIN_OVERLAP_PX = 2;
        private const int CLIP_LEFT_TOP_TOL = -1;
        private const int CLIP_RIGHT_BOTTOM_TOL = 2;
        private const int TRUNCATE_TOL_PX = 4;
        private const int CHECKBOX_GLYPH_RESERVE_PX = 20;
        private const int PIXEL_DIFF_THRESHOLD = 12;

        public static UiAuditResult RunMatrixAudit(
            MainForm main,
            UiMatrixAuditCallbacks jd,
            MethodInvoker pumpFrames)
        {
            UiAuditResult result = new UiAuditResult();
            if (main == null || main.IsDisposed)
            {
                result.AddFailure("[GLOBAL] MainForm is null or disposed.");
                return result;
            }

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

                        ThemePalette.SetActiveMode(mode);
                        ThemePalette.SetActiveFontScale(scale);
                        SafePump(pumpFrames);
                        result.CombosChecked++;

                        AuditComboViews(main, jd, comboTag, pumpFrames, result);
                    }
                }
            }
            finally
            {
                ThemePalette.SetActiveMode(origMode);
                ThemePalette.SetActiveFontScale(origScale);
                SafePump(pumpFrames);
            }

            return result;
        }

        private static void AuditComboViews(
            MainForm main,
            UiMatrixAuditCallbacks jd,
            string comboTag,
            MethodInvoker pumpFrames,
            UiAuditResult result)
        {
            // 1. MainForm CAD page (collapsed + expanded inline editor)
            main.SwitchPage(MainForm.PAGE_CUT);
            SafePump(pumpFrames);
            result.ViewsChecked++;
            AuditControlTree(main, comboTag + "/MainForm:CAD", result);

            if (main.CadGrid != null && !main.CadGrid.IsDisposed)
            {
                main.CadGrid.ExpandInlineEditor("inset");
                SafePump(pumpFrames);
                result.ViewsChecked++;
                AuditControlTree(main, comboTag + "/MainForm:CAD:ExpandedInset", result);
                main.CadGrid.CollapseInlineEditor();
                SafePump(pumpFrames);
            }

            // 2. MainForm JDPaint page + owner-drawn status widgets pixel check
            main.SwitchPage(MainForm.PAGE_SAMECOLOR);
            SafePump(pumpFrames);
            string jdpTag = comboTag + "/MainForm:JDPaint";
            result.ViewsChecked++;
            AuditControlTree(main, jdpTag, result);

            if (jd != null)
            {
                if (jd.ConnTextGetter != null)
                {
                    string connText = jd.ConnTextGetter();
                    if (string.IsNullOrEmpty(connText) || connText.Trim().Length == 0)
                    {
                        result.AddFailure("[" + jdpTag + "] EMPTY_TEXT ConnectionText is empty.");
                    }
                }
                AuditControlNotBlank(jd.ConnTextControl, jdpTag, "ConnTextControl", 10, result);
                AuditControlNotBlank(jd.ConnDotControl, jdpTag, "ConnDotControl", 1, result);
                AuditControlNotBlank(jd.TriggerBadgeControl, jdpTag, "TriggerBadgeControl", 1, result);
            }

            // 3. SettingsForm all 12 pages
            main.OpenSettings(0);
            SettingsForm settingsForm = main.SettingsWindow;
            if (settingsForm == null || settingsForm.IsDisposed)
            {
                result.AddFailure("[" + comboTag + "/SettingsForm] OPEN_FAILED SettingsWindow is null or disposed.");
            }
            else
            {
                try
                {
                    settingsForm.StartPosition = FormStartPosition.Manual;
                    settingsForm.Location = new Point(80, 60);
                    for (int p = 0; p < settingsForm.PageCount; p++)
                    {
                        settingsForm.SelectPage(p);
                        SafePump(pumpFrames);
                        result.ViewsChecked++;
                        AuditControlTree(settingsForm, comboTag + "/SettingsForm:p" + p.ToString(CultureInfo.InvariantCulture), result);
                    }
                }
                finally
                {
                    settingsForm.AllowRealClose();
                    settingsForm.Close();
                    SafePump(pumpFrames);
                }
            }

            // 4. JdpaintSchemeEditorForm all wizard tabs
            if (jd != null && jd.OpenSchemeEditor != null)
            {
                Form editor = jd.OpenSchemeEditor();
                try
                {
                    if (editor == null || editor.IsDisposed)
                    {
                        result.AddFailure("[" + comboTag + "/SchemeEditor] OPEN_FAILED editor is null or disposed.");
                    }
                    else
                    {
                        if (!editor.Visible)
                        {
                            editor.Show();
                        }
                        SafePump(pumpFrames);
                        TabControl tabs = jd.GetSchemeWizardTabs != null ? jd.GetSchemeWizardTabs(editor) : null;
                        if (tabs != null && tabs.TabCount > 0)
                        {
                            for (int t = 0; t < tabs.TabCount; t++)
                            {
                                tabs.SelectedIndex = t;
                                SafePump(pumpFrames);
                                result.ViewsChecked++;
                                AuditControlTree(editor, comboTag + "/SchemeEditor:tab" + t.ToString(CultureInfo.InvariantCulture), result);
                            }
                        }
                        else
                        {
                            result.ViewsChecked++;
                            AuditControlTree(editor, comboTag + "/SchemeEditor", result);
                        }
                    }
                }
                finally
                {
                    if (editor != null && !editor.IsDisposed)
                    {
                        if (jd.CloseSchemeEditor != null)
                        {
                            jd.CloseSchemeEditor(editor);
                        }
                        else
                        {
                            editor.Close();
                        }
                    }
                    SafePump(pumpFrames);
                }
            }

            // 5. JdpaintFloatingBarForm
            if (jd != null && jd.ShowFloatingBar != null)
            {
                Form bar = jd.ShowFloatingBar();
                try
                {
                    if (bar == null || bar.IsDisposed)
                    {
                        result.AddFailure("[" + comboTag + "/FloatingBar] OPEN_FAILED floating bar is null or disposed.");
                    }
                    else
                    {
                        SafePump(pumpFrames);
                        result.ViewsChecked++;
                        AuditControlTree(bar, comboTag + "/FloatingBar", result);
                    }
                }
                finally
                {
                    if (bar != null && !bar.IsDisposed)
                    {
                        if (jd.HideFloatingBar != null)
                        {
                            jd.HideFloatingBar(bar);
                        }
                        else
                        {
                            bar.Hide();
                        }
                    }
                    SafePump(pumpFrames);
                }
            }
        }

        public static void AuditControlTree(Control root, string viewTag, UiAuditResult result)
        {
            if (result == null)
            {
                return;
            }
            if (root == null || root.IsDisposed)
            {
                result.AddFailure("[" + viewTag + "] ROOT_INVALID control is null or disposed.");
                return;
            }
            if (!root.Visible)
            {
                return;
            }
            AuditContainerRecursive(root, viewTag, result);
        }

        private static void AuditContainerRecursive(Control parent, string viewTag, UiAuditResult result)
        {
            if (parent == null || parent.IsDisposed || !parent.Visible)
            {
                return;
            }

            CheckSingleLineTruncation(parent, viewTag, result);

            int childCount = parent.Controls.Count;
            if (childCount == 0)
            {
                return;
            }

            List<Control> visibleChildren = new List<Control>(childCount);
            for (int i = 0; i < childCount; i++)
            {
                Control c = parent.Controls[i];
                if (c != null && !c.IsDisposed && c.Visible && c.Width > 2 && c.Height > 2)
                {
                    visibleChildren.Add(c);
                }
            }

            // A. Direct sibling overlap check
            for (int i = 0; i < visibleChildren.Count; i++)
            {
                Control a = visibleChildren[i];
                for (int j = i + 1; j < visibleChildren.Count; j++)
                {
                    Control b = visibleChildren[j];
                    result.GeometryChecks++;
                    Rectangle inter = Rectangle.Intersect(a.Bounds, b.Bounds);
                    if (inter.Width >= MIN_OVERLAP_PX && inter.Height >= MIN_OVERLAP_PX)
                    {
                        result.AddFailure(
                            "[" + viewTag + "] OVERLAP parent=" + DescribeControl(parent) +
                            " a=" + DescribeControl(a) + " bounds=" + FormatRect(a.Bounds) +
                            " b=" + DescribeControl(b) + " bounds=" + FormatRect(b.Bounds) +
                            " inter=" + FormatRect(inter));
                    }
                }
            }

            // B. Direct child out-of-parent-bounds check
            Size client = parent.ClientSize;
            if (client.Width > 0 && client.Height > 0)
            {
                ScrollableControl sc = parent as ScrollableControl;
                bool isAutoScroll = (sc != null && sc.AutoScroll);

                for (int i = 0; i < visibleChildren.Count; i++)
                {
                    Control c = visibleChildren[i];
                    result.GeometryChecks++;
                    bool outX = (c.Left < CLIP_LEFT_TOP_TOL || c.Right > client.Width + CLIP_RIGHT_BOTTOM_TOL);
                    bool outY = (!isAutoScroll) && (c.Top < CLIP_LEFT_TOP_TOL || c.Bottom > client.Height + CLIP_RIGHT_BOTTOM_TOL);
                    if (outX || outY)
                    {
                        result.AddFailure(
                            "[" + viewTag + "] CLIP parent=" + DescribeControl(parent) +
                            " client=" + client.Width.ToString(CultureInfo.InvariantCulture) + "x" + client.Height.ToString(CultureInfo.InvariantCulture) +
                            " autoScroll=" + (isAutoScroll ? "true" : "false") +
                            " child=" + DescribeControl(c) + " bounds=" + FormatRect(c.Bounds));
                    }
                }
            }

            // Recurse into visible children
            for (int i = 0; i < visibleChildren.Count; i++)
            {
                AuditContainerRecursive(visibleChildren[i], viewTag, result);
            }
        }

        private static void CheckSingleLineTruncation(Control c, string viewTag, UiAuditResult result)
        {
            if (c == null || c.IsDisposed || !c.Visible)
            {
                return;
            }
            bool isLabel = (c is Label);
            bool isButton = (c is Button);
            bool isCheck = (c is CheckBox);
            bool isRadio = (c is RadioButton);
            if (!isLabel && !isButton && !isCheck && !isRadio)
            {
                return;
            }
            string text = c.Text;
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            if (isLabel && ((Label)c).AutoEllipsis)
            {
                return;
            }
            if (text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0)
            {
                return;
            }
            Font font = c.Font;
            if (font == null)
            {
                return;
            }

            Size measured = TextRenderer.MeasureText(
                text,
                font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            if (measured.Height > 0 && c.Height >= (int)(measured.Height * 1.65))
            {
                return;
            }

            int availW = c.ClientSize.Width - c.Padding.Horizontal;
            if (isCheck || isRadio)
            {
                availW -= CHECKBOX_GLYPH_RESERVE_PX;
            }

            result.GeometryChecks++;
            if (measured.Width > availW + TRUNCATE_TOL_PX)
            {
                int overflow = measured.Width - availW;
                result.AddFailure(
                    "[" + viewTag + "] TRUNCATE ctrl=" + DescribeControl(c) +
                    " text=\"" + TrimForReport(text) + "\"" +
                    " measuredW=" + measured.Width.ToString(CultureInfo.InvariantCulture) +
                    " availW=" + availW.ToString(CultureInfo.InvariantCulture) +
                    " overflow=" + overflow.ToString(CultureInfo.InvariantCulture));
            }
        }

        public static void AuditControlNotBlank(
            Control ctrl,
            string viewTag,
            string controlLabel,
            int minForegroundPixels,
            UiAuditResult result)
        {
            if (result == null)
            {
                return;
            }
            result.PixelChecks++;
            string label = string.IsNullOrEmpty(controlLabel) ? DescribeControl(ctrl) : controlLabel;
            if (ctrl == null || ctrl.IsDisposed)
            {
                result.AddFailure("[" + viewTag + "] BLANK_CTRL " + label + " is null or disposed.");
                return;
            }
            if (!ctrl.Visible)
            {
                result.AddFailure("[" + viewTag + "] BLANK_CTRL " + label + " is not visible.");
                return;
            }
            if (ctrl.Width <= 0 || ctrl.Height <= 0)
            {
                result.AddFailure("[" + viewTag + "] BLANK_CTRL " + label + " has zero size.");
                return;
            }

            int required = minForegroundPixels < 1 ? 1 : minForegroundPixels;
            ctrl.Refresh();
            Bitmap bmp = new Bitmap(ctrl.Width, ctrl.Height, PixelFormat.Format32bppArgb);
            try
            {
                ctrl.DrawToBitmap(bmp, new Rectangle(0, 0, ctrl.Width, ctrl.Height));
                Color corner = bmp.GetPixel(0, 0);
                int fgCount = 0;
                for (int y = 0; y < bmp.Height; y++)
                {
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        Color px = bmp.GetPixel(x, y);
                        if (Math.Abs(px.R - corner.R) > PIXEL_DIFF_THRESHOLD ||
                            Math.Abs(px.G - corner.G) > PIXEL_DIFF_THRESHOLD ||
                            Math.Abs(px.B - corner.B) > PIXEL_DIFF_THRESHOLD)
                        {
                            fgCount++;
                            if (fgCount >= required)
                            {
                                return;
                            }
                        }
                    }
                }
                result.AddFailure(
                    "[" + viewTag + "] BLANK_CTRL " + label +
                    " size=" + bmp.Width.ToString(CultureInfo.InvariantCulture) + "x" + bmp.Height.ToString(CultureInfo.InvariantCulture) +
                    " fgPixels=" + fgCount.ToString(CultureInfo.InvariantCulture) +
                    " minRequired=" + required.ToString(CultureInfo.InvariantCulture));
            }
            finally
            {
                bmp.Dispose();
            }
        }

        public static bool AuditImageFileNotUniform(string path, out string failureReason)
        {
            failureReason = "";
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                failureReason = "IMAGE_MISSING path=" + (path ?? "");
                return false;
            }
            FileInfo fi = new FileInfo(path);
            if (fi.Length <= 0)
            {
                failureReason = "IMAGE_EMPTY path=" + path;
                return false;
            }

            Bitmap bmp = null;
            try
            {
                bmp = new Bitmap(path);
                if (bmp.Width <= 0 || bmp.Height <= 0)
                {
                    failureReason = "IMAGE_ZERO_SIZE path=" + path;
                    return false;
                }
                Color corner = bmp.GetPixel(0, 0);
                int stepX = Math.Max(1, bmp.Width / 48);
                int stepY = Math.Max(1, bmp.Height / 48);
                for (int y = 0; y < bmp.Height; y += stepY)
                {
                    for (int x = 0; x < bmp.Width; x += stepX)
                    {
                        Color px = bmp.GetPixel(x, y);
                        if (Math.Abs(px.R - corner.R) > PIXEL_DIFF_THRESHOLD ||
                            Math.Abs(px.G - corner.G) > PIXEL_DIFF_THRESHOLD ||
                            Math.Abs(px.B - corner.B) > PIXEL_DIFF_THRESHOLD)
                        {
                            return true;
                        }
                    }
                }
                failureReason = "IMAGE_UNIFORM path=" + path;
                return false;
            }
            catch (ArgumentException ex)
            {
                failureReason = "IMAGE_INVALID path=" + path + " err=" + ex.Message;
                return false;
            }
            catch (IOException ex)
            {
                failureReason = "IMAGE_IO_ERROR path=" + path + " err=" + ex.Message;
                return false;
            }
            finally
            {
                if (bmp != null)
                {
                    bmp.Dispose();
                }
            }
        }

        private static void SafePump(MethodInvoker pumpFrames)
        {
            if (pumpFrames != null)
            {
                pumpFrames();
            }
        }

        private static string DescribeControl(Control c)
        {
            if (c == null)
            {
                return "<null>";
            }
            string typeName = c.GetType().Name;
            string name = c.Name;
            if (!string.IsNullOrEmpty(name))
            {
                return typeName + "(" + name + ")";
            }
            string text = c.Text;
            if (!string.IsNullOrEmpty(text))
            {
                return typeName + "[\"" + TrimForReport(text) + "\"]";
            }
            return typeName;
        }

        private static string TrimForReport(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }
            string clean = text.Replace("\r", "\\r").Replace("\n", "\\n");
            if (clean.Length > 36)
            {
                return clean.Substring(0, 33) + "...";
            }
            return clean;
        }

        private static string FormatRect(Rectangle r)
        {
            return "(" + r.X.ToString(CultureInfo.InvariantCulture) + "," +
                r.Y.ToString(CultureInfo.InvariantCulture) + "," +
                r.Width.ToString(CultureInfo.InvariantCulture) + "x" +
                r.Height.ToString(CultureInfo.InvariantCulture) + ")";
        }
    }
}
