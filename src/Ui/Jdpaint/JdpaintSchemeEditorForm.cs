using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using PureCS.Jdpaint;

namespace PureCS.Ui.Jdpaint
{
    /// <summary>
    /// JDPaint 5.21 4-page scheme editor, parameter verification & template sync dialog.
    /// Mirrored 1:1 from V2 scheme_template_mixin.py and jdpaint_template_sync.py preview.
    /// Preserves SchemeStore (schemes.json + .bak atomic backup & corruption isolation).
    /// Guards wizard sync through PathTemplateWizardOps.WizardBridge (decoupled from concrete wizard implementation).
    /// Compatible with Windows XP (800x600 safe) and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed class JdpaintSchemeEditorForm : Form
    {
        private readonly JdpaintWorkspaceController _controller;
        private readonly float _dpiScale;
        private ThemePalette _pal;
        private string _lastAppliedFontScale = null;
        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private bool _allowRealClose = false;
        private bool _suppressSchemeCombo = false;
        private bool _suppressToolCombo = false;
        private volatile bool _syncInProgress = false;

        private Panel _topBar;
        private Label _pickLbl;
        private Label _nameLbl;
        private ModernComboBox _schemeCombo;
        private ModernTextBoxHost _schemeNameHost;
        private TextBox _schemeNameBox;
        private RoundedButton _newBtn;
        private RoundedButton _saveBtn;
        private RoundedButton _deleteBtn;
        private RoundedButton _defaultBtn;
        private RoundedButton _syncBtn;
        private Label _statusBanner;

        private ModernTabControl _tabs;
        private TabPage _pageContour;
        private TabPage _pageTool;
        private TabPage _pageCutting;
        private TabPage _pagePath;
        private TabPage _pageVerify;

        // Page 1: Contour
        private ModernComboBox _radiusCompCombo;
        private TextBox _surfaceHeightBox;
        private TextBox _machiningDepthBox;
        private TextBox _sideAngleBox;
        private TextBox _allowanceBox;

        // Page 2: Tool
        private ModernComboBox _toolGroupCombo;
        private ModernComboBox _toolNameCombo;
        private RoundedButton _applyToolDefaultsBtn;
        private Label _toolGeometryLabel;
        private ModernComboBox _approachMethodCombo;
        private TextBox _machiningPrecisionBox;
        private ModernComboBox _cuttingDirectionCombo;
        private ModernComboBox _machiningOrderCombo;

        // Page 3: Cutting
        private TextBox _spindleSpeedBox;
        private TextBox _feedSpeedBox;
        private TextBox _cutDepthBox;
        private TextBox _slotDepthBox;
        private TextBox _pathSpacingBox;
        private TextBox _rampingAngleBox;
        private ModernComboBox _rampingModeCombo;

        // Page 4: Path
        private ModernComboBox _pathRadiusCompCombo;
        private ModernCheckBox _defineCompCheck;
        private TextBox _compValueBox;
        private ModernCheckBox _retainCurveHeightCheck;
        private ModernCheckBox _cutFromBottomCheck;
        private ModernComboBox _approachStyleCombo;
        private TextBox _approachLineLenBox;
        private TextBox _approachArcRadiusBox;
        private TextBox _approachArcAngleBox;
        private ModernComboBox _approachFailureCombo;
        private ModernComboBox _approachPositionCombo;

        // Page 5: Verify preview
        private Label _verifyTitleLabel;
        private Label _verifyNoteLabel;
        private SurfaceCard _verifyCard;
        private TextBox _verifyBox;

        private Panel _footerBar;
        private RoundedButton _closeBtn;

        public event EventHandler SchemesUpdated;

        public JdpaintSchemeEditorForm(JdpaintWorkspaceController controller)
        {
            if (controller == null) throw new ArgumentNullException("controller");
            _controller = controller;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _pal = ThemePalette.Current;

            Text = "精雕方案管理与 4 页参数核对";
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            Win32WindowHelper.FitToWorkArea(this, null, 780, 560, 740, 500);
            Win32WindowHelper.EnableDoubleBuffer(this);

            BuildLayout();
            RefreshSchemeList("");
            LoadInitialFormScheme();
            RefreshVerifyPreview();
            ApplyTheme(_pal);

            _controller.SchemesChanged += OnControllerSchemesChanged;
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public string CurrentSchemeName
        {
            get { return _schemeNameBox.Text.Trim(); }
        }

        public TabControl WizardTabs
        {
            get { return _tabs; }
        }

        public void AllowRealClose()
        {
            _allowRealClose = true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowRealClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        private void BuildLayout()
        {
            _topBar = new Panel();
            _topBar.Dock = DockStyle.Top;
            _topBar.Height = S(80);
            _topBar.Padding = new Padding(S(12), S(8), S(12), S(6));
            _topBar.Resize += delegate { LayoutTopBar(); };

            _pickLbl = MakeLabel("已存方案", 12, 10, 64, 26);
            _schemeCombo = new ModernComboBox();
            _schemeCombo.ItemHeight = S(20);
            _schemeCombo.SetBounds(S(82), S(10), S(170), S(26));
            _schemeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _schemeCombo.SelectedIndexChanged += OnSchemeComboChanged;

            _nameLbl = MakeLabel("方案名称", 264, 10, 64, 26);
            _schemeNameBox = AddText(_topBar, "", 334, 10, 180);
            _schemeNameHost = _schemeNameBox.Parent as ModernTextBoxHost;

            _newBtn = MakeButton("新建", 524, 10, 54, 26, UiButtonVariant.Secondary, OnNewSchemeClicked);
            _saveBtn = MakeButton("保存", 584, 10, 54, 26, UiButtonVariant.Primary, OnSaveSchemeClicked);
            _deleteBtn = MakeButton("删除", 644, 10, 54, 26, UiButtonVariant.Danger, OnDeleteSchemeClicked);

            _defaultBtn = MakeButton("载入默认", 12, 44, 82, 26, UiButtonVariant.Secondary, OnLoadDefaultClicked);
            _syncBtn = MakeButton("同步到精雕模板", 102, 44, 132, 26, UiButtonVariant.Soft, OnSyncToJdpaintClicked);

            _statusBanner = new Label();
            _statusBanner.SetBounds(S(244), S(44), S(470), S(26));
            _statusBanner.TextAlign = ContentAlignment.MiddleLeft;
            _statusBanner.AutoEllipsis = true;
            _statusBanner.Text = _controller.SchemeStatusText;

            _topBar.Controls.AddRange(new Control[] { _pickLbl, _schemeCombo, _nameLbl, _newBtn, _saveBtn, _deleteBtn, _defaultBtn, _syncBtn, _statusBanner });
            LayoutTopBar();

            _tabs = new ModernTabControl();
            _tabs.Dock = DockStyle.Fill;
            _tabs.Padding = new Point(S(14), S(6));
            _tabs.ItemSize = new Size(0, S(32));

            _pageContour = new TabPage("1 轮廓切割");
            _pageTool = new TabPage("2 刀具参数");
            _pageCutting = new TabPage("3 切削用量");
            _pagePath = new TabPage("4 加工路径");
            _pageVerify = new TabPage("核对预览");

            BuildContourPage(_pageContour);
            BuildToolPage(_pageTool);
            BuildCuttingPage(_pageCutting);
            BuildPathPage(_pagePath);
            BuildVerifyPage(_pageVerify);

            _tabs.TabPages.Add(_pageContour);
            _tabs.TabPages.Add(_pageTool);
            _tabs.TabPages.Add(_pageCutting);
            _tabs.TabPages.Add(_pagePath);
            _tabs.TabPages.Add(_pageVerify);
            _tabs.SelectedIndexChanged += delegate
            {
                if (_tabs.SelectedTab == _pageVerify)
                {
                    LayoutVerifyPage();
                    RefreshVerifyPreview();
                }
            };

            _footerBar = new Panel();
            _footerBar.Dock = DockStyle.Bottom;
            _footerBar.Height = S(44);
            _footerBar.Padding = new Padding(S(12), S(8), S(12), S(8));

            Label footerHint = new Label();
            footerHint.Dock = DockStyle.Fill;
            footerHint.TextAlign = ContentAlignment.MiddleLeft;
            footerHint.Text = "方案自动原子保存至 schemes.json（含 .bak 备份与损坏隔离）；不会改动 AutoCAD 图纸。";

            _closeBtn = new RoundedButton();
            _closeBtn.Text = "关闭";
            _closeBtn.Variant = UiButtonVariant.Secondary;
            _closeBtn.CornerRadius = 6;
            _closeBtn.Dock = DockStyle.Right;
            _closeBtn.Width = S(78);
            _closeBtn.Click += delegate { Close(); };

            _footerBar.Controls.Add(footerHint);
            _footerBar.Controls.Add(_closeBtn);

            Controls.Add(_tabs);
            Controls.Add(_footerBar);
            Controls.Add(_topBar);
        }

        private void BuildContourPage(TabPage page)
        {
            int y = 20;
            AddRowLabel(page, "半径补偿", 20, y);
            _radiusCompCombo = AddDropDown(page, RadiusCompensation.Values, 130, y, 160);
            _radiusCompCombo.SelectedIndexChanged += delegate { OnRadiusCompChanged(); };

            y += 38;
            AddRowLabel(page, "表面高度 (mm)", 20, y);
            _surfaceHeightBox = AddText(page, "0", 130, y, 160);

            y += 38;
            AddRowLabel(page, "加工深度 (mm)", 20, y);
            _machiningDepthBox = AddText(page, "25", 130, y, 160);

            y += 38;
            AddRowLabel(page, "侧面角度 (度)", 20, y);
            _sideAngleBox = AddText(page, "0", 130, y, 160);

            y += 38;
            AddRowLabel(page, "加工余量 (mm)", 20, y);
            _allowanceBox = AddText(page, "0", 130, y, 160);

            Label tip = MakeLabel("提示：半径补偿设为“关闭”时，侧面角度与加工余量将自动归零并禁用。", 20, y + 46, 560, 24);
            tip.Tag = "muted";
            page.Controls.Add(tip);
        }

        private void BuildToolPage(TabPage page)
        {
            int y = 18;
            AddRowLabel(page, "刀具组", 20, y);
            _toolGroupCombo = new ModernComboBox();
            _toolGroupCombo.ItemHeight = S(20);
            _toolGroupCombo.SetBounds(S(130), S(y), S(220), S(26));
            _toolGroupCombo.DropDownStyle = ComboBoxStyle.DropDown;
            _toolGroupCombo.SelectedIndexChanged += OnToolGroupChanged;
            page.Controls.Add(_toolGroupCombo);

            y += 36;
            AddRowLabel(page, "刀具名称", 20, y);
            _toolNameCombo = new ModernComboBox();
            _toolNameCombo.ItemHeight = S(20);
            _toolNameCombo.SetBounds(S(130), S(y), S(220), S(26));
            _toolNameCombo.DropDownStyle = ComboBoxStyle.DropDown;
            _toolNameCombo.SelectedIndexChanged += OnToolChanged;
            page.Controls.Add(_toolNameCombo);

            _applyToolDefaultsBtn = MakeButton("应用刀具默认转速/进给", 366, y, 176, 26, UiButtonVariant.Secondary, OnApplyToolDefaultsClicked);
            page.Controls.Add(_applyToolDefaultsBtn);

            y += 34;
            _toolGeometryLabel = MakeLabel("真实刀具库尚未加载，可直接填写刀具组与刀具名称。", 130, y, 480, 54);
            _toolGeometryLabel.Tag = "muted";
            page.Controls.Add(_toolGeometryLabel);

            y += 62;
            AddRowLabel(page, "逼近方式", 20, y);
            _approachMethodCombo = AddDropDown(page, ApproachMethod.Values, 130, y, 160);

            AddRowLabel(page, "加工精度 (mm)", 320, y);
            _machiningPrecisionBox = AddText(page, "0.01", 430, y, 140);

            y += 38;
            AddRowLabel(page, "走刀方向", 20, y);
            _cuttingDirectionCombo = AddDropDown(page, CuttingDirection.Values, 130, y, 160);

            AddRowLabel(page, "加工顺序", 320, y);
            _machiningOrderCombo = AddDropDown(page, MachiningOrder.Values, 430, y, 140);

            PopulateToolChoicesFromLibrary();
        }

        private void BuildCuttingPage(TabPage page)
        {
            int y = 20;
            page.Controls.Add(MakeLabel("主轴转速 (r/min)", 20, y, 134, 26));
            _spindleSpeedBox = AddText(page, "16000", 158, y, 140);

            AddRowLabel(page, "进给速度", 320, y);
            _feedSpeedBox = AddText(page, "6", 430, y, 150);

            y += 38;
            AddRowLabel(page, "吃刀深度 (mm)", 20, y);
            _cutDepthBox = AddText(page, "1", 158, y, 140);

            AddRowLabel(page, "开槽深度 (mm)", 320, y);
            _slotDepthBox = AddText(page, "0", 430, y, 150);

            y += 38;
            AddRowLabel(page, "路径间距 (mm)", 20, y);
            _pathSpacingBox = AddText(page, "0.5", 158, y, 140);

            AddRowLabel(page, "下刀角度 (度)", 320, y);
            _rampingAngleBox = AddText(page, "0.5", 430, y, 150);

            y += 38;
            AddRowLabel(page, "进刀方式", 20, y);
            _rampingModeCombo = AddDropDown(page, RampingMode.Values, 158, y, 140);

            Label tip = MakeLabel("校验规则：吃刀深度不能大于第 1 页“轮廓切割”的加工深度。", 20, y + 46, 560, 24);
            tip.Tag = "muted";
            page.Controls.Add(tip);
        }

        private void BuildPathPage(TabPage page)
        {
            int y = 18;
            AddRowLabel(page, "路径半径补偿", 20, y);
            _pathRadiusCompCombo = AddDropDown(page, RadiusCompensation.Values, 130, y, 160);
            _pathRadiusCompCombo.SelectedIndexChanged += delegate { OnPathRadiusCompChanged(); };

            _defineCompCheck = new ModernCheckBox();
            _defineCompCheck.Text = "定义补偿值";
            _defineCompCheck.SetBounds(S(320), S(y), S(106), S(26));
            _defineCompCheck.CheckedChanged += delegate { OnDefineCompChanged(); };
            page.Controls.Add(_defineCompCheck);

            _compValueBox = AddText(page, "0", 430, y, 130);

            y += 38;
            _retainCurveHeightCheck = new ModernCheckBox();
            _retainCurveHeightCheck.Text = "保留曲线高度";
            _retainCurveHeightCheck.SetBounds(S(130), S(y), S(150), S(26));
            page.Controls.Add(_retainCurveHeightCheck);

            _cutFromBottomCheck = new ModernCheckBox();
            _cutFromBottomCheck.Text = "从下向上切割";
            _cutFromBottomCheck.SetBounds(S(320), S(y), S(150), S(26));
            page.Controls.Add(_cutFromBottomCheck);

            y += 38;
            AddRowLabel(page, "进刀方式", 20, y);
            _approachStyleCombo = AddDropDown(page, ApproachStyle.Values, 130, y, 160);
            _approachStyleCombo.SelectedIndexChanged += delegate { OnApproachStyleChanged(); };

            AddRowLabel(page, "直线长度 (mm)", 320, y);
            _approachLineLenBox = AddText(page, "2", 430, y, 130);

            y += 38;
            AddRowLabel(page, "圆弧半径 (mm)", 20, y);
            _approachArcRadiusBox = AddText(page, "3", 130, y, 160);

            AddRowLabel(page, "圆弧角度 (度)", 320, y);
            _approachArcAngleBox = AddText(page, "90", 430, y, 130);

            y += 38;
            AddRowLabel(page, "计算失败时", 20, y);
            _approachFailureCombo = AddDropDown(page, ApproachFailure.Values, 130, y, 160);

            AddRowLabel(page, "进刀位置", 320, y);
            _approachPositionCombo = AddDropDown(page, ApproachPosition.Values, 430, y, 130);

            Label tip = MakeLabel("提示：配合“Alt+左键设起点”使用时，建议精雕模板进刀位置设为“轮廓起点”。", 20, y + 44, 580, 24);
            tip.Tag = "muted";
            page.Controls.Add(tip);
        }

        private void BuildVerifyPage(TabPage page)
        {
            _verifyTitleLabel = MakeLabel("方案参数核对预览", 16, 12, 660, 24);
            _verifyTitleLabel.Tag = "title";
            _verifyNoteLabel = MakeLabel("", 16, 36, 660, 22);
            _verifyNoteLabel.Tag = "muted";

            _verifyCard = new SurfaceCard();
            _verifyCard.ShowShadow = false;
            _verifyCard.CornerRadius = 8;
            _verifyCard.Padding = new Padding(S(8), S(6), S(8), S(6));

            _verifyBox = new TextBox();
            _verifyBox.Multiline = true;
            _verifyBox.ReadOnly = true;
            _verifyBox.BorderStyle = BorderStyle.None;
            _verifyBox.ScrollBars = ScrollBars.Vertical;
            _verifyBox.Dock = DockStyle.Fill;
            _verifyCard.Controls.Add(_verifyBox);

            page.Controls.Add(_verifyTitleLabel);
            page.Controls.Add(_verifyNoteLabel);
            page.Controls.Add(_verifyCard);
            page.Resize += delegate { LayoutVerifyPage(); };
            LayoutVerifyPage();
        }

        private void LayoutVerifyPage()
        {
            if (_pageVerify == null || _pageVerify.IsDisposed || _verifyCard == null || _verifyCard.IsDisposed) return;
            int cw = _pageVerify.ClientSize.Width;
            int ch = _pageVerify.ClientSize.Height;
            if (cw <= S(64) || ch <= S(96)) return;
            int padX = S(16);
            int topY = S(64);
            int innerW = Math.Max(S(120), cw - padX * 2);
            if (_verifyTitleLabel != null) _verifyTitleLabel.SetBounds(padX, S(12), innerW, S(24));
            if (_verifyNoteLabel != null) _verifyNoteLabel.SetBounds(padX, S(36), innerW, S(22));
            _verifyCard.SetBounds(padX, topY, innerW, Math.Max(S(80), ch - topY - S(16)));
        }

        private void LayoutTopBar()
        {
            if (_topBar == null || _topBar.IsDisposed || _deleteBtn == null) return;
            int w = _topBar.ClientSize.Width;
            if (w < S(320)) return;
            bool xl = (ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_XLARGE);
            int pad = S(12), gap = S(6), rowH = S(26), y1 = S(10), y2 = S(44);
            int btnW = S(xl ? 62 : 54), lblW = S(xl ? 74 : 64);
            _deleteBtn.SetBounds(w - pad - btnW, y1, btnW, rowH);
            _saveBtn.SetBounds(_deleteBtn.Left - gap - btnW, y1, btnW, rowH);
            _newBtn.SetBounds(_saveBtn.Left - gap - btnW, y1, btnW, rowH);
            int rem = Math.Max(S(160), _newBtn.Left - gap - pad - (lblW * 2 + gap * 3));
            int comboW = Math.Max(S(96), Math.Min(S(210), rem * 48 / 100));
            _pickLbl.SetBounds(pad, y1, lblW, rowH);
            _schemeCombo.SetBounds(_pickLbl.Right + gap, y1, comboW, rowH);
            _nameLbl.SetBounds(_schemeCombo.Right + gap, y1, lblW, rowH);
            if (_schemeNameHost != null) _schemeNameHost.SetBounds(_nameLbl.Right + gap, y1, Math.Max(S(80), rem - comboW), rowH);
            int defW = S(xl ? 92 : 82), syncW = S(xl ? 148 : 132);
            _defaultBtn.SetBounds(pad, y2, defW, rowH);
            _syncBtn.SetBounds(_defaultBtn.Right + gap, y2, syncW, rowH);
            _statusBanner.SetBounds(_syncBtn.Right + S(10), y2, Math.Max(S(100), w - pad - (_syncBtn.Right + S(10))), rowH);
        }

        private Label MakeLabel(string text, int x, int y, int w, int h)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.SetBounds(S(x), S(y), S(w), S(h));
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            return lbl;
        }

        private void AddRowLabel(Control parent, string text, int x, int y)
        {
            parent.Controls.Add(MakeLabel(text, x, y, 110, 26));
        }

        private TextBox AddText(Control parent, string text, int x, int y, int w)
        {
            ModernTextBoxHost host = new ModernTextBoxHost();
            host.CornerRadius = 6;
            host.Padding = new Padding(S(7), S(4), S(7), S(3));
            host.SetBounds(S(x), S(y), S(w), S(26));
            host.InnerTextBox.Text = text;
            parent.Controls.Add(host);
            return host.InnerTextBox;
        }

        private static void SetInputEnabled(TextBox tb, bool enabled)
        {
            if (tb == null) return;
            ModernTextBoxHost host = tb.Parent as ModernTextBoxHost;
            if (host != null) host.Enabled = enabled;
            else tb.Enabled = enabled;
        }

        private ModernComboBox AddDropDown(Control parent, string[] values, int x, int y, int w)
        {
            ModernComboBox cb = new ModernComboBox();
            cb.ItemHeight = S(20);
            cb.SetBounds(S(x), S(y), S(w), S(26));
            cb.DropDownStyle = ComboBoxStyle.DropDownList;
            if (values != null)
            {
                for (int i = 0; i < values.Length; i++) cb.Items.Add(values[i]);
                if (cb.Items.Count > 0) cb.SelectedIndex = 0;
            }
            parent.Controls.Add(cb);
            return cb;
        }

        private RoundedButton MakeButton(string text, int x, int y, int w, int h, UiButtonVariant variant, EventHandler onClick)
        {
            RoundedButton btn = new RoundedButton();
            btn.Text = text;
            btn.Variant = variant;
            btn.CornerRadius = 6;
            btn.SetBounds(S(x), S(y), S(w), S(h));
            btn.Click += onClick;
            return btn;
        }

        // ==================== Scheme Sync & Binding ====================
        public void RefreshSchemeList(string preferredName)
        {
            List<Scheme> list = _controller.Schemes;
            _suppressSchemeCombo = true;
            try
            {
                _schemeCombo.Items.Clear();
                for (int i = 0; i < list.Count; i++)
                {
                    _schemeCombo.Items.Add(list[i].Name);
                }
                string want = !string.IsNullOrEmpty(preferredName) ? preferredName : _controller.ActiveSchemeName;
                int idx = _schemeCombo.Items.IndexOf(want);
                if (idx < 0 && _schemeCombo.Items.Count > 0) idx = 0;
                if (idx >= 0) _schemeCombo.SelectedIndex = idx;
                _deleteBtn.Enabled = _schemeCombo.Items.Count > 0;
            }
            finally
            {
                _suppressSchemeCombo = false;
            }
            _statusBanner.Text = _controller.SchemeStatusText;
        }

        private void LoadInitialFormScheme()
        {
            Scheme active = _controller.FindScheme(_controller.ActiveSchemeName);
            if (active == null && _controller.Schemes.Count > 0)
            {
                active = _controller.Schemes[0];
            }
            if (active != null)
            {
                ApplySchemeToForm(active);
            }
            else
            {
                ApplySchemeToForm(JdpaintParameters.DefaultScheme("新模板"));
            }
        }

        public void ApplySchemeToForm(Scheme scheme)
        {
            if (scheme == null) return;
            _schemeNameBox.Text = scheme.Name;

            SetComboValue(_radiusCompCombo, scheme.Contour.RadiusCompensation);
            _surfaceHeightBox.Text = JdpaintParameters.FormatNumber(scheme.Contour.SurfaceHeight);
            _machiningDepthBox.Text = JdpaintParameters.FormatNumber(scheme.Contour.MachiningDepth);
            _sideAngleBox.Text = JdpaintParameters.FormatNumber(scheme.Contour.SideAngle);
            _allowanceBox.Text = JdpaintParameters.FormatNumber(scheme.Contour.Allowance);

            _suppressToolCombo = true;
            try
            {
                _toolGroupCombo.Text = scheme.Tool.GroupName;
                PopulateToolNamesForGroup(scheme.Tool.GroupName);
                _toolNameCombo.Text = scheme.Tool.ToolName;
            }
            finally
            {
                _suppressToolCombo = false;
            }
            SetComboValue(_approachMethodCombo, scheme.Tool.ApproachMethod);
            _machiningPrecisionBox.Text = JdpaintParameters.FormatNumber(scheme.Tool.MachiningPrecision);
            SetComboValue(_cuttingDirectionCombo, scheme.Tool.CuttingDirection);
            SetComboValue(_machiningOrderCombo, scheme.Tool.MachiningOrder);

            _spindleSpeedBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.SpindleSpeed);
            _feedSpeedBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.FeedSpeed);
            _cutDepthBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.CutDepth);
            _slotDepthBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.SlotDepth);
            _pathSpacingBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.PathSpacing);
            _rampingAngleBox.Text = JdpaintParameters.FormatNumber(scheme.Cutting.RampingAngle);
            SetComboValue(_rampingModeCombo, scheme.Cutting.RampingMode);

            SetComboValue(_pathRadiusCompCombo, scheme.Path.RadiusCompensation);
            _defineCompCheck.Checked = scheme.Path.DefineCompensation;
            _compValueBox.Text = JdpaintParameters.FormatNumber(scheme.Path.CompensationValue);
            _retainCurveHeightCheck.Checked = scheme.Path.RetainCurveHeight;
            _cutFromBottomCheck.Checked = scheme.Path.CutFromBottom;
            SetComboValue(_approachStyleCombo, scheme.Path.ApproachStyle);
            _approachLineLenBox.Text = JdpaintParameters.FormatNumber(scheme.Path.ApproachLineLength);
            _approachArcRadiusBox.Text = JdpaintParameters.FormatNumber(scheme.Path.ApproachArcRadius);
            _approachArcAngleBox.Text = JdpaintParameters.FormatNumber(scheme.Path.ApproachArcAngle);
            SetComboValue(_approachFailureCombo, scheme.Path.ApproachFailure);
            SetComboValue(_approachPositionCombo, scheme.Path.ApproachPosition);

            OnRadiusCompChanged();
            OnPathRadiusCompChanged();
            OnDefineCompChanged();
            OnApproachStyleChanged();
            UpdateToolGeometryDisplay();
            _deleteBtn.Enabled = (_controller.FindScheme(scheme.Name) != null);
        }

        public Scheme BuildSchemeFromForm(string overrideName)
        {
            string name = overrideName != null ? overrideName : _schemeNameBox.Text;
            string existingNative = "";
            Scheme existing = _controller.FindScheme(name.Trim());
            if (existing != null) existingNative = existing.NativeTemplate;

            return new Scheme(
                name,
                new ContourParameters(
                    _radiusCompCombo.Text,
                    _surfaceHeightBox.Text,
                    _machiningDepthBox.Text,
                    _sideAngleBox.Text,
                    _allowanceBox.Text),
                new ToolParameters(
                    _toolGroupCombo.Text,
                    _toolNameCombo.Text,
                    _approachMethodCombo.Text,
                    _machiningPrecisionBox.Text,
                    _cuttingDirectionCombo.Text,
                    _machiningOrderCombo.Text),
                new CuttingParameters(
                    _spindleSpeedBox.Text,
                    _feedSpeedBox.Text,
                    _cutDepthBox.Text,
                    _slotDepthBox.Text,
                    _pathSpacingBox.Text,
                    _rampingAngleBox.Text,
                    _rampingModeCombo.Text),
                new PathParameters(
                    _pathRadiusCompCombo.Text,
                    _defineCompCheck.Checked,
                    _compValueBox.Text,
                    _retainCurveHeightCheck.Checked,
                    _cutFromBottomCheck.Checked,
                    _approachStyleCombo.Text,
                    _approachLineLenBox.Text,
                    _approachArcRadiusBox.Text,
                    _approachArcAngleBox.Text,
                    _approachFailureCombo.Text,
                    _approachPositionCombo.Text),
                JdpaintParameters.EXECUTION_NATIVE,
                existingNative);
        }

        private void PopulateToolChoicesFromLibrary()
        {
            ToolLibrary lib = _controller.Library;
            if (lib == null) return;
            _suppressToolCombo = true;
            try
            {
                _toolGroupCombo.Items.Clear();
                List<string> groups = lib.GroupNames();
                for (int i = 0; i < groups.Count; i++) _toolGroupCombo.Items.Add(groups[i]);
            }
            finally
            {
                _suppressToolCombo = false;
            }
        }

        private void PopulateToolNamesForGroup(string groupName)
        {
            ToolLibrary lib = _controller.Library;
            _toolNameCombo.Items.Clear();
            if (lib == null) return;
            List<Tool> tools = lib.ToolsForGroup(groupName);
            for (int i = 0; i < tools.Count; i++) _toolNameCombo.Items.Add(tools[i].Name);
        }

        private void OnToolGroupChanged(object sender, EventArgs e)
        {
            if (_suppressToolCombo) return;
            _suppressToolCombo = true;
            try
            {
                PopulateToolNamesForGroup(_toolGroupCombo.Text);
                if (_toolNameCombo.Items.Count > 0) _toolNameCombo.SelectedIndex = 0;
            }
            finally
            {
                _suppressToolCombo = false;
            }
            UpdateToolGeometryDisplay();
        }

        private void OnToolChanged(object sender, EventArgs e)
        {
            if (_suppressToolCombo) return;
            UpdateToolGeometryDisplay();
        }

        private void UpdateToolGeometryDisplay()
        {
            ToolLibrary lib = _controller.Library;
            if (lib == null)
            {
                _toolGeometryLabel.Text = "真实刀具库尚未加载，可直接填写刀具组与刀具名称。";
                return;
            }
            try
            {
                Tool tool = lib.GetTool(_toolGroupCombo.Text.Trim(), _toolNameCombo.Text.Trim());
                KeyValuePair<string, string>[] vals = tool.DisplayValues();
                List<string> lines = new List<string>();
                for (int i = 0; i < vals.Length; i += 2)
                {
                    string line = vals[i].Key + "：" + vals[i].Value;
                    if (i + 1 < vals.Length) line += "    " + vals[i + 1].Key + "：" + vals[i + 1].Value;
                    lines.Add(line);
                }
                _toolGeometryLabel.Text = string.Join("\r\n", lines.ToArray());
            }
            catch (ToolLibraryError err)
            {
                _toolGeometryLabel.Text = FormatUserMessage(err, "无法读取当前刀具信息，请查看运行日志。");
            }
        }

        private void OnApplyToolDefaultsClicked(object sender, EventArgs e)
        {
            ToolLibrary lib = _controller.Library;
            if (lib == null)
            {
                SetBanner("真实刀具库尚未加载，无法填充默认转速/进给。", true);
                return;
            }
            try
            {
                Tool tool = lib.GetTool(_toolGroupCombo.Text.Trim(), _toolNameCombo.Text.Trim());
                _spindleSpeedBox.Text = JdpaintParameters.FormatNumber(tool.DefaultSpindleSpeed);
                _feedSpeedBox.Text = JdpaintParameters.FormatNumber(tool.DefaultFeedSpeed);
                SetBanner("已应用刀具默认主轴转速与进给速度。", false);
            }
            catch (ToolLibraryError err)
            {
                SetBanner(FormatUserMessage(err, "无法读取刀具默认参数，请查看运行日志。"), true);
            }
        }

        private void OnRadiusCompChanged()
        {
            bool closed = (_radiusCompCombo.Text == "关闭");
            SetInputEnabled(_sideAngleBox, !closed);
            SetInputEnabled(_allowanceBox, !closed);
            if (closed)
            {
                _sideAngleBox.Text = "0";
                _allowanceBox.Text = "0";
            }
        }

        private void OnPathRadiusCompChanged()
        {
            if (_pathRadiusCompCombo.Text == "关闭" && _defineCompCheck.Checked)
            {
                _defineCompCheck.Checked = false;
                OnDefineCompChanged();
            }
        }

        private void OnDefineCompChanged()
        {
            SetInputEnabled(_compValueBox, _defineCompCheck.Checked);
        }

        private void OnApproachStyleChanged()
        {
            string st = _approachStyleCombo.Text;
            SetInputEnabled(_approachLineLenBox, (st == "直线连接" || st == "直线相切"));
            SetInputEnabled(_approachArcRadiusBox, (st == "圆弧相切"));
            SetInputEnabled(_approachArcAngleBox, (st == "圆弧相切"));
            _approachFailureCombo.Enabled = (st != "关闭");
        }

        private void OnSchemeComboChanged(object sender, EventArgs e)
        {
            if (_suppressSchemeCombo || _schemeCombo.SelectedItem == null) return;
            string name = Convert.ToString(_schemeCombo.SelectedItem);
            Scheme s = _controller.FindScheme(name);
            if (s != null)
            {
                ApplySchemeToForm(s);
                _controller.SetActiveScheme(s.Name, true);
                RefreshVerifyPreview();
                SetBanner("已载入方案“" + s.Name + "”。", false);
            }
        }

        private void OnNewSchemeClicked(object sender, EventArgs e)
        {
            string suggested = SuggestNewName();
            try
            {
                Scheme s = BuildSchemeFromForm(suggested);
                _controller.SaveScheme(s);
                RefreshSchemeList(s.Name);
                ApplySchemeToForm(s);
                RefreshVerifyPreview();
                SetBanner("已新建方案“" + s.Name + "”（尚未写入精雕模板）。", false);
                RaiseSchemesUpdated();
            }
            catch (Exception ex)
            {
                SetBanner("新建失败：" + FormatUserMessage(ex, "发生未知系统异常，请查看运行日志。"), true);
            }
        }

        private void OnSaveSchemeClicked(object sender, EventArgs e)
        {
            try
            {
                Scheme s = BuildSchemeFromForm(null);
                _controller.SaveScheme(s);
                RefreshSchemeList(s.Name);
                _deleteBtn.Enabled = true;
                RefreshVerifyPreview();
                SetBanner("已保存方案“" + s.Name + "”至 schemes.json。", false);
                RaiseSchemesUpdated();
            }
            catch (Exception ex)
            {
                SetBanner("保存失败：" + FormatUserMessage(ex, "发生未知系统异常，请查看运行日志。"), true);
            }
        }

        private void OnDeleteSchemeClicked(object sender, EventArgs e)
        {
            string name = _schemeNameBox.Text.Trim();
            if (_controller.FindScheme(name) == null)
            {
                SetBanner("没有找到可删除的方案“" + name + "”。", true);
                return;
            }
            if (MessageBox.Show(
                this,
                "确定删除插件方案“" + name + "”吗？\n\n仅删除插件内方案记录，不会删除精雕软件中的同名模板。",
                "确认删除方案",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }
            try
            {
                _controller.DeleteScheme(name);
                RefreshSchemeList("");
                LoadInitialFormScheme();
                RefreshVerifyPreview();
                SetBanner("已删除方案“" + name + "”。", false);
                RaiseSchemesUpdated();
            }
            catch (Exception ex)
            {
                SetBanner("删除失败：" + FormatUserMessage(ex, "发生未知系统异常，请查看运行日志。"), true);
            }
        }

        private void OnLoadDefaultClicked(object sender, EventArgs e)
        {
            string name = _schemeNameBox.Text.Trim();
            if (string.IsNullOrEmpty(name)) name = SuggestNewName();
            ApplySchemeToForm(JdpaintParameters.DefaultScheme(name));
            RefreshVerifyPreview();
            SetBanner("已载入默认 4 页参数（点击“保存”持久化）。", false);
        }

        private void OnSyncToJdpaintClicked(object sender, EventArgs e)
        {
            if (_syncInProgress)
            {
                return;
            }
            if (PathTemplateWizardOps.WizardBridge == null)
            {
                SetBanner("精雕路径向导桥接尚未注册，暂不能直接写入精雕模板。", true);
                _controller.EmitLog("同步到精雕模板已跳过：PathTemplateWizardOps.WizardBridge 尚未注册。");
                return;
            }
            ToolLibrary library = _controller.Library;
            if (library == null)
            {
                SetBanner("真实刀具库 ToolLib.tst 尚未加载，不能写入精雕模板。", true);
                return;
            }
            Scheme scheme;
            try
            {
                scheme = BuildSchemeFromForm(null);
                SchemeStore.RequireExactTool(library, scheme);
            }
            catch (Exception ex)
            {
                SetBanner("同步校验失败：" + FormatUserMessage(ex, "方案参数校验出现异常，请检查输入项。"), true);
                return;
            }

            bool allowReplace = !string.IsNullOrEmpty(scheme.NativeTemplate) && scheme.NativeTemplate == scheme.Name;
            string targetName = scheme.Name;
            _syncInProgress = true;
            _syncBtn.Enabled = false;
            SetBanner("正在同步至精雕模板，请稍候...", false);
            _controller.EmitLog("开始后台同步方案至精雕模板：" + targetName);

            ThreadPool.QueueUserWorkItem(delegate
            {
                TemplateSaveResult res = null;
                Exception error = null;
                try
                {
                    WindowInfo w = Win32Input.FindMainWindow(0);
                    if (w == null || !Win32Defs.IsWindow(w.Main))
                    {
                        throw new TemplateError("未检测到 JDPaint 5.21 主窗口。");
                    }
                    res = PathTemplateWizardOps.SaveSchemeTemplate(
                        w, scheme, library, targetName,
                        delegate(string msg) { _controller.EmitLog(msg); },
                        30.0,
                        allowReplace);
                }
                catch (Exception ex)
                {
                    error = ex;
                }

                PostUiSafe(delegate
                {
                    _syncInProgress = false;
                    if (_syncBtn != null && !_syncBtn.IsDisposed)
                    {
                        _syncBtn.Enabled = true;
                    }
                    if (error != null)
                    {
                        string msg = FormatUserMessage(error, "同步到精雕模板时发生系统异常，请查看运行日志。");
                        SetBanner("同步失败：" + msg, true);
                        Trace.TraceWarning("Sync to JDPaint template failed: " + error.Message);
                        _controller.EmitLog("同步到精雕模板失败：" + msg);
                    }
                    else if (res != null)
                    {
                        SetBanner("已同步至精雕模板：" + res.Template, false);
                        _controller.EmitLog("已同步至精雕模板：" + res.Template);
                    }
                    else
                    {
                        SetBanner("同步未返回结果，请查看运行日志。", true);
                    }
                });
            });
        }

        private string FormatUserMessage(Exception ex, string fallbackChinese)
        {
            if (ex == null) return fallbackChinese;
            string raw = (ex.Message ?? "").Trim();
            string formatted = PureCS.Contracts.ChineseErrorFormatter.FormatMessage("", raw);
            if (formatted == PureCS.Contracts.ChineseErrorFormatter.GENERIC_SYSTEM_ERROR)
            {
                Trace.TraceWarning(fallbackChinese + " (" + ex.GetType().Name + ": " + raw + ")");
                return fallbackChinese;
            }
            return formatted;
        }

        private void PostUiSafe(MethodInvoker action)
        {
            Win32WindowHelper.PostUiSafe(this, action);
        }

        public void RefreshVerifyPreview()
        {
            try
            {
                Scheme s = BuildSchemeFromForm(null);
                JdpaintTemplatePreviewSnapshot snap =
                    JdpaintWorkspaceController.BuildPreviewFromScheme(s, _controller.Library, s.Name);
                _verifyTitleLabel.Text = snap.Title;
                _verifyNoteLabel.Text = snap.Note;
                List<string> lines = new List<string>();
                for (int g = 0; g < snap.Groups.Count; g++)
                {
                    TemplateDetailGroup grp = snap.Groups[g];
                    lines.Add("[" + grp.Section + "]");
                    for (int r = 0; r < grp.Rows.Length; r++)
                    {
                        lines.Add("  " + grp.Rows[r].Key + "：" + grp.Rows[r].Value);
                    }
                    lines.Add("");
                }
                _verifyBox.Text = string.Join("\r\n", lines.ToArray());
            }
            catch (Exception ex)
            {
                string msg = FormatUserMessage(ex, "参数校验出现异常，请检查输入项。");
                _verifyTitleLabel.Text = "参数校验未通过";
                _verifyNoteLabel.Text = msg;
                _verifyBox.Text = "请修正以下参数错误后重新核对：\r\n" + msg;
            }
        }

        private string SuggestNewName()
        {
            List<Scheme> list = _controller.Schemes;
            string baseName = "新模板";
            if (!NameExists(list, baseName)) return baseName;
            for (int i = 2; i < 999; i++)
            {
                string cand = baseName + " " + i.ToString(CultureInfo.InvariantCulture);
                if (!NameExists(list, cand)) return cand;
            }
            return baseName + " " + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture);
        }

        private static bool NameExists(IList<Scheme> list, string name)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Name == name) return true;
            }
            return false;
        }

        private static void SetComboValue(ComboBox combo, string value)
        {
            if (combo == null || string.IsNullOrEmpty(value)) return;
            int idx = combo.Items.IndexOf(value);
            if (idx >= 0) combo.SelectedIndex = idx;
        }

        private void SetBanner(string text, bool isError)
        {
            _statusBanner.Text = text ?? "";
            _statusBanner.ForeColor = isError ? _pal.Danger : _pal.Success;
        }

        private void RaiseSchemesUpdated()
        {
            EventHandler h = SchemesUpdated;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void OnControllerSchemesChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { RefreshSchemeList(""); });
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _pal = palette != null ? palette : ThemePalette.Current;
            string curFontScale = ThemePalette.ActiveFontScale;
            bool fontChanged = (_lastAppliedFontScale == null || _lastAppliedFontScale != curFontScale);

            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    BackColor = _pal.Bg;
                    _topBar.BackColor = _pal.HeadBg;
                    _footerBar.BackColor = _pal.StatusBg;
                    _statusBanner.ForeColor = _pal.Muted;
                    _tabs.ApplyTheme(_pal);

                    StyleChildControls(_topBar, fontChanged);
                    StyleChildControls(_footerBar, fontChanged);

                    TabPage[] pages = new TabPage[] { _pageContour, _pageTool, _pageCutting, _pagePath, _pageVerify };
                    for (int i = 0; i < pages.Length; i++)
                    {
                        pages[i].BackColor = _pal.CardBg;
                        StyleChildControls(pages[i], fontChanged);
                    }

                    _verifyCard.ApplyTheme(_pal);
                    _verifyBox.BackColor = _pal.CardBg;
                    _verifyBox.ForeColor = _pal.LogFg;

                    if (fontChanged)
                    {
                        _lastAppliedFontScale = curFontScale;
                        _statusBanner.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Regular, null);
                        _tabs.Font = ThemePalette.CreateFont("body", 9.0f, FontStyle.Bold, null);
                        _verifyBox.Font = ThemePalette.CreateFont("body", 9.0f, FontStyle.Regular, null);
                        LayoutTopBar();
                    }
                    LayoutVerifyPage();
                    Win32WindowHelper.ApplyTitleBarTheme(this, _pal.IsDark);
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        private void StyleChildControls(Control container, bool fontChanged)
        {
            Font bodyFont = fontChanged ? ThemePalette.CreateFont("body", 9.0f, FontStyle.Regular, null) : null;
            Font titleFont = fontChanged ? ThemePalette.CreateFont("body", 10.0f, FontStyle.Bold, null) : null;
            Font btnFont = fontChanged ? ThemePalette.CreateFont("small", 8.6f, FontStyle.Bold, null) : null;

            for (int i = 0; i < container.Controls.Count; i++)
            {
                Control c = container.Controls[i];
                if (c is Label)
                {
                    if (c == _statusBanner) continue;
                    string tag = c.Tag as string;
                    c.ForeColor = (tag == "muted") ? _pal.Muted : _pal.Text;
                    if (fontChanged) c.Font = (tag == "title") ? titleFont : bodyFont;
                }
                else if (c is RoundedButton)
                {
                    RoundedButton b = (RoundedButton)c;
                    b.ApplyTheme(_pal);
                    if (fontChanged) b.Font = btnFont;
                }
                else if (c is ModernTextBoxHost)
                {
                    ModernTextBoxHost host = (ModernTextBoxHost)c;
                    host.ApplyTheme(_pal);
                    if (fontChanged)
                    {
                        host.Font = bodyFont;
                        host.InnerTextBox.Font = bodyFont;
                    }
                }
                else if (c is ModernComboBox)
                {
                    ModernComboBox cb = (ModernComboBox)c;
                    cb.ApplyTheme(_pal);
                    if (fontChanged) cb.Font = bodyFont;
                }
                else if (c is ModernCheckBox)
                {
                    ModernCheckBox ck = (ModernCheckBox)c;
                    ck.ApplyTheme(_pal);
                    if (fontChanged) ck.Font = bodyFont;
                }
                else if (c is ModernRadioButton)
                {
                    ModernRadioButton rb = (ModernRadioButton)c;
                    rb.ApplyTheme(_pal);
                    if (fontChanged) rb.Font = bodyFont;
                }
                else if (c is SurfaceCard)
                {
                    ((SurfaceCard)c).ApplyTheme(_pal);
                }
            }
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(ThemePalette.Current); });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(_pal); });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _controller.SchemesChanged -= OnControllerSchemesChanged;
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
            }
            base.Dispose(disposing);
        }
    }
}
