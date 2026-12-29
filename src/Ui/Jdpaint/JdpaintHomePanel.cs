using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using PureCS.Jdpaint;

namespace PureCS.Ui.Jdpaint
{
    public sealed class JdpaintSettingsTabEventArgs : EventArgs
    {
        public readonly string TabKey;
        public JdpaintSettingsTabEventArgs(string tabKey) { TabKey = tabKey ?? ""; }
    }

    public sealed class JdpaintChipClickEventArgs : EventArgs
    {
        public readonly Rectangle ScreenBounds;
        public JdpaintChipClickEventArgs(Rectangle screenBounds) { ScreenBounds = screenBounds; }
    }

    /// <summary>
    /// T3 grouped hairline JDPaint 5.21 home workspace panel matching CadHomeGrid style.
    /// Layout:
    /// - Group header ("精雕任务") directly at top + single flat SurfaceCard containing:
    ///   1. 设起点并生成刀路 (with permanent inline template dropdown directly below)
    ///   2. 模板悬浮窗 (with status pill badge)
    /// - Transient bottom run bar (hidden while idle)
    /// Compatible with Windows XP and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class JdpaintHomePanel : UserControl, IThemeAwareControl
    {
        private const int OUTER_PAD_X = 8;
        private const int OUTER_PAD_Y = 8;
        private const int GROUP_PAD_V = 3;

        private readonly JdpaintWorkspaceController _controller;
        private readonly float _dpiScale;
        private ThemePalette _pal;
        private string _lastAppliedFontScale = null;
        private bool _suppressComboEvent = false;
        private int _scrollOffsetY = 0;
        private int _maxScrollY = 0;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private float Sf(float px) { return px * _dpiScale; }

        private JdpaintFloatingBarForm _floatingBar;
        private JdpaintSchemeEditorForm _schemeEditor;
        private MainForm _hostMainForm;

        private Panel _scrollHost;
        private Panel _contentHost;
        private ToolTip _toolTip;

        // T3 grouped hairline card
        private Label _groupLabel;
        private SurfaceCard _taskCard;
        private JdpaintTaskRowControl _generateRow;
        private Panel _tplRow;
        private Label _tplLabel;
        private ModernComboBox _tplCombo;
        private JdpaintTaskRowControl _floatingRow;

        // Transient run bar (only visible when busy / warning / danger)
        private Panel _runBarDivider;
        private Panel _runBar;
        private Label _runStatusLabel;
        private RoundedButton _cancelBtn;

        private string _generateChipCache = "";
        private string _floatingBadgeCache = "已开启";
        private int _selectedRowIndex = 0;
        private readonly Dictionary<Control, string> _toolTipCache = new Dictionary<Control, string>();

        public event EventHandler<JdpaintSettingsTabEventArgs> SettingsTabRequested;
        public event EventHandler FloatingBarToggled;

        public JdpaintHomePanel(JdpaintWorkspaceController controller)
        {
            if (controller == null) throw new ArgumentNullException("controller");
            _controller = controller;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _pal = ThemePalette.Current;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            BuildLayout();
            SyncFromController();
            ApplyTheme(_pal);
            RelayoutAll();

            _controller.StateChanged += OnControllerSyncEvent;
            _controller.TemplatesChanged += OnControllerSyncEvent;
            _controller.BusyChanged += OnControllerSyncEvent;
            _controller.RunStatusChanged += OnControllerRunStatusChanged;
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public JdpaintWorkspaceController Controller { get { return _controller; } }
        public JdpaintFloatingBarForm FloatingBar { get { return _floatingBar; } }
        public JdpaintSchemeEditorForm SchemeEditor { get { return _schemeEditor; } }
        public string GenerateCardChipText { get { return _generateChipCache; } }
        public string FloatingBarCardBadgeText { get { return _floatingBadgeCache; } }

        public void AttachHostMainForm(MainForm mainForm)
        {
            _hostMainForm = mainForm;
            _controller.AttachMainForm(mainForm);
        }

        private static int GetTierPx(int stdPx, int largePx, int xlargePx)
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return xlargePx;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return stdPx;
            return largePx;
        }

        private void BuildLayout()
        {
            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 380;
            _toolTip.ReshowDelay = 160;

            // Transient bottom run bar
            _runBar = new Panel();
            _runBar.Dock = DockStyle.Bottom;
            _runBar.Height = S(34);
            _runBar.Padding = new Padding(S(8), S(4), S(6), S(4));
            _runBar.Visible = false;
            Win32WindowHelper.EnableDoubleBuffer(_runBar);

            _cancelBtn = new RoundedButton();
            _cancelBtn.Text = "取消 (Esc)";
            _cancelBtn.Variant = UiButtonVariant.Danger;
            _cancelBtn.CornerRadius = S(6);
            _cancelBtn.Dock = DockStyle.Right;
            _cancelBtn.Width = S(GetTierPx(78, 86, 94));
            _cancelBtn.Visible = false;
            _cancelBtn.Click += delegate { _controller.RequestCancel(); };

            _runStatusLabel = new Label();
            _runStatusLabel.Text = _controller.RunStatusText ?? "";
            _runStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _runStatusLabel.ForeColor = _pal.InfoFg;
            _runStatusLabel.BackColor = _pal.StatusBg;
            _runStatusLabel.Dock = DockStyle.Fill;
            _runStatusLabel.AutoEllipsis = true;
            _runBar.Controls.Add(_runStatusLabel);
            _runBar.Controls.Add(_cancelBtn);

            _runBarDivider = new Panel();
            _runBarDivider.Dock = DockStyle.Bottom;
            _runBarDivider.Height = 1;
            _runBarDivider.Visible = false;

            // Scroll host (manual wheel scrolling avoids vertical scrollbar shrinking card width)
            _scrollHost = new Panel();
            _scrollHost.Dock = DockStyle.Fill;
            _scrollHost.AutoScroll = false;
            _scrollHost.Tag = UiSmokeAuditor.CUSTOM_VSCROLL_TAG;
            _scrollHost.Resize += delegate { RelayoutAll(); };
            _scrollHost.MouseWheel += OnContentMouseWheel;
            Win32WindowHelper.EnableDoubleBuffer(_scrollHost);

            _contentHost = new Panel();
            _contentHost.Location = Point.Empty;
            _contentHost.MouseWheel += OnContentMouseWheel;
            Win32WindowHelper.EnableDoubleBuffer(_contentHost);
            _scrollHost.Controls.Add(_contentHost);

            // 1. Group header (same role/style as CadHomeGrid.CreateGroupLabel)
            _groupLabel = new Label();
            _groupLabel.Text = "精雕任务";
            _groupLabel.Font = ThemePalette.CreateFont("small", FontStyle.Bold);
            _groupLabel.ForeColor = _pal.Hint;
            _groupLabel.BackColor = _pal.Bg;
            _groupLabel.AutoEllipsis = true;
            _groupLabel.TextAlign = ContentAlignment.BottomLeft;
            _groupLabel.Padding = new Padding(S(4), 0, S(4), S(2));

            // 2. Single flat SurfaceCard matching CadHomeGrid
            _taskCard = new SurfaceCard();
            _taskCard.CornerRadius = S(8);
            _taskCard.ShowShadow = false;
            _taskCard.ApplyTheme(_pal);

            _generateRow = new JdpaintTaskRowControl(1, "设起点并生成刀路", _pal);
            _generateRow.ShowBottomDivider = false;
            _generateRow.Selected = true;
            _generateRow.RowClicked += delegate { SelectTaskRow(0, false); OnGenerateClicked(); };
            _generateRow.GearClicked += delegate { SelectTaskRow(0, false); RaiseSettingsTab("jdp.hotkey"); };
            _generateRow.GotFocus += delegate { SelectTaskRow(0, false); };

            // Permanent inline template dropdown row inside Task Card 1 zone
            _tplRow = new Panel();
            _tplRow.Paint += OnTemplateRowPaint;
            Win32WindowHelper.EnableDoubleBuffer(_tplRow);

            _tplLabel = new Label();
            _tplLabel.Text = "模板";
            _tplLabel.TextAlign = ContentAlignment.MiddleLeft;
            _tplLabel.AutoEllipsis = false;

            _tplCombo = new ModernComboBox();
            _tplCombo.IntegralHeight = false;
            _tplCombo.MaxDropDownItems = 12;
            _tplCombo.SelectedIndexChanged += OnTemplateComboChanged;

            _tplRow.Controls.Add(_tplLabel);
            _tplRow.Controls.Add(_tplCombo);

            _floatingRow = new JdpaintTaskRowControl(2, "模板悬浮窗", _pal);
            _floatingRow.ShowBottomDivider = false;
            _floatingRow.Selected = false;
            _floatingRow.RowClicked += delegate { SelectTaskRow(1, false); ToggleFloatingBar(true); };
            _floatingRow.GearClicked += delegate { SelectTaskRow(1, false); RaiseSettingsTab("jdp.methods"); };
            _floatingRow.GotFocus += delegate { SelectTaskRow(1, false); };

            _taskCard.Controls.Add(_generateRow);
            _taskCard.Controls.Add(_tplRow);
            _taskCard.Controls.Add(_floatingRow);

            _contentHost.Controls.Add(_groupLabel);
            _contentHost.Controls.Add(_taskCard);

            Controls.Add(_scrollHost);
            Controls.Add(_runBarDivider);
            Controls.Add(_runBar);
        }

        private void OnContentMouseWheel(object sender, MouseEventArgs e)
        {
            HandledMouseEventArgs hme = e as HandledMouseEventArgs;
            if (hme != null && hme.Handled) return;
            if (_maxScrollY <= 0) return;
            int step = S(28);
            int delta = (e.Delta > 0) ? -step : step;
            int next = Math.Max(0, Math.Min(_maxScrollY, _scrollOffsetY + delta));
            if (next != _scrollOffsetY)
            {
                _scrollOffsetY = next;
                if (_contentHost != null && !_contentHost.IsDisposed)
                {
                    _contentHost.Top = -_scrollOffsetY;
                }
                if (hme != null) hme.Handled = true;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            OnContentMouseWheel(this, e);
        }

        private void OnTemplateRowPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.CardBg);

            // 3px vertical guide accent bar establishing parent-child hierarchy under Task 1
            int barW = Math.Max(2, S(3));
            int barX = S(10);
            int barTop = S(4);
            int barH = Math.Max(S(10), _tplRow.Height - S(9));
            Rectangle guideRect = new Rectangle(barX, barTop, barW, barH);
            SmoothingMode oldS = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                UiDrawHelper.FillRoundedRect(g, _pal.BrandBlue, guideRect, 1);
            }
            finally
            {
                g.SmoothingMode = oldS;
            }

