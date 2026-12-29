using System;
using System.Drawing;
using System.Windows.Forms;
using PureCS.Jdpaint;

namespace PureCS.Ui.Jdpaint
{
    public sealed partial class JdpaintSchemeEditorForm
    {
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
            footerHint.Text = "方案会自动保存到本地并保留备份；不会改动 AutoCAD 图纸。";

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
    }
}
