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
    /// - Compact connection status row (dot + text + trigger badge)
    /// - Group header ("精雕任务") + single flat SurfaceCard containing:
    ///   1. 设起点并生成刀路 (with permanent inline template dropdown directly below)
    ///   2. 模板悬浮窗 (with status pill badge)
    /// - Transient bottom run bar (hidden while idle)
    /// Compatible with Windows XP and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class JdpaintHomePanel : UserControl, IThemeAwareControl
    {
        private const int OUTER_PAD_X = 8;
        private const int OUTER_PAD_Y = 8;
        private const int GROUP_GAP = 6;
        private const int GROUP_PAD_V = 3;

        private readonly JdpaintWorkspaceController _controller;
        private readonly float _dpiScale;
        private ThemePalette _pal;
        private string _lastAppliedFontScale = null;
        private bool _suppressComboEvent = false;
        private string _connDisplayText = "未检测到窗口";
        private Color _connDotColor = Color.Gray;
        private Color _connTextColor = Color.Gray;
        private Font _connTextFont = null;
        private string _triggerBadgeText = "Alt+左键";
        private string _triggerBadgeKind = "enabled";

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private float Sf(float px) { return px * _dpiScale; }

        private JdpaintFloatingBarForm _floatingBar;
        private JdpaintSchemeEditorForm _schemeEditor;
        private MainForm _hostMainForm;

        private Panel _scrollHost;
        private Panel _contentHost;
        private ToolTip _toolTip;

        // Compact top status row
        private Panel _statusRow;
        private Panel _connDotBox;
        private Panel _connTextBox;
        private Panel _triggerBadgeBox;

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
            _controller.ConnectionStatusChanged += OnControllerConnectionChanged;
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public JdpaintWorkspaceController Controller { get { return _controller; } }
        public JdpaintFloatingBarForm FloatingBar { get { return _floatingBar; } }
        public JdpaintSchemeEditorForm SchemeEditor { get { return _schemeEditor; } }
        public string GenerateCardChipText { get { return _generateChipCache; } }
        public string FloatingBarCardBadgeText { get { return _floatingBadgeCache; } }
        public string ConnectionText { get { return _connDisplayText ?? ""; } }
        internal Control ConnTextControl { get { return _connTextBox; } }
        internal Control ConnDotControl { get { return _connDotBox; } }
        internal Control TriggerBadgeControl { get { return _triggerBadgeBox; } }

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
            _cancelBtn.Text = "取消任务";
            _cancelBtn.Variant = UiButtonVariant.Danger;
            _cancelBtn.CornerRadius = S(6);
            _cancelBtn.Dock = DockStyle.Right;
            _cancelBtn.Width = S(78);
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

            // Scroll host
            _scrollHost = new Panel();
            _scrollHost.Dock = DockStyle.Fill;
            _scrollHost.AutoScroll = true;
            _scrollHost.Resize += delegate { RelayoutAll(); };
            Win32WindowHelper.EnableDoubleBuffer(_scrollHost);

            _contentHost = new Panel();
            _contentHost.Location = Point.Empty;
            Win32WindowHelper.EnableDoubleBuffer(_contentHost);
            _scrollHost.Controls.Add(_contentHost);

            // 1. Compact connection status row (flat on pal.Bg)
            _statusRow = new Panel();
            Win32WindowHelper.EnableDoubleBuffer(_statusRow);

            _connDotBox = new Panel();
            _connDotBox.Paint += OnConnDotPaint;
            Win32WindowHelper.EnableDoubleBuffer(_connDotBox);

            _connTextColor = _pal.Muted;
            _connTextBox = new Panel();
            _connTextBox.Paint += OnConnTextPaint;
            Win32WindowHelper.EnableDoubleBuffer(_connTextBox);
            _toolTip.SetToolTip(_connTextBox, _connDisplayText);

            _triggerBadgeBox = new Panel();
            _triggerBadgeBox.Paint += OnTriggerBadgePaint;
            Win32WindowHelper.EnableDoubleBuffer(_triggerBadgeBox);

            _statusRow.Controls.Add(_connDotBox);
            _statusRow.Controls.Add(_connTextBox);
            _statusRow.Controls.Add(_triggerBadgeBox);

            // 2. Group header (same role/style as CadHomeGrid.CreateGroupLabel)
            _groupLabel = new Label();
            _groupLabel.Text = "精雕任务";
            _groupLabel.Font = ThemePalette.CreateFont("small", FontStyle.Bold);
            _groupLabel.ForeColor = _pal.Hint;
            _groupLabel.BackColor = _pal.Bg;
            _groupLabel.AutoEllipsis = true;
            _groupLabel.TextAlign = ContentAlignment.BottomLeft;
            _groupLabel.Padding = new Padding(S(4), 0, S(4), S(2));

            // 3. Single flat SurfaceCard matching CadHomeGrid
            _taskCard = new SurfaceCard();
            _taskCard.CornerRadius = S(8);
            _taskCard.ShowShadow = false;
            _taskCard.ApplyTheme(_pal);

            _generateRow = new JdpaintTaskRowControl(1, "设起点并生成刀路", _pal);
            _generateRow.ShowBottomDivider = false;
            _generateRow.RowClicked += delegate { OnGenerateClicked(); };
            _generateRow.GearClicked += delegate { RaiseSettingsTab("jdp.hotkey"); };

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
            _floatingRow.RowClicked += delegate { ToggleFloatingBar(true); };
            _floatingRow.GearClicked += delegate { RaiseSettingsTab("jdp.methods"); };

            _taskCard.Controls.Add(_generateRow);
            _taskCard.Controls.Add(_tplRow);
            _taskCard.Controls.Add(_floatingRow);

            _contentHost.Controls.Add(_statusRow);
            _contentHost.Controls.Add(_groupLabel);
            _contentHost.Controls.Add(_taskCard);

            Controls.Add(_scrollHost);
            Controls.Add(_runBarDivider);
            Controls.Add(_runBar);
        }

        private void OnConnDotPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.Bg);
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                int d = S(8);
                using (SolidBrush br = new SolidBrush(_connDotColor))
                {
                    g.FillEllipse(br, (_connDotBox.Width - d) / 2, (_connDotBox.Height - d) / 2, d, d);
                }
            }
            finally
            {
                g.SmoothingMode = old;
            }
        }

        private void OnConnTextPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.Bg);
            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            TextRenderingHint oldT = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            try
            {
                Font f = _connTextFont != null
                    ? _connTextFont
                    : ThemePalette.CreateFont("small", FontStyle.Bold);
                Rectangle r = new Rectangle(0, 0, Math.Max(1, _connTextBox.Width), Math.Max(1, _connTextBox.Height));
                TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                TextRenderer.DrawText(g, _connDisplayText ?? "", f, r, _connTextColor, flags);
            }
            finally
            {
                g.TextRenderingHint = oldT;
                g.PixelOffsetMode = oldP;
                g.SmoothingMode = oldS;
            }
        }

        private void OnTriggerBadgePaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.Bg);
            SmoothingMode oldS = g.SmoothingMode;
            PixelOffsetMode oldP = g.PixelOffsetMode;
            TextRenderingHint oldT = g.TextRenderingHint;
            UiDrawHelper.ConfigureHighQuality(g);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            try
            {
                Color bg, fg, bd;
                if (_triggerBadgeKind == "enabled") { bg = _pal.AccentSoft; fg = _pal.InfoFg; bd = _pal.InfoBorder; }
                else if (_triggerBadgeKind == "paused") { bg = _pal.WarningSoft; fg = _pal.Warning; bd = _pal.WarningBorder; }
                else { bg = _pal.SurfaceAlt; fg = _pal.Muted; bd = _pal.CardBorder; }

                Rectangle r = new Rectangle(0, 0, Math.Max(1, _triggerBadgeBox.Width - 1), Math.Max(1, _triggerBadgeBox.Height - 1));
                UiDrawHelper.FillRoundedRect(g, bg, r, S(5));
                UiDrawHelper.DrawRoundedRect(g, bd, r, S(5), 1.0f);
                Font f = ThemePalette.CreateFont("small", FontStyle.Bold);
                TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                TextRenderer.DrawText(g, _triggerBadgeText, f, r, fg, flags);
            }
            finally
            {
                g.TextRenderingHint = oldT;
                g.PixelOffsetMode = oldP;
                g.SmoothingMode = oldS;
            }
        }

        private void OnTemplateRowPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.CardBg);
            if (_tplRow.Width > S(24))
            {
                int divPad = S(10);
                using (Pen divPen = new Pen(_pal.Divider, 1.0f))
                {
                    g.DrawLine(divPen, divPad, _tplRow.Height - 1, _tplRow.Width - divPad - 1, _tplRow.Height - 1);
                }
            }
        }

        private int MeasureTriggerBadgeWidth(int maxAvail)
        {
            Font f = ThemePalette.CreateFont("small", FontStyle.Bold);
            Size measured = TextRenderer.MeasureText(_triggerBadgeText ?? "", f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            int minW = S(GetTierPx(66, 74, 84));
            int desired = Math.Max(minW, measured.Width + S(16));
            return Math.Min(desired, Math.Max(minW, maxAvail));
        }

        private void LayoutStatusRow(int innerW, int statusH)
        {
            int badgeMax = Math.Max(S(70), innerW / 2);
            int badgeW = MeasureTriggerBadgeWidth(badgeMax);
            int dotW = S(14);
            _connDotBox.SetBounds(S(2), 0, dotW, statusH);
            _triggerBadgeBox.SetBounds(innerW - badgeW - S(2), S(1), badgeW, Math.Max(S(16), statusH - S(2)));
            int textX = _connDotBox.Right + S(3);
            int textW = Math.Max(S(60), _triggerBadgeBox.Left - textX - S(6));
            _connTextBox.SetBounds(textX, 0, textW, statusH);
            _connTextBox.Invalidate();
            _triggerBadgeBox.Invalidate();
        }

        private void RelayoutAll()
        {
            if (_scrollHost == null || _scrollHost.IsDisposed || _taskCard == null) return;
            int hostW = _scrollHost.ClientSize.Width;
            if (hostW < S(80)) return;

            int padX = S(OUTER_PAD_X);
            int padY = S(OUTER_PAD_Y);
            int grpGap = S(GROUP_GAP);
            int grpPadV = S(GROUP_PAD_V);
            int statusH = S(GetTierPx(22, 24, 26));
            int lblH = S(GetTierPx(20, 22, 24));
            int rowH = S(GetTierPx(40, 44, 48));
            int tplItemH = S(GetTierPx(20, 22, 24));
            _tplCombo.ItemHeight = Math.Max(S(16), tplItemH);
            int comboH = Math.Max(S(22), _tplCombo.Height);
            int tplRowH = Math.Max(S(GetTierPx(38, 40, 44)), comboH + S(12));
            int cardH = grpPadV * 2 + rowH + tplRowH + rowH;
            int totalH = padY * 2 + statusH + grpGap + lblH + cardH;

            int innerW = Math.Max(S(160), hostW - padX * 2);
            if (totalH > _scrollHost.ClientSize.Height && !_scrollHost.VerticalScroll.Visible)
            {
                innerW = Math.Max(S(160), hostW - padX * 2 - SystemInformation.VerticalScrollBarWidth);
            }

            _contentHost.SuspendLayout();
            _taskCard.SuspendLayout();
            _tplRow.SuspendLayout();
            try
            {
                _contentHost.Size = new Size(padX * 2 + innerW, totalH);
                int y = padY;

                _statusRow.SetBounds(padX, y, innerW, statusH);
                LayoutStatusRow(innerW, statusH);
                y += statusH + grpGap;

                _groupLabel.SetBounds(padX, y, innerW, lblH);
                y += lblH;

                _taskCard.SetBounds(padX, y, innerW, cardH);
                int rowLeft = 2;
                int rowW = Math.Max(S(140), innerW - 4);
                int cy = grpPadV;

                _generateRow.SetBounds(rowLeft, cy, rowW, rowH);
                cy += rowH;

                _tplRow.SetBounds(rowLeft, cy, rowW, tplRowH);
                int tplPadL = S(12);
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

        private void SyncRowVisualState()
        {
            bool enabled = _controller.ClickStartpointEnabled;
            bool paused = _controller.IsHotkeyPaused;
            bool isBusy = _controller.IsBusy;
            bool barOn = _controller.FloatingBarEnabled;

            Color genDot = isBusy ? _pal.RunningBorder : ((enabled && !paused) ? _pal.BrandBlue : _pal.Hint);
            string genHint = isBusy ? "运行中" : _triggerBadgeText;
            _generateRow.SetState(isBusy, !isBusy, genDot, genHint, false, Color.Empty, Color.Empty, Color.Empty);

            Color flDot = barOn ? _pal.Success : _pal.Hint;
            Color flBg = barOn ? _pal.SuccessSoft : _pal.SurfaceAlt;
            Color flFg = barOn ? _pal.Success : _pal.Muted;
            Color flBd = barOn ? _pal.SuccessBorder : _pal.CardBorder;
            _floatingRow.SetState(false, true, flDot, _floatingBadgeCache, true, flBg, flFg, flBd);
        }

        public void SyncFromController()
        {
            bool enabled = _controller.ClickStartpointEnabled;
            bool paused = _controller.IsHotkeyPaused;
            bool isBusy = _controller.IsBusy;
            string tpl = (_controller.SelectedTemplate ?? "").Trim();
            _generateChipCache = tpl.Length > 0 ? ("模板：" + tpl) : "点击切换模板";

            _triggerBadgeText = !enabled ? "仅手动" : (paused ? "已暂停" : (_controller.EffectiveTriggerKey + "+左键"));
            _triggerBadgeKind = !enabled ? "disabled" : (paused ? "paused" : "enabled");
            if (_statusRow != null && _statusRow.Width > S(80))
            {
                LayoutStatusRow(_statusRow.Width, _statusRow.Height);
            }
            else
            {
                _triggerBadgeBox.Invalidate();
            }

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
            _tplCombo.Enabled = !isBusy && labels.Count > 0;
            _toolTip.SetToolTip(_tplCombo, tpl.Length > 0 ? ("当前模板：" + tpl) : "暂无精雕模板，请点击任务 2 右侧齿轮在设置中管理模板");

            bool barOn = _controller.FloatingBarEnabled;
            _floatingBadgeCache = barOn ? "已开启" : "已关闭";
            SyncRowVisualState();

            _toolTip.SetToolTip(_generateRow, "设起点并生成刀路 (" + _triggerBadgeText + ")\r\n点击左侧运行；点击右侧齿轮打开触发热键设置");
            _toolTip.SetToolTip(_floatingRow, "模板悬浮窗：" + _floatingBadgeCache + "\r\n点击切换悬浮窗开关；点击右侧齿轮打开精雕模板库");

            _cancelBtn.Visible = isBusy;
            _runStatusLabel.Text = _controller.RunStatusText;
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

        private void OnControllerConnectionChanged(object sender, JdpaintConnectionEventArgs e)
        {
            if (IsDisposed) return;
            InvokeUiSafe(delegate
            {
                if (e.Connected)
                {
                    string sel = e.SelectionCount.HasValue ? (" · 选 " + e.SelectionCount.Value.ToString(CultureInfo.InvariantCulture)) : "";
                    _connDisplayText = "已连接" + sel;
                    Color fg = (!e.SelectionCount.HasValue || e.SelectionCount.Value > 0) ? _pal.Success : _pal.Warning;
                    _connDotColor = fg;
                    _connTextColor = fg;
                }
                else
                {
                    _connDisplayText = "未检测到窗口";
                    _connDotColor = _pal.Hint;
                    _connTextColor = _pal.Muted;
                }
                _toolTip.SetToolTip(_connTextBox, _connDisplayText);
                _connTextBox.Invalidate();
                _connDotBox.Invalidate();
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
                    _statusRow.BackColor = _pal.Bg;
                    _connDotBox.BackColor = _pal.Bg;
                    _connDotColor = _controller.IsConnected ? _pal.Success : _pal.Hint;
                    _connDotBox.Invalidate();
                    _connTextBox.BackColor = _pal.Bg;
                    _connTextColor = _controller.IsConnected ? _pal.Success : _pal.Muted;
                    _connTextBox.Invalidate();
                    _triggerBadgeBox.BackColor = _pal.Bg;
                    _triggerBadgeBox.Invalidate();

                    _groupLabel.BackColor = _pal.Bg;
                    _groupLabel.ForeColor = _pal.Hint;
                    _taskCard.ApplyTheme(_pal);

                    _tplRow.BackColor = _pal.CardBg;
                    _tplLabel.BackColor = _pal.CardBg;
                    _tplLabel.ForeColor = _pal.Hint;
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

                        _connTextFont = smallBold;
                        _connTextBox.Invalidate();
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
                _controller.ConnectionStatusChanged -= OnControllerConnectionChanged;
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
                    ControlStyles.ResizeRedraw,
                    true);
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
                BackColor = _pal.CardBg;
                RebuildFonts();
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
                _running = running;
                _enabledState = enabled;
                _dotColor = dotColor;
                _chipText = chipText ?? "";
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
                    if (_running || (_pressed && _enabledState) || (_hovered && (_enabledState || _gearHot)))
                    {
                        Rectangle fillRect = new Rectangle(S(2), 0, Math.Max(1, rect.Width - S(4)), fillH);
                        UiDrawHelper.FillRoundedRect(g, fillBg, fillRect, S(4));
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

                    // Muted borderless index number
                    int numW = S(GetTierPx(14, 15, 17));
                    Rectangle numRect = new Rectangle(dotX + dotSz + S(5), 0, numW, fillH);
                    Color numFg = _running ? pal.RunningFg : pal.Muted;
                    TextRenderer.DrawText(g, _displayNumber.ToString(CultureInfo.InvariantCulture), _badgeFont, numRect, numFg, centerFlags);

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
                    int titleX = numRect.Right + S(4);
                    int availW = Math.Max(S(50), rightEdge - titleX);

                    // Optional right-side hint text or status pill (auto-dropped if tight so title never clips)
                    int chipW = 0;
                    Rectangle chipRect = Rectangle.Empty;
                    if (!_running && _chipText.Length > 0)
                    {
                        Size titleMeasure = TextRenderer.MeasureText(g, _title, _titleFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                        int padX = _chipIsPill ? S(7) : S(2);
                        Font pillFont = _chipIsPill ? ThemePalette.CreateFont("small", FontStyle.Bold) : _chipFont;
                        Size chipMeasure = TextRenderer.MeasureText(g, _chipText, pillFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                        int desiredChipW = chipMeasure.Width + padX * 2;
                        int maxChipW = availW - titleMeasure.Width - S(8);
                        if (maxChipW >= desiredChipW)
                        {
                            chipW = desiredChipW;
                        }
                        else if (_chipIsPill && maxChipW >= S(44))
                        {
                            chipW = maxChipW;
                        }

                        if (chipW > 0)
                        {
                            int chipH = S(GetTierPx(20, 22, 24));
                            chipRect = new Rectangle(rightEdge - chipW, (fillH - chipH) / 2, chipW, chipH);
                            if (_chipIsPill)
                            {
                                UiDrawHelper.FillRoundedRect(g, _chipBg, chipRect, S(5));
                                UiDrawHelper.DrawRoundedRect(g, _chipBd, chipRect, S(5), 1.0f);
                                TextRenderer.DrawText(g, _chipText, pillFont, chipRect, _chipFg, centerFlags);
                            }
                            else
                            {
                                Rectangle txtRect = new Rectangle(chipRect.X + padX, chipRect.Y, Math.Max(S(8), chipRect.Width - padX * 2), chipRect.Height);
                                TextRenderer.DrawText(g, _chipText, _chipFont, txtRect, pal.Hint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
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
