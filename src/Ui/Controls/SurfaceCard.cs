using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PureCS.Ui
{
    /// <summary>
    /// Double-buffered rounded surface container with optional lightweight shadow,
    /// muted alternate background, 1px crisp border, and optional left accent stripe.
    /// Zero AutoCAD / Infra.Cad / Jdpaint dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public class SurfaceCard : Panel
    {
        private ThemePalette _pal;
        private int _cornerRadius = 8;
        private bool _showShadow = true;
        private bool _useMutedSurface;
        private bool _interactiveHover;
        private bool _hovered;
        private Color _accentStripeColor = Color.Empty;
        private Color _borderColorOverride = Color.Empty;
        private Color _backColorOverride = Color.Empty;

        public SurfaceCard()
        {
            _pal = ThemePalette.Current;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            DoubleBuffered = true;
            BackColor = _pal.CardBg;
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set
            {
                int safe = value < 0 ? 0 : value;
                if (_cornerRadius != safe)
                {
                    _cornerRadius = safe;
                    Invalidate();
                }
            }
        }

        public bool ShowShadow
        {
            get { return _showShadow; }
            set
            {
                if (_showShadow != value)
                {
                    _showShadow = value;
                    Invalidate();
                }
            }
        }

        public bool UseMutedSurface
        {
            get { return _useMutedSurface; }
            set
            {
                if (_useMutedSurface != value)
                {
                    _useMutedSurface = value;
                    BackColor = ResolveSurfaceColor(_pal);
                    Invalidate();
                }
            }
        }

        public bool InteractiveHover
        {
            get { return _interactiveHover; }
            set
            {
                if (_interactiveHover != value)
                {
                    _interactiveHover = value;
                    if (!_interactiveHover && _hovered)
                    {
                        _hovered = false;
                        BackColor = ResolveSurfaceColor(_pal);
                    }
                    Invalidate();
                }
            }
        }

        public Color AccentStripeColor
        {
            get { return _accentStripeColor; }
            set
            {
                if (_accentStripeColor != value)
                {
                    _accentStripeColor = value;
                    Invalidate();
                }
            }
        }

        public Color BorderColorOverride
        {
            get { return _borderColorOverride; }
            set
            {
                if (_borderColorOverride != value)
                {
                    _borderColorOverride = value;
                    Invalidate();
                }
            }
        }

        public Color BackColorOverride
        {
            get { return _backColorOverride; }
            set
            {
                if (_backColorOverride != value)
                {
                    _backColorOverride = value;
                    BackColor = ResolveSurfaceColor(_pal);
                    Invalidate();
                }
            }
        }

        public void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            BackColor = ResolveSurfaceColor(_pal);
            Invalidate();
        }

        private Color ResolveSurfaceColor(ThemePalette pal)
        {
            if (!_backColorOverride.IsEmpty)
            {
                return _backColorOverride;
            }
            ThemePalette p = pal != null ? pal : ThemePalette.Current;
            if (_interactiveHover && _hovered)
            {
                return p.CardHover;
            }
            return _useMutedSurface ? p.SurfaceAlt : p.CardBg;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (_interactiveHover && !_hovered)
            {
                _hovered = true;
                BackColor = ResolveSurfaceColor(_pal);
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_interactiveHover && _hovered)
            {
                bool stillInside = IsHandleCreated && !IsDisposed && Visible &&
                    ClientRectangle.Contains(PointToClient(Control.MousePosition));
                if (!stillInside)
                {
                    _hovered = false;
                    BackColor = ResolveSurfaceColor(_pal);
                    Invalidate();
                }
            }
        }

        private Color ResolveOuterColor(ThemePalette pal)
        {
            if (Parent != null && !Parent.BackColor.IsEmpty && Parent.BackColor.A == 255)
            {
                return Parent.BackColor;
            }
            return pal.Bg;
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

            if (Width <= 4 || Height <= 4)
            {
                return;
            }

            SmoothingMode oldSmooth = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            System.Drawing.Text.TextRenderingHint oldHint = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                int bottomPad = _showShadow ? 3 : 1;
                Rectangle cardRect = new Rectangle(0, 0, Width - 1, Math.Max(2, Height - bottomPad));
                if (_showShadow)
                {
                    UiDrawHelper.DrawSoftCardShadow(g, cardRect, _cornerRadius, pal.IsDark);
                }

                Color fill = ResolveSurfaceColor(pal);
                Color border = _borderColorOverride.IsEmpty
                    ? ((_interactiveHover && _hovered) ? pal.CardHoverBorder : pal.CardBorder)
                    : _borderColorOverride;
                UiDrawHelper.FillRoundedRect(g, fill, cardRect, _cornerRadius);
                UiDrawHelper.DrawRoundedRect(g, border, cardRect, _cornerRadius, 1.0f);

                if (!_accentStripeColor.IsEmpty && _accentStripeColor.A > 0 && cardRect.Height > 16)
                {
                    int padY = Math.Min(10, Math.Max(4, _cornerRadius));
                    Rectangle stripeRect = new Rectangle(
                        cardRect.X + 2,
                        cardRect.Y + padY,
                        3,
                        Math.Max(6, cardRect.Height - padY * 2));
                    UiDrawHelper.FillRoundedRect(g, _accentStripeColor, stripeRect, 1);
                }
            }
            finally
            {
                g.TextRenderingHint = oldHint;
                g.PixelOffsetMode = oldPixel;
                g.SmoothingMode = oldSmooth;
            }
            base.OnPaint(e);
        }
    }
}
