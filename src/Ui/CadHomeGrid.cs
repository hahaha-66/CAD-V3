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

    public sealed class TaskOrderChangedEventArgs : EventArgs
    {
        public readonly string[] Order;

        public TaskOrderChangedEventArgs(string[] order)
        {
            Order = order != null ? (string[])order.Clone() : new string[0];
        }
    }

    /// <summary>
    /// 4x2 large-vector-icon CAD home task card grid.
    /// Features: TaskRegistry ordering, drag-and-drop reorder, top-right hover gear icon,
    /// bottom quick-param chip on tasks 2/3/5, left 3px state stripe, running indicator with cancel button.
    /// Zero hover bounce, zero flicker, icon + title + chip bar only.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed class CadHomeGrid : UserControl
    {
        private const int COLS = 4;
        private const int ROWS = 2;
        private const int GRID_PAD = 10;
        private const int CARD_GAP = 10;
        private const int RUN_BAR_H = 34;

        private readonly Dictionary<string, TaskCardControl> _cardsById;
        private readonly List<string> _order;
        private readonly Panel _runBar;
        private readonly Label _runStatusLabel;
        private readonly RoundedButton _cancelButton;
        private readonly Panel _runDivider;
        private readonly Panel _gridHost;
        private readonly ToolTip _toolTip;

        private ThemePalette _pal;
        private readonly float _dpiScale;
        private bool _editMode = false;
        private string _runningTaskId = null;
        private int _runningProgress = -1;
        private string _dragSourceId = null;
        private bool _dragMoved = false;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }

        public event EventHandler<TaskCardActionEventArgs> TaskRequested;
        public event EventHandler<TaskCardActionEventArgs> SettingsRequested;
        public event EventHandler<TaskCardActionEventArgs> QuickParamRequested;
        public event EventHandler<TaskOrderChangedEventArgs> OrderChanged;
        public event EventHandler CancelRequested;

        public CadHomeGrid()
        {
            _pal = ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            AutoScaleMode = AutoScaleMode.None;
            _cardsById = new Dictionary<string, TaskCardControl>(StringComparer.Ordinal);
            _order = new List<string>();
            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 450;
            _toolTip.ReshowDelay = 200;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);
            DoubleBuffered = true;
            BackColor = _pal.Bg;

            _gridHost = new Panel();
            _gridHost.Dock = DockStyle.Fill;
            _gridHost.BackColor = _pal.Bg;
            _gridHost.Resize += delegate { RelayoutCards(); };
            Win32WindowHelper.EnableDoubleBuffer(_gridHost);

            _runDivider = new Panel();
            _runDivider.Dock = DockStyle.Bottom;
            _runDivider.Height = 1;
            _runDivider.BackColor = _pal.Divider;

            _runBar = new Panel();
            _runBar.Dock = DockStyle.Bottom;
            _runBar.Height = S(RUN_BAR_H + 8);
            _runBar.BackColor = _pal.Bg;
            _runBar.Padding = new Padding(S(13), S(6), S(13), S(6));
            _runBar.Paint += OnRunBarPaint;
            Win32WindowHelper.EnableDoubleBuffer(_runBar);

            Panel runInner = new Panel();
            runInner.Dock = DockStyle.Fill;
            runInner.BackColor = _pal.StatusBg;
            runInner.Padding = new Padding(S(6), S(2), S(4), S(2));
            Win32WindowHelper.EnableDoubleBuffer(runInner);

            _cancelButton = new RoundedButton();
            _cancelButton.Text = "取消任务 (Esc)";
            _cancelButton.Variant = UiButtonVariant.Danger;
            _cancelButton.CornerRadius = S(6);
            _cancelButton.Dock = DockStyle.Right;
            _cancelButton.Width = S(110);
            _cancelButton.Visible = false;
            _cancelButton.Click += delegate
            {
                EventHandler handler = CancelRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            };

            _runStatusLabel = new Label();
            _runStatusLabel.Dock = DockStyle.Fill;
            _runStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _runStatusLabel.Text = "就绪 · 数字键 1～8 启动任务 · 右键或点右上齿轮直达设置";
            _runStatusLabel.AutoEllipsis = true;

            runInner.Controls.Add(_runStatusLabel);
            runInner.Controls.Add(_cancelButton);
            _runBar.Controls.Add(runInner);

            Controls.Add(_gridHost);
            Controls.Add(_runDivider);
            Controls.Add(_runBar);

            BuildCardsFromRegistry(null);
            ApplyTheme(_pal);
            RefreshFonts();

            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public bool EditMode
        {
            get { return _editMode; }
            set
            {
                if (_editMode != value)
                {
                    _editMode = value;
                    _dragSourceId = null;
                    _dragMoved = false;
                    foreach (KeyValuePair<string, TaskCardControl> kv in _cardsById)
                    {
                        kv.Value.EditMode = _editMode;
                    }
                    UpdateRunBarText();
                }
            }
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
            get { return _cardsById.Count; }
        }

        public void SetCardOrder(IEnumerable<string> rawOrder)
        {
            List<string> norm = SettingsSchema.NormalizeTaskCardOrder(rawOrder);
            _order.Clear();
            for (int i = 0; i < norm.Count; i++)
            {
                if (_cardsById.ContainsKey(norm[i]))
                {
                    _order.Add(norm[i]);
                }
            }
            // Append any registered CAD task missing from custom order
            foreach (KeyValuePair<string, TaskCardControl> kv in _cardsById)
            {
                if (!_order.Contains(kv.Key))
                {
                    _order.Add(kv.Key);
                }
            }
            RelayoutCards();
        }

        public void ResetCardOrder()
        {
            SetCardOrder(SettingsSchema.DEFAULT_TASK_CARD_ORDER);
            RaiseOrderChanged();
        }

        public void SetChipText(string taskId, string summaryText)
        {
            SetChipText(taskId, summaryText, Color.Empty);
        }

        public void SetChipText(string taskId, string summaryText, Color dotColor)
        {
            TaskCardControl card;
            if (taskId != null && _cardsById.TryGetValue(taskId, out card))
            {
                card.SetChip(summaryText, dotColor);
            }
        }

        public string GetChipText(string taskId)
        {
            TaskCardControl card;
            if (taskId != null && _cardsById.TryGetValue(taskId, out card))
            {
                return card.ChipText;
            }
            return "";
        }

        public void SetTaskRunning(string taskId, int progressPercent, string statusMessage)
        {
            _runningTaskId = string.IsNullOrEmpty(taskId) ? null : taskId;
            _runningProgress = progressPercent;
            foreach (KeyValuePair<string, TaskCardControl> kv in _cardsById)
            {
                bool isThis = (_runningTaskId != null && kv.Key == _runningTaskId);
                kv.Value.SetRunning(isThis, isThis ? progressPercent : -1);
            }
            _cancelButton.Visible = (_runningTaskId != null);
            if (!string.IsNullOrEmpty(statusMessage))
            {
                _runStatusLabel.Text = statusMessage;
                _runStatusLabel.ForeColor = _runningTaskId != null ? _pal.RunningFg : _pal.Muted;
            }
            else
            {
                UpdateRunBarText();
            }
        }

        public void SetTaskDone(string taskId, bool done)
        {
            TaskCardControl card;
            if (taskId != null && _cardsById.TryGetValue(taskId, out card))
            {
                card.SetDone(done);
            }
        }

        public void ClearRunning()
        {
            SetTaskRunning(null, -1, null);
        }

        public void SetIdleStatus(string message, Color foreColor)
        {
            if (_runningTaskId != null) return;
            _runStatusLabel.Text = message ?? "";
            _runStatusLabel.ForeColor = foreColor.IsEmpty ? _pal.Muted : foreColor;
        }

        public bool TriggerByDigit(int digit)
        {
            if (_runningTaskId != null || _editMode) return false;
            if (digit < 1 || digit > _order.Count) return false;
            string taskId = _order[digit - 1];
            RaiseTaskRequested(taskId);
            return true;
        }

        public void RefreshFonts()
        {
            if (IsDisposed) return;
            _runStatusLabel.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Regular, null);
            _cancelButton.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
            foreach (KeyValuePair<string, TaskCardControl> kv in _cardsById)
            {
                kv.Value.RefreshFonts();
            }
            RelayoutCards();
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
                    _gridHost.BackColor = _pal.Bg;
                    _runDivider.BackColor = _pal.Divider;
                    _runBar.BackColor = _pal.Bg;
                    if (_runStatusLabel.Parent != null) _runStatusLabel.Parent.BackColor = _pal.StatusBg;
                    _runStatusLabel.BackColor = _pal.StatusBg;
                    _runStatusLabel.ForeColor = _runningTaskId != null ? _pal.RunningFg : _pal.Muted;
                    _runBar.Invalidate();
                    _cancelButton.ApplyTheme(_pal);

                    foreach (KeyValuePair<string, TaskCardControl> kv in _cardsById)
                    {
                        kv.Value.ApplyTheme(_pal);
                    }
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        private void OnRunBarPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            UiDrawHelper.ConfigureHighQuality(g);
            try
            {
                Rectangle box = new Rectangle(S(10), S(3), Math.Max(1, _runBar.Width - S(21)), Math.Max(1, _runBar.Height - S(7)));
                UiDrawHelper.FillRoundedRect(g, _pal.StatusBg, box, S(7));
                UiDrawHelper.DrawRoundedRect(g, _pal.CardBorder, box, S(7), 1.0f);
            }
            finally
            {
                g.PixelOffsetMode = oldP;
                g.SmoothingMode = oldS;
            }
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

        private void BuildCardsFromRegistry(IList<string> customOrder)
        {
            List<TaskSpec> specs = TaskRegistry.ListCadTaskSpecs(customOrder);
            _cardsById.Clear();
            _order.Clear();
            Win32WindowHelper.ClearAndDisposeChildren(_gridHost);

            for (int i = 0; i < specs.Count; i++)
            {
                TaskSpec spec = specs[i];
                bool isAux = (spec.TaskId == "dimension" || spec.TaskId == "overlap" || spec.TaskId == "clean_impurity");
                bool isQuickEdit = (spec.TaskId == "inset" || spec.TaskId == "cut" || spec.TaskId == "layout");

                TaskCardControl card = new TaskCardControl(spec.TaskId, spec.Title, i + 1, isAux, isQuickEdit, _pal);
                card.SetChip(DefaultChipText(spec.TaskId), Color.Empty);
                card.TaskClicked += OnCardTaskClicked;
                card.GearClicked += OnCardGearClicked;
                card.ChipClicked += OnCardChipClicked;
                card.DragStarted += OnCardDragStarted;
                card.DragMoved += OnCardDragMoved;
                card.DragFinished += OnCardDragFinished;

                string tip;
                if (spec.TaskId == "layout")
                {
                    tip = "点击运行「" + spec.Title + "」；点击底部参数栏快捷改材质/数量/客户；点右上齿轮或右键直达设置";
                }
                else if (isQuickEdit)
                {
                    tip = "点击运行「" + spec.Title + "」；点击底部参数栏快捷改数值；点右上齿轮或右键直达设置";
                }
                else
                {
                    tip = "点击运行「" + spec.Title + "」（点右上齿轮或右键卡片直达设置）";
                }
                _toolTip.SetToolTip(card, tip);

                _cardsById[spec.TaskId] = card;
                _order.Add(spec.TaskId);
                _gridHost.Controls.Add(card);
            }

            RelayoutCards();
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

        private void RelayoutCards()
        {
            if (_gridHost == null || _gridHost.IsDisposed) return;
            int totalW = _gridHost.ClientSize.Width;
            int totalH = _gridHost.ClientSize.Height;
            if (totalW < 100 || totalH < 100) return;

            int pad = S(GRID_PAD);
            int gap = S(CARD_GAP);
            int availW = totalW - pad * 2 - gap * (COLS - 1);
            int availH = totalH - pad * 2 - gap * (ROWS - 1);
            int cardW = Math.Max(S(120), availW / COLS);
            int cardH = Math.Max(S(136), availH / ROWS);

            int gridUsedH = cardH * ROWS + gap * (ROWS - 1);
            int startY = pad;
            if (totalH - pad * 2 > gridUsedH + S(40))
            {
                // Gentle vertical cap so very tall monitors keep balanced card proportions
                int maxCardH = S(230);
                if (cardH > maxCardH)
                {
                    cardH = maxCardH;
                }
            }

            _gridHost.SuspendLayout();
            try
            {
                for (int i = 0; i < _order.Count; i++)
                {
                    TaskCardControl card;
                    if (!_cardsById.TryGetValue(_order[i], out card)) continue;
                    int r = i / COLS;
                    int c = i % COLS;
                    int x = pad + c * (cardW + gap);
                    int y = startY + r * (cardH + gap);
                    card.DisplayNumber = i + 1;
                    card.SetBounds(x, y, cardW, cardH);
                }
            }
            finally
            {
                _gridHost.ResumeLayout(false);
            }
        }

        private void UpdateRunBarText()
        {
            if (_runningTaskId != null)
            {
                TaskSpec spec = TaskRegistry.GetTaskSpec(_runningTaskId);
                string title = spec != null ? spec.Title : _runningTaskId;
                if (_runningProgress >= 0)
                {
                    _runStatusLabel.Text = "正在执行：「" + title + "」 " + _runningProgress + "%";
                }
                else
                {
                    _runStatusLabel.Text = "正在执行：「" + title + "」…（按 Esc 或点击右侧取消）";
                }
                _runStatusLabel.ForeColor = _pal.RunningFg;
                return;
            }
            if (_editMode)
            {
                _runStatusLabel.Text = "【排序模式】按住任务卡拖动换位，完成后退出排序模式";
                _runStatusLabel.ForeColor = _pal.Warning;
                return;
            }
            _runStatusLabel.Text = "就绪 · 数字键 1～8 启动任务 · 右键或点右上齿轮直达设置";
            _runStatusLabel.ForeColor = _pal.Muted;
        }

        private void OnCardTaskClicked(object sender, TaskCardActionEventArgs e)
        {
            if (_editMode) return;
            RaiseTaskRequested(e.TaskId);
        }

        private void OnCardGearClicked(object sender, TaskCardActionEventArgs e)
        {
            if (_editMode) return;
            EventHandler<TaskCardActionEventArgs> handler = SettingsRequested;
            if (handler != null) handler(this, e);
        }

        private void OnCardChipClicked(object sender, TaskCardActionEventArgs e)
        {
            if (_editMode) return;
            EventHandler<TaskCardActionEventArgs> handler = QuickParamRequested;
            if (handler != null) handler(this, e);
        }

        private void OnCardDragStarted(object sender, TaskCardActionEventArgs e)
        {
            if (!_editMode) return;
            _dragSourceId = e.TaskId;
            _dragMoved = false;
            TaskCardControl src;
            if (_cardsById.TryGetValue(e.TaskId, out src))
            {
                src.SetDragHighlight(true);
            }
        }

        private void OnCardDragMoved(object sender, MouseEventArgs e)
        {
            if (!_editMode || string.IsNullOrEmpty(_dragSourceId)) return;
            TaskCardControl src;
            if (!_cardsById.TryGetValue(_dragSourceId, out src)) return;

            Point screenPt = src.PointToScreen(e.Location);
            Point hostPt = _gridHost.PointToClient(screenPt);

            string targetId = null;
            for (int i = 0; i < _order.Count; i++)
            {
                string candId = _order[i];
                TaskCardControl cand;
                if (!_cardsById.TryGetValue(candId, out cand)) continue;
                if (cand.Bounds.Contains(hostPt))
                {
                    targetId = candId;
                    break;
                }
            }
            if (targetId != null && targetId != _dragSourceId)
            {
                int srcIdx = _order.IndexOf(_dragSourceId);
                int dstIdx = _order.IndexOf(targetId);
                if (srcIdx >= 0 && dstIdx >= 0)
                {
                    _order.RemoveAt(srcIdx);
                    _order.Insert(dstIdx, _dragSourceId);
                    _dragMoved = true;
                    RelayoutCards();
                }
            }
        }

        private void OnCardDragFinished(object sender, TaskCardActionEventArgs e)
        {
            if (string.IsNullOrEmpty(_dragSourceId)) return;
            TaskCardControl src;
            if (_cardsById.TryGetValue(_dragSourceId, out src))
            {
                src.SetDragHighlight(false);
            }
            bool moved = _dragMoved;
            _dragSourceId = null;
            _dragMoved = false;
            if (moved)
            {
                RaiseOrderChanged();
            }
        }

        private void RaiseTaskRequested(string taskId)
        {
            TaskCardControl card;
            Rectangle bounds = Rectangle.Empty;
            if (_cardsById.TryGetValue(taskId, out card))
            {
                bounds = card.RectangleToScreen(card.ClientRectangle);
            }
            EventHandler<TaskCardActionEventArgs> handler = TaskRequested;
            if (handler != null)
            {
                handler(this, new TaskCardActionEventArgs(taskId, bounds));
            }
        }

        private void RaiseOrderChanged()
        {
            EventHandler<TaskOrderChangedEventArgs> handler = OrderChanged;
            if (handler != null)
            {
                handler(this, new TaskOrderChangedEventArgs(_order.ToArray()));
            }
        }

        /// <summary>
        /// Renders a single card directly into a bitmap for headless/offscreen verification.
        /// </summary>
        public Bitmap RenderCardToBitmap(string taskId, int width, int height)
        {
            TaskCardControl card;
            if (taskId == null || !_cardsById.TryGetValue(taskId, out card))
            {
                throw new ArgumentException("Unknown taskId: " + (taskId ?? ""));
            }
            int w = Math.Max(S(120), width);
            int h = Math.Max(S(136), height);
            Rectangle oldBounds = card.Bounds;
            Bitmap bmp = new Bitmap(w, h);
            try
            {
                card.Size = new Size(w, h);
                card.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
            }
            finally
            {
                card.Bounds = oldBounds;
            }
            return bmp;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
                _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// Single-HWND double-buffered owner-drawn task card.
        /// Strictly zero geometric bounce on hover, icon + title + chip bar only.
        /// </summary>
        private sealed class TaskCardControl : Control
        {
            private const int CARD_RADIUS = 9;

            public readonly string TaskId;
            public readonly string Title;
            public readonly bool IsAux;
            public readonly bool IsQuickEdit;

            private ThemePalette _pal;
            private float _dpiScale;
            private int _displayNumber;
            private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
            private float Sf(float px) { return px * _dpiScale; }
            private string _chipText = "";
            private Color _chipDotColor = Color.Empty;
            private bool _hovered = false;
            private bool _pressed = false;
            private bool _gearHot = false;
            private bool _chipHot = false;
            private bool _editMode = false;
            private bool _dragHighlight = false;
            private bool _running = false;
            private int _progress = -1;
            private bool _done = false;
            private Rectangle _gearRect = Rectangle.Empty;
            private Rectangle _chipRect = Rectangle.Empty;

            private Font _badgeFont;
            private Font _titleFont;
            private Font _chipFont;
            private Font _arrowFont;

            public event EventHandler<TaskCardActionEventArgs> TaskClicked;
            public event EventHandler<TaskCardActionEventArgs> GearClicked;
            public event EventHandler<TaskCardActionEventArgs> ChipClicked;
            public event EventHandler<TaskCardActionEventArgs> DragStarted;
            public event EventHandler<MouseEventArgs> DragMoved;
            public event EventHandler<TaskCardActionEventArgs> DragFinished;

            public TaskCardControl(string taskId, string title, int displayNumber, bool isAux, bool isQuickEdit, ThemePalette pal)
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

            public string ChipText
            {
                get { return _chipText ?? ""; }
            }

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

            public void ApplyTheme(ThemePalette pal)
            {
                _pal = pal != null ? pal : ThemePalette.Current;
                _dpiScale = Win32WindowHelper.GetSystemDpiScale();
                BackColor = _pal.Bg;
                Invalidate();
            }

            private void DisposeFonts()
            {
                // Shared cached fonts are owned by ThemePalette; never Dispose() them.
                _badgeFont = null;
                _titleFont = null;
                _chipFont = null;
                _arrowFont = null;
            }

            public void RefreshFonts()
            {
                DisposeFonts();
                RebuildFonts();
                Invalidate();
            }

            private void RebuildFonts()
            {
                float titlePt = ThemePalette.GetFontSizePt("card_title");
                if (Title.Length >= 7 && titlePt >= 12.0f)
                {
                    titlePt -= 1.0f;
                }
                _badgeFont = ThemePalette.CreateFont("card_badge", 9.0f, FontStyle.Bold, null);
                _titleFont = ThemePalette.CreateSizedFont(titlePt, FontStyle.Bold);
                _chipFont = ThemePalette.CreateFont("card_chip", 8.8f, FontStyle.Bold, null);
                _arrowFont = ThemePalette.CreateFont("card_arrow", 8.2f, FontStyle.Bold, null);
            }

            private bool HitGear(Point p)
            {
                if (_editMode || _running) return false;
                return !_gearRect.IsEmpty && _gearRect.Contains(p);
            }

            private bool HitChip(Point p)
            {
                if (!IsQuickEdit || _editMode || _running) return false;
                return !_chipRect.IsEmpty && _chipRect.Contains(p);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                if (_editMode) return;
                if (!_hovered)
                {
                    _hovered = true;
                    Invalidate();
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                bool changed = _hovered || _gearHot || _chipHot || _pressed;
                _hovered = false;
                _gearHot = false;
                _chipHot = false;
                _pressed = false;
                if (changed) Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (_editMode)
                {
                    if (e.Button == MouseButtons.Left)
                    {
                        EventHandler<MouseEventArgs> dm = DragMoved;
                        if (dm != null) dm(this, e);
                    }
                    return;
                }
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
                if (_editMode)
                {
                    Capture = true;
                    EventHandler<TaskCardActionEventArgs> ds = DragStarted;
                    if (ds != null) ds(this, new TaskCardActionEventArgs(TaskId, RectangleToScreen(ClientRectangle)));
                    return;
                }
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
                if (e.Button != MouseButtons.Left) return;
                if (_editMode)
                {
                    Capture = false;
                    EventHandler<TaskCardActionEventArgs> df = DragFinished;
                    if (df != null) df(this, new TaskCardActionEventArgs(TaskId, RectangleToScreen(ClientRectangle)));
                    return;
                }
                if (!_pressed) return;
                _pressed = false;
                bool inside = ClientRectangle.Contains(e.Location);
                Invalidate();
                if (inside && !HitGear(e.Location) && !HitChip(e.Location))
                {
                    EventHandler<TaskCardActionEventArgs> t = TaskClicked;
                    if (t != null) t(this, new TaskCardActionEventArgs(TaskId, RectangleToScreen(ClientRectangle)));
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                ThemePalette pal = _pal;
                int w = Width;
                int h = Height;

                using (SolidBrush bgBr = new SolidBrush(pal.Bg))
                {
                    g.FillRectangle(bgBr, ClientRectangle);
                }

                Color accent = IsAux ? pal.AuxAccent : pal.Accent;
                Color fillBg = _dragHighlight ? pal.BrandBlueSoft : (_running ? pal.RunningSoft : (_pressed ? pal.CardPress : (_hovered ? pal.CardHover : pal.CardBg)));
                Color border = _dragHighlight ? pal.BrandBlue : (_running ? pal.RunningBorder : (_editMode ? pal.RunningBorder : (_pressed ? pal.CardPressBorder : (_hovered ? pal.CardHoverBorder : pal.CardBorder))));
                Color stripeColor = _running ? pal.RunningBorder : (_done ? pal.Success : accent);

                SmoothingMode oldMode = g.SmoothingMode;
                PixelOffsetMode oldPixel = g.PixelOffsetMode;
                TextRenderingHint oldTextHint = g.TextRenderingHint;
                UiDrawHelper.ConfigureHighQuality(g);
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                try
                {
                    int radius = S(CARD_RADIUS);
                    Rectangle cardRect = new Rectangle(S(1), S(1), Math.Max(1, w - S(3)), Math.Max(1, h - S(4)));
                    if (!_pressed)
                    {
                        UiDrawHelper.DrawSoftCardShadow(g, cardRect, radius, pal.IsDark);
                    }
                    UiDrawHelper.FillRoundedRect(g, fillBg, cardRect, radius);
                    UiDrawHelper.DrawRoundedRect(g, border, cardRect, radius, 1.0f);

                    // Left 3px rounded state/group accent bar
                    int stripeH = Math.Max(S(16), cardRect.Height - S(24));
                    Rectangle stripeRect = new Rectangle(cardRect.X + 1, cardRect.Y + S(12), Math.Max(3, S(3)), stripeH);
                    UiDrawHelper.FillRoundedRect(g, stripeColor, stripeRect, S(2));

                    TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    int topY = cardRect.Y + S(12);
                    int badgeSize = S(22);
                    int badgeX = cardRect.X + S(12);
                    Rectangle numRect = new Rectangle(badgeX, topY + S(1), S(24), badgeSize);
                    Color numBg = _running ? pal.RunningSoft : (IsAux ? pal.AuxSoft : (_hovered ? accent : pal.NumBg));
                    Color numBd = _running ? pal.RunningBorder : (IsAux ? UiDrawHelper.MixColor(pal.AuxSoft, pal.AuxAccent, 0.30f) : (_hovered ? accent : pal.NumBorder));
                    Color numFg = _running ? pal.RunningFg : (IsAux ? pal.AuxAccent : (_hovered ? pal.BadgeOnAccentFg : pal.NumFg));
                    UiDrawHelper.FillRoundedRect(g, numBg, numRect, S(5));
                    UiDrawHelper.DrawRoundedRect(g, numBd, numRect, S(5), 1.0f);
                    TextRenderer.DrawText(g, _displayNumber.ToString("00"), _badgeFont, numRect, numFg, centerFlags);

                    // Adjacent 24x24 soft rounded icon container
                    int iconBoxSz = S(24);
                    Rectangle iconBox = new Rectangle(numRect.Right + S(6), topY, iconBoxSz, iconBoxSz);
                    UiDrawHelper.FillRoundedRect(g, pal.SurfaceAlt, iconBox, S(6));
                    VectorIcons.DrawTaskIcon(g, TaskId, iconBox.X + S(1), iconBox.Y + S(1), iconBoxSz - S(2), accent, pal.SurfaceAlt, pal);

                    // Fixed gear hit rect (hover-only rounded button)
                    int gearSz = S(24);
                    _gearRect = new Rectangle(cardRect.Right - S(10) - gearSz, topY, gearSz, gearSz);
                    if (_hovered && !_editMode && !_running)
                    {
                        Color gBg = _gearHot ? pal.GearHoverBg : pal.SurfaceAlt;
                        Color gBd = _gearHot ? pal.BrandBlueBorder : pal.Divider;
                        Color gFg = _gearHot ? pal.GearHoverFg : pal.GearFg;
                        UiDrawHelper.FillRoundedRect(g, gBg, _gearRect, S(6));
                        UiDrawHelper.DrawRoundedRect(g, gBd, _gearRect, S(6), 1.0f);
                        VectorIcons.DrawGearIcon(g, _gearRect.X + gearSz * 0.5f, _gearRect.Y + gearSz * 0.5f, Sf(6.0f), Sf(4.2f), Sf(1.9f), gFg, gBg);
                    }
                    else if (_running)
                    {
                        Rectangle runRect = new Rectangle(cardRect.Right - S(58), topY + S(2), S(48), S(20));
                        UiDrawHelper.FillRoundedRect(g, pal.RunningSoft, runRect, S(6));
                        TextRenderer.DrawText(g, _progress >= 0 ? (_progress + "%") : "运行中", _arrowFont, runRect, pal.RunningFg, centerFlags);
                    }
                    else if (_done)
                    {
                        Rectangle doneRect = new Rectangle(cardRect.Right - S(62), topY + S(2), S(52), S(20));
                        UiDrawHelper.FillRoundedRect(g, pal.SuccessSoft, doneRect, S(6));
                        VectorIcons.DrawUiIcon(g, "check", doneRect.X + Sf(10.0f), doneRect.Y + doneRect.Height * 0.5f, Sf(10.5f), pal.Success, pal.SuccessSoft, pal.Success);
                        Rectangle doneTxtRect = new Rectangle(doneRect.X + S(17), doneRect.Y, doneRect.Width - S(19), doneRect.Height);
                        TextRenderer.DrawText(g, "完成", _arrowFont, doneTxtRect, pal.Success, centerFlags);
                    }

                    // Bottom parameter chip bar
                    int chipH = S(26);
                    int chipY = cardRect.Bottom - S(11) - chipH;
                    _chipRect = new Rectangle(badgeX, chipY, Math.Max(S(60), cardRect.Width - S(24)), chipH);

                    // Centered-vertically bold task title in middle zone
                    int titleTop = iconBox.Bottom + S(6);
                    int titleH = Math.Max(S(24), chipY - titleTop - S(6));
                    Rectangle titleRect = new Rectangle(badgeX, titleTop, Math.Max(S(40), cardRect.Width - S(24)), titleH);
                    TextFormatFlags titleFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    TextRenderer.DrawText(g, Title, _titleFont, titleRect, pal.Text, titleFlags);

                    // Bottom chip surface: editable blue-tint + GDI+ pencil vs read-only soft gray
                    Color chipBg = IsQuickEdit ? (_chipHot ? pal.QChipHoverBg : pal.QChipBg) : pal.SurfaceAlt;
                    Color chipBd = IsQuickEdit ? (_chipHot ? pal.QChipHoverBorder : pal.QChipBorder) : Color.Empty;
                    Color chipFg = IsQuickEdit ? pal.QChipFg : pal.TextSecondary;
                    Color dotCol = _chipDotColor.IsEmpty ? accent : _chipDotColor;

                    UiDrawHelper.FillRoundedRect(g, chipBg, _chipRect, S(6));
                    if (!chipBd.IsEmpty)
                    {
                        UiDrawHelper.DrawRoundedRect(g, chipBd, _chipRect, S(6), 1.0f);
                    }

                    float dotSz = Sf(5.0f);
                    using (SolidBrush dotBr = new SolidBrush(dotCol))
                    {
                        g.FillEllipse(dotBr, _chipRect.X + Sf(7.0f), _chipRect.Y + chipH * 0.5f - dotSz * 0.5f, dotSz, dotSz);
                    }

                    int textRightPad = S(7);
                    if (IsQuickEdit)
                    {
                        int penSz = S(13);
                        Rectangle penRect = new Rectangle(_chipRect.Right - S(6) - penSz, _chipRect.Y + (chipH - penSz) / 2, penSz, penSz);
                        UiDrawHelper.DrawPencilHint(g, penRect, pal.QChipFg);
                        textRightPad = penSz + S(10);
                    }

                    Rectangle chipTxtRect = new Rectangle(_chipRect.X + S(16), _chipRect.Y, Math.Max(S(16), _chipRect.Width - S(16) - textRightPad), _chipRect.Height);
                    TextFormatFlags chipFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    TextRenderer.DrawText(g, _chipText, _chipFont, chipTxtRect, chipFg, chipFlags);
                }
                finally
                {
                    g.TextRenderingHint = oldTextHint;
                    g.PixelOffsetMode = oldPixel;
                    g.SmoothingMode = oldMode;
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    DisposeFonts();
                }
                base.Dispose(disposing);
            }
        }
    }
}
