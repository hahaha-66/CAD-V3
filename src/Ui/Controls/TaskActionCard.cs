using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace PureCS.Ui
{
    /// <summary>
    /// Reusable owner-drawn base control for CAD and JDPaint task action cards.
    /// Encapsulates: soft two-layer shadow, rounded card surface, 3px left state stripe,
    /// top-left number badge, top-right hover gear or running/done capsule,
    /// vector icon container, bold centered title, and bottom chip bar with GDI+ hints.
    /// Zero hover bounce, zero XP-unsafe Unicode symbols. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public abstract class TaskActionCardBase : Control
    {
        private const float DEFAULT_RADIUS = 13.0f;

        private ThemePalette _pal;
        private float _dpiScale;
        private string _iconTaskKey = "";
        private string _title = "";
        private int _displayNumber = 1;
        private bool _isAux;
        private bool _isQuickEdit;
        private bool _usePencilHint;
        private string _chipText = "";
        private Color _chipDotColor = Color.Empty;

        private bool _hovered;
        private bool _pressed;
        private bool _gearHot;
        private bool _chipHot;
        private bool _editMode;
        private bool _dragHighlight;
        private bool _running;
        private int _progress = -1;
        private bool _done;

        private Rectangle _gearRect = Rectangle.Empty;
        private Rectangle _chipRect = Rectangle.Empty;

        private Font _badgeFont;
        private Font _titleFont;
        private Font _chipFont;
        private Font _arrowFont;

        protected TaskActionCardBase(string iconTaskKey, string title, int displayNumber, bool isAux, bool isQuickEdit, ThemePalette pal)
        {
            _iconTaskKey = iconTaskKey ?? "";
            _title = title ?? "";
            _displayNumber = displayNumber;
            _isAux = isAux;
            _isQuickEdit = isQuickEdit;
            _pal = pal != null ? pal : ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            BackColor = _pal.Bg;

            RebuildFonts();
        }

        protected ThemePalette Palette { get { return _pal; } }
        protected float DpiScale { get { return _dpiScale; } }
        protected int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        protected float Sf(float px) { return px * _dpiScale; }

        public string IconTaskKey
        {
            get { return _iconTaskKey; }
            set { _iconTaskKey = value ?? ""; Invalidate(); }
        }

        public string CardTitle
        {
            get { return _title; }
            set { _title = value ?? ""; RebuildFonts(); Invalidate(); }
        }

        public int DisplayNumber
        {
            get { return _displayNumber; }
            set { if (_displayNumber != value) { _displayNumber = value; Invalidate(); } }
        }

        public bool IsAux
        {
            get { return _isAux; }
            set { if (_isAux != value) { _isAux = value; Invalidate(); } }
        }

        public bool IsQuickEdit
        {
            get { return _isQuickEdit; }
            set { if (_isQuickEdit != value) { _isQuickEdit = value; Invalidate(); } }
        }

        public bool UsePencilHint
        {
            get { return _usePencilHint; }
            set { if (_usePencilHint != value) { _usePencilHint = value; Invalidate(); } }
        }

        public string ChipText
        {
            get { return _chipText; }
        }

        public bool IsHovered { get { return _hovered; } protected set { _hovered = value; } }
        public bool IsPressed { get { return _pressed; } protected set { _pressed = value; } }
        public bool IsGearHot { get { return _gearHot; } protected set { _gearHot = value; } }
        public bool IsChipHot { get { return _chipHot; } protected set { _chipHot = value; } }
        public bool IsDragHighlight { get { return _dragHighlight; } }
        public bool IsRunning { get { return _running; } }
        public bool IsDone { get { return _done; } }
        public int Progress { get { return _progress; } }
        public Rectangle GearRect { get { return _gearRect; } }
        public Rectangle ChipRect { get { return _chipRect; } }

        public bool EditMode
        {
            get { return _editMode; }
            set
            {
                if (_editMode != value)
                {
                    _editMode = value;
                    Cursor = value ? Cursors.SizeAll : Cursors.Hand;
                    _hovered = false;
                    _gearHot = false;
                    _chipHot = false;
                    Invalidate();
                }
            }
        }

        public void SetChip(string text, Color dotColor)
        {
            _chipText = text ?? "";
            _chipDotColor = dotColor;
            Invalidate();
        }

        public void SetRunning(bool running, int progress)
        {
            _running = running;
            _progress = progress;
            if (running) _done = false;
            Invalidate();
        }

        public void SetDone(bool done)
        {
            _done = done;
            Invalidate();
        }

        public void SetDragHighlight(bool active)
        {
            if (_dragHighlight != active)
            {
                _dragHighlight = active;
                Invalidate();
            }
        }

        public virtual void ApplyTheme(ThemePalette pal)
        {
            _pal = pal != null ? pal : ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetDpiScale(this);
            BackColor = _pal.Bg;
            Invalidate();
        }

        public virtual void RefreshFonts()
        {
            RebuildFonts();
            Invalidate();
        }

        protected virtual void RebuildFonts()
        {
            // Shared cached fonts are owned by ThemePalette; never Dispose() them.
            float titlePt = ThemePalette.GetFontSizePt("card_title");
            if (_title.Length >= 7 && titlePt >= 12.0f)
            {
                titlePt -= 1.0f;
            }
            _badgeFont = ThemePalette.CreateFont("card_badge", 9.0f, FontStyle.Bold, null);
            _titleFont = ThemePalette.CreateSizedFont(titlePt, FontStyle.Bold);
            _chipFont = ThemePalette.CreateFont("card_chip", 8.8f, FontStyle.Bold, null);
            _arrowFont = ThemePalette.CreateFont("card_arrow", 8.2f, FontStyle.Bold, null);
        }

        protected bool HitGear(Point p)
        {
            if (_editMode || _running) return false;
            return !_gearRect.IsEmpty && _gearRect.Contains(p);
        }

        protected bool HitChip(Point p)
        {
            if (!_isQuickEdit || _editMode || _running) return false;
            return !_chipRect.IsEmpty && _chipRect.Contains(p);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal != null ? _pal : ThemePalette.Current;
            Color outerBg = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : pal.Bg;

            using (SolidBrush bgBr = new SolidBrush(outerBg))
            {
                g.FillRectangle(bgBr, ClientRectangle);
            }

            if (Width <= 12 || Height <= 12)
            {
                return;
            }

            SmoothingMode oldSmooth = g.SmoothingMode;
            PixelOffsetMode oldPixel = g.PixelOffsetMode;
            TextRenderingHint oldHint = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                PaintCardChrome(g, pal);
            }
            finally
            {
                g.TextRenderingHint = oldHint;
                g.PixelOffsetMode = oldPixel;
                g.SmoothingMode = oldSmooth;
            }
        }

        protected virtual void PaintCardChrome(Graphics g, ThemePalette pal)
        {
            int w = Width;
            int h = Height;
            int radius = S((int)DEFAULT_RADIUS);

            Color accent = _isAux ? pal.AuxAccent : pal.Accent;
            Color softBg = _isAux ? pal.AuxSoft : pal.AccentSoft;

            Color fillBg = _dragHighlight
                ? pal.BrandBlueSoft
                : (_running ? pal.RunningSoft : (_pressed ? pal.CardPress : (_hovered ? pal.CardHover : pal.CardBg)));
            Color border = _dragHighlight
                ? pal.BrandBlue
                : (_running ? pal.RunningBorder : (_editMode ? pal.RunningBorder : (_pressed ? pal.CardPressBorder : (_hovered ? pal.CardHoverBorder : pal.CardBorder))));
            Color stripe = _running ? pal.Warning : (_done ? pal.Success : accent);

            Rectangle cardRect = new Rectangle(1, 1, Math.Max(4, w - 3), Math.Max(4, h - 5));
            if (!_pressed)
            {
                UiDrawHelper.DrawSoftCardShadow(g, cardRect, radius, pal.IsDark);
            }

            UiDrawHelper.FillRoundedRect(g, fillBg, cardRect, radius);
            UiDrawHelper.DrawRoundedRect(g, border, cardRect, radius, 1.0f);

            using (Pen bevelPen = new Pen(pal.CardBevel, 1.0f))
            {
                g.DrawLine(bevelPen, S(14), 2, Math.Max(S(15), w - S(14)), 2);
            }

            Rectangle stripeRect = new Rectangle(S(3), S(14), Math.Max(2, S(3)), Math.Max(S(12), h - S(30)));
            UiDrawHelper.FillRoundedRect(g, stripe, stripeRect, 1);

            PaintHeaderRow(g, pal, accent, fillBg);
            PaintBodyAndChip(g, pal, accent, softBg);
        }

        protected virtual void PaintHeaderRow(Graphics g, ThemePalette pal, Color accent, Color fillBg)
        {
            int w = Width;
            int headerCy = S(22);
            int badgeW = S(30);
            int badgeH = S(21);
            Rectangle numRect = new Rectangle(S(13), headerCy - badgeH / 2, badgeW, badgeH);
            Color numBg = _hovered ? accent : pal.NumBg;
            Color numBd = _hovered ? accent : pal.NumBorder;
            Color numFg = _hovered ? pal.BadgeOnAccentFg : pal.NumFg;

            UiDrawHelper.FillRoundedRect(g, numBg, numRect, S(6));
            UiDrawHelper.DrawRoundedRect(g, numBd, numRect, S(6), 1.0f);

            TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, _displayNumber.ToString("00"), _badgeFont, numRect, numFg, centerFlags);

            int gearSize = S(24);
            _gearRect = new Rectangle(w - S(13) - gearSize, headerCy - gearSize / 2, gearSize, gearSize);
            if (_hovered && !_editMode && !_running)
            {
                Color gBg = _gearHot ? pal.GearHoverBg : fillBg;
                Color gBd = _gearHot ? pal.BrandBlueBorder : fillBg;
                Color gFg = _gearHot ? pal.GearHoverFg : pal.GearFg;
                UiDrawHelper.FillRoundedRect(g, gBg, _gearRect, S(7));
                UiDrawHelper.DrawRoundedRect(g, gBd, _gearRect, S(7), 1.0f);
                VectorIcons.DrawGearIcon(g, _gearRect.X + gearSize * 0.5f, _gearRect.Y + gearSize * 0.5f, Sf(6.2f), Sf(4.3f), Sf(2.0f), gFg, gBg);
            }
            else if (_running)
            {
                string runBadge = _progress >= 0 ? (_progress + "%") : "运行中";
                Rectangle runRect = new Rectangle(w - S(64), headerCy - S(10), S(51), S(20));
                UiDrawHelper.FillRoundedRect(g, pal.WarningSoft, runRect, S(8));
                TextRenderer.DrawText(g, runBadge, _arrowFont, runRect, pal.Warning, centerFlags);
            }
            else if (_done)
            {
                Rectangle doneRect = new Rectangle(w - S(66), headerCy - S(10), S(53), S(20));
                UiDrawHelper.FillRoundedRect(g, pal.SuccessSoft, doneRect, S(8));
                UiDrawHelper.DrawCheckMark(g, new Rectangle(doneRect.X + S(5), doneRect.Y + S(4), S(12), S(12)), pal.Success);
                Rectangle doneTxt = new Rectangle(doneRect.X + S(18), doneRect.Y, doneRect.Width - S(20), doneRect.Height);
                TextRenderer.DrawText(g, "完成", _arrowFont, doneTxt, pal.Success, centerFlags);
            }
        }

        protected virtual void PaintBodyAndChip(Graphics g, ThemePalette pal, Color accent, Color softBg)
        {
            int w = Width;
            int h = Height;
            int chipPadX = S(11);
            int chipH = S(26);
            int chipY = h - S(13) - chipH;
            int chipW = Math.Max(S(60), w - chipPadX * 2);
            _chipRect = new Rectangle(chipPadX, chipY, chipW, chipH);

            int topY = S(34);
            int spaceH = Math.Max(S(60), chipY - topY);
            float iconSize = h >= S(185) ? Sf(44.0f) : Sf(38.0f);
            float iconY = topY + Math.Max(Sf(2.0f), (spaceH - iconSize - Sf(26.0f)) * 0.42f);
            float iconX = (w - iconSize) * 0.5f;
            VectorIcons.DrawTaskIcon(g, _iconTaskKey, iconX, iconY, iconSize, accent, softBg, pal);

            int titleTop = (int)Math.Round(iconY + iconSize + Sf(6.0f));
            int titleH = Math.Max(S(20), chipY - titleTop - S(4));
            Rectangle titleRect = new Rectangle(S(8), titleTop, Math.Max(12, w - S(16)), titleH);
            TextFormatFlags titleFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, _title, _titleFont, titleRect, pal.Text, titleFlags);

            PaintChipBar(g, pal, accent, _chipRect);
        }

        protected virtual void PaintChipBar(Graphics g, ThemePalette pal, Color accent, Rectangle chipRect)
        {
            Color chipBg = _isQuickEdit ? (_chipHot ? pal.QChipHoverBg : pal.QChipBg) : pal.SurfaceAlt;
            Color chipBd = _isQuickEdit ? (_chipHot ? pal.QChipHoverBorder : pal.QChipBorder) : Color.Empty;
            Color chipFg = _isQuickEdit ? pal.QChipFg : pal.Muted;
            Color dotCol = _chipDotColor.IsEmpty ? accent : _chipDotColor;

            UiDrawHelper.FillRoundedRect(g, chipBg, chipRect, S(8));
            if (!chipBd.IsEmpty)
            {
                UiDrawHelper.DrawRoundedRect(g, chipBd, chipRect, S(8), 1.0f);
            }

            float dotSz = Sf(6.0f);
            using (SolidBrush dotBr = new SolidBrush(dotCol))
            {
                g.FillEllipse(dotBr, chipRect.X + Sf(7.0f), chipRect.Y + chipRect.Height * 0.5f - dotSz * 0.5f, dotSz, dotSz);
            }

            int rightPad = S(6);
            if (_isQuickEdit)
            {
                int pillW = S(36);
                int pillH = chipRect.Height - S(6);
                Rectangle pillRect = new Rectangle(chipRect.Right - S(3) - pillW, chipRect.Y + S(3), pillW, pillH);
                UiDrawHelper.FillRoundedRect(g, pal.EditPillBg, pillRect, S(6));

                TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                Rectangle editTxt = new Rectangle(pillRect.X + S(4), pillRect.Y, S(16), pillRect.Height);
                TextRenderer.DrawText(g, "改", _arrowFont, editTxt, pal.EditPillFg, centerFlags);

                Rectangle hintRect = new Rectangle(pillRect.Right - S(15), pillRect.Y + S(3), S(12), pillRect.Height - S(6));
                if (_usePencilHint)
                {
                    UiDrawHelper.DrawPencilHint(g, hintRect, pal.EditPillFg);
                }
                else
                {
                    UiDrawHelper.DrawChevronDown(g, hintRect, pal.EditPillFg);
                }
                rightPad = pillW + S(8);
            }

            Rectangle chipTxt = new Rectangle(
                chipRect.X + S(17),
                chipRect.Y,
                Math.Max(S(16), chipRect.Width - S(17) - rightPad),
                chipRect.Height);
            TextFormatFlags chipFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, _chipText, _chipFont, chipTxt, chipFg, chipFlags);
        }
    }
}
