using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PureCS.Ui
{
    internal static class ModernInputDraw
    {
        public const TextFormatFlags LeftFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
        public const TextFormatFlags CenterFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;

        public static Color OuterBg(Control c, ThemePalette pal)
        {
            return (c.Parent != null && c.Parent.BackColor.A == 255) ? c.Parent.BackColor : pal.Bg;
        }

        public static void FillOuter(Graphics g, Control c, ThemePalette pal)
        {
            using (SolidBrush br = new SolidBrush(OuterBg(c, pal)))
            {
                g.FillRectangle(br, c.ClientRectangle);
            }
        }
    }

    /// <summary>
    /// Modern rounded CheckBox inheriting native CheckBox for full WinForms compatibility.
    /// Draws a 15x15 rounded box with pure GDI+ checkmark (zero Unicode glyph risk).
    /// </summary>
    public class ModernCheckBox : CheckBox
    {
        private ThemePalette _pal;
        private bool _hovered;
        private bool _toggleStyle = false;

        public ModernCheckBox()
        {
            _pal = ThemePalette.Current;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            AutoSize = false;
            Height = 24;
            Cursor = Cursors.Hand;
        }

        public bool ToggleStyle
        {
            get { return _toggleStyle; }
            set
            {
                if (_toggleStyle != value)
                {
                    _toggleStyle = value;
                    Invalidate();
                }
            }
        }

        public static Size GetToggleTrackSize(string fontScale)
        {
            string norm = ThemePalette.NormalizeFontScale(fontScale);
            if (norm == ThemePalette.FONT_SCALE_STANDARD)
            {
                return new Size(32, 18);
            }
            if (norm == ThemePalette.FONT_SCALE_XLARGE)
            {
                return new Size(38, 21);
            }
            return new Size(36, 20);
        }

        public void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            ForeColor = _pal.Text;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            ModernInputDraw.FillOuter(g, this, pal);

            SmoothingMode oldSmooth = g.SmoothingMode;
            System.Drawing.Text.TextRenderingHint oldHint = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                bool isChecked = (CheckState != CheckState.Unchecked);
                if (_toggleStyle)
                {
                    Size trackSize = GetToggleTrackSize(ThemePalette.ActiveFontScale);
                    int trackW = Math.Min(trackSize.Width, Math.Max(16, Width - 6));
                    int trackH = Math.Min(trackSize.Height, Math.Max(12, Height - 4));
                    Rectangle trackRect = new Rectangle(2, (Height - trackH) / 2, trackW, trackH);
                    int radius = trackH / 2;

                    Color trackBg;
                    Color trackBorder;
                    if (!Enabled)
                    {
                        trackBg = pal.SurfaceAlt;
                        trackBorder = pal.Divider;
                    }
                    else if (isChecked)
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
                    int knobX;
                    if (CheckState == CheckState.Indeterminate)
                    {
                        knobX = trackRect.X + (trackRect.Width - knobDia) / 2;
                    }
                    else
                    {
                        knobX = isChecked ? (trackRect.Right - pad - knobDia) : (trackRect.X + pad);
                    }
                    Rectangle knobRect = new Rectangle(knobX, trackRect.Y + pad, knobDia, knobDia);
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

                    int textX = trackRect.Right + 8;
                    Rectangle toggleTxtRect = new Rectangle(textX, 0, Math.Max(4, Width - textX - 2), Height);
                    TextRenderer.DrawText(g, Text ?? "", Font, toggleTxtRect, Enabled ? pal.Text : pal.Hint, ModernInputDraw.LeftFlags);
                    return;
                }

                int boxSize = 15;
                Rectangle boxRect = new Rectangle(1, (Height - boxSize) / 2, boxSize, boxSize);
                Color fill = !Enabled ? pal.SurfaceAlt : (isChecked ? pal.Accent : pal.InputBg);
                Color border = !Enabled ? pal.Divider : (isChecked || _hovered || Focused ? pal.Accent : pal.BorderStrong);

                UiDrawHelper.FillRoundedRect(g, fill, boxRect, 4);
                UiDrawHelper.DrawRoundedRect(g, border, boxRect, 4, 1.0f);
                if (Focused && ShowFocusCues && Enabled)
                {
                    UiDrawHelper.DrawFocusRing(g, boxRect, 4, pal);
                }
                if (CheckState == CheckState.Checked)
                {
                    UiDrawHelper.DrawCheckMark(g, boxRect, pal.BadgeOnAccentFg);
                }
                else if (CheckState == CheckState.Indeterminate)
                {
                    Rectangle bar = new Rectangle(boxRect.X + 4, boxRect.Y + boxRect.Height / 2 - 1, boxRect.Width - 8, 2);
                    using (SolidBrush bb = new SolidBrush(pal.BadgeOnAccentFg)) { g.FillRectangle(bb, bar); }
                }
                Rectangle txtRect = new Rectangle(boxSize + 8, 0, Math.Max(4, Width - boxSize - 10), Height);
                TextRenderer.DrawText(g, Text ?? "", Font, txtRect, Enabled ? pal.Text : pal.Hint, ModernInputDraw.LeftFlags);
            }
            finally
            {
                g.TextRenderingHint = oldHint;
                g.SmoothingMode = oldSmooth;
            }
        }
    }

    /// <summary>
    /// Modern dual-ring RadioButton inheriting native RadioButton.
    /// </summary>
    public class ModernRadioButton : RadioButton
    {
        private ThemePalette _pal;
        private bool _hovered;

        public ModernRadioButton()
        {
            _pal = ThemePalette.Current;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            AutoSize = false;
            Height = 24;
            Cursor = Cursors.Hand;
        }

        public void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            ForeColor = _pal.Text;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            ModernInputDraw.FillOuter(g, this, pal);

            SmoothingMode oldSmooth = g.SmoothingMode;
            System.Drawing.Text.TextRenderingHint oldHint = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                int sz = 15;
                Rectangle outer = new Rectangle(1, (Height - sz) / 2, sz, sz);
                Color ring = !Enabled ? pal.Divider : (Checked || _hovered || Focused ? pal.Accent : pal.BorderStrong);
                using (SolidBrush fb = new SolidBrush(!Enabled ? pal.SurfaceAlt : pal.InputBg))
                using (Pen rp = new Pen(ring, Checked ? 1.5f : 1.0f))
                {
                    g.FillEllipse(fb, outer);
                    g.DrawEllipse(rp, outer);
                }
                if (Focused && ShowFocusCues && Enabled)
                {
                    UiDrawHelper.DrawFocusRing(g, outer, sz / 2, pal);
                }
                if (Checked)
                {
                    using (SolidBrush ib = new SolidBrush(Enabled ? pal.Accent : pal.Hint))
                    {
                        g.FillEllipse(ib, outer.X + 4, outer.Y + 4, sz - 8, sz - 8);
                    }
                }
                Rectangle txtRect = new Rectangle(sz + 8, 0, Math.Max(4, Width - sz - 10), Height);
                TextRenderer.DrawText(g, Text ?? "", Font, txtRect, Enabled ? pal.Text : pal.Hint, ModernInputDraw.LeftFlags);
            }
            finally
            {
                g.TextRenderingHint = oldHint;
                g.SmoothingMode = oldSmooth;
            }
        }
    }

    /// <summary>
    /// Flat owner-drawn ComboBox keeping native dropdown list, wheel, and keyboard handling.
    /// Paints crisp rounded border and vector chevron over WM_PAINT.
    /// </summary>
    public class ModernComboBox : ComboBox
    {
        private const int WM_PAINT = 0x000F;
        private ThemePalette _pal;
        private bool _hovered;

        public ModernComboBox()
        {
            _pal = ThemePalette.Current;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            ItemHeight = 22;
            DropDownStyle = ComboBoxStyle.DropDownList;
            BackColor = _pal.InputBg;
            ForeColor = _pal.InputFg;
        }

        public void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            BackColor = _pal.InputBg;
            ForeColor = _pal.InputFg;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            if (e.Index < 0 || e.Index >= Items.Count)
            {
                using (SolidBrush br = new SolidBrush(pal.InputBg)) { e.Graphics.FillRectangle(br, e.Bounds); }
                return;
            }
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (SolidBrush br = new SolidBrush(selected ? pal.RailActBg : pal.InputBg))
            {
                e.Graphics.FillRectangle(br, e.Bounds);
            }
            Color fg = !Enabled ? pal.Hint : (selected ? pal.RailActFg : pal.InputFg);
            Rectangle txtRect = new Rectangle(e.Bounds.X + 7, e.Bounds.Y, Math.Max(4, e.Bounds.Width - 14), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, txtRect, fg, ModernInputDraw.LeftFlags);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_PAINT && IsHandleCreated && !IsDisposed && Width > 6 && Height > 6)
            {
                ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
                Color bg = Enabled ? pal.InputBg : pal.SurfaceAlt;
                Color bd = !Enabled ? pal.Divider : ((Focused || DroppedDown) ? pal.Accent : (_hovered ? pal.BorderStrong : pal.CardBorder));
                using (Graphics g = Graphics.FromHwnd(Handle))
                {
                    UiDrawHelper.ConfigureHighQuality(g);
                    int arrowW = 24;
                    bool isEditable = (DropDownStyle == ComboBoxStyle.DropDown);
                    if (isEditable)
                    {
                        g.ExcludeClip(new Rectangle(3, 3, Math.Max(1, Width - arrowW - 4), Math.Max(1, Height - 6)));
                    }
                    ModernInputDraw.FillOuter(g, this, pal);
                    Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
                    UiDrawHelper.FillRoundedRect(g, bg, box, 6);
                    if (Focused && ShowFocusCues && Enabled)
                    {
                        Rectangle focusBox = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                        UiDrawHelper.DrawFocusRing(g, focusBox, 5, pal);
                    }
                    else
                    {
                        UiDrawHelper.DrawRoundedRect(g, bd, box, 6, 1.0f);
                    }

                    if (!isEditable)
                    {
                        string txt = SelectedIndex >= 0 && SelectedIndex < Items.Count ? GetItemText(Items[SelectedIndex]) : (Text ?? "");
                        Rectangle txtRect = new Rectangle(8, 0, Math.Max(4, Width - arrowW - 8), Height);
                        TextRenderer.DrawText(g, txt, Font, txtRect, Enabled ? pal.InputFg : pal.Hint, ModernInputDraw.LeftFlags);
                    }
                    UiDrawHelper.DrawChevronDown(g, new Rectangle(Width - arrowW, 0, arrowW, Height), Enabled ? pal.Muted : pal.Hint);
                }
            }
        }
    }

    /// <summary>
    /// Rounded single-pixel focus-bordered host wrapping a borderless TextBox and optional unit suffix.
    /// </summary>
    public class ModernTextBoxHost : Panel
    {
        private readonly TextBox _inner;
        private readonly Label _unitLabel;
        private ThemePalette _pal;
        private int _cornerRadius = 6;
        private bool _innerFocused;
        private bool _hovered;
        private bool _hasError;

        public ModernTextBoxHost()
        {
            _pal = ThemePalette.Current;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            Padding = new Padding(8, 5, 8, 5);
            Height = 30;
            Cursor = Cursors.IBeam;

            _inner = new TextBox();
            _inner.BorderStyle = BorderStyle.None;
            _inner.Dock = DockStyle.Fill;
            _inner.GotFocus += delegate { _innerFocused = true; Invalidate(); };
            _inner.LostFocus += delegate { _innerFocused = false; Invalidate(); };
            _inner.MouseEnter += delegate { UpdateHoverState(true); };
            _inner.MouseLeave += delegate { UpdateHoverState(false); };

            _unitLabel = new Label();
            _unitLabel.Dock = DockStyle.Right;
            _unitLabel.AutoSize = true;
            _unitLabel.TextAlign = ContentAlignment.MiddleRight;
            _unitLabel.Padding = new Padding(6, 0, 0, 0);
            _unitLabel.Visible = false;
            _unitLabel.Cursor = Cursors.IBeam;
            _unitLabel.Click += delegate { _inner.Focus(); };
            _unitLabel.MouseEnter += delegate { UpdateHoverState(true); };
            _unitLabel.MouseLeave += delegate { UpdateHoverState(false); };

            Controls.Add(_inner);
            Controls.Add(_unitLabel);
            ApplyTheme(_pal);
        }

        private void UpdateHoverState(bool entered)
        {
            bool next = entered;
            if (!entered && IsHandleCreated && !IsDisposed && Visible)
            {
                Point pt = PointToClient(Control.MousePosition);
                if (ClientRectangle.Contains(pt))
                {
                    next = true;
                }
            }
            if (_hovered != next)
            {
                _hovered = next;
                Invalidate();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            UpdateHoverState(true);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            UpdateHoverState(false);
        }

        public TextBox InnerTextBox { get { return _inner; } }
        public int CornerRadius { get { return _cornerRadius; } set { _cornerRadius = value < 0 ? 0 : value; Invalidate(); } }
        public bool HasError { get { return _hasError; } set { if (_hasError != value) { _hasError = value; Invalidate(); } } }
        public override string Text { get { return _inner.Text; } set { _inner.Text = value ?? ""; } }

        public string UnitText
        {
            get { return _unitLabel.Text; }
            set { string val = value ?? ""; _unitLabel.Text = val; _unitLabel.Visible = val.Length > 0; }
        }

        public void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            Color bg = Enabled ? _pal.InputBg : _pal.SurfaceAlt;
            BackColor = bg;
            _inner.BackColor = bg;
            _inner.ForeColor = Enabled ? _pal.InputFg : _pal.Hint;
            _unitLabel.BackColor = bg;
            _unitLabel.ForeColor = _pal.Muted;
            Invalidate();
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); _inner.Focus(); }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            _inner.Enabled = Enabled;
            ApplyTheme(_pal);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            ModernInputDraw.FillOuter(e.Graphics, this, pal);
            UiDrawHelper.ConfigureHighQuality(e.Graphics);
            Rectangle box = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            UiDrawHelper.FillRoundedRect(e.Graphics, Enabled ? pal.InputBg : pal.SurfaceAlt, box, _cornerRadius);
            if (!Enabled)
            {
                UiDrawHelper.DrawRoundedRect(e.Graphics, pal.Divider, box, _cornerRadius, 1.0f);
            }
            else if (_hasError)
            {
                if (_innerFocused && Width > 6 && Height > 6)
                {
                    Color errGlow = Color.FromArgb(pal.IsDark ? 72 : 48, pal.Danger);
                    Rectangle innerBox = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                    UiDrawHelper.DrawRoundedRect(e.Graphics, errGlow, box, _cornerRadius, 2.0f);
                    UiDrawHelper.DrawRoundedRect(e.Graphics, pal.Danger, innerBox, Math.Max(0, _cornerRadius - 1), 1.0f);
                }
                else
                {
                    UiDrawHelper.DrawRoundedRect(e.Graphics, pal.Danger, box, _cornerRadius, 1.0f);
                }
            }
            else if (_innerFocused && Width > 6 && Height > 6)
            {
                Rectangle focusBox = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                UiDrawHelper.DrawFocusRing(e.Graphics, focusBox, Math.Max(0, _cornerRadius - 1), pal);
            }
            else
            {
                Color bd = _hovered ? pal.BorderStrong : pal.CardBorder;
                UiDrawHelper.DrawRoundedRect(e.Graphics, bd, box, _cornerRadius, 1.0f);
            }
        }
    }

    /// <summary>
    /// Flat TabControl with owner-drawn headers and bottom accent indicator bar.
    /// Keeps native TabPages collection, click hit-testing, and keyboard navigation.
    /// </summary>
    public class ModernTabControl : TabControl
    {
        private ThemePalette _pal;
        private int _hoverIndex = -1;

        public ModernTabControl()
        {
            _pal = ThemePalette.Current;
            DrawMode = TabDrawMode.OwnerDrawFixed;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            Padding = new Point(14, 6);
            ItemSize = new Size(0, 32);
        }

        public void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            for (int i = 0; i < TabPages.Count; i++)
            {
                TabPages[i].BackColor = _pal.CardBg;
                TabPages[i].ForeColor = _pal.Text;
            }
            Invalidate();
        }

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = -1;
            for (int i = 0; i < TabCount; i++)
            {
                if (GetTabRect(i).Contains(e.Location)) { hit = i; break; }
            }
            if (hit != _hoverIndex) { _hoverIndex = hit; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1) { _hoverIndex = -1; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            using (SolidBrush bgBr = new SolidBrush(pal.Bg)) { g.FillRectangle(bgBr, ClientRectangle); }
            if (TabCount <= 0) return;

            int stripH = GetTabRect(0).Bottom + 1;
            using (SolidBrush stripBr = new SolidBrush(pal.HeadBg)) { g.FillRectangle(stripBr, 0, 0, Width, stripH); }
            using (Pen divPen = new Pen(pal.Divider, 1.0f)) { g.DrawLine(divPen, 0, stripH, Width, stripH); }

            UiDrawHelper.ConfigureHighQuality(g);
            for (int i = 0; i < TabCount; i++)
            {
                Rectangle r = GetTabRect(i);
                bool active = (i == SelectedIndex);
                bool hot = (i == _hoverIndex);
                using (SolidBrush tb = new SolidBrush(active ? pal.CardBg : (hot ? pal.SurfaceHover : pal.HeadBg)))
                {
                    g.FillRectangle(tb, r);
                }
                TextRenderer.DrawText(g, TabPages[i].Text, Font, r, active ? pal.Accent : (hot ? pal.Text : pal.Muted), ModernInputDraw.CenterFlags);
                if (active)
                {
                    int barW = Math.Max(14, (int)Math.Round(r.Width * 0.60));
                    int maxBarW = Math.Max(6, r.Width - 6);
                    if (barW > maxBarW) barW = maxBarW;
                    int barH = 3;
                    int barX = r.X + (r.Width - barW) / 2;
                    int barY = r.Bottom - barH;
                    RectangleF pillRect = new RectangleF(barX, barY, barW, barH);
                    using (GraphicsPath pillPath = UiDrawHelper.CreateRoundedRectPath(pillRect, 1.5f))
                    using (SolidBrush ab = new SolidBrush(pal.Accent))
                    {
                        g.FillPath(ab, pillPath);
                    }
                    if (Focused && ShowFocusCues && r.Width > 8 && r.Height > 8)
                    {
                        Rectangle focusRect = new Rectangle(r.X + 2, r.Y + 2, r.Width - 5, r.Height - 5);
                        UiDrawHelper.DrawFocusRing(g, focusRect, 4, pal);
                    }
                }
            }

            Rectangle pageRect = DisplayRectangle;
            int fx = Math.Max(0, pageRect.X - 1);
            int fy = Math.Max(stripH, pageRect.Y - 1);
            Rectangle frame = new Rectangle(fx, fy, Math.Max(1, Width - fx - 1), Math.Max(1, Height - fy - 1));
            using (SolidBrush bodyBr = new SolidBrush(pal.CardBg))
            using (Pen bodyPen = new Pen(pal.CardBorder, 1.0f))
            {
                g.FillRectangle(bodyBr, frame);
                g.DrawRectangle(bodyPen, frame);
            }
        }
    }
}
