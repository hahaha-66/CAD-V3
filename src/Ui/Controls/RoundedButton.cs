using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PureCS.Ui
{
    public enum UiButtonVariant
    {
        Secondary,
        Primary,
        Soft,
        Ghost,
        Danger,
        SegActive,
        SegInactive
    }

    /// <summary>
    /// Modern owner-drawn rounded button inheriting native Button so existing
    /// reflection tests and WinForms accept/cancel semantics continue to work.
    /// Fixed bounds across hover/press states (zero geometric bounce).
    /// Compatible with Windows XP SP3 and C# 2.0 / .NET 2.0.
    /// </summary>
    public class RoundedButton : Button
    {
        private ThemePalette _pal;
        private UiButtonVariant _variant = UiButtonVariant.Secondary;
        private int _cornerRadius = 6;
        private string _iconName = "";
        private int _iconSize = 14;
        private bool _hovered;
        private bool _pressed;

        public RoundedButton()
        {
            _pal = ThemePalette.Current;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            DoubleBuffered = true;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Regular, null);
        }

        public UiButtonVariant Variant
        {
            get { return _variant; }
            set
            {
                if (_variant != value)
                {
                    _variant = value;
                    Invalidate();
                }
            }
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

        public string IconName
        {
            get { return _iconName; }
            set
            {
                string norm = value ?? "";
                if (!string.Equals(_iconName, norm, StringComparison.Ordinal))
                {
                    _iconName = norm;
                    Invalidate();
                }
            }
        }

        public int IconSize
        {
            get { return _iconSize; }
            set
            {
                int safe = value < 8 ? 8 : value;
                if (_iconSize != safe)
                {
                    _iconSize = safe;
                    Invalidate();
                }
            }
        }

        public void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            Color fg;
            Color bg;
            Color bd;
            ResolveColors(_pal, out bg, out bd, out fg);
            ForeColor = fg;
            Invalidate();
        }

        private void ResolveColors(ThemePalette pal, out Color bg, out Color border, out Color fg)
        {
            if (!Enabled)
            {
                bg = pal.SurfaceAlt;
                border = pal.Divider;
                fg = pal.Hint;
                return;
            }

            if (_variant == UiButtonVariant.Primary)
            {
                bg = (_hovered || _pressed) ? pal.AccentDark : pal.Accent;
                border = bg;
                fg = pal.BadgeOnAccentFg;
                return;
            }

            if (_variant == UiButtonVariant.Soft)
            {
                bg = _pressed ? pal.CardPress : (_hovered ? pal.QChipHoverBg : pal.AccentSoft);
                border = _hovered || _pressed ? pal.BrandBlueBorder : pal.AccentSoft;
                fg = pal.AccentDark;
                if (pal.IsDark)
                {
                    fg = pal.RailActFg;
                }
                return;
            }

            if (_variant == UiButtonVariant.Ghost)
            {
                bg = _pressed ? pal.CardPress : (_hovered ? pal.SurfaceHover : ResolveOuterBackColor(pal));
                border = (_hovered || _pressed) ? pal.BorderStrong : Color.Empty;
                fg = _hovered || _pressed ? pal.Text : pal.TextSecondary;
                return;
            }

            if (_variant == UiButtonVariant.SegActive)
            {
                bg = _pressed ? pal.CardPress : pal.SegActiveBg;
                border = pal.CardBorder;
                fg = pal.SegActiveFg;
                return;
            }

            if (_variant == UiButtonVariant.SegInactive)
            {
                bg = _pressed ? pal.CardPress : (_hovered ? pal.SurfaceHover : ResolveOuterBackColor(pal));
                border = Color.Empty;
                fg = _hovered || _pressed ? pal.Text : pal.Muted;
                return;
            }

            if (_variant == UiButtonVariant.Danger)
            {
                bg = _pressed
                    ? UiDrawHelper.MixColor(pal.DangerSoft, pal.Danger, 0.25f)
                    : (_hovered ? pal.DangerSoft : pal.CardBg);
                border = _hovered || _pressed ? pal.Danger : pal.DangerBorder;
                fg = pal.Danger;
                return;
            }

            // Secondary (default)
            bg = _pressed ? pal.CardPress : (_hovered ? pal.CardHover : pal.CardBg);
            border = _pressed ? pal.CardPressBorder : (_hovered ? pal.BorderStrong : pal.CardBorder);
            fg = pal.Text;
        }

        private Color ResolveOuterBackColor(ThemePalette pal)
        {
            if (Parent != null && !Parent.BackColor.IsEmpty && Parent.BackColor.A == 255)
            {
                return Parent.BackColor;
            }
            return pal.Bg;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!_hovered)
            {
                _hovered = true;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hovered || _pressed)
            {
                _hovered = false;
                _pressed = false;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            if (mevent.Button == MouseButtons.Left && Enabled)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            if (_pressed)
            {
                _pressed = false;
                Invalidate();
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;

            Color outerBg = ResolveOuterBackColor(pal);
            using (SolidBrush outerBr = new SolidBrush(outerBg))
            {
                g.FillRectangle(outerBr, ClientRectangle);
            }

            if (Width <= 2 || Height <= 2)
            {
                return;
            }

            SmoothingMode oldSmooth = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            System.Drawing.Text.TextRenderingHint oldHint = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                Color bg;
                Color border;
                Color fg;
                ResolveColors(pal, out bg, out border, out fg);

                Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
                UiDrawHelper.FillRoundedRect(g, bg, rect, _cornerRadius);
                if (!border.IsEmpty && border.A > 0)
                {
                    UiDrawHelper.DrawRoundedRect(g, border, rect, _cornerRadius, 1.0f);
                }

                if (Focused && ShowFocusCues && Enabled && Width > 6 && Height > 6)
                {
                    Rectangle focusRect = new Rectangle(2, 2, Width - 5, Height - 5);
                    UiDrawHelper.DrawFocusRing(g, focusRect, Math.Max(0, _cornerRadius - 2), pal);
                }

                string txt = Text ?? "";
                bool hasIcon = _iconName.Length > 0;
                int pressOffsetY = (_pressed && Enabled) ? 1 : 0;
                TextFormatFlags flags = TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPadding |
                    TextFormatFlags.EndEllipsis;

                if (hasIcon)
                {
                    int gap = txt.Length > 0 ? 5 : 0;
                    Size txtSize = txt.Length > 0
                        ? TextRenderer.MeasureText(g, txt, Font, new Size(Math.Max(1, Width - _iconSize - gap - 8), Height), flags)
                        : Size.Empty;
                    int contentW = _iconSize + gap + txtSize.Width;
                    int startX = (Width - contentW) / 2;
                    if (startX < 6) startX = 6;

                    float iconCx = startX + _iconSize * 0.5f;
                    float iconCy = Height * 0.5f + pressOffsetY;
                    VectorIcons.DrawUiIcon(g, _iconName, iconCx, iconCy, _iconSize, fg, bg, fg);

                    if (txt.Length > 0)
                    {
                        Rectangle textRect = new Rectangle(
                            startX + _iconSize + gap,
                            pressOffsetY,
                            Math.Max(4, Width - (startX + _iconSize + gap) - 6),
                            Math.Max(1, Height - pressOffsetY));
                        TextRenderer.DrawText(g, txt, Font, textRect, fg, flags | TextFormatFlags.Left);
                    }
                }
                else
                {
                    Rectangle textRect = new Rectangle(4, pressOffsetY, Math.Max(4, Width - 8), Math.Max(1, Height - pressOffsetY));
                    TextRenderer.DrawText(g, txt, Font, textRect, fg, flags | TextFormatFlags.HorizontalCenter);
                }
            }
            finally
            {
                g.TextRenderingHint = oldHint;
                g.PixelOffsetMode = oldPixel;
                g.SmoothingMode = oldSmooth;
            }
        }
    }
}
