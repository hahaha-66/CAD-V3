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
        private readonly Button _cancelButton;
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
            _runBar.Height = S(RUN_BAR_H);
            _runBar.BackColor = _pal.StatusBg;
            _runBar.Padding = new Padding(S(12), S(4), S(12), S(4));
            Win32WindowHelper.EnableDoubleBuffer(_runBar);

            _cancelButton = new Button();
            _cancelButton.Text = "取消任务 (Esc)";
            _cancelButton.Dock = DockStyle.Right;
            _cancelButton.Width = S(112);
            _cancelButton.FlatStyle = FlatStyle.Flat;
            _cancelButton.FlatAppearance.BorderSize = 1;
            _cancelButton.Cursor = Cursors.Hand;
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

            _runBar.Controls.Add(_runStatusLabel);
            _runBar.Controls.Add(_cancelButton);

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
                    _runBar.BackColor = _pal.StatusBg;
                    _runStatusLabel.ForeColor = _runningTaskId != null ? _pal.RunningFg : _pal.Muted;

                    _cancelButton.BackColor = _pal.DangerSoft;
                    _cancelButton.ForeColor = _pal.Danger;
                    _cancelButton.FlatAppearance.BorderColor = _pal.DangerBorder;
                    _cancelButton.FlatAppearance.MouseOverBackColor = _pal.Danger;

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
            private const float RADIUS = 13.0f;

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
                Color softBg = IsAux ? pal.AuxSoft : pal.AccentSoft;

                Color fillBg = _dragHighlight
                    ? pal.BrandBlueSoft
                    : (_running
                        ? pal.RunningSoft
                        : (_pressed
                            ? pal.CardPress
                            : (_hovered ? pal.CardHover : pal.CardBg)));

                Color border = _dragHighlight
                    ? pal.BrandBlue
                    : (_running
                        ? pal.RunningBorder
                        : (_editMode
                            ? pal.RunningBorder
                            : (_pressed
                                ? pal.CardPressBorder
                                : (_hovered ? pal.CardHoverBorder : pal.CardBorder))));

                Color stripeColor = _running
                    ? pal.Warning
                    : (_done ? pal.Success : accent);

                SmoothingMode oldMode = g.SmoothingMode;
                TextRenderingHint oldTextHint = g.TextRenderingHint;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                try
                {
                    // Flat 2px bottom shadow (hidden when pressed for crisp tactile feel without moving bounds)
                    if (!_pressed)
                    {
                        RectangleF shRect = new RectangleF(Sf(1.0f), Sf(3.0f), w - Sf(2.5f), h - Sf(4.0f));
                        using (GraphicsPath shPath = VectorIcons.CreateRoundedRectPath(shRect, Sf(RADIUS)))
                        using (SolidBrush shBr = new SolidBrush(pal.CardShadow))
                        {
                            g.FillPath(shBr, shPath);
                        }
                    }

                    // Card shell (always fixed geometry: zero bounce on hover)
                    RectangleF cardRect = new RectangleF(Sf(1.0f), Sf(1.0f), w - Sf(2.5f), h - Sf(4.0f));
                    using (GraphicsPath cardPath = VectorIcons.CreateRoundedRectPath(cardRect, Sf(RADIUS)))
                    using (SolidBrush cardBr = new SolidBrush(fillBg))
                    using (Pen cardPen = new Pen(border, 1.0f))
                    {
                        g.FillPath(cardBr, cardPath);
                        g.DrawPath(cardPen, cardPath);
                    }

                    // 1px top highlight bevel
                    using (Pen bevelPen = new Pen(pal.CardBevel, 1.0f))
                    {
                        g.DrawLine(bevelPen, Sf(14.0f), Sf(2.0f), Math.Max(Sf(15.0f), w - Sf(14.0f)), Sf(2.0f));
                    }

                    // Left 3px state/group stripe
                    using (SolidBrush stripeBr = new SolidBrush(stripeColor))
                    {
                        float sy = Sf(14.0f);
                        float sh = Math.Max(Sf(12.0f), h - Sf(30.0f));
                        g.FillRectangle(stripeBr, Sf(2.5f), sy, Sf(3.0f), sh);
                    }

                    // Top row: number badge (left), done badge / gear hover pill (right)
                    int headerCy = S(22);
                    int badgeW = S(30);
                    int badgeH = S(21);
                    int badgeX = S(13);
                    string numText = _displayNumber.ToString("00");
                    RectangleF numRect = new RectangleF(badgeX, headerCy - badgeH * 0.5f, badgeW, badgeH);
                    Color numBg = _hovered ? accent : pal.NumBg;
                    Color numBd = _hovered ? accent : pal.NumBorder;
                    Color numFg = _hovered ? pal.BadgeOnAccentFg : pal.NumFg;
                    using (GraphicsPath np = VectorIcons.CreateRoundedRectPath(numRect, Sf(6.0f)))
                    using (SolidBrush nb = new SolidBrush(numBg))
                    using (Pen npen = new Pen(numBd, 1.0f))
                    {
                        g.FillPath(nb, np);
                        g.DrawPath(npen, np);
                    }
                    TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    Rectangle numBox = new Rectangle(
                        (int)Math.Round(numRect.X),
                        (int)Math.Round(numRect.Y),
                        (int)Math.Round(numRect.Width),
                        (int)Math.Round(numRect.Height));
                    TextRenderer.DrawText(g, numText, _badgeFont, numBox, numFg, centerFlags);

                    // Fixed gear hit rect (visible only on hover so zero jump)
                    int gearSize = S(24);
                    _gearRect = new Rectangle(w - S(13) - gearSize, headerCy - gearSize / 2, gearSize, gearSize);
                    if (_hovered && !_editMode && !_running)
                    {
                        Color gBg = _gearHot ? pal.GearHoverBg : fillBg;
                        Color gBd = _gearHot ? pal.BrandBlueBorder : fillBg;
                        Color gFg = _gearHot ? pal.GearHoverFg : pal.GearFg;
                        using (GraphicsPath gp = VectorIcons.CreateRoundedRectPath(_gearRect, Sf(7.0f)))
                        using (SolidBrush gb = new SolidBrush(gBg))
                        using (Pen gpen = new Pen(gBd, 1.0f))
                        {
                            g.FillPath(gb, gp);
                            g.DrawPath(gpen, gp);
                        }
                        VectorIcons.DrawGearIcon(g, _gearRect.X + gearSize * 0.5f, _gearRect.Y + gearSize * 0.5f, Sf(6.2f), Sf(4.3f), Sf(2.0f), gFg, gBg);
                    }
                    else if (_running)
                    {
                        string runBadge = _progress >= 0 ? (_progress + "%") : "运行中";
                        Rectangle runRect = new Rectangle(w - S(64), headerCy - S(10), S(51), S(20));
                        using (GraphicsPath rp = VectorIcons.CreateRoundedRectPath(runRect, Sf(8.0f)))
                        using (SolidBrush rb = new SolidBrush(pal.WarningSoft))
                        {
                            g.FillPath(rb, rp);
                        }
                        TextRenderer.DrawText(g, runBadge, _arrowFont, runRect, pal.Warning, centerFlags);
                    }
                    else if (_done)
                    {
                        Rectangle doneRect = new Rectangle(w - S(66), headerCy - S(10), S(53), S(20));
                        using (GraphicsPath dp = VectorIcons.CreateRoundedRectPath(doneRect, Sf(8.0f)))
                        using (SolidBrush db = new SolidBrush(pal.SuccessSoft))
                        {
                            g.FillPath(db, dp);
                        }
                        VectorIcons.DrawUiIcon(g, "check", doneRect.X + Sf(11.0f), headerCy, Sf(11.0f), pal.Success, pal.SuccessSoft, pal.Success);
                        Rectangle doneTxtRect = new Rectangle(doneRect.X + S(18), doneRect.Y, doneRect.Width - S(20), doneRect.Height);
                        TextRenderer.DrawText(g, "完成", _arrowFont, doneTxtRect, pal.Success, centerFlags);
                    }

                    // Bottom parameter chip bar
                    int chipPadX = S(11);
                    int chipH = S(26);
                    int chipY = h - S(13) - chipH;
                    int chipW = Math.Max(S(60), w - chipPadX * 2);
                    _chipRect = new Rectangle(chipPadX, chipY, chipW, chipH);

                    // Vertical rhythm for centered icon + title
                    int topContentY = S(34);
                    int spaceH = Math.Max(S(60), chipY - topContentY);
                    float iconSize = h >= S(185) ? Sf(44.0f) : Sf(38.0f);
                    float iconY = topContentY + Math.Max(Sf(2.0f), (spaceH - iconSize - Sf(26.0f)) * 0.42f);
                    float iconX = (w - iconSize) * 0.5f;
                    VectorIcons.DrawTaskIcon(g, TaskId, iconX, iconY, iconSize, accent, softBg, pal);

                    // Centered bold title
                    int titleTop = (int)Math.Round(iconY + iconSize + Sf(6.0f));
                    int titleH = Math.Max(S(20), chipY - titleTop - S(4));
                    Rectangle titleRect = new Rectangle(S(8), titleTop, w - S(16), titleH);
                    TextFormatFlags titleFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    TextRenderer.DrawText(g, Title, _titleFont, titleRect, pal.Text, titleFlags);

                    // Draw bottom chip bar
                    Color chipBg = IsQuickEdit
                        ? (_chipHot ? pal.QChipHoverBg : pal.QChipBg)
                        : pal.SurfaceAlt;
                    Color chipBd = IsQuickEdit
                        ? (_chipHot ? pal.QChipHoverBorder : pal.QChipBorder)
                        : Color.Empty;
                    Color chipFg = IsQuickEdit ? pal.QChipFg : pal.Muted;
                    Color dotCol = _chipDotColor.IsEmpty ? accent : _chipDotColor;

                    using (GraphicsPath cp = VectorIcons.CreateRoundedRectPath(_chipRect, Sf(8.0f)))
                    using (SolidBrush cb = new SolidBrush(chipBg))
                    {
                        g.FillPath(cb, cp);
                        if (!chipBd.IsEmpty)
                        {
                            using (Pen cpen = new Pen(chipBd, 1.0f))
                            {
                                g.DrawPath(cpen, cp);
                            }
                        }
                    }

                    // Leading color dot
                    float dotSz = Sf(6.0f);
                    using (SolidBrush dotBr = new SolidBrush(dotCol))
                    {
                        g.FillEllipse(dotBr, _chipRect.X + Sf(7.0f), _chipRect.Y + chipH * 0.5f - dotSz * 0.5f, dotSz, dotSz);
                    }

                    int textRightPad = S(6);
                    if (IsQuickEdit)
                    {
                        int pillW = S(36);
                        int pillH = chipH - S(6);
                        Rectangle pillRect = new Rectangle(_chipRect.Right - S(3) - pillW, _chipRect.Y + S(3), pillW, pillH);
                        using (GraphicsPath pp = VectorIcons.CreateRoundedRectPath(pillRect, Sf(6.0f)))
                        using (SolidBrush pb = new SolidBrush(pal.EditPillBg))
                        {
                            g.FillPath(pb, pp);
                        }
                        Rectangle editTxtRect = new Rectangle(pillRect.X + S(4), pillRect.Y, S(16), pillRect.Height);
                        TextRenderer.DrawText(g, "改", _arrowFont, editTxtRect, pal.EditPillFg, centerFlags);
                        VectorIcons.DrawUiIcon(g, "chevron_down", pillRect.Right - Sf(9.0f), pillRect.Y + pillRect.Height * 0.5f, Sf(9.0f), pal.EditPillFg, pal.EditPillBg, pal.EditPillFg);
                        textRightPad = pillW + S(8);
                    }

                    Rectangle chipTxtRect = new Rectangle(
                        _chipRect.X + S(17),
                        _chipRect.Y,
                        Math.Max(S(16), _chipRect.Width - S(17) - textRightPad),
                        _chipRect.Height);
                    TextFormatFlags chipFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    TextRenderer.DrawText(g, _chipText, _chipFont, chipTxtRect, chipFg, chipFlags);
                }
                finally
                {
                    g.TextRenderingHint = oldTextHint;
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
