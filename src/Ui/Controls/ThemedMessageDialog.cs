using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PureCS.Ui
{
    public enum ThemedMessageKind
    {
        Info,
        Warning,
        Error,
        Confirm
    }

    /// <summary>
    /// Unified dual-theme modal message and confirmation dialog replacing raw
    /// WinForms MessageBox.Show. Inherits ThemedForm (AutoScaleMode.None, DPI
    /// scaling, titlebar sync) and supports 3 font-scale tiers with dynamic
    /// wrapping and 800x600 / 125% DPI / xlarge safety.
    /// Zero AutoCAD / Infra.Cad / Jdpaint dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public class ThemedMessageDialog : ThemedForm, IThemeAwareControl
    {
        private const TextFormatFlags WRAP_FLAGS =
            TextFormatFlags.Left |
            TextFormatFlags.Top |
            TextFormatFlags.WordBreak |
            TextFormatFlags.TextBoxControl |
            TextFormatFlags.NoPrefix;

        private const TextFormatFlags BTN_FLAGS =
            TextFormatFlags.SingleLine |
            TextFormatFlags.NoPadding;

        private readonly ThemedMessageKind _kind;
        private readonly bool _destructive;
        private readonly string _messageTitle;
        private readonly string _messageBody;
        private readonly string _confirmText;
        private readonly string _cancelText;
        private readonly Rectangle _ownerWorkArea;

        private Panel _bodyHost;
        private Panel _iconPanel;
        private Panel _textScrollPanel;
        private Label _titleLabel;
        private Label _messageLabel;
        private Panel _footerDivider;
        private Panel _footerPanel;
        private RoundedButton _primaryBtn;
        private RoundedButton _secondaryBtn;

        private ThemedMessageDialog(
            IWin32Window owner,
            ThemedMessageKind kind,
            string title,
            string message,
            string confirmText,
            string cancelText,
            bool destructive)
        {
            _kind = kind;
            _destructive = destructive;
            _messageTitle = string.IsNullOrEmpty(title) ? ResolveDefaultTitle(kind) : title;
            _messageBody = message ?? "";
            _confirmText = string.IsNullOrEmpty(confirmText) ? "确定" : confirmText;
            _cancelText = string.IsNullOrEmpty(cancelText) ? "取消" : cancelText;
            _ownerWorkArea = ResolveWorkArea(owner);

            Text = _messageTitle;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
            KeyPreview = true;

            BuildControls();
            ApplyPaletteAndLayout(ThemePalette.Current);
        }

        public ThemedMessageKind Kind
        {
            get { return _kind; }
        }

        public bool Destructive
        {
            get { return _destructive; }
        }

        public string MessageTitle
        {
            get { return _messageTitle; }
        }

        public string MessageBody
        {
            get { return _messageBody; }
        }

        public RoundedButton PrimaryButton
        {
            get { return _primaryBtn; }
        }

        public RoundedButton SecondaryButton
        {
            get { return _secondaryBtn; }
        }

        public Panel BodyHost
        {
            get { return _bodyHost; }
        }

        public Panel IconPanel
        {
            get { return _iconPanel; }
        }

        public Panel TextScrollPanel
        {
            get { return _textScrollPanel; }
        }

        public Label TitleLabel
        {
            get { return _titleLabel; }
        }

        public Label MessageLabel
        {
            get { return _messageLabel; }
        }

        public Panel FooterPanel
        {
            get { return _footerPanel; }
        }

        public static void ShowInfo(IWin32Window owner, string title, string message)
        {
            using (ThemedMessageDialog dlg = new ThemedMessageDialog(
                owner, ThemedMessageKind.Info, title, message, "确定", null, false))
            {
                dlg.ShowDialog(owner);
            }
        }

        public static void ShowWarning(IWin32Window owner, string title, string message)
        {
            using (ThemedMessageDialog dlg = new ThemedMessageDialog(
                owner, ThemedMessageKind.Warning, title, message, "确定", null, false))
            {
                dlg.ShowDialog(owner);
            }
        }

        public static void ShowError(IWin32Window owner, string title, string message)
        {
            using (ThemedMessageDialog dlg = new ThemedMessageDialog(
                owner, ThemedMessageKind.Error, title, message, "确定", null, false))
            {
                dlg.ShowDialog(owner);
            }
        }

        public static bool Confirm(
            IWin32Window owner,
            string title,
            string message,
            string confirmText,
            string cancelText,
            bool destructive)
        {
            using (ThemedMessageDialog dlg = new ThemedMessageDialog(
                owner, ThemedMessageKind.Confirm, title, message, confirmText, cancelText, destructive))
            {
                return dlg.ShowDialog(owner) == DialogResult.Yes;
            }
        }

        public static ThemedMessageDialog CreateForPreview(
            ThemedMessageKind kind,
            string title,
            string message,
            string confirmText,
            string cancelText,
            bool destructive)
        {
            return new ThemedMessageDialog(null, kind, title, message, confirmText, cancelText, destructive);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            ApplyPaletteAndLayout(palette != null ? palette : ThemePalette.Current);
        }

        protected override void OnApplyTheme(ThemePalette pal, bool fontChanged)
        {
            base.OnApplyTheme(pal, fontChanged);
            ApplyPaletteAndLayout(pal);
        }

        private static string ResolveDefaultTitle(ThemedMessageKind kind)
        {
            if (kind == ThemedMessageKind.Warning) return "提示";
            if (kind == ThemedMessageKind.Error) return "错误";
            if (kind == ThemedMessageKind.Confirm) return "确认操作";
            return "提示信息";
        }

        private static Rectangle ResolveWorkArea(IWin32Window owner)
        {
            try
            {
                if (owner != null && owner.Handle != IntPtr.Zero)
                {
                    Rectangle wa = Screen.FromHandle(owner.Handle).WorkingArea;
                    if (wa.Width >= 320 && wa.Height >= 240)
                    {
                        return wa;
                    }
                }
            }
            catch (ArgumentException ex)
            {
                System.Diagnostics.Trace.TraceWarning("ThemedMessageDialog screen lookup failed: " + ex.Message);
            }

            Rectangle fallback = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.WorkingArea
                : new Rectangle(0, 0, 800, 600);
            if (fallback.Width < 320 || fallback.Height < 240)
            {
                return new Rectangle(0, 0, 800, 600);
            }
            return fallback;
        }

        private void BuildControls()
        {
            _bodyHost = new Panel();
            Win32WindowHelper.EnableDoubleBuffer(_bodyHost);
            _bodyHost.Paint += OnBodyHostPaint;

            _iconPanel = new Panel();
            Win32WindowHelper.EnableDoubleBuffer(_iconPanel);
            _iconPanel.Paint += OnIconPanelPaint;

            _textScrollPanel = new Panel();
            _textScrollPanel.AutoScroll = true;
            Win32WindowHelper.EnableDoubleBuffer(_textScrollPanel);

            _titleLabel = new Label();
            _titleLabel.UseCompatibleTextRendering = false;
            _titleLabel.AutoSize = false;
            _titleLabel.Text = _messageTitle;
            _titleLabel.TextAlign = ContentAlignment.TopLeft;

            _messageLabel = new Label();
            _messageLabel.UseCompatibleTextRendering = false;
            _messageLabel.AutoSize = false;
            _messageLabel.Text = _messageBody;
            _messageLabel.TextAlign = ContentAlignment.TopLeft;

            _textScrollPanel.Controls.Add(_messageLabel);
            _textScrollPanel.Controls.Add(_titleLabel);

            _bodyHost.Controls.Add(_textScrollPanel);
            _bodyHost.Controls.Add(_iconPanel);

            _footerDivider = new Panel();
            _footerDivider.Height = 1;

            _footerPanel = new Panel();
            Win32WindowHelper.EnableDoubleBuffer(_footerPanel);

            _primaryBtn = new RoundedButton();
            _primaryBtn.Text = _confirmText;
            _primaryBtn.CornerRadius = 6;
            if (_kind == ThemedMessageKind.Confirm)
            {
                _primaryBtn.Variant = _destructive ? UiButtonVariant.Danger : UiButtonVariant.Primary;
                _primaryBtn.DialogResult = DialogResult.Yes;

                _secondaryBtn = new RoundedButton();
                _secondaryBtn.Text = _cancelText;
                _secondaryBtn.Variant = UiButtonVariant.Secondary;
                _secondaryBtn.CornerRadius = 6;
                _secondaryBtn.DialogResult = DialogResult.No;
                _footerPanel.Controls.Add(_secondaryBtn);
            }
            else
            {
                _primaryBtn.Variant = UiButtonVariant.Primary;
                _primaryBtn.DialogResult = DialogResult.OK;
            }

            _footerPanel.Controls.Add(_primaryBtn);

            Controls.Add(_bodyHost);
            Controls.Add(_footerDivider);
            Controls.Add(_footerPanel);

            AcceptButton = (_destructive && _secondaryBtn != null) ? _secondaryBtn : _primaryBtn;
            CancelButton = _secondaryBtn != null ? _secondaryBtn : _primaryBtn;
        }

        private void ApplyPaletteAndLayout(ThemePalette pal)
        {
            if (IsDisposed || pal == null || _bodyHost == null)
            {
                return;
            }

            BackColor = pal.CardBg;
            ForeColor = pal.Text;
            _bodyHost.BackColor = pal.CardBg;
            _iconPanel.BackColor = pal.CardBg;
            _textScrollPanel.BackColor = pal.CardBg;
            _titleLabel.ForeColor = pal.Text;
            _messageLabel.ForeColor = pal.TextSecondary;
            _footerDivider.BackColor = pal.Divider;
            _footerPanel.BackColor = pal.Bg;

            Font titleFont = ThemePalette.CreateFont("section", 10.6f, FontStyle.Bold, null);
            Font bodyFont = ThemePalette.CreateFont("body", 9.6f, FontStyle.Regular, null);
            Font btnFont = ThemePalette.CreateFont("body", 9.2f, FontStyle.Bold, null);

            _titleLabel.Font = titleFont;
            _messageLabel.Font = bodyFont;
            _primaryBtn.Font = btnFont;
            _primaryBtn.ApplyTheme(pal);
            if (_secondaryBtn != null)
            {
                _secondaryBtn.Font = btnFont;
                _secondaryBtn.ApplyTheme(pal);
            }

            LayoutDialog(titleFont, bodyFont, btnFont);
            _bodyHost.Invalidate();
            _iconPanel.Invalidate();
            Invalidate();
            if (IsHandleCreated)
            {
                Win32WindowHelper.ApplyTitleBarTheme(this, pal.IsDark);
            }
        }

        private Color ResolveTopAccentColor(ThemePalette pal)
        {
            if (_kind == ThemedMessageKind.Error || (_kind == ThemedMessageKind.Confirm && _destructive))
            {
                return pal.Danger;
            }
            if (_kind == ThemedMessageKind.Warning)
            {
                return pal.Warning;
            }
            return pal.BrandBlue;
        }

        private void DrawTopAccentBar(Graphics g, int width)
        {
            if (g == null || width <= 0)
            {
                return;
            }
            ThemePalette pal = ActivePalette != null ? ActivePalette : ThemePalette.Current;
            int barH = Math.Max(2, S(2));
            using (SolidBrush br = new SolidBrush(ResolveTopAccentColor(pal)))
            {
                g.FillRectangle(br, 0, 0, width, barH);
            }
        }

        private void OnBodyHostPaint(object sender, PaintEventArgs e)
        {
            DrawTopAccentBar(e.Graphics, _bodyHost.Width);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawTopAccentBar(e.Graphics, ClientSize.Width);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Control defaultBtn = (_destructive && _secondaryBtn != null) ? _secondaryBtn : _primaryBtn;
            if (defaultBtn != null && defaultBtn.Visible && defaultBtn.Enabled)
            {
                ActiveControl = defaultBtn;
                defaultBtn.Focus();
            }
        }

        private int ComputeTargetClientWidth()
        {
            string scale = ThemePalette.ActiveFontScale;
            int baseW = 420;
            if (scale == ThemePalette.FONT_SCALE_LARGE) baseW = 450;
            else if (scale == ThemePalette.FONT_SCALE_XLARGE) baseW = 490;

            int len = _messageBody.Length;
            if (len > 140) baseW += 70;
            else if (len > 60) baseW += 36;

            int minW = S(360);
            int maxW = Math.Min(S(580), Math.Max(minW, _ownerWorkArea.Width - S(48)));
            int target = S(baseW);
            if (target < minW) target = minW;
            if (target > maxW) target = maxW;
            return target;
        }

        private void LayoutDialog(Font titleFont, Font bodyFont, Font btnFont)
        {
            int padX = S(20);
            int topPad = S(20);
            int bottomPad = S(18);
            int iconSize = S(36);
            int iconGap = S(14);
            int titleGap = S(8);
            int footerH = ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_XLARGE ? S(60) : S(56);
            int btnH = ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_XLARGE ? S(34) : S(32);
            int btnGap = S(10);

            int clientW = ComputeTargetClientWidth();
            int primW = MeasureButtonWidth(_primaryBtn.Text, btnFont);
            int secW = _secondaryBtn != null ? MeasureButtonWidth(_secondaryBtn.Text, btnFont) : 0;
            int buttonsMinW = padX * 2 + primW + (_secondaryBtn != null ? (secW + btnGap) : 0);
            if (clientW < buttonsMinW)
            {
                clientW = buttonsMinW;
            }

            int textColW = Math.Max(S(160), clientW - padX * 2 - iconSize - iconGap);
            int titleH = Math.Max(
                titleFont.Height + S(4),
                TextRenderer.MeasureText(_messageTitle, titleFont, new Size(textColW, 240), WRAP_FLAGS).Height + S(4));

            int bodyTextH = _messageBody.Length > 0
                ? TextRenderer.MeasureText(_messageBody, bodyFont, new Size(textColW, 4000), WRAP_FLAGS).Height + S(8)
                : bodyFont.Height;

            int desiredScrollH = titleH + titleGap + bodyTextH + S(4);
            int maxBodyAreaH = Math.Min(S(380), Math.Max(S(120), _ownerWorkArea.Height - footerH - S(160)));
            bool needScroll = desiredScrollH > maxBodyAreaH;
            int scrollH = needScroll ? maxBodyAreaH : Math.Max(iconSize, desiredScrollH);

            if (needScroll)
            {
                int innerW = Math.Max(S(120), textColW - SystemInformation.VerticalScrollBarWidth - S(4));
                titleH = Math.Max(
                    titleFont.Height + S(4),
                    TextRenderer.MeasureText(_messageTitle, titleFont, new Size(innerW, 240), WRAP_FLAGS).Height + S(4));
                bodyTextH = _messageBody.Length > 0
                    ? TextRenderer.MeasureText(_messageBody, bodyFont, new Size(innerW, 4000), WRAP_FLAGS).Height + S(8)
                    : bodyFont.Height;
                _titleLabel.SetBounds(0, 0, innerW, titleH);
                _messageLabel.SetBounds(0, titleH + titleGap, innerW, bodyTextH);
            }
            else
            {
                _titleLabel.SetBounds(0, 0, textColW, titleH);
                _messageLabel.SetBounds(0, titleH + titleGap, textColW, bodyTextH);
            }

            int bodyHostH = topPad + scrollH + bottomPad;
            _bodyHost.SetBounds(0, 0, clientW, bodyHostH);
            _iconPanel.SetBounds(padX, topPad, iconSize, iconSize);
            _textScrollPanel.SetBounds(padX + iconSize + iconGap, topPad, textColW, scrollH);

            _footerDivider.SetBounds(0, bodyHostH, clientW, 1);
            _footerPanel.SetBounds(0, bodyHostH + 1, clientW, footerH);

            int btnY = (footerH - btnH) / 2;
            _primaryBtn.SetBounds(clientW - padX - primW, btnY, primW, btnH);
            if (_secondaryBtn != null)
            {
                _secondaryBtn.SetBounds(_primaryBtn.Left - btnGap - secW, btnY, secW, btnH);
            }

            ClientSize = new Size(clientW, bodyHostH + 1 + footerH);
        }

        private int MeasureButtonWidth(string text, Font font)
        {
            Size sz = TextRenderer.MeasureText(text ?? "", font, new Size(400, 100), BTN_FLAGS);
            int w = sz.Width + S(32);
            int minW = S(84);
            return w < minW ? minW : w;
        }

        private void OnIconPanelPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = ActivePalette != null ? ActivePalette : ThemePalette.Current;
            using (SolidBrush bgBr = new SolidBrush(pal.CardBg))
            {
                g.FillRectangle(bgBr, _iconPanel.ClientRectangle);
            }

            SmoothingMode oldSmooth = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                DrawDialogGlyph(g, _iconPanel.ClientRectangle, pal, _kind, _destructive);
            }
            finally
            {
                g.PixelOffsetMode = oldPixel;
                g.SmoothingMode = oldSmooth;
            }
        }

        private static void DrawDialogGlyph(
            Graphics g,
            Rectangle bounds,
            ThemePalette pal,
            ThemedMessageKind kind,
            bool destructive)
        {
            float size = Math.Min(bounds.Width, bounds.Height);
            float cx = bounds.X + bounds.Width * 0.5f;
            float cy = bounds.Y + bounds.Height * 0.5f;
            float pad = 1.5f;
            RectangleF circle = new RectangleF(cx - size * 0.5f + pad, cy - size * 0.5f + pad, size - pad * 2.0f, size - pad * 2.0f);

            Color soft;
            Color border;
            Color accent;
            if (kind == ThemedMessageKind.Error || (kind == ThemedMessageKind.Confirm && destructive))
            {
                soft = pal.DangerSoft;
                border = pal.DangerBorder;
                accent = pal.Danger;
            }
            else if (kind == ThemedMessageKind.Warning)
            {
                soft = pal.WarningSoft;
                border = pal.WarningBorder;
                accent = pal.Warning;
            }
            else
            {
                soft = pal.InfoSoft;
                border = pal.InfoBorder;
                accent = pal.InfoFg;
            }

            using (SolidBrush fillBr = new SolidBrush(soft))
            using (Pen ringPen = new Pen(border, 1.2f))
            {
                g.FillEllipse(fillBr, circle);
                g.DrawEllipse(ringPen, circle);
            }

            float stroke = Math.Max(2.0f, size * 0.068f);
            using (Pen pen = new Pen(accent, stroke))
            using (SolidBrush dotBr = new SolidBrush(accent))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (kind == ThemedMessageKind.Error)
                {
                    float d = size * 0.16f;
                    g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                    g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
                    return;
                }

                if (kind == ThemedMessageKind.Warning || (kind == ThemedMessageKind.Confirm && destructive))
                {
                    float dot = Math.Max(2.8f, stroke * 1.15f);
                    g.DrawLine(pen, cx, cy - size * 0.21f, cx, cy + size * 0.06f);
                    g.FillEllipse(dotBr, cx - dot * 0.5f, cy + size * 0.17f, dot, dot);
                    return;
                }

                if (kind == ThemedMessageKind.Confirm)
                {
                    float arcR = size * 0.12f;
                    RectangleF arcRect = new RectangleF(cx - arcR, cy - size * 0.22f, arcR * 2.0f, arcR * 1.9f);
                    g.DrawArc(pen, arcRect, 195.0f, 235.0f);
                    g.DrawLine(pen, cx, cy + size * 0.01f, cx, cy + size * 0.09f);
                    float dot = Math.Max(2.8f, stroke * 1.15f);
                    g.FillEllipse(dotBr, cx - dot * 0.5f, cy + size * 0.18f, dot, dot);
                    return;
                }

                // Info glyph: pure vector dot + vertical bar
                float idot = Math.Max(2.8f, stroke * 1.15f);
                g.FillEllipse(dotBr, cx - idot * 0.5f, cy - size * 0.23f, idot, idot);
                g.DrawLine(pen, cx, cy - size * 0.05f, cx, cy + size * 0.21f);
            }
        }
    }
}