            if (_tplRow.Width > S(24))
            {
                int divPad = S(10);
                using (Pen divPen = new Pen(_pal.Divider, 1.0f))
                {
                    g.DrawLine(divPen, divPad, _tplRow.Height - 1, _tplRow.Width - divPad - 1, _tplRow.Height - 1);
                }
            }
        }

        private void SelectTaskRow(int index, bool focusControl)
        {
            int next = (index == 1) ? 1 : 0;
            bool changed = (_selectedRowIndex != next);
            _selectedRowIndex = next;
            if (changed || (_generateRow != null && _generateRow.Selected != (next == 0)))
            {
                if (_generateRow != null && !_generateRow.IsDisposed)
                {
                    _generateRow.Selected = (next == 0);
                }
            }
            if (changed || (_floatingRow != null && _floatingRow.Selected != (next == 1)))
            {
                if (_floatingRow != null && !_floatingRow.IsDisposed)
                {
                    _floatingRow.Selected = (next == 1);
                }
            }
            if (focusControl)
            {
                Control target = (next == 1) ? (Control)_floatingRow : (Control)_generateRow;
                if (target != null && !target.IsDisposed && target.CanFocus)
                {
                    target.Focus();
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            bool onCombo = (_tplCombo != null && !_tplCombo.IsDisposed &&
                (_tplCombo.Focused || (_tplCombo.IsHandleCreated && _tplCombo.DroppedDown)));
            if (!onCombo)
            {
                if (keyData == Keys.Up)
                {
                    SelectTaskRow(0, true);
                    return true;
                }
                if (keyData == Keys.Down)
                {
                    SelectTaskRow(1, true);
                    return true;
                }
                if (keyData == Keys.Enter)
                {
                    if (_cancelBtn != null && _cancelBtn.Focused)
                    {
                        return base.ProcessCmdKey(ref msg, keyData);
                    }
                    if (_selectedRowIndex == 1)
                    {
                        ToggleFloatingBar(true);
                    }
                    else
                    {
                        OnGenerateClicked();
                    }
                    return true;
                }
                if (keyData == Keys.Space)
                {
                    if (_cancelBtn != null && _cancelBtn.Focused)
                    {
                        return base.ProcessCmdKey(ref msg, keyData);
                    }
                    ToggleFloatingBar(true);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SetToolTipCached(Control ctrl, string text)
        {
            if (_toolTip == null || ctrl == null || ctrl.IsDisposed) return;
            string next = text ?? "";
            string prev;
            if (_toolTipCache.TryGetValue(ctrl, out prev) && string.Equals(prev, next, StringComparison.Ordinal))
            {
                return;
            }
            _toolTipCache[ctrl] = next;
            _toolTip.SetToolTip(ctrl, next);
        }

        private void RelayoutAll()
        {
            if (_scrollHost == null || _scrollHost.IsDisposed || _taskCard == null) return;
            int hostW = _scrollHost.ClientSize.Width;
            if (hostW < S(80)) return;

            int padX = S(OUTER_PAD_X);
            int padY = S(OUTER_PAD_Y);
            int grpPadV = S(GROUP_PAD_V);
            int lblH = S(GetTierPx(20, 22, 24));
            int rowH = S(GetTierPx(40, 44, 48));
            int tplItemH = S(GetTierPx(20, 22, 24));
            _tplCombo.ItemHeight = Math.Max(S(16), tplItemH);
            int comboH = Math.Max(S(22), _tplCombo.Height);
            int tplRowH = Math.Max(S(GetTierPx(38, 40, 44)), comboH + S(12));
            int cardH = grpPadV * 2 + rowH + tplRowH + rowH;
            int totalH = padY * 2 + lblH + cardH;

            int innerW = Math.Max(S(160), hostW - padX * 2);
            int hostH = _scrollHost.ClientSize.Height;
            _maxScrollY = Math.Max(0, totalH - hostH);
            if (_scrollOffsetY > _maxScrollY) _scrollOffsetY = _maxScrollY;
            if (_scrollOffsetY < 0) _scrollOffsetY = 0;

            _contentHost.SuspendLayout();
            _taskCard.SuspendLayout();
            _tplRow.SuspendLayout();
            try
            {
                _contentHost.SetBounds(0, -_scrollOffsetY, padX * 2 + innerW, totalH);
                int y = padY;

                _groupLabel.SetBounds(padX, y, innerW, lblH);
                y += lblH;

                _taskCard.SetBounds(padX, y, innerW, cardH);
                int rowLeft = 2;
                int rowW = Math.Max(S(140), innerW - 4);
                int cy = grpPadV;

                _generateRow.SetBounds(rowLeft, cy, rowW, rowH);
                cy += rowH;

                _tplRow.SetBounds(rowLeft, cy, rowW, tplRowH);
                int tplPadL = S(18);
                int tplPadR = S(10);
                Font lblFont = _tplLabel.Font != null ? _tplLabel.Font : ThemePalette.CreateFont("small", FontStyle.Regular);
                Size lblMeasure = TextRenderer.MeasureText(_tplLabel.Text, lblFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                int tplLblW = Math.Max(S(GetTierPx(30, 34, 38)), lblMeasure.Width + S(6));
                int tplInnerH = Math.Max(S(18), tplRowH - 1);
                _tplLabel.SetBounds(tplPadL, 0, tplLblW, tplInnerH);

                int comboX = _tplLabel.Right + S(4);
                int comboW = Math.Max(S(80), rowW - comboX - tplPadR);
                int comboTop = Math.Max(S(2), (tplInnerH - _tplCombo.Height) / 2);
                _tplCombo.SetBounds(comboX, comboTop, comboW, _tplCombo.Height);
                _tplRow.Invalidate();
                cy += tplRowH;

                _floatingRow.SetBounds(rowLeft, cy, rowW, rowH);
                if (_cancelBtn != null)
                {
                    int wantCancelW = S(GetTierPx(78, 86, 94));
                    if (_cancelBtn.Width != wantCancelW) _cancelBtn.Width = wantCancelW;
                }
            }
            finally
            {
                _tplRow.ResumeLayout(false);
                _taskCard.ResumeLayout(false);
                _contentHost.ResumeLayout(false);
            }
        }

        private void OnTemplateComboChanged(object sender, EventArgs e)
        {
            if (_suppressComboEvent || _controller.IsBusy || _tplCombo.SelectedItem == null) return;
            string picked = Convert.ToString(_tplCombo.SelectedItem);
            if (!string.IsNullOrEmpty(picked))
            {
                _controller.SetSelectedTemplate(picked, true);
            }
        }

        private void OnGenerateClicked()
        {
            if (_controller.IsBusy)
            {
                _controller.EmitLog("[精雕生成] 当前有精雕任务正在执行，已忽略重复点击。");
                return;
            }
            _controller.GenerateToolpaths("card");
        }

        public JdpaintSchemeEditorForm EnsureSchemeEditor()
        {
            if (_schemeEditor == null || _schemeEditor.IsDisposed)
            {
                _schemeEditor = new JdpaintSchemeEditorForm(_controller);
                _schemeEditor.SchemesUpdated += delegate { SyncFromController(); };
            }
            return _schemeEditor;
        }

        public void OpenSchemeEditor()
        {
            JdpaintSchemeEditorForm editor = EnsureSchemeEditor();
            Win32WindowHelper.PresentSmooth(editor, null, !editor.Visible, _pal.IsDark);
        }

        private void RaiseSettingsTab(string tabKey)
        {
            EventHandler<JdpaintSettingsTabEventArgs> h = SettingsTabRequested;
            if (h != null) h(this, new JdpaintSettingsTabEventArgs(tabKey));
            else if (_hostMainForm != null && !_hostMainForm.IsDisposed) _hostMainForm.OpenSettingsByKey(tabKey);
        }

        private bool TemplateItemsEqual(List<string> labels)
        {
            if (_tplCombo.Items.Count != labels.Count) return false;
            for (int i = 0; i < labels.Count; i++)
            {
                if (!string.Equals(Convert.ToString(_tplCombo.Items[i]), labels[i], StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        private string FormatTriggerHint()
        {
            bool enabled = _controller.ClickStartpointEnabled;
            bool paused = _controller.IsHotkeyPaused;
            return !enabled ? "仅手动" : (paused ? "已暂停" : (_controller.EffectiveTriggerKey + "+左键"));
        }

        private void SyncRowVisualState()
        {
            bool enabled = _controller.ClickStartpointEnabled;
            bool paused = _controller.IsHotkeyPaused;
            bool isBusy = _controller.IsBusy;
            bool barOn = _controller.FloatingBarEnabled;

            Color genDot = isBusy ? _pal.RunningBorder : ((enabled && !paused) ? _pal.BrandBlue : _pal.Hint);
            string genHint = isBusy ? "运行中" : FormatTriggerHint();
            _generateRow.SetState(isBusy, !isBusy, genDot, genHint, false, Color.Empty, Color.Empty, Color.Empty);

            Color flDot = barOn ? _pal.Success : _pal.Hint;
            Color flBg = barOn ? _pal.SuccessSoft : _pal.SurfaceAlt;
            Color flFg = barOn ? _pal.Success : _pal.Muted;
            Color flBd = barOn ? _pal.SuccessBorder : _pal.CardBorder;
            _floatingRow.SetState(false, true, flDot, _floatingBadgeCache, true, flBg, flFg, flBd);
        }

        public void SyncFromController()
        {
            bool isBusy = _controller.IsBusy;
            string tpl = (_controller.SelectedTemplate ?? "").Trim();
            _generateChipCache = tpl.Length > 0 ? ("模板：" + tpl) : "点击切换模板";
            string triggerHint = FormatTriggerHint();

            // Sync template dropdown without unnecessary clears
            List<string> labels = _controller.NativeTemplateLabels;
            _suppressComboEvent = true;
            try
            {
                if (!TemplateItemsEqual(labels))
                {
                    _tplCombo.Items.Clear();
                    for (int i = 0; i < labels.Count; i++) _tplCombo.Items.Add(labels[i]);
                }
                if (tpl.Length > 0)
                {
                    int idx = labels.IndexOf(tpl);
                    if (idx >= 0 && _tplCombo.SelectedIndex != idx) _tplCombo.SelectedIndex = idx;
                }
                else if (labels.Count > 0 && _tplCombo.SelectedIndex != 0)
                {
                    _tplCombo.SelectedIndex = 0;
                }
            }
            finally
            {
                _suppressComboEvent = false;
            }
            bool nextTplEnabled = !isBusy && labels.Count > 0;
            if (_tplCombo.Enabled != nextTplEnabled) _tplCombo.Enabled = nextTplEnabled;
            SetToolTipCached(_tplCombo, tpl.Length > 0 ? ("当前模板：" + tpl) : "暂无精雕模板，请点击任务 2 右侧齿轮在设置中管理模板");

            bool barOn = _controller.FloatingBarEnabled;
            _floatingBadgeCache = barOn ? "已开启" : "已关闭";
            SyncRowVisualState();

            SetToolTipCached(_generateRow, "设起点并生成刀路 (" + triggerHint + ")\r\n点击左侧运行；点击右侧齿轮打开触发热键设置");
            SetToolTipCached(_floatingRow, "模板悬浮窗：" + _floatingBadgeCache + "\r\n点击切换悬浮窗开关；点击右侧齿轮打开精雕模板库");

            if (_cancelBtn.Visible != isBusy) _cancelBtn.Visible = isBusy;
            string statusTxt = _controller.RunStatusText ?? "";
            if (!string.Equals(_runStatusLabel.Text, statusTxt, StringComparison.Ordinal))
            {
                _runStatusLabel.Text = statusTxt;
            }
            ApplyRunStatusColor(_controller.RunStatusLevel);
            UpdateRunBarVisibility(isBusy, _controller.RunStatusLevel);
            SyncFloatingBarState();
        }

        private void UpdateRunBarVisibility(bool isBusy, string level)
        {
            bool show = isBusy || level == JdpaintWorkspaceController.STATUS_DANGER || level == JdpaintWorkspaceController.STATUS_WARNING;
            if (_runBar.Visible != show) _runBar.Visible = show;
            if (_runBarDivider.Visible != show) _runBarDivider.Visible = show;
        }

        private void ApplyRunStatusColor(string level)
        {
            if (level == JdpaintWorkspaceController.STATUS_SUCCESS) _runStatusLabel.ForeColor = _pal.Success;
            else if (level == JdpaintWorkspaceController.STATUS_WARNING) _runStatusLabel.ForeColor = _pal.Warning;
            else if (level == JdpaintWorkspaceController.STATUS_DANGER) _runStatusLabel.ForeColor = _pal.Danger;
            else _runStatusLabel.ForeColor = _pal.InfoFg;
        }

        private void OnControllerSyncEvent(object sender, EventArgs e)
        {
            if (!IsDisposed) InvokeUiSafe(SyncFromController);
        }

        private void OnControllerRunStatusChanged(object sender, JdpaintRunStatusEventArgs e)
        {
            if (IsDisposed) return;
            InvokeUiSafe(delegate
            {
                _runStatusLabel.Text = e.Text;
                ApplyRunStatusColor(e.Level);
                UpdateRunBarVisibility(_controller.IsBusy, e.Level);
            });
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _pal = palette != null ? palette : ThemePalette.Current;
            string curFontScale = ThemePalette.ActiveFontScale;
            bool fontChanged = (_lastAppliedFontScale == null || _lastAppliedFontScale != curFontScale);
            _lastAppliedFontScale = curFontScale;

            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    BackColor = _pal.Bg;
                    _scrollHost.BackColor = _pal.Bg;
                    _contentHost.BackColor = _pal.Bg;

                    _groupLabel.BackColor = _pal.Bg;
                    _groupLabel.ForeColor = _pal.Hint;
                    _taskCard.ApplyTheme(_pal);

                    _tplRow.BackColor = _pal.CardBg;
                    _tplLabel.BackColor = _pal.CardBg;
                    _tplLabel.ForeColor = _pal.Text;
                    _tplCombo.ApplyTheme(_pal);

                    _generateRow.ApplyTheme(_pal);
                    _floatingRow.ApplyTheme(_pal);
                    SyncRowVisualState();

                    _runBarDivider.BackColor = _pal.Divider;
                    _runBar.BackColor = _pal.RailBg;
                    _runStatusLabel.BackColor = _pal.RailBg;
                    ApplyRunStatusColor(_controller.RunStatusLevel);
                    _cancelBtn.ApplyTheme(_pal);

                    if (fontChanged)
                    {
                        Font smallBold = ThemePalette.CreateFont("small", FontStyle.Bold);
                        Font smallReg = ThemePalette.CreateFont("small", FontStyle.Regular);

                        _groupLabel.Font = smallBold;
                        _tplLabel.Font = smallReg;
                        _tplCombo.Font = smallBold;
                        _tplCombo.ItemHeight = Math.Max(S(16), S(GetTierPx(20, 22, 24)));
                        _generateRow.RefreshFonts();
                        _floatingRow.RefreshFonts();
                        _runStatusLabel.Font = smallReg;
                        _cancelBtn.Font = smallBold;
                        RelayoutAll();
                    }
                    else
                    {
                        _tplRow.Invalidate();
                    }

                    if (_floatingBar != null && !_floatingBar.IsDisposed) _floatingBar.ApplyTheme(_pal);
                    if (_schemeEditor != null && !_schemeEditor.IsDisposed) _schemeEditor.ApplyTheme(_pal);
                }
                finally { ResumeLayout(false); }
            }
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            if (FindForm() is MainForm) return;
            if (!IsDisposed) InvokeUiSafe(delegate { ApplyTheme(ThemePalette.Current); });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            if (!IsDisposed) InvokeUiSafe(delegate { ApplyTheme(_pal); });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopFloatingBarPoll();
                StopDirectFocusTimer();
                _controller.StateChanged -= OnControllerSyncEvent;
                _controller.TemplatesChanged -= OnControllerSyncEvent;
                _controller.BusyChanged -= OnControllerSyncEvent;
                _controller.RunStatusChanged -= OnControllerRunStatusChanged;
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;

                if (_floatingBar != null && !_floatingBar.IsDisposed) { _floatingBar.Dispose(); _floatingBar = null; }
                if (_schemeEditor != null && !_schemeEditor.IsDisposed) { _schemeEditor.AllowRealClose(); _schemeEditor.Dispose(); _schemeEditor = null; }
                if (_toolTip != null) { _toolTip.Dispose(); _toolTip = null; }
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// Flat borderless task row inside a grouped SurfaceCard matching CadHomeGrid.TaskRowControl.
        /// Double-buffered, ClearTypeGridFit, zero hover geometry jump.
        /// </summary>
        private sealed class JdpaintTaskRowControl : Control
        {
            private readonly int _displayNumber;
            private readonly string _title;
            private ThemePalette _pal;
            private float _dpiScale;
            private bool _hovered = false;
            private bool _pressed = false;
            private bool _gearHot = false;
            private bool _selected = false;
            private bool _hasState = false;
            private bool _running = false;
            private bool _enabledState = true;
            private bool _showBottomDivider = false;
            private Color _dotColor;
            private string _chipText = "";
            private bool _chipIsPill = false;
            private Color _chipBg = Color.Empty;
            private Color _chipFg = Color.Empty;
            private Color _chipBd = Color.Empty;
            private Rectangle _gearRect = Rectangle.Empty;

            private Font _badgeFont;
            private Font _titleFont;
            private Font _chipFont;
            private Font _pillFont;

            private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
            private float Sf(float px) { return px * _dpiScale; }

            public event EventHandler RowClicked;
            public event EventHandler GearClicked;

            public JdpaintTaskRowControl(int displayNumber, string title, ThemePalette pal)
            {
                _displayNumber = displayNumber;
                _title = title ?? "";
                Text = _title;
                _pal = pal != null ? pal : ThemePalette.Current;
                _dotColor = _pal.BrandBlue;
                _dpiScale = Win32WindowHelper.GetSystemDpiScale();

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
                BackColor = _pal.CardBg;
                RebuildFonts();
            }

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

            public void SetState(bool running, bool enabled, Color dotColor, string chipText, bool chipIsPill, Color chipBg, Color chipFg, Color chipBd)
            {
                string nextChip = chipText ?? "";
                if (_hasState
                    && _running == running
                    && _enabledState == enabled
                    && _dotColor == dotColor
                    && string.Equals(_chipText, nextChip, StringComparison.Ordinal)
                    && _chipIsPill == chipIsPill
                    && _chipBg == chipBg
                    && _chipFg == chipFg
                    && _chipBd == chipBd)
                {
                    return;
                }
                _hasState = true;
                _running = running;
                _enabledState = enabled;
                _dotColor = dotColor;
                _chipText = nextChip;
                _chipIsPill = chipIsPill;
                _chipBg = chipBg;
                _chipFg = chipFg;
                _chipBd = chipBd;
                Cursor = _enabledState ? Cursors.Hand : Cursors.Default;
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
                _pillFont = ThemePalette.CreateFont("small", FontStyle.Bold);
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

            private bool HitGear(Point p)
            {
                if (_running) return false;
                return !_gearRect.IsEmpty && _gearRect.Contains(p);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                if (!_hovered) { _hovered = true; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (_hovered || _gearHot || _pressed)
                {
                    _hovered = false;
                    _gearHot = false;
                    _pressed = false;
                    Invalidate();
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                bool gHot = HitGear(e.Location);
                if (gHot != _gearHot)
                {
                    _gearHot = gHot;
                    Invalidate();
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Right)
                {
                    if (!_running)
                    {
                        EventHandler g = GearClicked;
                        if (g != null) g(this, EventArgs.Empty);
                    }
                    return;
                }
                if (e.Button != MouseButtons.Left) return;
                if (HitGear(e.Location))
                {
                    EventHandler g = GearClicked;
                    if (g != null) g(this, EventArgs.Empty);
                    return;
                }
                if (!_enabledState) return;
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
                if (inside && _enabledState && !HitGear(e.Location))
                {
                    EventHandler r = RowClicked;
                    if (r != null) r(this, EventArgs.Empty);
                }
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
                    : ((_pressed && _enabledState) ? pal.CardPress
                    : ((_hovered && (_enabledState || _gearHot)) ? pal.CardHover : pal.CardBg));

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
                    if (_running || (_pressed && _enabledState) || (_hovered && (_enabledState || _gearHot)))
                    {
                        UiDrawHelper.FillRoundedRect(g, fillBg, fillRect, S(4));
                    }

                    // Active left indicator for keyboard/selection state
                    if (_selected)
                    {
                        Color indColor = _running ? pal.RunningBorder : pal.BrandBlue;
                        UiDrawHelper.DrawActiveLeftIndicator(g, fillRect, indColor);
                    }

                    // Subtle keyboard focus ring when actually focused
                    if (Focused)
                    {
                        Rectangle focusRect = new Rectangle(S(3), S(2), Math.Max(4, rect.Width - S(6)), Math.Max(4, fillH - S(4)));
                        UiDrawHelper.DrawFocusRing(g, focusRect, S(5), pal);
                    }

                    TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    TextFormatFlags leftFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

                    // Left 6px anti-aliased signal dot
                    int dotSz = S(6);
                    int dotX = S(10);
                    int dotY = (fillH - dotSz) / 2;
                    using (SolidBrush dotBr = new SolidBrush(_dotColor))
                    {
                        g.FillEllipse(dotBr, dotX, dotY, dotSz, dotSz);
                    }

                    // Compact micro keycap for task index (1/2) matching CAD home page
                    string numText = _displayNumber.ToString(CultureInfo.InvariantCulture);
                    int numMinH = S(GetTierPx(16, 18, 20));
                    Size numCapSz = UiDrawHelper.MeasureKeyCap(g, numText, _badgeFont, S(3), numMinH);
                    int numH = Math.Min(Math.Max(S(14), fillH - S(8)), numCapSz.Height);
                    int numW = Math.Max(numH, numCapSz.Width);
                    Rectangle numRect = new Rectangle(dotX + dotSz + S(5), (fillH - numH) / 2, numW, numH);
                    UiDrawHelper.DrawKeyCap(g, numText, _badgeFont, numRect, pal);

                    // Right gear icon button or running pill
                    int gearSz = S(GetTierPx(26, 28, 30));
                    _gearRect = new Rectangle(rect.Right - S(6) - gearSz, (fillH - gearSz) / 2, gearSz, gearSz);
                    if (_running)
                    {
                        _gearRect = Rectangle.Empty;
                        Rectangle runBadge = new Rectangle(rect.Right - S(58), (fillH - S(22)) / 2, S(50), S(22));
                        UiDrawHelper.FillRoundedRect(g, pal.RunningSoft, runBadge, S(5));
                        TextRenderer.DrawText(g, "运行中", _chipFont, runBadge, pal.RunningFg, centerFlags);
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
                    int titleX = numRect.Right + S(6);
                    int availW = Math.Max(S(50), rightEdge - titleX);

                    // Optional right-side KeyCap shortcut chip or status pill (auto-dropped if tight so title never clips)
                    int chipW = 0;
                    Rectangle chipRect = Rectangle.Empty;
                    if (!_running && _chipText.Length > 0)
                    {
                        Size titleMeasure = TextRenderer.MeasureText(g, _title, _titleFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                        int maxChipW = availW - titleMeasure.Width - S(8);
                        if (_chipIsPill)
                        {
                            int padX = S(7);
                            Size chipMeasure = TextRenderer.MeasureText(g, _chipText, _pillFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                            int desiredChipW = chipMeasure.Width + padX * 2;
                            if (maxChipW >= desiredChipW) chipW = desiredChipW;
                            else if (maxChipW >= S(44)) chipW = maxChipW;
                            if (chipW > 0)
                            {
                                int chipH = S(GetTierPx(20, 22, 24));
                                chipRect = new Rectangle(rightEdge - chipW, (fillH - chipH) / 2, chipW, chipH);
                                UiDrawHelper.FillRoundedRect(g, _chipBg, chipRect, S(5));
                                UiDrawHelper.DrawRoundedRect(g, _chipBd, chipRect, S(5), 1.0f);
                                TextRenderer.DrawText(g, _chipText, _pillFont, chipRect, _chipFg, centerFlags);
                            }
                        }
                        else
                        {
                            int capMinH = S(GetTierPx(18, 20, 22));
                            Size capSz = UiDrawHelper.MeasureKeyCap(g, _chipText, _chipFont, S(5), capMinH);
                            if (maxChipW >= capSz.Width)
                            {
                                chipW = capSz.Width;
                                int chipH = Math.Min(Math.Max(S(16), fillH - S(8)), capSz.Height);
                                chipRect = new Rectangle(rightEdge - chipW, (fillH - chipH) / 2, chipW, chipH);
                                UiDrawHelper.DrawKeyCap(g, _chipText, _chipFont, chipRect, pal);
                            }
                        }
                    }

                    int titleW = Math.Max(S(40), (chipW > 0 ? (chipRect.Left - S(6)) : rightEdge) - titleX);
                    Rectangle titleRect = new Rectangle(titleX, 0, titleW, fillH);
                    TextRenderer.DrawText(g, _title, _titleFont, titleRect, _enabledState ? pal.Text : pal.Hint, leftFlags);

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
