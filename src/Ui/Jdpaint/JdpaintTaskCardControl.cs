using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using PureCS.Ui;

namespace PureCS.Ui.Jdpaint
{
    /// <summary>
    /// Standalone rounded JDPaint task card matching CadTaskCardControl V2 visual language:
    /// 2px hard shadow, soft-tinted number badge, full-pill status/hotkey badge, and subtle gear button.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    internal sealed class JdpaintTaskCardControl : Control
    {
        private readonly int _displayNumber;
        private readonly string _title;
        private ThemePalette _pal;
        private float _dpiScale;
        private bool _hovered = false;
        private bool _pressed = false;
        private bool _gearHot = false;
        private bool _selected = false;
        private bool _hasAttachedFooter = false;
        private bool _hasState = false;
        private bool _running = false;
        private bool _enabledState = true;
        private Color _dotColor;
        private string _chipText = "";
        private bool _chipIsPill = false;
        private Color _chipBg = Color.Empty;
        private Color _chipFg = Color.Empty;
        private Color _chipBd = Color.Empty;
        private Rectangle _gearRect = Rectangle.Empty;

        private Font _badgeFont;
        private Font _titleFont;
        private Font _chipFont;
        private Font _pillFont;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private float Sf(float px) { return px * _dpiScale; }

        public event EventHandler RowClicked;
        public event EventHandler GearClicked;
        public event EventHandler VisualStateChanged;

        public JdpaintTaskCardControl(int displayNumber, string title, ThemePalette pal)
        {
            _displayNumber = displayNumber;
            _title = title ?? "";
            Text = _title;
            _pal = pal != null ? pal : ThemePalette.Current;
            _dotColor = _pal.BrandBlue;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);
            DoubleBuffered = true;
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = _pal.Bg;
            RebuildFonts();
        }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); RaiseVisualStateChanged(); } }
        }

        public bool HasAttachedFooter
        {
            get { return _hasAttachedFooter; }
            set { if (_hasAttachedFooter != value) { _hasAttachedFooter = value; Invalidate(); } }
        }

        public bool IsHighlighted { get { return _hovered || _selected; } }
        public bool IsRunning { get { return _running; } }

        public void SetState(bool running, bool enabled, Color dotColor, string chipText, bool chipIsPill, Color chipBg, Color chipFg, Color chipBd)
        {
            string nextChip = chipText ?? "";
            if (_hasState
                && _running == running
                && _enabledState == enabled
                && _dotColor == dotColor
                && string.Equals(_chipText, nextChip, StringComparison.Ordinal)
                && _chipIsPill == chipIsPill
                && _chipBg == chipBg
                && _chipFg == chipFg
                && _chipBd == chipBd)
            {
                return;
            }
            bool runningChanged = (_running != running);
            _hasState = true;
            _running = running;
            if (running)
            {
                _gearRect = Rectangle.Empty;
                _gearHot = false;
                _pressed = false;
            }
            _enabledState = enabled;
            _dotColor = dotColor;
            _chipText = nextChip;
            _chipIsPill = chipIsPill;
            _chipBg = chipBg;
            _chipFg = chipFg;
            _chipBd = chipBd;
            Cursor = _enabledState ? Cursors.Hand : Cursors.Default;
            Invalidate();
            if (runningChanged)
            {
                RaiseVisualStateChanged();
            }
        }

        public void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            BackColor = _pal.Bg;
            Invalidate();
        }

        public void RefreshFonts() { RebuildFonts(); Invalidate(); }

        private void RebuildFonts()
        {
            _badgeFont = ThemePalette.CreateFont("small", FontStyle.Bold);
            _titleFont = ThemePalette.CreateFont("card_title", FontStyle.Bold);
            _chipFont = ThemePalette.CreateFont("small", FontStyle.Regular);
            _pillFont = ThemePalette.CreateFont("small", FontStyle.Bold);
        }

        private void RaiseVisualStateChanged()
        {
            EventHandler h = VisualStateChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        private bool HitGear(Point p) { return !_running && !_gearRect.IsEmpty && _gearRect.Contains(p); }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!_hovered) { _hovered = true; Invalidate(); RaiseVisualStateChanged(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hovered || _gearHot || _pressed)
            {
                bool hoverChanged = _hovered;
                _hovered = false;
                _gearHot = false;
                _pressed = false;
                Invalidate();
                if (hoverChanged) RaiseVisualStateChanged();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool gHot = HitGear(e.Location);
            if (gHot != _gearHot) { _gearHot = gHot; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                if (!_running)
                {
                    EventHandler g = GearClicked;
                    if (g != null) g(this, EventArgs.Empty);
                }
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (HitGear(e.Location))
            {
                EventHandler g = GearClicked;
                if (g != null) g(this, EventArgs.Empty);
                return;
            }
            if (!_enabledState) return;
            _pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !_pressed) return;
            _pressed = false;
            bool inside = ClientRectangle.Contains(e.Location);
            Invalidate();
            if (inside && _enabledState && !HitGear(e.Location))
            {
                EventHandler r = RowClicked;
                if (r != null) r(this, EventArgs.Empty);
            }
        }

        private void PaintCardSurface(Graphics g, ThemePalette pal, bool isHighlighted, Color fillBg, Color borderColor, out Rectangle bodyRect)
        {
            int r = S(8);
            int bodyW = Math.Max(1, Width - 1);
            if (_hasAttachedFooter)
            {
                bodyRect = new Rectangle(0, 0, bodyW, Height);
                using (GraphicsPath fillPath = CadTaskCardControl.CreateTopRoundedPath(bodyRect, r, true))
                using (SolidBrush fillBr = new SolidBrush(fillBg))
                    g.FillPath(fillBr, fillPath);
                if (pal.IsDark && !isHighlighted && !_running && bodyW > r * 2 + 4)
                {
                    using (Pen sheen = new Pen(Color.FromArgb(20, 255, 255, 255), 1.0f))
                        g.DrawLine(sheen, r, 1, bodyW - r, 1);
                }
                using (GraphicsPath bdPath = CadTaskCardControl.CreateTopRoundedPath(bodyRect, r, false))
                using (Pen bdPen = new Pen(borderColor, 1.0f))
                    g.DrawPath(bdPen, bdPath);
            }
            else
            {
                int bodyH = Math.Max(1, Height - 3);
                bodyRect = new Rectangle(0, 0, bodyW, bodyH);
                UiDrawHelper.FillRoundedRect(g, pal.CardShadow, new Rectangle(0, 2, bodyW, bodyH), r);
                UiDrawHelper.FillRoundedRect(g, fillBg, bodyRect, r);
                if (pal.IsDark && !isHighlighted && !_running && bodyW > r * 2 + 4)
                {
                    using (Pen sheen = new Pen(Color.FromArgb(20, 255, 255, 255), 1.0f))
                        g.DrawLine(sheen, r, 1, bodyW - r, 1);
                }
                UiDrawHelper.DrawRoundedRect(g, borderColor, bodyRect, r, 1.0f);
            }

            if (isHighlighted || _running)
            {
                int barW = Math.Max(2, S(3));
                int topInset = S(6);
                int botInset = _hasAttachedFooter ? 0 : S(6);
                int barH = bodyRect.Height - topInset - botInset;
                if (barH >= 4)
                {
                    UiDrawHelper.FillRoundedRect(g, _running ? pal.RunningBorder : pal.BrandBlue,
                        new Rectangle(1, topInset, barW, barH), _hasAttachedFooter ? 0 : 1);
                }
            }

            if (Focused)
            {
                Rectangle focusRect = new Rectangle(
                    S(3),
                    S(3),
                    Math.Max(4, bodyRect.Width - S(6)),
                    Math.Max(4, bodyRect.Height - (_hasAttachedFooter ? S(5) : S(6))));
                UiDrawHelper.DrawFocusRing(g, focusRect, Math.Max(2, S(6)), pal);
            }
        }

        private Rectangle PaintNumberBadge(Graphics g, ThemePalette pal, bool isHighlighted, int contentH, TextFormatFlags centerFlags)
        {
            int badgeSz = S(CadHomeGrid.GetTierPx(21, 22, 24));
            Rectangle badgeRect = new Rectangle(S(9), (contentH - badgeSz) / 2, badgeSz, badgeSz);
            int badgeR = S(6);

            Color bBg;
            Color bBd = Color.Empty;
            Color bFg;

            if (_running)
            {
                bBg = pal.RunningSoft;
                bBd = pal.RunningBorder;
                bFg = pal.RunningFg;
            }
            else if (isHighlighted)
            {
                bBg = pal.BrandBlue;
                bFg = Color.White;
            }
            else
            {
                bBg = pal.IsDark ? Color.FromArgb(0x17, 0x25, 0x3D) : Color.FromArgb(0xEF, 0xF6, 0xFF);
                bBd = pal.IsDark ? Color.FromArgb(0x24, 0x3C, 0x64) : Color.FromArgb(0xDB, 0xEA, 0xFE);
                bFg = pal.IsDark ? Color.FromArgb(0x60, 0xA5, 0xFA) : Color.FromArgb(0x25, 0x63, 0xEB);
            }

            UiDrawHelper.FillRoundedRect(g, bBg, badgeRect, badgeR);
            if (!bBd.IsEmpty) UiDrawHelper.DrawRoundedRect(g, bBd, badgeRect, badgeR, 1.0f);
            TextRenderer.DrawText(g, _displayNumber.ToString(CultureInfo.InvariantCulture), _badgeFont, badgeRect, bFg, centerFlags);
            return badgeRect;
        }

        private int PaintRightAction(Graphics g, ThemePalette pal, bool isHighlighted, Color fillBg, Rectangle bodyRect, TextFormatFlags centerFlags)
        {
            int contentH = bodyRect.Height;
            if (_running)
            {
                _gearRect = Rectangle.Empty;
                int runW = S(50);
                int runH = S(CadHomeGrid.GetTierPx(22, 24, 26));
                Rectangle runBadge = new Rectangle(bodyRect.Right - S(7) - runW, (contentH - runH) / 2, runW, runH);
                UiDrawHelper.FillRoundedRect(g, pal.RunningSoft, runBadge, runH / 2);
                UiDrawHelper.DrawRoundedRect(g, pal.RunningBorder, runBadge, runH / 2, 1.0f);
                TextRenderer.DrawText(g, "运行中", _chipFont, runBadge, pal.RunningFg, centerFlags);
                return runBadge.Left - S(5);
            }

            int gearSz = S(CadHomeGrid.GetTierPx(24, 26, 28));
            _gearRect = new Rectangle(bodyRect.Right - S(6) - gearSz, (contentH - gearSz) / 2, gearSz, gearSz);
            float cx = _gearRect.X + gearSz * 0.5f;
            float cy = _gearRect.Y + gearSz * 0.5f;
            if (isHighlighted || _gearHot)
            {
                Color gBd = pal.IsDark ? Color.FromArgb(0x2C, 0x3E, 0x5A) : Color.FromArgb(0xDB, 0xEA, 0xFE);
                UiDrawHelper.FillRoundedRect(g, pal.GearHoverBg, _gearRect, S(6));
                UiDrawHelper.DrawRoundedRect(g, gBd, _gearRect, S(6), 1.0f);
                VectorIcons.DrawGearIcon(g, cx, cy, Sf(5.8f), Sf(4.0f), Sf(1.8f), pal.GearHoverFg, pal.GearHoverBg);
            }
            else
            {
                Color quietGear = pal.IsDark ? Color.FromArgb(0x52, 0x62, 0x7A) : Color.FromArgb(0xB6, 0xC2, 0xD2);
                VectorIcons.DrawGearIcon(g, cx, cy, Sf(5.8f), Sf(4.0f), Sf(1.8f), quietGear, fillBg);
            }
            return _gearRect.Left - S(5);
        }

        private void PaintChipAndTitle(Graphics g, ThemePalette pal, bool isHighlighted, int titleX, int rightEdge, int contentH, TextFormatFlags leftFlags, TextFormatFlags centerFlags)
        {
            TextFormatFlags noPad = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int availW = Math.Max(S(50), rightEdge - titleX);
            Size titleMeasure = TextRenderer.MeasureText(g, _title, _titleFont, Size.Empty, noPad);
            int maxChipW = availW - titleMeasure.Width - S(6);

            int chipW = 0;
            Rectangle chipRect = Rectangle.Empty;
            if (!_running && _chipText.Length > 0 && maxChipW > 0)
            {
                int pillH = S(CadHomeGrid.GetTierPx(22, 24, 26));
                int pillR = pillH / 2;
                if (_chipIsPill)
                {
                    int dotSz = Math.Max(4, S(5));
                    int dotGap = S(5);
                    int padL = S(8);
                    int padR = S(8);
                    Size txtSz = TextRenderer.MeasureText(g, _chipText, _pillFont, Size.Empty, noPad);
                    int desiredW = padL + dotSz + dotGap + txtSz.Width + padR;
                    if (maxChipW >= desiredW)
                    {
                        chipW = desiredW;
                        chipRect = new Rectangle(rightEdge - chipW, (contentH - pillH) / 2, chipW, pillH);
                        UiDrawHelper.FillRoundedRect(g, _chipBg, chipRect, pillR);
                        UiDrawHelper.DrawRoundedRect(g, _chipBd, chipRect, pillR, 1.0f);

                        int dotX = chipRect.X + padL;
                        int dotY = chipRect.Y + (pillH - dotSz) / 2;
                        using (SolidBrush dotBr = new SolidBrush(_dotColor))
                        {
                            g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);
                        }
                        int txtX = dotX + dotSz + dotGap;
                        int txtW = Math.Max(S(10), chipRect.Right - padR - txtX);
                        TextRenderer.DrawText(g, _chipText, _pillFont,
                            new Rectangle(txtX, chipRect.Y, txtW, pillH), _chipFg, leftFlags);
                    }
                }
                else
                {
                    int padH = S(8);
                    Size txtSz = TextRenderer.MeasureText(g, _chipText, _chipFont, Size.Empty, noPad);
                    int desiredW = padH * 2 + txtSz.Width;
                    if (maxChipW >= desiredW)
                    {
                        chipW = desiredW;
                        chipRect = new Rectangle(rightEdge - chipW, (contentH - pillH) / 2, chipW, pillH);
                        Color cBg;
                        Color cBd;
                        Color cFg;
                        if (string.Equals(_chipText, "已暂停", StringComparison.Ordinal))
                        {
                            cBg = pal.WarningSoft;
                            cBd = pal.WarningBorder;
                            cFg = pal.Warning;
                        }
                        else if (string.Equals(_chipText, "仅手动", StringComparison.Ordinal))
                        {
                            cBg = pal.SurfaceAlt;
                            cBd = pal.CardBorder;
                            cFg = pal.Muted;
                        }
                        else
                        {
                            cBg = isHighlighted ? pal.QChipHoverBg : pal.QChipBg;
                            cBd = isHighlighted ? pal.QChipHoverBorder : pal.QChipBorder;
                            cFg = pal.QChipFg;
                        }
                        UiDrawHelper.FillRoundedRect(g, cBg, chipRect, pillR);
                        UiDrawHelper.DrawRoundedRect(g, cBd, chipRect, pillR, 1.0f);
                        TextRenderer.DrawText(g, _chipText, _chipFont, chipRect, cFg, centerFlags);
                    }
                }
            }

            int titleW = Math.Max(S(40), (chipW > 0 ? (chipRect.Left - S(6)) : rightEdge) - titleX);
            TextRenderer.DrawText(g, _title, _titleFont,
                new Rectangle(titleX, 0, titleW, contentH), _enabledState ? pal.Text : pal.Hint, leftFlags);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal;
            using (SolidBrush bgBr = new SolidBrush(pal.Bg))
            {
                g.FillRectangle(bgBr, ClientRectangle);
            }
            if (Width <= 4 || Height <= 4) return;

            bool isHighlighted = _hovered || _selected;
            Color fillBg = _running ? pal.RunningSoft
                : ((_pressed && _enabledState) ? ThemePalette.Blend(pal.CardHover, pal.BrandBlue, 0.12f)
                : ((isHighlighted && (_enabledState || _gearHot)) ? pal.CardHover : pal.CardBg));
            Color borderColor = _running ? pal.RunningBorder
                : (isHighlighted ? pal.CardHoverBorder : pal.CardBorder);

            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            TextRenderingHint oldT = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            try
            {
                Rectangle bodyRect;
                PaintCardSurface(g, pal, isHighlighted, fillBg, borderColor, out bodyRect);
                TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                TextFormatFlags leftFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                Rectangle badgeRect = PaintNumberBadge(g, pal, isHighlighted, bodyRect.Height, centerFlags);
                int rightEdge = PaintRightAction(g, pal, isHighlighted, fillBg, bodyRect, centerFlags);
                PaintChipAndTitle(g, pal, isHighlighted, badgeRect.Right + S(7), rightEdge, bodyRect.Height, leftFlags, centerFlags);
            }
            finally
            {
                g.TextRenderingHint = oldT;
                g.PixelOffsetMode = oldP;
                g.SmoothingMode = oldS;
            }
        }
    }
}
