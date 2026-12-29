using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PureCS.Ui
{
    public enum InlineBannerLevel
    {
        Info,
        Success,
        Warning,
        Error
    }

    /// <summary>
    /// Double-buffered owner-drawn inline notification banner supporting Info,
    /// Success, Warning, and Error levels with ClearType text wrapping and a
    /// dismissible close button. Zero Unicode glyph dependency (XP SP3 safe).
    /// Zero AutoCAD / Infra.Cad / Jdpaint dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public class InlineBanner : Control, IThemeAwareControl
    {
        private const TextFormatFlags TEXT_FLAGS =
            TextFormatFlags.Left |
            TextFormatFlags.Top |
            TextFormatFlags.WordBreak |
            TextFormatFlags.TextBoxControl |
            TextFormatFlags.NoPrefix;

        private readonly float _dpiScale;
        private ThemePalette _pal;
        private Font _textFont;
        private InlineBannerLevel _level = InlineBannerLevel.Info;
        private string _bannerText = "";
        private bool _closeButtonVisible = true;
        private bool _closeHovered;
        private bool _closePressed;
        private bool _updatingHeight;
        private Rectangle _cardRect;
        private Rectangle _iconRect;
        private Rectangle _textRect;
        private Rectangle _closeRect;

        public event EventHandler Closed;

        public InlineBanner()
        {
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _pal = ThemePalette.Current;
            _textFont = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            DoubleBuffered = true;
            TabStop = false;
            Padding = new Padding(S(14), S(6), S(14), S(2));
            Height = S(38);
            Visible = false;
            UpdateLayoutRects();
        }

        private int S(int px)
        {
            return Win32WindowHelper.ScalePx(px, _dpiScale);
        }

        public InlineBannerLevel Level
        {
            get { return _level; }
            set
            {
                if (_level != value)
                {
                    _level = value;
                    Invalidate();
                }
            }
        }

        public string BannerText
        {
            get { return _bannerText; }
            set
            {
                string next = value ?? "";
                if (!string.Equals(_bannerText, next, StringComparison.Ordinal))
                {
                    _bannerText = next;
                    Text = next;
                    UpdateHeightForWidth(Width);
                    UpdateLayoutRects();
                    Invalidate();
                }
            }
        }

        public bool CloseButtonVisible
        {
            get { return _closeButtonVisible; }
            set
            {
                if (_closeButtonVisible != value)
                {
                    _closeButtonVisible = value;
                    UpdateHeightForWidth(Width);
                    UpdateLayoutRects();
                    Invalidate();
                }
            }
        }

        public bool IsShown
        {
            get { return Visible; }
        }

        public Rectangle CardBounds
        {
            get
            {
                UpdateLayoutRects();
                return _cardRect;
            }
        }

        public Rectangle IconBounds
        {
            get
            {
                UpdateLayoutRects();
                return _iconRect;
            }
        }

        public Rectangle TextBounds
        {
            get
            {
                UpdateLayoutRects();
                return _textRect;
            }
        }

        public Rectangle CloseButtonBounds
        {
            get
            {
                UpdateLayoutRects();
                return _closeRect;
            }
        }

        public void ShowMessage(InlineBannerLevel level, string text)
        {
            _level = level;
            _bannerText = text ?? "";
            Text = _bannerText;
            _closeHovered = false;
            _closePressed = false;
            UpdateHeightForWidth(Width);
            UpdateLayoutRects();
            Visible = true;
            Invalidate();
        }

        public void ClearBanner()
        {
            _bannerText = "";
            Text = "";
            _closeHovered = false;
            _closePressed = false;
            Cursor = Cursors.Default;
            Visible = false;
            Invalidate();
        }

        public void PerformCloseClick()
        {
            ClearBanner();
            EventHandler handler = Closed;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        public void ApplyTheme(ThemePalette palette)
        {
            _pal = palette != null ? palette : ThemePalette.Current;
            _textFont = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            Font = _textFont;
            if (_bannerText.Length > 0)
            {
                UpdateHeightForWidth(Width);
            }
            UpdateLayoutRects();
            Invalidate();
        }

        public int MeasureRequiredHeight(int availableWidth)
        {
            int padTop = Padding.Top;
            int padBottom = Padding.Bottom;
            int padX = Padding.Left + Padding.Right;
            int innerPadX = S(10);
            int stripeW = Math.Max(3, S(3));
            int leftPad = stripeW + S(9);
            int rightPad = innerPadX;
            int iconSize = S(16);
            int iconGap = S(8);
            int closeW = _closeButtonVisible ? S(22) : 0;
            int closeGap = _closeButtonVisible ? S(6) : 0;

            int cardW = Math.Max(S(120), availableWidth - padX - 1);
            int textW = Math.Max(S(60), cardW - leftPad - rightPad - iconSize - iconGap - closeW - closeGap);

            Font f = _textFont != null ? _textFont : ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            Size measured = _bannerText.Length > 0
                ? TextRenderer.MeasureText(_bannerText, f, new Size(textW, 600), TEXT_FLAGS)
                : new Size(0, f.Height);

            int cardH = Math.Max(S(32), measured.Height + S(14));
            int totalH = cardH + padTop + padBottom;
            int minH = S(32) + padTop + padBottom;
            int maxH = S(128) + padTop + padBottom;
            if (totalH < minH) totalH = minH;
            if (totalH > maxH) totalH = maxH;
            return totalH;
        }

        private void UpdateHeightForWidth(int availableWidth)
        {
            if (_updatingHeight || availableWidth <= 0)
            {
                return;
            }
            int targetH = MeasureRequiredHeight(availableWidth);
            if (Height != targetH)
            {
                _updatingHeight = true;
                try
                {
                    Height = targetH;
                }
                finally
                {
                    _updatingHeight = false;
                }
            }
        }

        private void UpdateLayoutRects()
        {
            int left = Padding.Left;
            int top = Padding.Top;
            int cardW = Math.Max(1, Width - Padding.Left - Padding.Right - 1);
            int cardH = Math.Max(1, Height - Padding.Top - Padding.Bottom - 1);
            _cardRect = new Rectangle(left, top, cardW, cardH);

            int innerPadX = S(10);
            int stripeW = Math.Max(3, S(3));
            int leftPad = stripeW + S(9);
            int iconSize = S(16);
            int iconGap = S(8);
            int closeSize = _closeButtonVisible ? S(20) : 0;
            int closeGap = _closeButtonVisible ? S(6) : 0;

            int iconX = _cardRect.X + leftPad;
            int iconY = _cardRect.Y + Math.Max(S(6), (_cardRect.Height - iconSize) / 2);
            _iconRect = new Rectangle(iconX, iconY, iconSize, iconSize);

            if (_closeButtonVisible)
            {
                int closeX = _cardRect.Right - innerPadX + S(2) - closeSize;
                int closeY = _cardRect.Y + Math.Max(S(4), (_cardRect.Height - closeSize) / 2);
                _closeRect = new Rectangle(closeX, closeY, closeSize, closeSize);
            }
            else
            {
                _closeRect = Rectangle.Empty;
            }

            int textX = _iconRect.Right + iconGap;
            int textRight = _closeButtonVisible
                ? (_closeRect.Left - closeGap)
                : (_cardRect.Right - innerPadX);
            int textW = Math.Max(12, textRight - textX);

            Font f = _textFont != null ? _textFont : ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            int measuredH = _bannerText.Length > 0
                ? TextRenderer.MeasureText(_bannerText, f, new Size(textW, 600), TEXT_FLAGS).Height
                : f.Height;
            int availH = Math.Max(12, _cardRect.Height - S(10));
            int textH = Math.Min(availH, Math.Max(f.Height, measuredH));
            int textY = _cardRect.Y + Math.Max(S(5), (_cardRect.Height - textH) / 2);
            _textRect = new Rectangle(textX, textY, textW, textH);
        }

        private void ResolveLevelColors(ThemePalette pal, out Color bg, out Color border, out Color accent)
        {
            if (_level == InlineBannerLevel.Success)
            {
                bg = pal.SuccessSoft;
                border = pal.SuccessBorder;
                accent = pal.Success;
                return;
            }
            if (_level == InlineBannerLevel.Warning)
            {
                bg = pal.WarningSoft;
                border = pal.WarningBorder;
                accent = pal.Warning;
                return;
            }
            if (_level == InlineBannerLevel.Error)
            {
                bg = pal.DangerSoft;
                border = pal.DangerBorder;
                accent = pal.Danger;
                return;
            }
            bg = pal.InfoSoft;
            border = pal.InfoBorder;
            accent = pal.InfoFg;
        }

        private Color ResolveOuterColor(ThemePalette pal)
        {
            if (Parent != null && !Parent.BackColor.IsEmpty && Parent.BackColor.A == 255)
            {
                return Parent.BackColor;
            }
            return pal.Bg;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_bannerText.Length > 0)
            {
                UpdateHeightForWidth(Width);
            }
            UpdateLayoutRects();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hit = _closeButtonVisible && _closeRect.Contains(e.Location);
            if (hit != _closeHovered)
            {
                _closeHovered = hit;
                Cursor = hit ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_closeHovered || _closePressed)
            {
                _closeHovered = false;
                _closePressed = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && _closeButtonVisible && _closeRect.Contains(e.Location))
            {
                _closePressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasPressed = _closePressed;
            _closePressed = false;
            if (wasPressed && e.Button == MouseButtons.Left && _closeButtonVisible && _closeRect.Contains(e.Location))
            {
                PerformCloseClick();
                return;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            Color outerBg = ResolveOuterColor(pal);
            using (SolidBrush outerBr = new SolidBrush(outerBg))
            {
                g.FillRectangle(outerBr, ClientRectangle);
            }

            if (Width <= 8 || Height <= 8)
            {
                return;
            }

            UpdateLayoutRects();

            SmoothingMode oldSmooth = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            System.Drawing.Text.TextRenderingHint oldHint = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                Color bg;
                Color border;
                Color accent;
                ResolveLevelColors(pal, out bg, out border, out accent);

                int radius = S(6);
                int stripeW = Math.Max(3, S(3));
                using (GraphicsPath cardPath = UiDrawHelper.CreateRoundedRectPath(_cardRect, radius))
                {
                    using (SolidBrush bgBr = new SolidBrush(bg))
                    {
                        g.FillPath(bgBr, cardPath);
                    }
                    GraphicsState clipState = g.Save();
                    try
                    {
                        g.SetClip(cardPath, CombineMode.Intersect);
                        using (SolidBrush stripeBr = new SolidBrush(accent))
                        {
                            g.FillRectangle(stripeBr, _cardRect.X, _cardRect.Y, stripeW, _cardRect.Height);
                        }
                    }
                    finally
                    {
                        g.Restore(clipState);
                    }
                    using (Pen bdPen = new Pen(border, 1.0f))
                    {
                        g.DrawPath(bdPen, cardPath);
                    }
                }

                DrawLevelGlyph(g, _iconRect, _level, accent);

                Font f = _textFont != null ? _textFont : ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
                if (_bannerText.Length > 0)
                {
                    TextRenderer.DrawText(g, _bannerText, f, _textRect, pal.Text, TEXT_FLAGS);
                }

                if (_closeButtonVisible && _closeRect.Width > 4 && _closeRect.Height > 4)
                {
                    DrawCloseButton(g, _closeRect, pal, accent, _closeHovered, _closePressed);
                }
            }
            finally
            {
                g.TextRenderingHint = oldHint;
                g.PixelOffsetMode = oldPixel;
                g.SmoothingMode = oldSmooth;
            }
        }

        private static void DrawLevelGlyph(Graphics g, Rectangle rect, InlineBannerLevel level, Color accent)
        {
            float x = rect.X;
            float y = rect.Y;
            float s = Math.Min(rect.Width, rect.Height);
            float cx = x + rect.Width * 0.5f;
            float cy = y + rect.Height * 0.5f;

            if (level == InlineBannerLevel.Warning)
            {
                PointF[] tri = new PointF[]
                {
                    new PointF(cx, cy - s * 0.44f),
                    new PointF(cx + s * 0.46f, cy + s * 0.40f),
                    new PointF(cx - s * 0.46f, cy + s * 0.40f)
                };
                using (Pen pen = new Pen(accent, Math.Max(1.3f, s * 0.10f)))
                using (SolidBrush br = new SolidBrush(accent))
                {
                    pen.LineJoin = LineJoin.Round;
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawPolygon(pen, tri);
                    g.DrawLine(pen, cx, cy - s * 0.12f, cx, cy + s * 0.12f);
                    float dot = Math.Max(1.8f, s * 0.12f);
                    g.FillEllipse(br, cx - dot * 0.5f, cy + s * 0.21f, dot, dot);
                }
                return;
            }

            if (level == InlineBannerLevel.Error)
            {
                float d = s * 0.21f;
                using (Pen ring = new Pen(accent, Math.Max(1.3f, s * 0.10f)))
                {
                    ring.StartCap = LineCap.Round;
                    ring.EndCap = LineCap.Round;
                    g.DrawEllipse(ring, cx - s * 0.44f, cy - s * 0.44f, s * 0.88f, s * 0.88f);
                    g.DrawLine(ring, cx - d, cy - d, cx + d, cy + d);
                    g.DrawLine(ring, cx + d, cy - d, cx - d, cy + d);
                }
                return;
            }

            if (level == InlineBannerLevel.Success)
            {
                using (Pen ring = new Pen(accent, Math.Max(1.3f, s * 0.10f)))
                {
                    g.DrawEllipse(ring, cx - s * 0.44f, cy - s * 0.44f, s * 0.88f, s * 0.88f);
                }
                Rectangle inner = new Rectangle((int)(cx - s * 0.34f), (int)(cy - s * 0.34f), (int)(s * 0.68f), (int)(s * 0.68f));
                UiDrawHelper.DrawCheckMark(g, inner, accent);
                return;
            }

            // Info: crisp vector ring + dot + bar (no Font allocation)
            using (Pen ring = new Pen(accent, Math.Max(1.3f, s * 0.10f)))
            using (SolidBrush br = new SolidBrush(accent))
            {
                ring.StartCap = LineCap.Round;
                ring.EndCap = LineCap.Round;
                g.DrawEllipse(ring, cx - s * 0.44f, cy - s * 0.44f, s * 0.88f, s * 0.88f);
                float dot = Math.Max(1.8f, s * 0.13f);
                g.FillEllipse(br, cx - dot * 0.5f, cy - s * 0.27f, dot, dot);
                g.DrawLine(ring, cx, cy - s * 0.04f, cx, cy + s * 0.24f);
            }
        }

        private static void DrawCloseButton(Graphics g, Rectangle rect, ThemePalette pal, Color accent, bool hovered, bool pressed)
        {
            if (hovered || pressed)
            {
                Color hl = pressed
                    ? UiDrawHelper.MixColor(pal.CardPress, accent, 0.22f)
                    : UiDrawHelper.MixColor(pal.CardHover, accent, 0.12f);
                Color bd = pressed
                    ? UiDrawHelper.MixColor(pal.CardPressBorder, accent, 0.35f)
                    : UiDrawHelper.MixColor(pal.BorderStrong, accent, 0.25f);
                UiDrawHelper.FillRoundedRect(g, hl, rect, 4);
                UiDrawHelper.DrawRoundedRect(g, bd, rect, 4, 1.0f);
            }

            float cx = rect.X + rect.Width * 0.5f;
            float cy = rect.Y + rect.Height * 0.5f;
            float arm = Math.Max(3.0f, Math.Min(rect.Width, rect.Height) * 0.21f);
            Color fg = hovered ? pal.Text : pal.Muted;
            using (Pen pen = new Pen(fg, 1.4f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, cx - arm, cy - arm, cx + arm, cy + arm);
                g.DrawLine(pen, cx + arm, cy - arm, cx - arm, cy + arm);
            }
        }
    }
}
