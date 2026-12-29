using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using PureCS.App;
using PureCS.Contracts;

namespace PureCS.Ui
{
    public sealed class TaskCardActionEventArgs : EventArgs
    {
        public readonly string TaskId;
        public readonly Rectangle ScreenBounds;

        public TaskCardActionEventArgs(string taskId, Rectangle screenBounds)
        {
            TaskId = taskId ?? "";
            ScreenBounds = screenBounds;
        }
    }

    /// <summary>
    /// Single-column near-sighted-friendly CAD action strip list (tasks 1-8).
    /// Replaces the old 4x2 grid and drag-sort mode with high-contrast full-width strips,
    /// always-visible gear buttons, and inline accordion editors for tasks 2/3/5.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class CadHomeGrid : UserControl
    {
        private const int OUTER_PAD_X = 8;
        private const int OUTER_PAD_Y = 8;
        private const int ROW_GAP = 6;

        private readonly Dictionary<string, TaskRowControl> _rowsById;
        private readonly List<string> _order;
        private readonly Panel _scrollHost;
        private readonly ToolTip _toolTip;

        private ThemePalette _pal;
        private readonly float _dpiScale;
        private string _runningTaskId = null;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }

        public event EventHandler<TaskCardActionEventArgs> TaskRequested;
        public event EventHandler<TaskCardActionEventArgs> SettingsRequested;
        public event EventHandler CancelRequested;

        public CadHomeGrid()
        {
            _pal = ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            AutoScaleMode = AutoScaleMode.None;
            _rowsById = new Dictionary<string, TaskRowControl>(StringComparer.Ordinal);
            _order = new List<string>();
            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 420;
            _toolTip.ReshowDelay = 180;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);
            DoubleBuffered = true;
            BackColor = _pal.Bg;

            _scrollHost = new Panel();
            _scrollHost.Dock = DockStyle.Fill;
            _scrollHost.AutoScroll = true;
            _scrollHost.BackColor = _pal.Bg;
            _scrollHost.Resize += delegate { RelayoutRows(); };
            Win32WindowHelper.EnableDoubleBuffer(_scrollHost);

            Controls.Add(_scrollHost);

            BuildRowsFromRegistry();
            ApplyTheme(_pal);
            RefreshFonts();

            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public string RunningTaskId
        {
            get { return _runningTaskId; }
        }

        public string[] CardOrder
        {
            get { return _order.ToArray(); }
        }

        public int CardCount
        {
            get { return _rowsById.Count; }
        }

        public void SetCardOrder(IEnumerable<string> rawOrder)
        {
            List<string> norm = SettingsSchema.NormalizeTaskCardOrder(rawOrder);
            _order.Clear();
            for (int i = 0; i < norm.Count; i++)
            {
                if (_rowsById.ContainsKey(norm[i]))
                {
                    _order.Add(norm[i]);
                }
            }
            foreach (KeyValuePair<string, TaskRowControl> kv in _rowsById)
            {
                if (!_order.Contains(kv.Key))
                {
                    _order.Add(kv.Key);
                }
            }
            RelayoutRows();
        }

        public void SetChipText(string taskId, string summaryText)
        {
            SetChipText(taskId, summaryText, Color.Empty);
        }

        public void SetChipText(string taskId, string summaryText, Color dotColor)
        {
            TaskRowControl row;
            if (taskId != null && _rowsById.TryGetValue(taskId, out row))
            {
                row.SetChip(summaryText, dotColor);
                string tip = BuildRowTooltip(row.TaskId, row.Title, summaryText, row.IsQuickEdit);
                _toolTip.SetToolTip(row, tip);
            }
        }

        public string GetChipText(string taskId)
        {
            TaskRowControl row;
            if (taskId != null && _rowsById.TryGetValue(taskId, out row))
            {
                return row.ChipText;
            }
            return "";
        }

        public void SetTaskRunning(string taskId, int progressPercent, string statusMessage)
        {
            _runningTaskId = string.IsNullOrEmpty(taskId) ? null : taskId;
            if (_runningTaskId != null)
            {
                CollapseInlineEditor();
            }
            foreach (KeyValuePair<string, TaskRowControl> kv in _rowsById)
            {
                bool isThis = (_runningTaskId != null && kv.Key == _runningTaskId);
                kv.Value.SetRunning(isThis, isThis ? progressPercent : -1);
            }
        }

