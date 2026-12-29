using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
    /// V2 standalone rounded-card JDPaint 5.21 home workspace panel matching CadHomeGrid style.
    /// Layout:
    /// - CadGroupHeaderControl ("精雕任务", "2 项") directly at top + borderless _cardsHost containing:
    ///   1. 设起点并生成刀路 (top-rounded card seamlessly attached to inline template dropdown footer)
    ///   2. 模板悬浮窗 (standalone rounded card with 2px hard shadow and status pill badge)
    /// - Transient bottom run bar (hidden while idle)
    /// Compatible with Windows XP and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class JdpaintHomePanel : UserControl, IThemeAwareControl
    {
        private const int OUTER_PAD_X = 10;
        private const int OUTER_PAD_Y = 8;
        private const int HEADER_GAP = 5;
        private const int CARD_GAP = 8;

        private readonly JdpaintWorkspaceController _controller;
        private readonly float _dpiScale;
        private ThemePalette _pal;
        private string _lastAppliedFontScale = null;
        private bool _suppressComboEvent = false;
        private int _scrollOffsetY = 0;
        private int _maxScrollY = 0;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }

        private JdpaintFloatingBarForm _floatingBar;
        private JdpaintSchemeEditorForm _schemeEditor;
        private MainForm _hostMainForm;

        private Panel _scrollHost;
        private Panel _contentHost;
        private ToolTip _toolTip;

        // V2 standalone rounded cards matching CadHomeGrid
        private CadGroupHeaderControl _groupHeader;
        private Panel _cardsHost;
        private JdpaintTaskCardControl _generateRow;
        private Panel _tplRow;
        private Label _tplLabel;
        private ModernComboBox _tplCombo;
        private JdpaintTaskCardControl _floatingRow;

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

            // 1. Owner-drawn group header matching CadHomeGrid
            _groupHeader = new CadGroupHeaderControl("精雕任务", "2 项", false, _pal);
            _groupHeader.Text = "精雕任务";
            _groupHeader.MouseWheel += OnContentMouseWheel;

            // 2. Borderless transparent canvas container holding standalone cards
            _cardsHost = new Panel();
            _cardsHost.BackColor = _pal.Bg;
            _cardsHost.MouseWheel += OnContentMouseWheel;
            Win32WindowHelper.EnableDoubleBuffer(_cardsHost);

            _generateRow = new JdpaintTaskCardControl(1, "设起点并生成刀路", _pal);
            _generateRow.HasAttachedFooter = true;
            _generateRow.Selected = true;
            _generateRow.RowClicked += delegate { SelectTaskRow(0, false); OnGenerateClicked(); };
            _generateRow.GearClicked += delegate { SelectTaskRow(0, false); RaiseSettingsTab("jdp.hotkey"); };
            _generateRow.GotFocus += delegate { SelectTaskRow(0, false); };
            _generateRow.VisualStateChanged += delegate
            {
                if (_tplRow != null && !_tplRow.IsDisposed) _tplRow.Invalidate();
            };
            _generateRow.MouseWheel += OnContentMouseWheel;

            // Permanent inline template dropdown row seamlessly attached under Task Card 1
            _tplRow = new Panel();
            _tplRow.BackColor = _pal.Bg;
            _tplRow.Paint += OnTemplateRowPaint;
            _tplRow.MouseWheel += OnContentMouseWheel;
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

            _floatingRow = new JdpaintTaskCardControl(2, "模板悬浮窗", _pal);
            _floatingRow.HasAttachedFooter = false;
            _floatingRow.Selected = false;
            _floatingRow.RowClicked += delegate { SelectTaskRow(1, false); ToggleFloatingBar(true); };
            _floatingRow.GearClicked += delegate { SelectTaskRow(1, false); RaiseSettingsTab("jdp.methods"); };
            _floatingRow.GotFocus += delegate { SelectTaskRow(1, false); };
            _floatingRow.MouseWheel += OnContentMouseWheel;

            _cardsHost.Controls.Add(_generateRow);
            _cardsHost.Controls.Add(_tplRow);
            _cardsHost.Controls.Add(_floatingRow);

            _contentHost.Controls.Add(_groupHeader);
            _contentHost.Controls.Add(_cardsHost);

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

        private Color GetTemplateSurfaceColor()
        {
            return _pal.IsDark
                ? Color.FromArgb(0x17, 0x20, 0x30)
                : Color.FromArgb(0xF8, 0xFA, 0xFE);
        }

        private void OnTemplateRowPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette pal = _pal;
            using (SolidBrush bgBr = new SolidBrush(pal.Bg)) { g.FillRectangle(bgBr, _tplRow.ClientRectangle); }
            int w = _tplRow.Width;
            int h = _tplRow.Height;
            if (w <= 4 || h <= 4) return;

            int r = S(8);
            int bodyW = Math.Max(1, w - 1);
            int bodyH = Math.Max(1, h - 3);
            Rectangle bodyRect = new Rectangle(0, 0, bodyW, bodyH);
            Color surfColor = GetTemplateSurfaceColor();
            Color topSepColor = pal.IsDark ? Color.FromArgb(0x2A, 0x3A, 0x54) : Color.FromArgb(0xDC, 0xE7, 0xF7);
            bool genRunning = (_generateRow != null && _generateRow.IsRunning);
            bool genHighlighted = (_generateRow != null && _generateRow.IsHighlighted);
            Color bdColor = genRunning ? pal.RunningBorder : (genHighlighted ? pal.CardHoverBorder : pal.CardBorder);

            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            try
            {
                using (GraphicsPath shadowPath = CadTaskCardControl.CreateBottomRoundedPath(new Rectangle(0, 2, bodyW, bodyH), r, true))
                using (SolidBrush shadowBr = new SolidBrush(pal.CardShadow))
                    g.FillPath(shadowBr, shadowPath);
                using (GraphicsPath fillPath = CadTaskCardControl.CreateBottomRoundedPath(bodyRect, r, true))
                using (SolidBrush fillBr = new SolidBrush(surfColor))
                    g.FillPath(fillBr, fillPath);
                using (GraphicsPath bdPath = CadTaskCardControl.CreateBottomRoundedPath(bodyRect, r, false))
                using (Pen bdPen = new Pen(bdColor, 1.0f))
                    g.DrawPath(bdPen, bdPath);
                using (Pen sepPen = new Pen(topSepColor, 1.0f))
                    g.DrawLine(sepPen, 1, 0, Math.Max(1, bodyW - 1), 0);
                if (genRunning || genHighlighted)
                {
                    int barH = bodyH - S(6);
                    if (barH >= 4)
                        UiDrawHelper.FillRoundedRect(g, genRunning ? pal.RunningBorder : pal.BrandBlue, new Rectangle(1, 0, Math.Max(2, S(3)), barH), 1);
                }
            }
            finally
            {
                g.PixelOffsetMode = oldP;
                g.SmoothingMode = oldS;
            }
        }

        private void SelectTaskRow(int index, bool focusControl)
        {
            int next = (index == 1) ? 1 : 0;
            bool changed = (_selectedRowIndex != next);
            _selectedRowIndex = next;
            if ((changed || (_generateRow != null && _generateRow.Selected != (next == 0))) && _generateRow != null && !_generateRow.IsDisposed)
                _generateRow.Selected = (next == 0);
            if ((changed || (_floatingRow != null && _floatingRow.Selected != (next == 1))) && _floatingRow != null && !_floatingRow.IsDisposed)
                _floatingRow.Selected = (next == 1);
            if (focusControl)
            {
                Control target = (next == 1) ? (Control)_floatingRow : (Control)_generateRow;
                if (target != null && !target.IsDisposed && target.CanFocus) target.Focus();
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
            if (_scrollHost == null || _scrollHost.IsDisposed || _cardsHost == null) return;
            int hostW = _scrollHost.ClientSize.Width;
            if (hostW < S(80)) return;

            int padX = S(OUTER_PAD_X);
            int padY = S(OUTER_PAD_Y);
            int hdrGap = S(HEADER_GAP);
            int cardGap = S(CARD_GAP);
            int hdrH = S(GetTierPx(20, 22, 24));
            int rowH = S(GetTierPx(40, 43, 47));
            int tplItemH = S(GetTierPx(20, 22, 24));
            _tplCombo.ItemHeight = Math.Max(S(16), tplItemH);
            int comboH = Math.Max(S(22), _tplCombo.Height);
            int tplRowH = Math.Max(S(GetTierPx(40, 42, 46)), comboH + S(14));
            int cardsH = rowH + tplRowH + cardGap + rowH;
            int totalH = padY * 2 + hdrH + hdrGap + cardsH;

            int innerW = Math.Max(S(160), hostW - padX * 2);
            int hostH = _scrollHost.ClientSize.Height;
            _maxScrollY = Math.Max(0, totalH - hostH);
            if (_scrollOffsetY > _maxScrollY) _scrollOffsetY = _maxScrollY;
            if (_scrollOffsetY < 0) _scrollOffsetY = 0;

            _contentHost.SuspendLayout();
            _cardsHost.SuspendLayout();
            _tplRow.SuspendLayout();
            try
            {
                _contentHost.SetBounds(0, -_scrollOffsetY, padX * 2 + innerW, totalH);
                int y = padY;

                _groupHeader.SetBounds(padX, y, innerW, hdrH);
                y += hdrH + hdrGap;

                _cardsHost.SetBounds(padX, y, innerW, cardsH);
                int cy = 0;

                _generateRow.SetBounds(0, cy, innerW, rowH);
                cy += rowH;

                _tplRow.SetBounds(0, cy, innerW, tplRowH);
                int tplPadL = S(12);
                int tplPadR = S(10);
                Font lblFont = _tplLabel.Font != null ? _tplLabel.Font : ThemePalette.CreateFont("small", FontStyle.Regular);
                Size lblMeasure = TextRenderer.MeasureText(_tplLabel.Text, lblFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                int tplLblW = Math.Max(S(GetTierPx(30, 34, 38)), lblMeasure.Width + S(6));
                int tplInnerH = Math.Max(S(18), tplRowH - 3);
                _tplLabel.SetBounds(tplPadL, 0, tplLblW, tplInnerH);

                int comboX = _tplLabel.Right + S(4);
                int comboW = Math.Max(S(80), innerW - comboX - tplPadR);
                int comboTop = Math.Max(S(2), (tplInnerH - _tplCombo.Height) / 2);
                _tplCombo.SetBounds(comboX, comboTop, comboW, _tplCombo.Height);
                _tplRow.Invalidate();
                cy += tplRowH + cardGap;

                _floatingRow.SetBounds(0, cy, innerW, rowH);
                if (_cancelBtn != null)
                {
                    int wantCancelW = S(GetTierPx(78, 86, 94));
                    if (_cancelBtn.Width != wantCancelW) _cancelBtn.Width = wantCancelW;
                }
            }
            finally
            {
                _tplRow.ResumeLayout(false);
                _cardsHost.ResumeLayout(false);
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

                    _groupHeader.ApplyTheme(_pal);
                    _cardsHost.BackColor = _pal.Bg;

                    Color tplBg = GetTemplateSurfaceColor();
                    _tplRow.BackColor = _pal.Bg;
                    _tplLabel.BackColor = tplBg;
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

                        _groupHeader.RefreshFonts();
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
    }
}
