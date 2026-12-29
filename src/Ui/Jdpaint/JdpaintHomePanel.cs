using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
    /// Narrow-bar near-sighted-friendly JDPaint 5.21 home workspace panel.
    /// Layout:
    /// - Top card: connection dot + [<] template combo [>] + primary [设起点并生成刀路 (Alt+左键)]
    /// - Mid zone: 2x2 high-contrast safety-critical numeric dashboard
    /// - Lower zone: 3 compact process summary rows + 2x2 action buttons + 2 utility buttons
    /// - Transient busy/error run bar hidden while idle
    /// Compatible with Windows XP and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class JdpaintHomePanel : UserControl
    {
        private const int OUTER_PAD = 6;
        private const int SECTION_GAP = 5;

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

        private JdpaintFloatingBarForm _floatingBar;
        private JdpaintSchemeEditorForm _schemeEditor;
        private MainForm _hostMainForm;

        private Panel _scrollHost;
        private Panel _contentHost;
        private ToolTip _toolTip;

        // Top card
        private SurfaceCard _topCard;
        private Panel _statusRow;
        private Panel _connDotBox;
        private Panel _connTextBox;
        private Panel _triggerBadgeBox;
        private Panel _selectorRow;
        private RoundedButton _prevTplBtn;
        private ModernComboBox _tplCombo;
        private RoundedButton _nextTplBtn;
        private RoundedButton _generateBtn;

        // 2x2 safety dashboard
        private Panel _dashHost;
        private SurfaceCard[] _dashCards = new SurfaceCard[4];
        private Label[] _dashTitles = new Label[4];
        private Label[] _dashValues = new Label[4];

        // 3 compact summary rows
        private SurfaceCard _summaryCard;
        private Label[] _sumLabels = new Label[3];
        private Label[] _sumValues = new Label[3];

        // 2x2 action buttons + 2 bottom utility buttons
        private Panel _actionsHost;
        private RoundedButton _floatingBtn;
        private RoundedButton _calibrateBtn;
        private RoundedButton _schemeEditorBtn;
        private RoundedButton _hotkeyToggleBtn;
        private Panel _utilHost;
        private RoundedButton _refreshTplBtn;
        private RoundedButton _settingsBtn;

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
            UpdateDashboardFromPreview(_controller.LastPreview);
            ApplyTheme(_pal);

            _controller.StateChanged += OnControllerSyncEvent;
            _controller.TemplatesChanged += OnControllerSyncEvent;
            _controller.BusyChanged += OnControllerSyncEvent;
            _controller.RunStatusChanged += OnControllerRunStatusChanged;
            _controller.ConnectionStatusChanged += OnControllerConnectionChanged;
            _controller.PreviewUpdated += OnControllerPreviewUpdated;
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

        private static float GetTierPt(float stdPt, float largePt, float xlargePt)
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return xlargePt;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return stdPt;
            return largePt;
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

            _cancelBtn = MakeBtn("取消任务", UiButtonVariant.Danger, delegate { _controller.RequestCancel(); });
            _cancelBtn.Dock = DockStyle.Right;
            _cancelBtn.Width = S(78);
            _cancelBtn.Visible = false;

            _runStatusLabel = MakeLabel(_controller.RunStatusText, ContentAlignment.MiddleLeft, _pal.InfoFg, _pal.StatusBg);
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

            // 1. Top card: status + template switcher + primary button
            _topCard = new SurfaceCard();
            _topCard.CornerRadius = S(9);
            _topCard.ShowShadow = false;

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

            _selectorRow = new Panel();
            Win32WindowHelper.EnableDoubleBuffer(_selectorRow);

            _prevTplBtn = new RoundedButton();
            _prevTplBtn.Text = "";
            _prevTplBtn.IconName = "chevron_left";
            _prevTplBtn.IconSize = S(11);
            _prevTplBtn.Variant = UiButtonVariant.Secondary;
            _prevTplBtn.CornerRadius = S(6);
            _prevTplBtn.Click += delegate { StepTemplate(-1); };

            _nextTplBtn = new RoundedButton();
            _nextTplBtn.Text = "";
            _nextTplBtn.IconName = "chevron_right";
            _nextTplBtn.IconSize = S(11);
            _nextTplBtn.Variant = UiButtonVariant.Secondary;
            _nextTplBtn.CornerRadius = S(6);
            _nextTplBtn.Click += delegate { StepTemplate(1); };

            _tplCombo = new ModernComboBox();
            _tplCombo.IntegralHeight = false;
            _tplCombo.MaxDropDownItems = 12;
            _tplCombo.SelectedIndexChanged += OnTemplateComboChanged;

            _selectorRow.Controls.Add(_prevTplBtn);
            _selectorRow.Controls.Add(_tplCombo);
            _selectorRow.Controls.Add(_nextTplBtn);

            _generateBtn = MakeBtn("设起点并生成刀路 (Alt+左键)", UiButtonVariant.Primary, delegate { OnGenerateClicked(); });
            _generateBtn.CornerRadius = S(7);

            _topCard.Controls.Add(_statusRow);
            _topCard.Controls.Add(_selectorRow);
            _topCard.Controls.Add(_generateBtn);

            // 2. 2x2 Safety-critical numeric dashboard
            _dashHost = new Panel();
            Win32WindowHelper.EnableDoubleBuffer(_dashHost);
            string[] metricTitles = new string[] { "加工深度", "当前刀具", "切削直径", "转速/进给" };
            for (int i = 0; i < 4; i++)
            {
                SurfaceCard card = new SurfaceCard();
                card.CornerRadius = S(8);
                card.ShowShadow = false;
                Label t = MakeLabel(metricTitles[i], ContentAlignment.MiddleCenter, _pal.Muted, _pal.CardBg);
                Label v = MakeLabel("--", ContentAlignment.MiddleCenter, (i % 2 == 0) ? _pal.Accent : _pal.AuxAccent, _pal.CardBg);
                v.AutoEllipsis = true;
                card.Controls.Add(v);
                card.Controls.Add(t);
                _dashCards[i] = card;
                _dashTitles[i] = t;
                _dashValues[i] = v;
                _dashHost.Controls.Add(card);
            }

            // 3. Compact 3-row key process summary
            _summaryCard = new SurfaceCard();
            _summaryCard.CornerRadius = S(8);
            _summaryCard.ShowShadow = false;
            string[] sumKeys = new string[] { "半径补偿", "走刀方向", "表面高度/余量" };
            for (int i = 0; i < 3; i++)
            {
                Label k = MakeLabel(sumKeys[i], ContentAlignment.MiddleLeft, _pal.Muted, _pal.CardBg);
                Label v = MakeLabel("--", ContentAlignment.MiddleRight, _pal.Text, _pal.CardBg);
                v.AutoEllipsis = true;
                _sumLabels[i] = k;
                _sumValues[i] = v;
                _summaryCard.Controls.Add(k);
                _summaryCard.Controls.Add(v);
            }

            // 4. 2x2 large action buttons + 2 bottom utility buttons
            _actionsHost = new Panel();
            Win32WindowHelper.EnableDoubleBuffer(_actionsHost);
            _floatingBtn = MakeBtn("模板悬浮窗", UiButtonVariant.Soft, delegate { ToggleFloatingBar(true); });
            _calibrateBtn = MakeBtn("核对精雕", UiButtonVariant.Soft, delegate { _controller.CalibrateNativeTemplate(); });
            _schemeEditorBtn = MakeBtn("方案编辑", UiButtonVariant.Secondary, delegate { OpenSchemeEditor(); });
            _hotkeyToggleBtn = MakeBtn("暂停触发", UiButtonVariant.Secondary, delegate { _controller.ToggleHotkeyPause(); });
            _actionsHost.Controls.AddRange(new Control[] { _floatingBtn, _calibrateBtn, _schemeEditorBtn, _hotkeyToggleBtn });

            _utilHost = new Panel();
            Win32WindowHelper.EnableDoubleBuffer(_utilHost);
            _refreshTplBtn = MakeBtn("刷新模板", UiButtonVariant.Secondary, delegate { _controller.ReadNativeTemplates(false, false); });
            _settingsBtn = MakeBtn("精雕设置", UiButtonVariant.Secondary, delegate { RaiseSettingsTab("jdp.hotkey"); });
            _utilHost.Controls.Add(_refreshTplBtn);
            _utilHost.Controls.Add(_settingsBtn);

            _contentHost.Controls.AddRange(new Control[] {
                _topCard, _dashHost, _summaryCard, _actionsHost, _utilHost
            });

            Controls.Add(_scrollHost);
            Controls.Add(_runBarDivider);
            Controls.Add(_runBar);
        }

        private static Label MakeLabel(string text, ContentAlignment align, Color fg, Color bg)
        {
            Label lbl = new Label();
            lbl.Text = text ?? "";
            lbl.TextAlign = align;
            lbl.ForeColor = fg;
            lbl.BackColor = bg;
            return lbl;
        }

        private RoundedButton MakeBtn(string text, UiButtonVariant variant, EventHandler onClick)
        {
            RoundedButton btn = new RoundedButton();
            btn.Text = text;
            btn.Variant = variant;
            btn.CornerRadius = S(6);
            btn.Click += onClick;
            return btn;
        }

        private void OnConnDotPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.CardBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = S(9);
            using (SolidBrush br = new SolidBrush(_connDotColor))
            {
                g.FillEllipse(br, (_connDotBox.Width - d) / 2, (_connDotBox.Height - d) / 2, d, d);
            }
        }

        private void OnConnTextPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.CardBg);
            UiDrawHelper.ConfigureHighQuality(g);
            Font f = _connTextFont != null
                ? _connTextFont
                : ThemePalette.CreateSizedFont(GetTierPt(8.2f, 8.8f, 9.5f), FontStyle.Bold);
            Rectangle r = new Rectangle(0, 0, Math.Max(1, _connTextBox.Width), Math.Max(1, _connTextBox.Height));
            TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, _connDisplayText ?? "", f, r, _connTextColor, flags);
        }

        private void OnTriggerBadgePaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_pal.CardBg);
            UiDrawHelper.ConfigureHighQuality(g);
            Color bg, fg, bd;
            if (_triggerBadgeKind == "enabled") { bg = _pal.AccentSoft; fg = _pal.InfoFg; bd = _pal.InfoBorder; }
            else if (_triggerBadgeKind == "paused") { bg = _pal.WarningSoft; fg = _pal.Warning; bd = _pal.WarningBorder; }
            else { bg = _pal.SurfaceAlt; fg = _pal.Muted; bd = _pal.CardBorder; }

            Rectangle r = new Rectangle(0, 0, Math.Max(1, _triggerBadgeBox.Width - 1), Math.Max(1, _triggerBadgeBox.Height - 1));
            UiDrawHelper.FillRoundedRect(g, bg, r, S(6));
            UiDrawHelper.DrawRoundedRect(g, bd, r, S(6), 1.0f);
            Font f = ThemePalette.CreateSizedFont(GetTierPt(7.8f, 8.3f, 8.8f), FontStyle.Bold);
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, _triggerBadgeText, f, r, fg, flags);
        }

        private void RelayoutAll()
        {
            if (_scrollHost == null || _scrollHost.IsDisposed) return;
            int hostW = _scrollHost.ClientSize.Width;
            if (hostW < S(120)) return;

            int pad = S(OUTER_PAD);
            int gap = S(SECTION_GAP);
            int innerW = Math.Max(S(180), hostW - pad * 2);

            // Pre-compute total height so standard/large/xlarge fit one screen with zero vertical scroll
            int statusH = S(GetTierPx(22, 24, 26));
            int selH = S(GetTierPx(28, 30, 32));
            int genH = S(GetTierPx(34, 37, 40));
            int topCardH = S(6) + statusH + S(4) + selH + S(5) + genH + S(6);

            int tileH = S(GetTierPx(45, 50, 56));
            int tileGap = S(5);
            int dashH = tileH * 2 + tileGap;

            int sumRowH = S(GetTierPx(19, 20, 22));
            int sumCardH = S(4) * 2 + sumRowH * 3;

            int actH = S(GetTierPx(29, 31, 34));
            int actGap = S(5);
            int actionsH = actH * 2 + actGap;

            int utilH = S(GetTierPx(27, 29, 32));
            int totalH = pad * 2 + topCardH + gap + dashH + gap + sumCardH + gap + actionsH + S(4) + utilH;

            if (totalH > _scrollHost.ClientSize.Height && !_scrollHost.VerticalScroll.Visible)
            {
                innerW = Math.Max(S(180), hostW - pad * 2 - SystemInformation.VerticalScrollBarWidth);
            }

            _contentHost.SuspendLayout();
            try
            {
                _contentHost.Size = new Size(pad * 2 + innerW, totalH);
                int y = pad;

                // 1. Top card
                _topCard.SetBounds(pad, y, innerW, topCardH);
                int cx = S(9);
                int cw = innerW - cx * 2;
                int cy = S(6);

                _statusRow.SetBounds(cx, cy, cw, statusH);
                int badgeW = S(GetTierPx(74, 82, 92));
                _connDotBox.SetBounds(0, 0, S(14), statusH);
                _triggerBadgeBox.SetBounds(cw - badgeW, S(1), badgeW, statusH - S(2));
                _connTextBox.SetBounds(_connDotBox.Right + S(2), 0, Math.Max(S(60), cw - badgeW - _connDotBox.Right - S(6)), statusH);
                _connTextBox.Invalidate();
                cy += statusH + S(4);

                _selectorRow.SetBounds(cx, cy, cw, selH);
                int stepW = S(GetTierPx(26, 28, 30));
                _prevTplBtn.SetBounds(0, 0, stepW, selH);
                _nextTplBtn.SetBounds(cw - stepW, 0, stepW, selH);
                int comboW = Math.Max(S(80), cw - (stepW + S(4)) * 2);
                _tplCombo.ItemHeight = Math.Max(S(16), selH - S(6));
                _tplCombo.SetBounds(stepW + S(4), 0, comboW, selH);
                int actualCbH = _tplCombo.Height;
                _tplCombo.Top = Math.Max(0, (selH - actualCbH) / 2);
                cy += selH + S(5);

                _generateBtn.SetBounds(cx, cy, cw, genH);
                y += topCardH + gap;

                // 2. 2x2 Safety Dashboard
                _dashHost.SetBounds(pad, y, innerW, dashH);
                int halfW = (innerW - tileGap) / 2;
                for (int i = 0; i < 4; i++)
                {
                    int c = i % 2;
                    int r = i / 2;
                    int tw = (c == 1) ? (innerW - halfW - tileGap) : halfW;
                    _dashCards[i].SetBounds(c * (halfW + tileGap), r * (tileH + tileGap), tw, tileH);
                    int titleH = S(GetTierPx(15, 17, 19));
                    _dashTitles[i].SetBounds(S(6), S(4), tw - S(12), titleH);
                    _dashValues[i].SetBounds(S(6), S(4) + titleH, tw - S(12), tileH - titleH - S(6));
                }
                y += dashH + gap;

                // 3. 3-row key summary
                _summaryCard.SetBounds(pad, y, innerW, sumCardH);
                int sy = S(4);
                int lblW = S(GetTierPx(84, 92, 106));
                int sx = S(9);
                int sw = innerW - sx * 2;
                for (int i = 0; i < 3; i++)
                {
                    _sumLabels[i].SetBounds(sx, sy, lblW, sumRowH);
                    _sumValues[i].SetBounds(sx + lblW + S(4), sy, Math.Max(S(50), sw - lblW - S(4)), sumRowH);
                    sy += sumRowH;
                }
                y += sumCardH + gap;

                // 4. 2x2 action buttons
                _actionsHost.SetBounds(pad, y, innerW, actionsH);
                int abw = (innerW - actGap) / 2;
                int abwRight = innerW - abw - actGap;
                _floatingBtn.SetBounds(0, 0, abw, actH);
                _calibrateBtn.SetBounds(abw + actGap, 0, abwRight, actH);
                _schemeEditorBtn.SetBounds(0, actH + actGap, abw, actH);
                _hotkeyToggleBtn.SetBounds(abw + actGap, actH + actGap, abwRight, actH);
                y += actionsH + S(4);

                // 5. 2 bottom utility buttons
                _utilHost.SetBounds(pad, y, innerW, utilH);
                _refreshTplBtn.SetBounds(0, 0, abw, utilH);
                _settingsBtn.SetBounds(abw + actGap, 0, abwRight, utilH);
            }
            finally
            {
                _contentHost.ResumeLayout(false);
            }
        }

        private void StepTemplate(int delta)
        {
            if (_controller.IsBusy) return;
            List<string> labels = _controller.NativeTemplateLabels;
            if (labels.Count <= 1) return;
            int idx = labels.IndexOf(_controller.SelectedTemplate);
            if (idx < 0) idx = 0;
            int next = (idx + delta) % labels.Count;
            if (next < 0) next += labels.Count;
            _controller.SetSelectedTemplate(labels[next], true);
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

        public void SyncFromController()
        {
            bool enabled = _controller.ClickStartpointEnabled;
            bool paused = _controller.IsHotkeyPaused;
            string tpl = (_controller.SelectedTemplate ?? "").Trim();
            _generateChipCache = tpl.Length > 0 ? ("模板：" + tpl) : "点击切换模板";

            _triggerBadgeText = !enabled ? "仅手动" : (paused ? "已暂停" : (_controller.EffectiveTriggerKey + "+左键"));
            _triggerBadgeKind = !enabled ? "disabled" : (paused ? "paused" : "enabled");
            _triggerBadgeBox.Invalidate();

            string btnHint = !enabled ? "手动" : (paused ? "已暂停" : (_controller.EffectiveTriggerKey + "+左键"));
            _generateBtn.Text = "设起点并生成刀路 (" + btnHint + ")";
            _toolTip.SetToolTip(_generateBtn, _generateBtn.Text);

            // Sync template dropdown
            List<string> labels = _controller.NativeTemplateLabels;
            _suppressComboEvent = true;
            try
            {
                _tplCombo.Items.Clear();
                for (int i = 0; i < labels.Count; i++) _tplCombo.Items.Add(labels[i]);
                if (tpl.Length > 0)
                {
                    int idx = labels.IndexOf(tpl);
                    if (idx >= 0) _tplCombo.SelectedIndex = idx;
                }
                else if (labels.Count > 0)
                {
                    _tplCombo.SelectedIndex = 0;
                }
            }
            finally
            {
                _suppressComboEvent = false;
            }
            _toolTip.SetToolTip(_tplCombo, tpl.Length > 0 ? ("当前模板：" + tpl) : "暂无模板，请点「刷新模板」或「精雕设置」");

            bool barOn = _controller.FloatingBarEnabled;
            _floatingBadgeCache = barOn ? "已开启" : "已关闭";
            _floatingBtn.Variant = barOn ? UiButtonVariant.Primary : UiButtonVariant.Secondary;
            _floatingBtn.ApplyTheme(_pal);

            _hotkeyToggleBtn.Text = paused ? "恢复触发" : "暂停触发";
            _hotkeyToggleBtn.Variant = paused ? UiButtonVariant.Soft : UiButtonVariant.Secondary;
            _hotkeyToggleBtn.ApplyTheme(_pal);

            bool idle = !_controller.IsBusy;
            _generateBtn.Enabled = idle;
            _prevTplBtn.Enabled = idle && labels.Count > 1;
            _nextTplBtn.Enabled = idle && labels.Count > 1;
            _tplCombo.Enabled = idle && labels.Count > 0;
            _hotkeyToggleBtn.Enabled = idle;
            _refreshTplBtn.Enabled = idle;
            _calibrateBtn.Enabled = idle;
            _schemeEditorBtn.Enabled = idle;
            _cancelBtn.Visible = _controller.IsBusy;

            _runStatusLabel.Text = _controller.RunStatusText;
            ApplyRunStatusColor(_controller.RunStatusLevel);
            UpdateRunBarVisibility(_controller.IsBusy, _controller.RunStatusLevel);
            SyncFloatingBarState();
        }

        private void UpdateRunBarVisibility(bool isBusy, string level)
        {
            bool show = isBusy || level == JdpaintWorkspaceController.STATUS_DANGER || level == JdpaintWorkspaceController.STATUS_WARNING;
            if (_runBar.Visible != show) _runBar.Visible = show;
            if (_runBarDivider.Visible != show) _runBarDivider.Visible = show;
        }

        private static string LookupMetric(Dictionary<string, string> kv, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                string val;
                if (kv.TryGetValue(keys[i], out val) && !string.IsNullOrEmpty(val))
                {
                    return val.Trim();
                }
            }
            return "";
        }

        private static string CompactNumber(string raw)
        {
            string s = (raw ?? "").Trim();
            string[] units = new string[] { "r/min", "转/分", "rpm", "mm/s", "mm/min", "mm" };
            for (int i = 0; i < units.Length; i++)
            {
                if (s.EndsWith(units[i], StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(0, s.Length - units[i].Length).Trim();
                    break;
                }
            }
            if (s.EndsWith(".00", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 3);
            else if (s.EndsWith(".0", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 2);
            return s;
        }

        private void UpdateDashboardFromPreview(JdpaintTemplatePreviewSnapshot snap)
        {
            Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.Ordinal);
            if (snap != null && snap.Groups != null)
            {
                for (int g = 0; g < snap.Groups.Count; g++)
                {
                    TemplateDetailGroup grp = snap.Groups[g];
                    if (grp == null || grp.Rows == null) continue;
                    for (int r = 0; r < grp.Rows.Length; r++)
                    {
                        string k = (grp.Rows[r].Key ?? "").Trim();
                        string v = (grp.Rows[r].Value ?? "").Trim();
                        if (k.Length > 0 && !kv.ContainsKey(k)) kv[k] = v;
                    }
                }
            }

            string depth = LookupMetric(kv, "加工深度");
            string tool = LookupMetric(kv, "刀具名称", "刀具", "刀型", "名义直径");
            string cutDia = LookupMetric(kv, "切削直径", "名义直径");
            string rpm = CompactNumber(LookupMetric(kv, "主轴转速"));
            string feed = CompactNumber(LookupMetric(kv, "进给速度"));

            string rpmFeed = "--";
            if (rpm.Length > 0 && feed.Length > 0) rpmFeed = rpm + "/" + feed;
            else if (rpm.Length > 0) rpmFeed = rpm;
            else if (feed.Length > 0) rpmFeed = feed;

            SetDashTile(0, depth.Length > 0 ? depth : "--");
            SetDashTile(1, tool.Length > 0 ? tool : "--");
            SetDashTile(2, cutDia.Length > 0 ? cutDia : "--");
            SetDashTile(3, rpmFeed);

            string comp = LookupMetric(kv, "半径补偿", "补偿方式", "补偿值");
            string dir = LookupMetric(kv, "走刀方向", "铣削方式");
            string topZ = LookupMetric(kv, "表面高度", "顶部高度");
            string margin = LookupMetric(kv, "底面余量", "侧壁余量", "加工余量");
            string zSummary = "--";
            if (topZ.Length > 0 && margin.Length > 0) zSummary = topZ + " / " + margin;
            else if (topZ.Length > 0) zSummary = topZ;
            else if (margin.Length > 0) zSummary = margin;

            _sumValues[0].Text = comp.Length > 0 ? comp : "--";
            _sumValues[1].Text = dir.Length > 0 ? dir : "--";
            _sumValues[2].Text = zSummary;
            for (int i = 0; i < 3; i++)
            {
                _toolTip.SetToolTip(_sumValues[i], _sumLabels[i].Text + "：" + _sumValues[i].Text);
            }
        }

        private void SetDashTile(int idx, string text)
        {
            _dashValues[idx].Text = text;
            _toolTip.SetToolTip(_dashValues[idx], _dashTitles[idx].Text + "：" + text);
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

        private void OnControllerPreviewUpdated(object sender, EventArgs e)
        {
            if (!IsDisposed) InvokeUiSafe(delegate { UpdateDashboardFromPreview(_controller.LastPreview); });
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
                    _dashHost.BackColor = _pal.Bg;
                    _actionsHost.BackColor = _pal.Bg;
                    _utilHost.BackColor = _pal.Bg;

                    _topCard.ApplyTheme(_pal);
                    _statusRow.BackColor = _pal.CardBg;
                    _selectorRow.BackColor = _pal.CardBg;
                    _connDotBox.BackColor = _pal.CardBg;
                    _connDotColor = _controller.IsConnected ? _pal.Success : _pal.Hint;
                    _connDotBox.Invalidate();
                    _connTextBox.BackColor = _pal.CardBg;
                    _connTextColor = _controller.IsConnected ? _pal.Success : _pal.Muted;
                    _connTextBox.Invalidate();
                    _triggerBadgeBox.BackColor = _pal.CardBg;
                    _triggerBadgeBox.Invalidate();
                    _prevTplBtn.ApplyTheme(_pal);
                    _nextTplBtn.ApplyTheme(_pal);
                    _tplCombo.ApplyTheme(_pal);
                    _generateBtn.ApplyTheme(_pal);

                    for (int i = 0; i < 4; i++)
                    {
                        _dashCards[i].ApplyTheme(_pal);
                        _dashTitles[i].BackColor = _pal.CardBg;
                        _dashTitles[i].ForeColor = _pal.Muted;
                        _dashValues[i].BackColor = _pal.CardBg;
                        _dashValues[i].ForeColor = (i % 2 == 0) ? _pal.Accent : _pal.AuxAccent;
                    }

                    _summaryCard.ApplyTheme(_pal);
                    for (int i = 0; i < 3; i++)
                    {
                        _sumLabels[i].BackColor = _pal.CardBg;
                        _sumLabels[i].ForeColor = _pal.Muted;
                        _sumValues[i].BackColor = _pal.CardBg;
                        _sumValues[i].ForeColor = _pal.Text;
                    }

                    _floatingBtn.Variant = _controller.FloatingBarEnabled ? UiButtonVariant.Primary : UiButtonVariant.Secondary;
                    _floatingBtn.ApplyTheme(_pal);
                    _calibrateBtn.ApplyTheme(_pal);
                    _schemeEditorBtn.ApplyTheme(_pal);
                    _hotkeyToggleBtn.Variant = _controller.IsHotkeyPaused ? UiButtonVariant.Soft : UiButtonVariant.Secondary;
                    _hotkeyToggleBtn.ApplyTheme(_pal);
                    _refreshTplBtn.ApplyTheme(_pal);
                    _settingsBtn.ApplyTheme(_pal);

                    _runBarDivider.BackColor = _pal.Divider;
                    _runBar.BackColor = _pal.StatusBg;
                    _runStatusLabel.BackColor = _pal.StatusBg;
                    ApplyRunStatusColor(_controller.RunStatusLevel);
                    _cancelBtn.ApplyTheme(_pal);

                    if (fontChanged)
                    {
                        Font smallBold = ThemePalette.CreateSizedFont(GetTierPt(8.2f, 8.8f, 9.5f), FontStyle.Bold);
                        Font smallReg = ThemePalette.CreateSizedFont(GetTierPt(8.2f, 8.8f, 9.5f), FontStyle.Regular);
                        Font genFont = ThemePalette.CreateSizedFont(GetTierPt(9.6f, 10.4f, 11.4f), FontStyle.Bold);
                        Font dashTitleFont = ThemePalette.CreateSizedFont(GetTierPt(8.2f, 8.8f, 9.5f), FontStyle.Regular);
                        Font dashValFont = ThemePalette.CreateSizedFont(GetTierPt(13.0f, 14.0f, 15.0f), FontStyle.Bold);
                        Font dashValCompact = ThemePalette.CreateSizedFont(GetTierPt(11.5f, 12.6f, 13.8f), FontStyle.Bold);

                        _connTextFont = smallBold;
                        _connTextBox.Invalidate();
                        _tplCombo.Font = smallBold;
                        _tplCombo.ItemHeight = S(GetTierPx(22, 24, 26));
                        _generateBtn.Font = genFont;
                        for (int i = 0; i < 4; i++)
                        {
                            _dashTitles[i].Font = dashTitleFont;
                            _dashValues[i].Font = (i == 3) ? dashValCompact : dashValFont;
                        }
                        for (int i = 0; i < 3; i++)
                        {
                            _sumLabels[i].Font = smallReg;
                            _sumValues[i].Font = smallBold;
                        }
                        _floatingBtn.Font = smallBold;
                        _calibrateBtn.Font = smallBold;
                        _schemeEditorBtn.Font = smallBold;
                        _hotkeyToggleBtn.Font = smallBold;
                        _refreshTplBtn.Font = smallReg;
                        _settingsBtn.Font = smallReg;
                        _runStatusLabel.Font = smallReg;
                        _cancelBtn.Font = smallBold;
                        RelayoutAll();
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
                _controller.PreviewUpdated -= OnControllerPreviewUpdated;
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