        public void SetTaskDone(string taskId, bool done)
        {
            TaskRowControl row;
            if (taskId != null && _rowsById.TryGetValue(taskId, out row))
            {
                row.SetDone(done);
            }
        }

        public void ClearRunning()
        {
            SetTaskRunning(null, -1, null);
        }

        public void SetIdleStatus(string message, Color foreColor)
        {
            // Status bar is unified on MainForm in the narrow shell.
        }

        public void RequestCancelFromHost()
        {
            EventHandler h = CancelRequested;
            if (h != null) h(this, EventArgs.Empty);
        }

        public bool TriggerByDigit(int digit)
        {
            if (_runningTaskId != null) return false;
            if (digit < 1 || digit > _order.Count) return false;
            RaiseTaskRequested(_order[digit - 1]);
            return true;
        }

        public void RefreshFonts()
        {
            if (IsDisposed) return;
            foreach (KeyValuePair<string, TaskRowControl> kv in _rowsById)
            {
                kv.Value.RefreshFonts();
            }
            if (!string.IsNullOrEmpty(_expandedTaskId) && _inlinePanel != null && !_inlinePanel.IsDisposed)
            {
                RebuildInlineEditorContent(_expandedTaskId);
            }
            RelayoutRows();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _pal = palette != null ? palette : ThemePalette.Current;
            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    BackColor = _pal.Bg;
                    _scrollHost.BackColor = _pal.Bg;
                    foreach (KeyValuePair<string, TaskRowControl> kv in _rowsById)
                    {
                        kv.Value.ApplyTheme(_pal);
                    }
                    ApplyInlinePanelTheme();
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        private static int GetTierPx(int stdPx, int largePx, int xlargePx)
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return xlargePx;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return stdPx;
            return largePx;
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            if (FindForm() is MainForm) return;
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(ThemePalette.Current); });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { RefreshFonts(); });
        }

        private void BuildRowsFromRegistry()
        {
            List<TaskSpec> specs = TaskRegistry.ListCadTaskSpecs(SettingsSchema.DEFAULT_TASK_CARD_ORDER);
            _rowsById.Clear();
            _order.Clear();
            Win32WindowHelper.ClearAndDisposeChildren(_scrollHost);
            _inlinePanel = null;

            for (int i = 0; i < specs.Count; i++)
            {
                TaskSpec spec = specs[i];
                bool isAux = (spec.TaskId == "dimension" || spec.TaskId == "overlap" || spec.TaskId == "clean_impurity");
                bool isQuickEdit = IsInlineEditableTask(spec.TaskId);
                string defChip = DefaultChipText(spec.TaskId);

                TaskRowControl row = new TaskRowControl(spec.TaskId, spec.Title, i + 1, isAux, isQuickEdit, _pal);
                row.SetChip(defChip, Color.Empty);
                row.TaskClicked += OnRowTaskClicked;
                row.GearClicked += OnRowGearClicked;
                row.ChipClicked += OnRowChipClicked;

                _toolTip.SetToolTip(row, BuildRowTooltip(spec.TaskId, spec.Title, defChip, isQuickEdit));
                _rowsById[spec.TaskId] = row;
                _order.Add(spec.TaskId);
                _scrollHost.Controls.Add(row);
            }

            RelayoutRows();
        }

        private static string BuildRowTooltip(string taskId, string title, string chipText, bool isQuickEdit)
        {
            string baseTip = title + (string.IsNullOrEmpty(chipText) ? "" : (" (" + chipText + ")"));
            if (isQuickEdit)
            {
                return baseTip + "\r\n点击左侧运行；点击蓝色参数胶囊原地展开快改；点击右侧齿轮打开设置";
            }
            return baseTip + "\r\n点击运行；点击右侧齿轮打开设置";
        }

        private static string DefaultChipText(string taskId)
        {
            if (taskId == "bh") return "同色匹配 · 8mm";
            if (taskId == "inset") return "3.0mm · 青色";
            if (taskId == "cut") return "切割留量 3mm";
            if (taskId == "align") return "无号补 BH · 保原图";
            if (taskId == "layout") return "未设置";
            if (taskId == "dimension") return "切线分段 · 整数";
            if (taskId == "overlap") return "同层同色 · 删前确认";
            if (taskId == "clean_impurity") return "隔离后询问 · Alt+Q";
            return "";
        }

        private void UpdateRowExpandedStates()
        {
            foreach (KeyValuePair<string, TaskRowControl> kv in _rowsById)
            {
                kv.Value.SetExpanded(_expandedTaskId != null && kv.Key == _expandedTaskId);
            }
        }

        private void RelayoutRows()
        {
            if (_scrollHost == null || _scrollHost.IsDisposed) return;
            int hostW = _scrollHost.ClientSize.Width;
            if (hostW < S(80)) return;

            int padX = S(OUTER_PAD_X);
            int padY = S(OUTER_PAD_Y);
            int gap = S(ROW_GAP);
            int rowH = S(GetTierPx(44, 48, 54));
            int inlineH = MeasureInlineEditorHeight();
            int innerW = Math.Max(S(160), hostW - padX * 2);

            // Account for vertical scrollbar width when content exceeds viewport height
            int totalContentH = padY * 2 + _order.Count * rowH + Math.Max(0, _order.Count - 1) * gap;
            if (inlineH > 0) totalContentH += gap + inlineH;
            if (totalContentH > _scrollHost.ClientSize.Height && !_scrollHost.VerticalScroll.Visible)
            {
                innerW = Math.Max(S(160), hostW - padX * 2 - SystemInformation.VerticalScrollBarWidth);
            }

            Point scrollPos = _scrollHost.AutoScrollPosition;
            int y = padY + scrollPos.Y;

            _scrollHost.SuspendLayout();
            try
            {
                for (int i = 0; i < _order.Count; i++)
                {
                    TaskRowControl row;
                    if (!_rowsById.TryGetValue(_order[i], out row)) continue;
                    row.DisplayNumber = i + 1;
                    row.SetBounds(padX, y, innerW, rowH);
                    y += rowH + gap;

                    if (_expandedTaskId != null && _order[i] == _expandedTaskId && _inlinePanel != null && !_inlinePanel.IsDisposed)
                    {
                        _inlinePanel.SetBounds(padX, y - S(2), innerW, inlineH);
                        LayoutInlineEditorControls();
                        y += inlineH + gap - S(2);
                    }
                }
            }
            finally
            {
                _scrollHost.ResumeLayout(false);
            }
        }

        private void OnRowTaskClicked(object sender, TaskCardActionEventArgs e)
        {
            if (_runningTaskId != null) return;
            RaiseTaskRequested(e.TaskId);
        }

        private void OnRowGearClicked(object sender, TaskCardActionEventArgs e)
        {
            EventHandler<TaskCardActionEventArgs> h = SettingsRequested;
            if (h != null) h(this, e);
        }

        private void OnRowChipClicked(object sender, TaskCardActionEventArgs e)
        {
            if (_runningTaskId != null) return;
            ToggleInlineEditor(e.TaskId);
        }

        private void RaiseTaskRequested(string taskId)
        {
            TaskRowControl row;
            Rectangle bounds = Rectangle.Empty;
            if (_rowsById.TryGetValue(taskId, out row))
            {
                bounds = row.RectangleToScreen(row.ClientRectangle);
            }
            EventHandler<TaskCardActionEventArgs> h = TaskRequested;
            if (h != null) h(this, new TaskCardActionEventArgs(taskId, bounds));
        }

        public Bitmap RenderCardToBitmap(string taskId, int width, int height)
        {
            TaskRowControl row;
            if (taskId == null || !_rowsById.TryGetValue(taskId, out row))
            {
                throw new ArgumentException("Unknown taskId: " + (taskId ?? ""));
            }
            int w = Math.Max(S(200), width);
            int h = Math.Max(S(44), height);
            Rectangle oldBounds = row.Bounds;
            Bitmap bmp = new Bitmap(w, h);
            try
            {
                row.Size = new Size(w, h);
                row.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
            }
            finally
            {
                row.Bounds = oldBounds;
            }
            return bmp;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClearInlineFontRefs();
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
                _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// High-contrast single-row action strip (double-buffered, ClearTypeGridFit, zero hover bounce).
        /// </summary>
        private sealed class TaskRowControl : Control
        {
            private const int ROW_RADIUS = 8;

            public readonly string TaskId;
            public readonly string Title;
            public readonly bool IsAux;
            public readonly bool IsQuickEdit;

            private ThemePalette _pal;
            private float _dpiScale;
            private int _displayNumber;
            private string _chipText = "";
            private Color _chipDotColor = Color.Empty;
            private bool _hovered = false;
            private bool _pressed = false;
            private bool _gearHot = false;
            private bool _chipHot = false;
            private bool _expanded = false;
            private bool _running = false;
            private int _progress = -1;
            private bool _done = false;
            private Rectangle _gearRect = Rectangle.Empty;
            private Rectangle _chipRect = Rectangle.Empty;

            private Font _badgeFont;
            private Font _titleFont;
            private Font _chipFont;

            private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
            private float Sf(float px) { return px * _dpiScale; }

            public event EventHandler<TaskCardActionEventArgs> TaskClicked;
            public event EventHandler<TaskCardActionEventArgs> GearClicked;
            public event EventHandler<TaskCardActionEventArgs> ChipClicked;

            public TaskRowControl(string taskId, string title, int displayNumber, bool isAux, bool isQuickEdit, ThemePalette pal)
            {
                TaskId = taskId ?? "";
                Title = title ?? "";
                _displayNumber = displayNumber;
                IsAux = isAux;
                IsQuickEdit = isQuickEdit;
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

            public string ChipText { get { return _chipText ?? ""; } }

            public int DisplayNumber
            {
                get { return _displayNumber; }
                set
                {
                    if (_displayNumber != value)
                    {
                        _displayNumber = value;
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

            public void SetExpanded(bool expanded)
            {
                if (_expanded != expanded)
                {
                    _expanded = expanded;
                    Invalidate();
                }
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

            public void ApplyTheme(ThemePalette pal)
            {
                _pal = pal != null ? pal : ThemePalette.Current;
                _dpiScale = Win32WindowHelper.GetSystemDpiScale();
                BackColor = _pal.Bg;
                Invalidate();
            }

            public void RefreshFonts()
            {
                RebuildFonts();
                Invalidate();
            }

            private void RebuildFonts()
            {
                float titlePt = GetTierPt(10.5f, 11.5f, 13.0f);
                float badgePt = GetTierPt(9.5f, 10.2f, 11.2f);
                float chipPt = GetTierPt(8.0f, 8.6f, 9.2f);
                _badgeFont = ThemePalette.CreateSizedFont(badgePt, FontStyle.Bold);
                _titleFont = ThemePalette.CreateSizedFont(titlePt, FontStyle.Bold);
                _chipFont = ThemePalette.CreateSizedFont(chipPt, FontStyle.Bold);
            }

            private static float GetTierPt(float stdVal, float largeVal, float xlargeVal)
            {
                string s = ThemePalette.ActiveFontScale;
                if (s == ThemePalette.FONT_SCALE_XLARGE) return xlargeVal;
                if (s == ThemePalette.FONT_SCALE_STANDARD) return stdVal;
                return largeVal;
            }

            private bool HitGear(Point p)
            {
                if (_running) return false;
                return !_gearRect.IsEmpty && _gearRect.Contains(p);
            }

            private bool HitChip(Point p)
            {
                if (!IsQuickEdit || _running) return false;
                return !_chipRect.IsEmpty && _chipRect.Contains(p);
            }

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
                    _hovered = false; _gearHot = false; _chipHot = false; _pressed = false;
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

            private static void DrawChevronUp(Graphics g, Rectangle rect, Color color)
            {
                float cx = rect.X + rect.Width * 0.5f;
                float cy = rect.Y + rect.Height * 0.5f;
                float halfW = Math.Max(3.0f, Math.Min(rect.Width, rect.Height) * 0.30f);
                float halfH = Math.Max(1.8f, halfW * 0.55f);
                PointF[] pts = new PointF[]
                {
                    new PointF(cx - halfW, cy + halfH),
                    new PointF(cx, cy - halfH),
                    new PointF(cx + halfW, cy + halfH),
                };
                using (Pen pen = new Pen(color, 1.6f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, pts);
                }
            }

            private string BuildCompactChipText()
            {
                string raw = _chipText ?? "";
                if (TaskId == "cut" && raw.StartsWith("切割留量 ", StringComparison.Ordinal))
                {
                    return "留量 " + raw.Substring(5);
                }
                if (TaskId == "align")
                {
                    int sep = raw.IndexOf(" · ", StringComparison.Ordinal);
                    if (sep > 0) return raw.Substring(0, sep);
                }
                if (TaskId == "overlap")
                {
                    int sep = raw.IndexOf(" · ", StringComparison.Ordinal);
                    if (sep > 0) return raw.Substring(sep + 3);
                }
                if (TaskId == "clean_impurity")
                {
                    int sep = raw.IndexOf(" · ", StringComparison.Ordinal);
                    if (sep > 0) return raw.Substring(sep + 3);
                }
                if (TaskId == "layout" && raw.StartsWith("未选材质 · ", StringComparison.Ordinal))
                {
                    return "待选 · " + raw.Substring(7);
                }
                return raw;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                ThemePalette pal = _pal;
                using (SolidBrush bgBr = new SolidBrush(pal.Bg))
                {
                    g.FillRectangle(bgBr, ClientRectangle);
                }

                Color accent = IsAux ? pal.AuxAccent : pal.Accent;
                Color fillBg = _running ? pal.RunningSoft
                    : (_pressed ? pal.CardPress
                    : (_hovered ? pal.CardHover : pal.CardBg));
                Color border = _running ? pal.RunningBorder
                    : (_expanded ? pal.Accent
                    : (_pressed ? pal.CardPressBorder
                    : (_hovered ? pal.CardHoverBorder : pal.CardBorder)));
                Color stripeColor = _running ? pal.RunningBorder : (_done ? pal.Success : accent);

                SmoothingMode oldS = g.SmoothingMode;
                PixelOffsetMode oldP = g.PixelOffsetMode;
                TextRenderingHint oldT = g.TextRenderingHint;
                UiDrawHelper.ConfigureHighQuality(g);
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                try
                {
                    int rad = S(ROW_RADIUS);
                    Rectangle rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                    UiDrawHelper.FillRoundedRect(g, fillBg, rect, rad);
                    UiDrawHelper.DrawRoundedRect(g, border, rect, rad, _expanded ? 1.5f : 1.0f);

                    // Left 4px bold accent stripe
                    int stripeH = Math.Max(S(18), rect.Height - S(14));
                    Rectangle stripeRect = new Rectangle(rect.X + 2, rect.Y + (rect.Height - stripeH) / 2, Math.Max(4, S(4)), stripeH);
                    UiDrawHelper.FillRoundedRect(g, stripeColor, stripeRect, S(2));

                    TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    TextFormatFlags leftFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

                    // Large bold numeric badge 1-8
                    int badgeSz = S(GetTierPx(24, 26, 28));
                    Rectangle badgeRect = new Rectangle(stripeRect.Right + S(6), (rect.Height - badgeSz) / 2, badgeSz, badgeSz);
                    Color bBg = _running ? pal.RunningSoft : (IsAux ? pal.AuxSoft : pal.NumBg);
                    Color bBd = _running ? pal.RunningBorder : (IsAux ? UiDrawHelper.MixColor(pal.AuxSoft, pal.AuxAccent, 0.35f) : pal.NumBorder);
                    Color bFg = _running ? pal.RunningFg : (IsAux ? pal.AuxAccent : pal.NumFg);
                    UiDrawHelper.FillRoundedRect(g, bBg, badgeRect, S(6));
                    UiDrawHelper.DrawRoundedRect(g, bBd, badgeRect, S(6), 1.0f);
                    TextRenderer.DrawText(g, _displayNumber.ToString(), _badgeFont, badgeRect, bFg, centerFlags);

                    // Always-visible right gear button (28x28 or 30x30)
                    int gearSz = S(GetTierPx(28, 28, 30));
                    _gearRect = new Rectangle(rect.Right - S(4) - gearSz, (rect.Height - gearSz) / 2, gearSz, gearSz);
                    if (_running)
                    {
                        _gearRect = Rectangle.Empty;
                        Rectangle runBadge = new Rectangle(rect.Right - S(58), (rect.Height - S(22)) / 2, S(52), S(22));
                        UiDrawHelper.FillRoundedRect(g, pal.RunningSoft, runBadge, S(6));
                        TextRenderer.DrawText(g, _progress >= 0 ? (_progress + "%") : "运行中", _chipFont, runBadge, pal.RunningFg, centerFlags);
                    }
                    else
                    {
                        Color gBg = _gearHot ? pal.GearHoverBg : Color.Transparent;
                        Color gFg = _gearHot ? pal.GearHoverFg : pal.GearFg;
                        if (_gearHot)
                        {
                            UiDrawHelper.FillRoundedRect(g, gBg, _gearRect, S(6));
                            UiDrawHelper.DrawRoundedRect(g, pal.BrandBlueBorder, _gearRect, S(6), 1.0f);
                        }
                        VectorIcons.DrawGearIcon(g, _gearRect.X + gearSz * 0.5f, _gearRect.Y + gearSz * 0.5f,
                            Sf(6.4f), Sf(4.4f), Sf(2.0f), gFg, _gearHot ? gBg : fillBg);
                    }

                    int rightEdge = _running ? (rect.Right - S(62)) : (_gearRect.Left - S(4));
                    int titleX = badgeRect.Right + S(7);
                    int availW = Math.Max(S(60), rightEdge - titleX);

                    // Give full priority to bold task title; use compact chip label when row is narrow
                    Size titleMeasure = TextRenderer.MeasureText(g, Title, _titleFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    int arrowSpace = IsQuickEdit ? S(15) : 0;
                    string fullChip = _chipText ?? "";
                    Size fullChipMeasure = TextRenderer.MeasureText(g, fullChip, _chipFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    int fullChipW = fullChipMeasure.Width + S(12) + arrowSpace;

                    string drawnChip = fullChip;
                    int desiredChipW = fullChipW;
                    if (titleMeasure.Width + S(8) + fullChipW > availW)
                    {
                        drawnChip = BuildCompactChipText();
                        Size compactMeasure = TextRenderer.MeasureText(g, drawnChip, _chipFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                        desiredChipW = compactMeasure.Width + S(12) + arrowSpace;
                    }

                    int maxChipW = Math.Max(S(46), availW - titleMeasure.Width - S(6));
                    int chipW = Math.Min(desiredChipW, maxChipW);
                    if (chipW < S(40)) chipW = 0;

                    if (chipW > 0)
                    {
                        int chipH = S(GetTierPx(24, 26, 28));
                        _chipRect = new Rectangle(rightEdge - chipW, (rect.Height - chipH) / 2, chipW, chipH);
                        Color cBg = IsQuickEdit
                            ? ((_expanded || _chipHot) ? pal.QChipHoverBg : pal.QChipBg)
                            : pal.SurfaceAlt;
                        Color cBd = IsQuickEdit
                            ? ((_expanded || _chipHot) ? pal.Accent : pal.QChipBorder)
                            : Color.Empty;
                        Color cFg = IsQuickEdit ? pal.QChipFg : pal.TextSecondary;
                        UiDrawHelper.FillRoundedRect(g, cBg, _chipRect, S(6));
                        if (!cBd.IsEmpty)
                        {
                            UiDrawHelper.DrawRoundedRect(g, cBd, _chipRect, S(6), 1.0f);
                        }
                        Rectangle txtRect = new Rectangle(
                            _chipRect.X + S(6),
                            _chipRect.Y,
                            Math.Max(S(10), _chipRect.Width - S(10) - arrowSpace),
                            _chipRect.Height);
                        TextRenderer.DrawText(g, drawnChip, _chipFont, txtRect, cFg, leftFlags);

                        if (IsQuickEdit)
                        {
                            Rectangle arrRect = new Rectangle(_chipRect.Right - S(15), _chipRect.Y, S(12), _chipRect.Height);
                            if (_expanded) DrawChevronUp(g, arrRect, pal.Accent);
                            else UiDrawHelper.DrawChevronDown(g, arrRect, cFg);
                        }
                    }
                    else
                    {
                        _chipRect = Rectangle.Empty;
                    }

                    int titleW = Math.Max(S(40), (chipW > 0 ? (_chipRect.Left - S(5)) : rightEdge) - titleX);
                    Rectangle titleRect = new Rectangle(titleX, 0, titleW, rect.Height);
                    TextRenderer.DrawText(g, Title, _titleFont, titleRect, pal.Text, leftFlags);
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
}
