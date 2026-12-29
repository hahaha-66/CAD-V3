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
    /// Grouped T3-style flat fine-line CAD action list (tasks 1-8).
    /// Group 1 (核心加工): tasks 1-5 plus inline accordion for tasks 2/3/5.
    /// Group 2 (标注与清理): tasks 6-8.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class CadHomeGrid : UserControl
    {
        private const int OUTER_PAD_X = 8;
        private const int OUTER_PAD_Y = 8;
        private const int GROUP_GAP = 10;
        private const int GROUP_PAD_V = 3;

        private readonly Dictionary<string, TaskRowControl> _rowsById;
        private readonly List<string> _order;
        private readonly Panel _scrollHost;
        private readonly ToolTip _toolTip;

        private Label _coreGroupLabel;
        private SurfaceCard _coreGroupCard;
        private Label _auxGroupLabel;
        private SurfaceCard _auxGroupCard;

        private ThemePalette _pal;
        private readonly float _dpiScale;
        private string _runningTaskId = null;
        private int _selectedIndex = -1;
        private int _scrollOffsetY = 0;
        private int _maxScrollY = 0;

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
            _scrollHost.AutoScroll = false;
            _scrollHost.Tag = UiSmokeAuditor.CUSTOM_VSCROLL_TAG;
            _scrollHost.BackColor = _pal.Bg;
            _scrollHost.Resize += delegate { RelayoutRows(); };
            _scrollHost.Paint += OnScrollHostPaint;
            _scrollHost.MouseWheel += OnChildMouseWheel;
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

        public int SelectedIndex
        {
            get { return _selectedIndex; }
        }

        public string SelectedTaskId
        {
            get { return (_selectedIndex >= 0 && _selectedIndex < _order.Count) ? _order[_selectedIndex] : ""; }
        }

        public bool HasExpandedInlineEditor
        {
            get { return !string.IsNullOrEmpty(_expandedTaskId) && _inlinePanel != null && !_inlinePanel.IsDisposed; }
        }

        public void SelectIndex(int index)
        {
            if (_order.Count == 0 || index < 0)
            {
                ClearSelection();
                return;
            }
            if (index >= _order.Count) index = _order.Count - 1;
            _selectedIndex = index;
            UpdateRowSelectedStates();
            ScrollRowIntoView(_order[_selectedIndex]);
        }

        public void MoveSelection(int delta)
        {
            if (_order.Count == 0) return;
            int next;
            if (_selectedIndex < 0) next = (delta >= 0) ? 0 : (_order.Count - 1);
            else next = Math.Max(0, Math.Min(_order.Count - 1, _selectedIndex + delta));
            _selectedIndex = next;
            UpdateRowSelectedStates();
            ScrollRowIntoView(_order[_selectedIndex]);
        }

        public bool TriggerSelectedTask()
        {
            if (_runningTaskId != null || _selectedIndex < 0 || _selectedIndex >= _order.Count) return false;
            RaiseTaskRequested(_order[_selectedIndex]);
            return true;
        }

        public bool ToggleSelectedInlineEditor()
        {
            if (_runningTaskId != null || _selectedIndex < 0 || _selectedIndex >= _order.Count) return false;
            string taskId = _order[_selectedIndex];
            if (!IsInlineEditableTask(taskId)) return false;
            ToggleInlineEditor(taskId);
            return true;
        }

        public void ClearSelection()
        {
            if (_selectedIndex == -1) return;
            _selectedIndex = -1;
            UpdateRowSelectedStates();
        }

        private void UpdateRowSelectedStates()
        {
            string selId = SelectedTaskId;
            foreach (KeyValuePair<string, TaskRowControl> kv in _rowsById)
            {
                kv.Value.Selected = (selId.Length > 0 && kv.Key == selId);
            }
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
            if (_selectedIndex >= _order.Count) _selectedIndex = -1;
            UpdateRowSelectedStates();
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
            Font grpFont = ThemePalette.CreateFont("small", FontStyle.Bold);
            if (_coreGroupLabel != null) _coreGroupLabel.Font = grpFont;
            if (_auxGroupLabel != null) _auxGroupLabel.Font = grpFont;
            foreach (KeyValuePair<string, TaskRowControl> kv in _rowsById)
            {
                kv.Value.RefreshFonts();
            }
            if (!string.IsNullOrEmpty(_expandedTaskId) && _inlinePanel != null && !_inlinePanel.IsDisposed)
            {
                RebuildInlineEditorContent(_expandedTaskId);
            }
            if (_selectedIndex >= _order.Count) _selectedIndex = -1;
            UpdateRowSelectedStates();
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
                    if (_coreGroupLabel != null)
                    {
                        _coreGroupLabel.BackColor = _pal.Bg;
                        _coreGroupLabel.ForeColor = _pal.Hint;
                    }
                    if (_auxGroupLabel != null)
                    {
                        _auxGroupLabel.BackColor = _pal.Bg;
                        _auxGroupLabel.ForeColor = _pal.Hint;
                    }
                    if (_coreGroupCard != null) _coreGroupCard.ApplyTheme(_pal);
                    if (_auxGroupCard != null) _auxGroupCard.ApplyTheme(_pal);
                    foreach (KeyValuePair<string, TaskRowControl> kv in _rowsById)
                    {
                        kv.Value.ApplyTheme(_pal);
                    }
                    ApplyInlinePanelTheme();
                    _scrollHost.Invalidate();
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

        private static bool IsAuxTask(string taskId)
        {
            return taskId == "dimension" || taskId == "overlap" || taskId == "clean_impurity";
        }

        private Label CreateGroupLabel(string text)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Font = ThemePalette.CreateFont("small", FontStyle.Bold);
            lbl.ForeColor = _pal.Hint;
            lbl.BackColor = _pal.Bg;
            lbl.AutoEllipsis = true;
            lbl.TextAlign = ContentAlignment.BottomLeft;
            lbl.Padding = new Padding(S(4), 0, S(4), S(2));
            return lbl;
        }

        private SurfaceCard CreateGroupCard()
        {
            SurfaceCard card = new SurfaceCard();
            card.CornerRadius = S(8);
            card.ShowShadow = false;
            card.ApplyTheme(_pal);
            return card;
        }

        private void BuildRowsFromRegistry()
        {
            List<TaskSpec> specs = TaskRegistry.ListCadTaskSpecs(SettingsSchema.DEFAULT_TASK_CARD_ORDER);
            _rowsById.Clear();
            _order.Clear();
            Win32WindowHelper.ClearAndDisposeChildren(_scrollHost);
            _inlinePanel = null;

            _coreGroupLabel = CreateGroupLabel("核心加工");
            _coreGroupLabel.MouseWheel += OnChildMouseWheel;
            _coreGroupCard = CreateGroupCard();
            _coreGroupCard.MouseWheel += OnChildMouseWheel;
            _auxGroupLabel = CreateGroupLabel("标注与清理");
            _auxGroupLabel.MouseWheel += OnChildMouseWheel;
            _auxGroupCard = CreateGroupCard();
            _auxGroupCard.MouseWheel += OnChildMouseWheel;

            _scrollHost.Controls.Add(_coreGroupLabel);
            _scrollHost.Controls.Add(_coreGroupCard);
            _scrollHost.Controls.Add(_auxGroupLabel);
            _scrollHost.Controls.Add(_auxGroupCard);

            for (int i = 0; i < specs.Count; i++)
            {
                TaskSpec spec = specs[i];
                bool isAux = IsAuxTask(spec.TaskId);
                bool isQuickEdit = IsInlineEditableTask(spec.TaskId);
                string defChip = DefaultChipText(spec.TaskId);

                TaskRowControl row = new TaskRowControl(spec.TaskId, spec.Title, i + 1, isAux, isQuickEdit, _pal);
                row.SetChip(defChip, Color.Empty);
                row.TaskClicked += OnRowTaskClicked;
                row.GearClicked += OnRowGearClicked;
                row.ChipClicked += OnRowChipClicked;
                row.MouseWheel += OnChildMouseWheel;

                _toolTip.SetToolTip(row, BuildRowTooltip(spec.TaskId, spec.Title, defChip, isQuickEdit));
                _rowsById[spec.TaskId] = row;
                _order.Add(spec.TaskId);
                if (isAux)
                {
                    _auxGroupCard.Controls.Add(row);
                }
                else
                {
                    _coreGroupCard.Controls.Add(row);
                }
            }

            if (_selectedIndex >= _order.Count) _selectedIndex = -1;
            UpdateRowSelectedStates();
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
            if (_scrollHost == null || _scrollHost.IsDisposed || _coreGroupCard == null || _auxGroupCard == null) return;
            int hostW = _scrollHost.ClientSize.Width;
            if (hostW < S(80)) return;

            int padX = S(OUTER_PAD_X);
            int padY = S(OUTER_PAD_Y);
            int grpGap = S(GROUP_GAP);
            int grpPadV = S(GROUP_PAD_V);
            int lblH = S(GetTierPx(20, 22, 24));
            int rowH = S(GetTierPx(39, 43, 47));
            int inlineH = MeasureInlineEditorHeight();
            int innerW = Math.Max(S(160), hostW - padX * 2);

            List<TaskRowControl> coreRows = new List<TaskRowControl>();
            List<TaskRowControl> auxRows = new List<TaskRowControl>();
            for (int i = 0; i < _order.Count; i++)
            {
                TaskRowControl row;
                if (!_rowsById.TryGetValue(_order[i], out row)) continue;
                row.DisplayNumber = i + 1;
                if (row.IsAux) auxRows.Add(row);
                else coreRows.Add(row);
            }

            bool inlineActive = (!string.IsNullOrEmpty(_expandedTaskId) && _inlinePanel != null && !_inlinePanel.IsDisposed && _inlinePanel.Visible);
            bool inlineInAux = inlineActive && IsAuxTask(_expandedTaskId);
            int coreCardH = grpPadV * 2 + coreRows.Count * rowH + (inlineActive && !inlineInAux ? inlineH : 0);
            int auxCardH = grpPadV * 2 + auxRows.Count * rowH + (inlineActive && inlineInAux ? inlineH : 0);
            int totalContentH = padY * 2 + lblH + coreCardH + grpGap + lblH + auxCardH;

            int prevMaxScrollY = _maxScrollY;
            _maxScrollY = Math.Max(0, totalContentH - _scrollHost.ClientSize.Height);
            if (_scrollOffsetY > _maxScrollY) _scrollOffsetY = _maxScrollY;
            if (_scrollOffsetY < 0) _scrollOffsetY = 0;

            int y = padY - _scrollOffsetY;

            _scrollHost.SuspendLayout();
            _coreGroupCard.SuspendLayout();
            _auxGroupCard.SuspendLayout();
            try
            {
                _coreGroupLabel.SetBounds(padX, y, innerW, lblH);
                y += lblH;

                _coreGroupCard.SetBounds(padX, y, innerW, coreCardH);
                LayoutGroupRows(_coreGroupCard, coreRows, innerW, grpPadV, rowH, inlineActive && !inlineInAux ? inlineH : 0);
                y += coreCardH + grpGap;

                _auxGroupLabel.SetBounds(padX, y, innerW, lblH);
                y += lblH;

                _auxGroupCard.SetBounds(padX, y, innerW, auxCardH);
                LayoutGroupRows(_auxGroupCard, auxRows, innerW, grpPadV, rowH, inlineActive && inlineInAux ? inlineH : 0);
            }
            finally
            {
                _auxGroupCard.ResumeLayout(false);
                _coreGroupCard.ResumeLayout(false);
                _scrollHost.ResumeLayout(false);
            }

            if (_maxScrollY != prevMaxScrollY)
            {
                _scrollHost.Invalidate();
            }
        }

        private bool HandleScrollWheel(int delta)
        {
            if (_maxScrollY <= 0 || delta == 0) return false;
            int step = Math.Max(1, S(36));
            int move = -(delta * step) / 120;
            if (move == 0) move = (delta > 0) ? -1 : 1;
            int next = _scrollOffsetY + move;
            if (next < 0) next = 0;
            if (next > _maxScrollY) next = _maxScrollY;
            if (next == _scrollOffsetY) return false;
            _scrollOffsetY = next;
            if (_selectedIndex >= _order.Count) _selectedIndex = -1;
            UpdateRowSelectedStates();
            RelayoutRows();
            _scrollHost.Invalidate();
            return true;
        }

        private void OnChildMouseWheel(object sender, MouseEventArgs e)
        {
            if (ShouldSkipWheelForCombo(sender)) return;
            if (HandleScrollWheel(e.Delta))
            {
                HandledMouseEventArgs hme = e as HandledMouseEventArgs;
                if (hme != null) hme.Handled = true;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (ShouldSkipWheelForCombo(null))
            {
                base.OnMouseWheel(e);
                return;
            }
            if (HandleScrollWheel(e.Delta))
            {
                HandledMouseEventArgs hme = e as HandledMouseEventArgs;
                if (hme != null) hme.Handled = true;
                return;
            }
            base.OnMouseWheel(e);
        }

        private void OnScrollHostPaint(object sender, PaintEventArgs e)
        {
            if (_maxScrollY <= 0 || _scrollHost == null || _scrollHost.IsDisposed) return;
            int viewH = _scrollHost.ClientSize.Height;
            int viewW = _scrollHost.ClientSize.Width;
            int padY = S(OUTER_PAD_Y);
            int totalH = viewH + _maxScrollY;
            if (viewH <= padY * 2 || totalH <= 0) return;

            int trackTop = padY;
            int trackH = viewH - padY * 2;
            int thumbH = (int)((long)trackH * viewH / totalH);
            int minThumbH = S(24);
            if (thumbH < minThumbH) thumbH = minThumbH;
            if (thumbH > trackH) thumbH = trackH;

            int maxThumbMove = trackH - thumbH;
            int thumbY = trackTop + (maxThumbMove > 0 ? (int)((long)maxThumbMove * _scrollOffsetY / _maxScrollY) : 0);
            int barW = Math.Max(2, S(3));
            int barX = viewW - S(4);
            if (barX < 0) return;

            using (SolidBrush br = new SolidBrush(_pal.Muted))
            {
                e.Graphics.FillRectangle(br, barX, thumbY, barW, thumbH);
            }
        }

        private void LayoutGroupRows(SurfaceCard groupCard, List<TaskRowControl> rows, int cardW, int padV, int rowH, int inlineH)
        {
            int rowLeft = 2;
            int rowW = Math.Max(S(140), cardW - 4);
            int cy = padV;
            for (int i = 0; i < rows.Count; i++)
            {
                TaskRowControl row = rows[i];
                bool isExpandedHere = (inlineH > 0 && _expandedTaskId != null && row.TaskId == _expandedTaskId && _inlinePanel != null && !_inlinePanel.IsDisposed);
                bool isLast = (i == rows.Count - 1);
                row.ShowBottomDivider = !isLast && !isExpandedHere;
                row.SetBounds(rowLeft, cy, rowW, rowH);
                cy += rowH;

                if (isExpandedHere)
                {
                    if (_inlinePanel.Parent != groupCard)
                    {
                        groupCard.Controls.Add(_inlinePanel);
                    }
                    _inlineHasBottomDivider = !isLast;
                    _inlinePanel.SetBounds(1, cy, Math.Max(S(140), cardW - 2), inlineH);
                    LayoutInlineEditorControls();
                    _inlinePanel.Invalidate();
                    cy += inlineH;
                }
            }
        }

        private void OnRowTaskClicked(object sender, TaskCardActionEventArgs e)
        {
            if (_runningTaskId != null) return;
            int idx = _order.IndexOf(e.TaskId);
            if (idx >= 0) SelectIndex(idx);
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
            int idx = _order.IndexOf(e.TaskId);
            if (idx >= 0) SelectIndex(idx);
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
        /// T3 flat borderless row inside a grouped SurfaceCard (double-buffered, ClearTypeGridFit, zero hover bounce).
        /// </summary>
        private sealed class TaskRowControl : Control
        {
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
            private bool _selected = false;
            private bool _running = false;
            private int _progress = -1;
            private bool _done = false;
            private bool _showBottomDivider = true;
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
                BackColor = _pal.CardBg;
                RebuildFonts();
            }

            public string ChipText { get { return _chipText ?? ""; } }

            public bool Selected
            {
                get { return _selected; }
                set
                {
                    if (_selected != value)
                    {
                        _selected = value;
                        Invalidate();
                    }
                }
            }

            public bool ShowBottomDivider
            {
                get { return _showBottomDivider; }
                set
                {
                    if (_showBottomDivider != value)
                    {
                        _showBottomDivider = value;
                        Invalidate();
                    }
                }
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
                BackColor = _pal.CardBg;
                Invalidate();
            }

            public void RefreshFonts()
            {
                RebuildFonts();
                Invalidate();
            }

            private void RebuildFonts()
            {
                _badgeFont = ThemePalette.CreateFont("small", FontStyle.Regular);
                _titleFont = ThemePalette.CreateFont("card_title", FontStyle.Bold);
                _chipFont = ThemePalette.CreateFont("small", FontStyle.Regular);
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
                using (SolidBrush bgBr = new SolidBrush(pal.CardBg))
                {
                    g.FillRectangle(bgBr, ClientRectangle);
                }

                Color fillBg = _running ? pal.RunningSoft
                    : (_pressed ? pal.CardPress
                    : (_selected ? UiDrawHelper.MixColor(pal.BrandBlue, _hovered ? pal.CardHover : pal.CardBg, _hovered ? 0.87f : 0.90f)
                    : (_hovered ? pal.CardHover : pal.CardBg)));
                Color dotColor = _running ? pal.RunningBorder
                    : (_done ? pal.Success
                    : (IsAux ? pal.AuxAccent : pal.BrandBlue));

                SmoothingMode oldS = g.SmoothingMode;
                PixelOffsetMode oldP = g.PixelOffsetMode;
                TextRenderingHint oldT = g.TextRenderingHint;
                UiDrawHelper.ConfigureHighQuality(g);
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                try
                {
                    Rectangle rect = new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height));
                    int fillH = _showBottomDivider ? Math.Max(1, rect.Height - 1) : rect.Height;
                    Rectangle fillRect = new Rectangle(S(2), 0, Math.Max(1, rect.Width - S(4)), fillH);
                    if (_running || _selected || _pressed || _hovered)
                    {
                        UiDrawHelper.FillRoundedRect(g, fillBg, fillRect, S(4));
                        Rectangle bdRect = new Rectangle(fillRect.X, fillRect.Y, Math.Max(1, fillRect.Width - 1), Math.Max(1, fillRect.Height - 1));
                        if (_selected && !_running)
                        {
                            UiDrawHelper.DrawRoundedRect(g, pal.BrandBlueBorder, bdRect, S(4), 1.0f);
                            UiDrawHelper.DrawActiveLeftIndicator(g, fillRect, pal.BrandBlue);
                        }
                        else if (_running)
                        {
                            UiDrawHelper.DrawActiveLeftIndicator(g, fillRect, pal.RunningBorder);
                        }
                        else
                        {
                            UiDrawHelper.DrawRoundedRect(g, pal.CardHoverBorder, bdRect, S(4), 1.0f);
                        }
                    }

                    TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    TextFormatFlags leftFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

                    // Left anti-aliased signal dot
                    int dotSz = S(5);
                    int dotX = S(9);
                    int dotY = (fillH - dotSz) / 2;
                    using (SolidBrush dotBr = new SolidBrush(dotColor))
                    {
                        g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);
                    }

                    // Compact keyboard shortcut micro keycap 1-8
                    int keyW = S(GetTierPx(18, 19, 20));
                    int keyH = S(GetTierPx(18, 19, 20));
                    Rectangle keyRect = new Rectangle(dotX + dotSz + S(4), (fillH - keyH) / 2, keyW, keyH);
                    UiDrawHelper.DrawKeyCap(g, _displayNumber.ToString(), _badgeFont, keyRect, pal);

                    // Always-visible right gear button
                    int gearSz = S(GetTierPx(26, 28, 30));
                    _gearRect = new Rectangle(rect.Right - S(6) - gearSz, (fillH - gearSz) / 2, gearSz, gearSz);
                    if (_running)
                    {
                        _gearRect = Rectangle.Empty;
                        Rectangle runBadge = new Rectangle(rect.Right - S(58), (fillH - S(22)) / 2, S(50), S(22));
                        UiDrawHelper.FillRoundedRect(g, pal.RunningSoft, runBadge, S(5));
                        TextRenderer.DrawText(g, _progress >= 0 ? (_progress + "%") : "运行中", _chipFont, runBadge, pal.RunningFg, centerFlags);
                    }
                    else
                    {
                        Color gBg = _gearHot ? pal.GearHoverBg : Color.Transparent;
                        Color gFg = _gearHot ? pal.GearHoverFg : pal.GearFg;
                        if (_gearHot)
                        {
                            UiDrawHelper.FillRoundedRect(g, gBg, _gearRect, S(5));
                        }
                        VectorIcons.DrawGearIcon(g, _gearRect.X + gearSz * 0.5f, _gearRect.Y + gearSz * 0.5f,
                            Sf(6.0f), Sf(4.1f), Sf(1.9f), gFg, _gearHot ? gBg : fillBg);
                    }

                    int rightEdge = _running ? (rect.Right - S(62)) : (_gearRect.Left - S(4));
                    int titleX = keyRect.Right + S(5);
                    int availW = Math.Max(S(50), rightEdge - titleX);

                    Size titleMeasure = TextRenderer.MeasureText(g, Title, _titleFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    int arrowSpace = IsQuickEdit ? S(13) : 0;
                    int chipPadX = IsQuickEdit ? S(6) : S(2);
                    string fullChip = _chipText ?? "";
                    Size fullChipMeasure = TextRenderer.MeasureText(g, fullChip, _chipFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    int fullChipW = fullChipMeasure.Width + chipPadX * 2 + arrowSpace;

                    string drawnChip = fullChip;
                    int desiredChipW = fullChipW;
                    if (titleMeasure.Width + S(8) + fullChipW > availW)
                    {
                        drawnChip = BuildCompactChipText();
                        Size compactMeasure = TextRenderer.MeasureText(g, drawnChip, _chipFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                        desiredChipW = compactMeasure.Width + chipPadX * 2 + arrowSpace;
                    }

                    int maxChipW = Math.Max(S(40), availW - titleMeasure.Width - S(6));
                    int chipW = Math.Min(desiredChipW, maxChipW);
                    if (chipW < S(36)) chipW = 0;

                    if (chipW > 0)
                    {
                        int chipH = S(GetTierPx(22, 24, 26));
                        _chipRect = new Rectangle(rightEdge - chipW, (fillH - chipH) / 2, chipW, chipH);
                        if (IsQuickEdit)
                        {
                            Color cBg = _expanded ? pal.BrandBlueSoft : (_chipHot ? pal.QChipHoverBg : pal.QChipBg);
                            Color cBd = _expanded ? pal.BrandBlue : (_chipHot ? pal.QChipHoverBorder : pal.QChipBorder);
                            Color cFg = _expanded ? pal.BrandBlue : pal.QChipFg;
                            UiDrawHelper.FillRoundedRect(g, cBg, _chipRect, S(5));
                            UiDrawHelper.DrawRoundedRect(g, cBd, _chipRect, S(5), 1.0f);
                            Rectangle txtRect = new Rectangle(
                                _chipRect.X + chipPadX,
                                _chipRect.Y,
                                Math.Max(S(10), _chipRect.Width - chipPadX - arrowSpace - S(2)),
                                _chipRect.Height);
                            TextRenderer.DrawText(g, drawnChip, _chipFont, txtRect, cFg, leftFlags);

                            Rectangle arrRect = new Rectangle(_chipRect.Right - S(14), _chipRect.Y, S(11), _chipRect.Height);
                            if (_expanded) DrawChevronUp(g, arrRect, pal.BrandBlue);
                            else UiDrawHelper.DrawChevronDown(g, arrRect, cFg);
                        }
                        else
                        {
                            Rectangle txtRect = new Rectangle(_chipRect.X + chipPadX, _chipRect.Y, Math.Max(S(10), _chipRect.Width - chipPadX * 2), _chipRect.Height);
                            TextRenderer.DrawText(g, drawnChip, _chipFont, txtRect, pal.Hint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                        }
                    }
                    else
                    {
                        _chipRect = Rectangle.Empty;
                    }

                    int titleW = Math.Max(S(40), (chipW > 0 ? (_chipRect.Left - S(5)) : rightEdge) - titleX);
                    Rectangle titleRect = new Rectangle(titleX, 0, titleW, fillH);
                    TextRenderer.DrawText(g, Title, _titleFont, titleRect, pal.Text, leftFlags);

                    // 1px inset horizontal fine divider
                    if (_showBottomDivider && Width > S(24))
                    {
                        g.SmoothingMode = SmoothingMode.Default;
                        int divPad = S(10);
                        using (Pen divPen = new Pen(pal.Divider, 1.0f))
                        {
                            g.DrawLine(divPen, divPad, Height - 1, Width - divPad - 1, Height - 1);
                        }
                    }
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
