using System;
using System.Collections.Generic;
using System.Drawing;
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
    /// Standalone 8-card CAD action list (tasks 1-8) with crisp group headers.
    /// Group 1 (核心加工): 5 standalone rounded cards plus seamless inline accordion for tasks 2/3/5.
    /// Group 2 (标注与清理): 3 standalone rounded cards.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class CadHomeGrid : UserControl
    {
        private const int PAD_H = 10;
        private const int PAD_TOP = 8;
        private const int PAD_BOTTOM = 10;
        private const int CARD_GAP = 6;
        private const int HEADER_GAP = 5;
        private const int GROUP_GAP = 10;

        private readonly Dictionary<string, CadTaskCardControl> _rowsById;
        private readonly List<string> _order;
        private readonly Panel _scrollHost;
        private readonly ToolTip _toolTip;

        private CadGroupHeaderControl _coreGroupHeader;
        private CadGroupHeaderControl _auxGroupHeader;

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
            _rowsById = new Dictionary<string, CadTaskCardControl>(StringComparer.Ordinal);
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
            foreach (KeyValuePair<string, CadTaskCardControl> kv in _rowsById)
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
            foreach (KeyValuePair<string, CadTaskCardControl> kv in _rowsById)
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
            CadTaskCardControl row;
            if (taskId != null && _rowsById.TryGetValue(taskId, out row))
            {
                row.SetChip(summaryText, dotColor);
                string tip = BuildRowTooltip(row.TaskId, row.Title, summaryText, row.IsQuickEdit);
                _toolTip.SetToolTip(row, tip);
            }
        }

        public string GetChipText(string taskId)
        {
            CadTaskCardControl row;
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
            foreach (KeyValuePair<string, CadTaskCardControl> kv in _rowsById)
            {
                bool isThis = (_runningTaskId != null && kv.Key == _runningTaskId);
                kv.Value.SetRunning(isThis, isThis ? progressPercent : -1);
            }
        }

        public void SetTaskDone(string taskId, bool done)
        {
            CadTaskCardControl row;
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
            if (_coreGroupHeader != null) _coreGroupHeader.RefreshFonts();
            if (_auxGroupHeader != null) _auxGroupHeader.RefreshFonts();
            foreach (KeyValuePair<string, CadTaskCardControl> kv in _rowsById)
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
                    if (_coreGroupHeader != null) _coreGroupHeader.ApplyTheme(_pal);
                    if (_auxGroupHeader != null) _auxGroupHeader.ApplyTheme(_pal);
                    foreach (KeyValuePair<string, CadTaskCardControl> kv in _rowsById)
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

        internal static int GetTierPx(int stdPx, int largePx, int xlargePx)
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

        private void BuildRowsFromRegistry()
        {
            List<TaskSpec> specs = TaskRegistry.ListCadTaskSpecs(SettingsSchema.DEFAULT_TASK_CARD_ORDER);
            _rowsById.Clear();
            _order.Clear();
            Win32WindowHelper.ClearAndDisposeChildren(_scrollHost);
            _inlinePanel = null;

            _coreGroupHeader = new CadGroupHeaderControl("核心加工", "0 项", false, _pal);
            _coreGroupHeader.MouseWheel += OnChildMouseWheel;
            _auxGroupHeader = new CadGroupHeaderControl("标注与清理", "0 项", true, _pal);
            _auxGroupHeader.MouseWheel += OnChildMouseWheel;

            _scrollHost.Controls.Add(_coreGroupHeader);
            _scrollHost.Controls.Add(_auxGroupHeader);

            int coreCount = 0;
            int auxCount = 0;
            for (int i = 0; i < specs.Count; i++)
            {
                TaskSpec spec = specs[i];
                bool isAux = IsAuxTask(spec.TaskId);
                bool isQuickEdit = IsInlineEditableTask(spec.TaskId);
                string defChip = DefaultChipText(spec.TaskId);

                CadTaskCardControl row = new CadTaskCardControl(spec.TaskId, spec.Title, i + 1, isAux, isQuickEdit, _pal);
                row.SetChip(defChip, Color.Empty);
                row.TaskClicked += OnRowTaskClicked;
                row.GearClicked += OnRowGearClicked;
                row.ChipClicked += OnRowChipClicked;
                row.MouseWheel += OnChildMouseWheel;

                _toolTip.SetToolTip(row, BuildRowTooltip(spec.TaskId, spec.Title, defChip, isQuickEdit));
                _rowsById[spec.TaskId] = row;
                _order.Add(spec.TaskId);
                _scrollHost.Controls.Add(row);

                if (isAux) auxCount++;
                else coreCount++;
            }

            _coreGroupHeader.CountText = coreCount + " 项";
            _auxGroupHeader.CountText = auxCount + " 项";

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
            foreach (KeyValuePair<string, CadTaskCardControl> kv in _rowsById)
            {
                kv.Value.SetExpanded(_expandedTaskId != null && kv.Key == _expandedTaskId);
            }
        }

        private int MeasureGroupHeight(List<CadTaskCardControl> rows, int rowH, int cardGap, int inlineH)
        {
            int h = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                h += rowH;
                bool expandedHere = (inlineH > 0 && _expandedTaskId != null && rows[i].TaskId == _expandedTaskId);
                if (expandedHere) h += inlineH;
                if (i < rows.Count - 1) h += cardGap;
            }
            return h;
        }

        private void RelayoutRows()
        {
            if (_scrollHost == null || _scrollHost.IsDisposed || _coreGroupHeader == null || _auxGroupHeader == null) return;
            int hostW = _scrollHost.ClientSize.Width;
            if (hostW < S(80)) return;

            int padH = S(PAD_H);
            int padTop = S(PAD_TOP);
            int padBot = S(PAD_BOTTOM);
            int cardGap = S(CARD_GAP);
            int hdrGap = S(HEADER_GAP);
            int grpGap = S(GROUP_GAP);
            int hdrH = S(GetTierPx(20, 22, 24));
            int rowH = S(GetTierPx(39, 42, 46));
            int inlineH = MeasureInlineEditorHeight();
            int cardW = Math.Max(S(160), hostW - padH * 2);

            List<CadTaskCardControl> coreRows = new List<CadTaskCardControl>();
            List<CadTaskCardControl> auxRows = new List<CadTaskCardControl>();
            for (int i = 0; i < _order.Count; i++)
            {
                CadTaskCardControl row;
                if (!_rowsById.TryGetValue(_order[i], out row)) continue;
                row.DisplayNumber = i + 1;
                if (row.IsAux) auxRows.Add(row);
                else coreRows.Add(row);
            }

            _coreGroupHeader.CountText = coreRows.Count + " 项";
            _auxGroupHeader.CountText = auxRows.Count + " 项";

            bool inlineActive = (!string.IsNullOrEmpty(_expandedTaskId) && _inlinePanel != null && !_inlinePanel.IsDisposed && _inlinePanel.Visible);
            int activeInlineH = inlineActive ? inlineH : 0;

            int coreH = MeasureGroupHeight(coreRows, rowH, cardGap, activeInlineH);
            int auxH = MeasureGroupHeight(auxRows, rowH, cardGap, activeInlineH);
            int totalContentH = padTop + hdrH + hdrGap + coreH + grpGap + hdrH + hdrGap + auxH + padBot;

            int prevMaxScrollY = _maxScrollY;
            _maxScrollY = Math.Max(0, totalContentH - _scrollHost.ClientSize.Height);
            if (_scrollOffsetY > _maxScrollY) _scrollOffsetY = _maxScrollY;
            if (_scrollOffsetY < 0) _scrollOffsetY = 0;

            int y = padTop - _scrollOffsetY;

            _scrollHost.SuspendLayout();
            try
            {
                _coreGroupHeader.SetBounds(padH, y, cardW, hdrH);
                y += hdrH + hdrGap;
                y = LayoutStandaloneGroup(coreRows, padH, y, cardW, rowH, cardGap, activeInlineH);
                y += grpGap;

                _auxGroupHeader.SetBounds(padH, y, cardW, hdrH);
                y += hdrH + hdrGap;
                LayoutStandaloneGroup(auxRows, padH, y, cardW, rowH, cardGap, activeInlineH);
            }
            finally
            {
                _scrollHost.ResumeLayout(false);
            }

            if (_maxScrollY != prevMaxScrollY)
            {
                _scrollHost.Invalidate();
            }
        }

        private int LayoutStandaloneGroup(
            List<CadTaskCardControl> rows,
            int padH,
            int startY,
            int cardW,
            int rowH,
            int cardGap,
            int inlineH)
        {
            int cy = startY;
            for (int i = 0; i < rows.Count; i++)
            {
                CadTaskCardControl row = rows[i];
                bool isExpandedHere = (inlineH > 0 && _expandedTaskId != null && row.TaskId == _expandedTaskId && _inlinePanel != null && !_inlinePanel.IsDisposed);
                row.SetBounds(padH, cy, cardW, rowH);
                cy += rowH;

                if (isExpandedHere)
                {
                    if (_inlinePanel.Parent != _scrollHost)
                    {
                        _scrollHost.Controls.Add(_inlinePanel);
                    }
                    // Strictly flush at card.Bottom: 0px overlap between siblings.
                    _inlinePanel.SetBounds(padH, cy, cardW, inlineH);
                    LayoutInlineEditorControls();
                    _inlinePanel.Invalidate();
                    cy += inlineH;
                }

                if (i < rows.Count - 1)
                {
                    cy += cardGap;
                }
            }
            return cy;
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
            e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (_maxScrollY <= 0 || _scrollHost == null || _scrollHost.IsDisposed) return;
            int viewH = _scrollHost.ClientSize.Height;
            int viewW = _scrollHost.ClientSize.Width;
            int padTop = S(PAD_TOP);
            int padBot = S(PAD_BOTTOM);
            int totalH = viewH + _maxScrollY;
            if (viewH <= padTop + padBot || totalH <= 0) return;

            int trackTop = padTop;
            int trackH = viewH - padTop - padBot;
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
            CadTaskCardControl row;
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
            CadTaskCardControl row;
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
    }
}
