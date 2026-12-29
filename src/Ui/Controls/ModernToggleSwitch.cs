using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PureCS.Ui
{
    /// <summary>
    /// Pure GDI+ owner-drawn pill toggle switch with dual-layer focus ring,
    /// subtle hover feedback, optional right-side state text, and zero timer animations.
    /// Adapts track dimensions across the 3 UI font scales. Compatible with XP SP3 and C# 2.0 / .NET 2.0.
    /// </summary>
    public class ModernToggleSwitch : Control, IThemeAwareControl
    {
        private ThemePalette _pal;
        private bool _checked;
        private string _onText = "";
        private string _offText = "";
        private bool _hovered;

        public event EventHandler CheckedChanged;

        public ModernToggleSwitch()
        {
            _pal = ThemePalette.Current;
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
            Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Regular, null);
            Size = new Size(48, 30);
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    OnCheckedChanged(EventArgs.Empty);
                }
            }
        }

        public string OnText
        {
            get { return _onText; }
            set
            {
                string norm = value ?? "";
                if (!string.Equals(_onText, norm, StringComparison.Ordinal))
                {
                    _onText = norm;
                    Invalidate();
                }
            }
        }

        public string OffText
        {
            get { return _offText; }
            set
            {
                string norm = value ?? "";
                if (!string.Equals(_offText, norm, StringComparison.Ordinal))
                {
                    _offText = norm;
                    Invalidate();
                }
            }
        }

        public void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            Font = ThemePalette.CreateFont("body", 9.5f, FontStyle.Regular, null);
            ForeColor = _pal.Text;
            Invalidate();
        }

        protected virtual void OnCheckedChanged(EventArgs e)
        {
            EventHandler handler = CheckedChanged;
            if (handler != null)
            {
                handler(this, e);
            }
        }

        public static Size GetTrackSizeForScale(string fontScale)
        {
            string norm = ThemePalette.NormalizeFontScale(fontScale);
            if (norm == ThemePalette.FONT_SCALE_STANDARD)
            {
                return new Size(36, 20);
            }
            if (norm == ThemePalette.FONT_SCALE_XLARGE)
            {
                return new Size(44, 24);
            }
            return new Size(40, 22);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size track = GetTrackSizeForScale(ThemePalette.ActiveFontScale);
            int w = track.Width + 4;
            int h = Math.Max(track.Height + 6, 26);
            string label = GetLongerLabelText();
            if (label.Length > 0)
            {
                Size txtSize = TextRenderer.MeasureText(label, Font, new Size(240, 60),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                w += 8 + txtSize.Width;
                if (txtSize.Height + 4 > h) h = txtSize.Height + 4;
            }
            return new Size(w, h);
        }

        private string GetLongerLabelText()
        {
            if (_onText.Length == 0 && _offText.Length == 0) return "";
            return _onText.Length >= _offText.Length ? _onText : _offText;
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
            if (_hovered)
            {
                _hovered = false;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled && CanFocus)
            {
                Focus();
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Enabled)
            {
                Checked = !Checked;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                Checked = !Checked;
                e.Handled = true;
                e.SuppressKeyPress = true;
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

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            Color outerBg = ResolveOuterBackColor(pal);

            using (SolidBrush outerBr = new SolidBrush(outerBg))
            {
                g.FillRectangle(outerBr, ClientRectangle);
            }

            if (Width <= 8 || Height <= 8)
            {
                return;
            }

            SmoothingMode oldSmooth = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            System.Drawing.Text.TextRenderingHint oldHint = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                Size trackSize = GetTrackSizeForScale(ThemePalette.ActiveFontScale);
                int trackW = Math.Min(trackSize.Width, Width - 4);
                int trackH = Math.Min(trackSize.Height, Height - 4);
                int trackX = 2;
                int trackY = (Height - trackH) / 2;
                Rectangle trackRect = new Rectangle(trackX, trackY, trackW, trackH);
                int radius = trackH / 2;

                Color trackBg;
                Color trackBorder;
                if (!Enabled)
                {
                    trackBg = pal.SurfaceAlt;
                    trackBorder = pal.Divider;
                }
                else if (_checked)
                {
                    trackBg = _hovered
                        ? UiDrawHelper.MixColor(pal.BrandBlue, pal.IsDark ? Color.White : Color.Black, 0.12f)
                        : pal.BrandBlue;
                    trackBorder = Color.Empty;
                }
                else
                {
                    trackBg = _hovered
                        ? UiDrawHelper.MixColor(pal.ToggleOffBg, pal.BorderStrong, 0.35f)
                        : pal.ToggleOffBg;
                    trackBorder = _hovered ? pal.BorderStrong : pal.ToggleOffBorder;
                }

                UiDrawHelper.FillRoundedRect(g, trackBg, trackRect, radius);
                if (!trackBorder.IsEmpty && trackBorder.A > 0)
                {
                    UiDrawHelper.DrawRoundedRect(g, trackBorder, trackRect, radius, 1.0f);
                }

                if (Focused && ShowFocusCues && Enabled)
                {
                    UiDrawHelper.DrawFocusRing(g, trackRect, radius, pal);
                }

                int pad = 2;
                int knobDia = Math.Max(6, trackH - pad * 2);
                int knobX = _checked ? (trackRect.Right - pad - knobDia) : (trackRect.X + pad);
                int knobY = trackRect.Y + pad;
                Rectangle knobRect = new Rectangle(knobX, knobY, knobDia, knobDia);

                Color knobFill = Enabled ? pal.ToggleKnob : UiDrawHelper.MixColor(pal.ToggleKnob, pal.SurfaceAlt, 0.45f);
                Color knobBorder = Enabled
                    ? Color.FromArgb(pal.IsDark ? 64 : 42, 0, 0, 0)
                    : pal.Divider;

                using (SolidBrush kb = new SolidBrush(knobFill))
                using (Pen kp = new Pen(knobBorder, 1.0f))
                {
                    g.FillEllipse(kb, knobRect);
                    g.DrawEllipse(kp, knobRect);
                }

                string stateTxt = _checked ? _onText : _offText;
                if (stateTxt.Length > 0 && Width > trackRect.Right + 10)
                {
                    Rectangle textRect = new Rectangle(
                        trackRect.Right + 8,
                        0,
                        Math.Max(4, Width - trackRect.Right - 8),
                        Height);
                    TextFormatFlags flags = TextFormatFlags.Left |
                        TextFormatFlags.VerticalCenter |
                        TextFormatFlags.SingleLine |
                        TextFormatFlags.NoPadding |
                        TextFormatFlags.EndEllipsis;
                    TextRenderer.DrawText(g, stateTxt, Font, textRect, Enabled ? pal.Text : pal.Hint, flags);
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
