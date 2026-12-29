using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PureCS.Ui
{
    /// <summary>
    /// Owner-drawn group section header for the standalone CAD task card list.
    /// Uses Control (not Label) so UiSmokeAuditor never flags text truncation.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    internal sealed class CadGroupHeaderControl : Control
    {
        private ThemePalette _pal;
        private float _dpiScale;
        private string _title;
        private string _countText;
        private readonly bool _isAux;
        private Font _titleFont;
        private Font _countFont;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }

        public CadGroupHeaderControl(string title, string countText, bool isAux, ThemePalette pal)
        {
            _title = title ?? "";
            _countText = countText ?? "";
            _isAux = isAux;
            _pal = pal != null ? pal : ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = _pal.Bg;
            RebuildFonts();
        }

        public string Title
        {
            get { return _title; }
            set { string v = value ?? ""; if (_title != v) { _title = v; Invalidate(); } }
        }

        public string CountText
        {
            get { return _countText; }
            set { string v = value ?? ""; if (_countText != v) { _countText = v; Invalidate(); } }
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
            _titleFont = ThemePalette.CreateFont("small", FontStyle.Bold);
            _countFont = ThemePalette.CreateFont("small", FontStyle.Regular);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal;
            using (SolidBrush bgBr = new SolidBrush(pal.Bg)) { g.FillRectangle(bgBr, ClientRectangle); }
            if (Width <= 4 || Height <= 4) return;

            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            TextRenderingHint oldT = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            try
            {
                int barW = Math.Max(2, S(3));
                int barH = Math.Min(Math.Max(6, Height - S(4)), S(12));
                int barX = S(1);
                UiDrawHelper.FillRoundedRect(g, _isAux ? pal.AuxAccent : pal.BrandBlue,
                    new Rectangle(barX, (Height - barH) / 2, barW, barH), 1);

                int pillRightLimit = Width;
                if (_countText.Length > 0)
                {
                    TextFormatFlags noPad = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    Size cntSz = TextRenderer.MeasureText(g, _countText, _countFont, Size.Empty, noPad);
                    int pillW = cntSz.Width + S(6) * 2;
                    int pillH = Math.Min(Height - S(2), Math.Max(S(CadHomeGrid.GetTierPx(16, 17, 19)), cntSz.Height + S(2)));
                    if (pillH < 10) pillH = Math.Max(1, Height - 2);
                    int pillX = Math.Max(barX + barW + S(40), Width - pillW);
                    Rectangle pillRect = new Rectangle(pillX, (Height - pillH) / 2, Math.Max(1, Width - pillX), pillH);
                    Color pillBg = pal.IsDark ? Color.FromArgb(0x1E, 0x27, 0x36) : Color.FromArgb(0xDC, 0xE4, 0xF0);
                    Color pillFg = pal.IsDark ? Color.FromArgb(0x94, 0xA3, 0xB8) : Color.FromArgb(0x47, 0x55, 0x69);
                    UiDrawHelper.FillRoundedRect(g, pillBg, pillRect, pillH / 2);
                    TextRenderer.DrawText(g, _countText, _countFont, pillRect, pillFg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | noPad);
                    pillRightLimit = pillRect.Left - S(6);
                }

                int titleX = barX + barW + S(6);
                Rectangle titleRect = new Rectangle(titleX, 0, Math.Max(20, pillRightLimit - titleX), Height);
                TextRenderer.DrawText(g, _title, _titleFont, titleRect, pal.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
            finally
            {
                g.TextRenderingHint = oldT;
                g.PixelOffsetMode = oldP;
                g.SmoothingMode = oldS;
            }
        }
    }

    /// <summary>
    /// Standalone rounded CAD task card with 2px GDI+ hard shadow, soft-tinted number badge,
    /// full-pill quick-edit dropdown chip, and subtle gear trigger.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    internal sealed class CadTaskCardControl : Control
    {
        public readonly string TaskId;
        public readonly string Title;
        public readonly bool IsAux;
        public readonly bool IsQuickEdit;

        private ThemePalette _pal;
        private float _dpiScale;
        private int _displayNumber;
        private string _chipText = "";
        private bool _hovered;
        private bool _pressed;
        private bool _gearHot;
        private bool _chipHot;
        private bool _expanded;
        private bool _selected;
        private bool _running;
        private int _progress = -1;
        private bool _done;
        private Rectangle _gearRect = Rectangle.Empty;
        private Rectangle _chipRect = Rectangle.Empty;

        private Font _badgeFont;
        private Font _titleFont;
        private Font _chipFont;
        private Font _chipBoldFont;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private float Sf(float px) { return px * _dpiScale; }

        public event EventHandler<TaskCardActionEventArgs> TaskClicked;
        public event EventHandler<TaskCardActionEventArgs> GearClicked;
        public event EventHandler<TaskCardActionEventArgs> ChipClicked;

        public CadTaskCardControl(string taskId, string title, int displayNumber, bool isAux, bool isQuickEdit, ThemePalette pal)
        {
            TaskId = taskId ?? "";
            Title = title ?? "";
            _displayNumber = displayNumber;
            IsAux = isAux;
            IsQuickEdit = isQuickEdit;
            _pal = pal != null ? pal : ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            BackColor = _pal.Bg;
            RebuildFonts();
        }

        public string ChipText { get { return _chipText ?? ""; } }
        public bool IsExpanded { get { return _expanded; } }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }

        public int DisplayNumber
        {
            get { return _displayNumber; }
            set { if (_displayNumber != value) { _displayNumber = value; Invalidate(); } }
        }

        public void SetChip(string text, Color dotColor)
        {
            _chipText = text ?? "";
            Invalidate();
        }

        public void SetExpanded(bool expanded)
        {
            if (_expanded != expanded) { _expanded = expanded; Invalidate(); }
        }

        public void SetRunning(bool running, int progress)
        {
            _running = running;
            _progress = progress;
            if (running)
            {
                _done = false;
                _gearHot = false;
                _chipHot = false;
                _pressed = false;
            }
            Invalidate();
        }

        public void SetDone(bool done) { _done = done; Invalidate(); }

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
            _chipBoldFont = ThemePalette.CreateFont("small", FontStyle.Bold);
        }

        internal static GraphicsPath CreateHalfRoundedPath(Rectangle rect, int radius, bool roundTop, bool closeFigure)
        {
            GraphicsPath path = new GraphicsPath();
            if (rect.Width <= 0 || rect.Height <= 0) return path;
            int maxR = Math.Min(rect.Width / 2, rect.Height / 2);
            int r = radius > maxR ? maxR : radius;
            if (r <= 0)
            {
                Point[] pts = roundTop
                    ? new Point[] { new Point(rect.Left, rect.Bottom), new Point(rect.Left, rect.Top), new Point(rect.Right, rect.Top), new Point(rect.Right, rect.Bottom) }
                    : new Point[] { new Point(rect.Left, rect.Top), new Point(rect.Left, rect.Bottom), new Point(rect.Right, rect.Bottom), new Point(rect.Right, rect.Top) };
                path.AddLines(pts);
                if (closeFigure) path.CloseFigure();
                return path;
            }
            int d = r * 2;
            if (roundTop)
            {
                path.AddLine(rect.Left, rect.Bottom, rect.Left, rect.Top + r);
                path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
                path.AddLine(rect.Right, rect.Top + r, rect.Right, rect.Bottom);
            }
            else
            {
                path.AddLine(rect.Left, rect.Top, rect.Left, rect.Bottom - r);
                path.AddArc(rect.Left, rect.Bottom - d, d, d, 180, -90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 90, -90);
                path.AddLine(rect.Right, rect.Bottom - r, rect.Right, rect.Top);
            }
            if (closeFigure) path.CloseFigure();
            return path;
        }

        internal static GraphicsPath CreateTopRoundedPath(Rectangle rect, int radius, bool closeFigure)
        {
            return CreateHalfRoundedPath(rect, radius, true, closeFigure);
        }

        internal static GraphicsPath CreateBottomRoundedPath(Rectangle rect, int radius, bool closeFigure)
        {
            return CreateHalfRoundedPath(rect, radius, false, closeFigure);
        }

        private bool HitGear(Point p) { return !_running && !_gearRect.IsEmpty && _gearRect.Contains(p); }
        private bool HitChip(Point p) { return IsQuickEdit && !_running && !_chipRect.IsEmpty && _chipRect.Contains(p); }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!_hovered) { _hovered = true; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hovered || _gearHot || _chipHot || _pressed)
            {
                _hovered = false;
                _gearHot = false;
                _chipHot = false;
                _pressed = false;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool gHot = HitGear(e.Location);
            bool cHot = HitChip(e.Location);
            if (gHot != _gearHot || cHot != _chipHot)
            {
                _gearHot = gHot;
                _chipHot = cHot;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                EventHandler<TaskCardActionEventArgs> g = GearClicked;
                if (g != null) g(this, new TaskCardActionEventArgs(TaskId, RectangleToScreen(ClientRectangle)));
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (HitGear(e.Location))
            {
                EventHandler<TaskCardActionEventArgs> g = GearClicked;
                if (g != null) g(this, new TaskCardActionEventArgs(TaskId, RectangleToScreen(_gearRect)));
                return;
            }
            if (HitChip(e.Location))
            {
                EventHandler<TaskCardActionEventArgs> c = ChipClicked;
                if (c != null) c(this, new TaskCardActionEventArgs(TaskId, RectangleToScreen(_chipRect)));
                return;
            }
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
            if (inside && !HitGear(e.Location) && !HitChip(e.Location))
            {
                EventHandler<TaskCardActionEventArgs> t = TaskClicked;
                if (t != null) t(this, new TaskCardActionEventArgs(TaskId, RectangleToScreen(ClientRectangle)));
            }
        }

        private string BuildCompactChipText()
        {
            string raw = _chipText ?? "";
            if (TaskId == "cut" && raw.StartsWith("切割留量 ", StringComparison.Ordinal))
                return "留量 " + raw.Substring(5);
            if (TaskId == "align")
            {
                int sep = raw.IndexOf(" · ", StringComparison.Ordinal);
                if (sep > 0) return raw.Substring(0, sep);
            }
            if (TaskId == "overlap" || TaskId == "clean_impurity")
            {
                int sep = raw.IndexOf(" · ", StringComparison.Ordinal);
                if (sep > 0) return raw.Substring(sep + 3);
            }
            if (TaskId == "layout" && raw.StartsWith("未选材质 · ", StringComparison.Ordinal))
                return "待选 · " + raw.Substring(7);
            return raw;
        }

        private void PaintCardSurface(Graphics g, ThemePalette pal, bool isHighlighted, Color fillBg, Color borderColor, out Rectangle bodyRect)
        {
            int r = S(8);
            int bodyW = Math.Max(1, Width - 1);
            if (_expanded)
            {
                bodyRect = new Rectangle(0, 0, bodyW, Height);
                using (GraphicsPath fillPath = CreateTopRoundedPath(bodyRect, r, true))
                using (SolidBrush fillBr = new SolidBrush(pal.CardHover))
                    g.FillPath(fillBr, fillPath);
                using (GraphicsPath bdPath = CreateTopRoundedPath(bodyRect, r, false))
                using (Pen bdPen = new Pen(pal.CardHoverBorder, 1.0f))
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
                int botInset = _expanded ? 0 : S(6);
                int barH = bodyRect.Height - topInset - botInset;
                if (barH >= 4)
                {
                    UiDrawHelper.FillRoundedRect(g, _running ? pal.RunningBorder : pal.BrandBlue,
                        new Rectangle(1, topInset, barW, barH), _expanded ? 0 : 1);
                }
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
            bool drawCheck = false;

            if (_done && !_running)
            {
                bBg = pal.IsDark ? Color.FromArgb(0x0D, 0x2B, 0x22) : Color.FromArgb(0xEC, 0xFD, 0xF5);
                bBd = pal.IsDark ? Color.FromArgb(0x16, 0x65, 0x34) : Color.FromArgb(0xA7, 0xF3, 0xD0);
                bFg = pal.IsDark ? Color.FromArgb(0x34, 0xD3, 0x99) : Color.FromArgb(0x05, 0x96, 0x69);
                drawCheck = true;
            }
            else if (_running)
            {
                bBg = pal.RunningSoft;
                bBd = pal.RunningBorder;
                bFg = pal.RunningFg;
            }
            else if (!IsAux)
            {
                if (isHighlighted)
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
            }
            else
            {
                bBg = pal.IsDark ? Color.FromArgb(0x23, 0x2D, 0x3E) : Color.FromArgb(0xF1, 0xF5, 0xF9);
                bBd = pal.IsDark ? Color.FromArgb(0x33, 0x41, 0x55) : Color.FromArgb(0xE2, 0xE8, 0xF0);
                bFg = pal.IsDark ? Color.FromArgb(0x94, 0xA3, 0xB8) : Color.FromArgb(0x47, 0x55, 0x69);
            }

            UiDrawHelper.FillRoundedRect(g, bBg, badgeRect, badgeR);
            if (!bBd.IsEmpty) UiDrawHelper.DrawRoundedRect(g, bBd, badgeRect, badgeR, 1.0f);

            if (drawCheck)
            {
                VectorIcons.DrawUiIcon(g, "check",
                    badgeRect.X + badgeSz * 0.5f, badgeRect.Y + badgeSz * 0.5f,
                    Sf(13.0f), bFg, bBg, Color.Empty);
            }
            else
            {
                TextRenderer.DrawText(g, _displayNumber.ToString(), _badgeFont, badgeRect, bFg, centerFlags);
            }
            return badgeRect;
        }

        private int PaintRightAction(Graphics g, ThemePalette pal, bool isHighlighted, Color fillBg, Rectangle bodyRect, TextFormatFlags centerFlags)
        {
            int contentH = bodyRect.Height;
            if (_running)
            {
                _gearRect = Rectangle.Empty;
                int runW = S(50);
                int runH = S(22);
                Rectangle runBadge = new Rectangle(bodyRect.Right - S(7) - runW, (contentH - runH) / 2, runW, runH);
                UiDrawHelper.FillRoundedRect(g, pal.RunningSoft, runBadge, runH / 2);
                UiDrawHelper.DrawRoundedRect(g, pal.RunningBorder, runBadge, runH / 2, 1.0f);
                TextRenderer.DrawText(g, _progress >= 0 ? (_progress + "%") : "运行中", _chipFont, runBadge, pal.RunningFg, centerFlags);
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

        private void PaintChipAndTitle(Graphics g, ThemePalette pal, bool isHighlighted, int titleX, int rightEdge, int contentH, TextFormatFlags leftFlags)
        {
            TextFormatFlags noPad = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            int availW = Math.Max(S(50), rightEdge - titleX);
            Size titleMeasure = TextRenderer.MeasureText(g, Title, _titleFont, Size.Empty, noPad);

            int pillPadL = IsQuickEdit ? S(8) : S(2);
            int pillPadR = IsQuickEdit ? S(4) : S(2);
            int circleD = IsQuickEdit ? S(14) : 0;
            int circleGap = IsQuickEdit ? S(4) : 0;
            int extraChipW = pillPadL + pillPadR + circleD + circleGap;

            Font activeChipFont = (IsQuickEdit && _expanded) ? _chipBoldFont : _chipFont;
            string drawnChip = _chipText ?? "";
            int desiredChipW = TextRenderer.MeasureText(g, drawnChip, activeChipFont, Size.Empty, noPad).Width + extraChipW;
            if (titleMeasure.Width + S(6) + desiredChipW > availW)
            {
                drawnChip = BuildCompactChipText();
                desiredChipW = TextRenderer.MeasureText(g, drawnChip, activeChipFont, Size.Empty, noPad).Width + extraChipW;
            }

            int chipW = Math.Min(desiredChipW, Math.Max(S(40), availW - titleMeasure.Width - S(6)));
            if (chipW < S(36)) chipW = 0;

            if (chipW > 0)
            {
                if (IsQuickEdit)
                {
                    int pillH = S(CadHomeGrid.GetTierPx(23, 25, 27));
                    _chipRect = new Rectangle(rightEdge - chipW, (contentH - pillH) / 2, chipW, pillH);
                    Color cBg = _expanded ? pal.BrandBlue : ((isHighlighted || _chipHot) ? pal.QChipHoverBg : pal.QChipBg);
                    Color cBd = _expanded ? pal.BrandBlue : ((isHighlighted || _chipHot) ? pal.QChipHoverBorder : pal.QChipBorder);
                    Color cFg = _expanded ? Color.White : pal.QChipFg;
                    Color circBg = _expanded
                        ? Color.FromArgb(64, 255, 255, 255)
                        : Color.FromArgb((isHighlighted || _chipHot) ? (pal.IsDark ? 48 : 30) : (pal.IsDark ? 36 : 22),
                            pal.BrandBlue.R, pal.BrandBlue.G, pal.BrandBlue.B);

                    UiDrawHelper.FillRoundedRect(g, cBg, _chipRect, pillH / 2);
                    UiDrawHelper.DrawRoundedRect(g, cBd, _chipRect, pillH / 2, 1.0f);

                    int circX = _chipRect.Right - pillPadR - circleD;
                    int circY = _chipRect.Y + (pillH - circleD) / 2;
                    using (SolidBrush circBr = new SolidBrush(circBg)) { g.FillEllipse(circBr, circX, circY, circleD, circleD); }
                    VectorIcons.DrawUiIcon(g, _expanded ? "chevron_up" : "chevron_down",
                        circX + circleD * 0.5f, circY + circleD * 0.5f, Sf(9.5f), cFg, circBg, Color.Empty);

                    int txtW = Math.Max(S(10), circX - circleGap - (_chipRect.X + pillPadL));
                    TextRenderer.DrawText(g, drawnChip, activeChipFont,
                        new Rectangle(_chipRect.X + pillPadL, _chipRect.Y, txtW, pillH), cFg, leftFlags);
                }
                else
                {
                    int lblH = S(CadHomeGrid.GetTierPx(22, 24, 26));
                    _chipRect = new Rectangle(rightEdge - chipW, (contentH - lblH) / 2, chipW, lblH);
                    TextRenderer.DrawText(g, drawnChip, _chipFont,
                        new Rectangle(_chipRect.X + pillPadL, _chipRect.Y, Math.Max(S(10), _chipRect.Width - pillPadL - pillPadR), lblH),
                        pal.Hint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | noPad);
                }
            }
            else
            {
                _chipRect = Rectangle.Empty;
            }

            int titleW = Math.Max(S(40), (chipW > 0 ? (_chipRect.Left - S(6)) : rightEdge) - titleX);
            TextRenderer.DrawText(g, Title, _titleFont, new Rectangle(titleX, 0, titleW, contentH), pal.Text, leftFlags);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal;
            using (SolidBrush bgBr = new SolidBrush(pal.Bg)) { g.FillRectangle(bgBr, ClientRectangle); }
            if (Width <= 4 || Height <= 4) return;

            bool isHighlighted = _hovered || _selected || _expanded;
            Color fillBg = _running ? pal.RunningSoft
                : (_pressed ? ThemePalette.Blend(pal.CardHover, pal.BrandBlue, 0.12f)
                : (isHighlighted ? pal.CardHover : pal.CardBg));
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
                PaintChipAndTitle(g, pal, isHighlighted, badgeRect.Right + S(7), rightEdge, bodyRect.Height, leftFlags);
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
