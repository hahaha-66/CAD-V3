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
            _pageCards.Clear();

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

            _statusBannerCard = new SurfaceCard();
            _statusBannerCard.CornerRadius = 6;
            _statusBannerCard.ShowShadow = false;
            _statusBannerCard.Padding = new Padding(S(10), 0, S(10), 0);
            _statusBannerCard.SetBounds(S(244), S(44), S(470), S(26));

            _statusBanner = new Label();
            _statusBanner.Dock = DockStyle.Fill;
            _statusBanner.TextAlign = ContentAlignment.MiddleLeft;
            _statusBanner.AutoEllipsis = true;
            _statusBanner.Text = _controller.SchemeStatusText;
            _statusBannerCard.Controls.Add(_statusBanner);

            _topBar.Controls.AddRange(new Control[] { _pickLbl, _schemeCombo, _nameLbl, _newBtn, _saveBtn, _deleteBtn, _defaultBtn, _syncBtn, _statusBannerCard });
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
                LayoutAllPageCards();
                if (_tabs.SelectedTab == _pageVerify)
                {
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
            footerHint.AutoEllipsis = true;
            footerHint.Padding = new Padding(0, 0, S(12), 0);
            footerHint.Tag = "muted";
            footerHint.Text = "方案自动本地保存并保留备份；不改动 CAD 图纸  ·  Ctrl+S 保存 · Esc 关闭";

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

        private void AddPageHeader(TabPage page, string title, string subtitle)
        {
            Label titleLbl = MakeLabel(title, 16, 10, 660, 22);
            titleLbl.Tag = "title";
            Label noteLbl = MakeLabel(subtitle, 16, 32, 660, 20);
            noteLbl.Tag = "muted";
            page.Controls.Add(titleLbl);
            page.Controls.Add(noteLbl);
        }

        private SurfaceCard CreateSectionCard(TabPage page, string sectionTitle, int y, int h)
        {
            SurfaceCard card = new SurfaceCard();
            card.CornerRadius = 8;
            card.ShowShadow = false;
            card.SetBounds(S(16), S(y), S(688), S(h));

            Label secLbl = MakeLabel(sectionTitle, 20, 10, 320, 20);
            secLbl.Tag = "section";
            card.Controls.Add(secLbl);

            page.Controls.Add(card);
            _pageCards.Add(card);
            return card;
        }

        private void BuildContourPage(TabPage page)
        {
            AddPageHeader(page, "轮廓切割参数", "设置轮廓半径补偿、Z 向表面高度、加工深度与侧面余量。");
            _contourCard = CreateSectionCard(page, "几何补偿与深度", 58, 196);

            int y = 38;
            AddRowLabel(_contourCard, "半径补偿", 20, y, 136);
            _radiusCompCombo = AddDropDown(_contourCard, RadiusCompensation.Values, 160, y, 168);
            _radiusCompCombo.SelectedIndexChanged += delegate { OnRadiusCompChanged(); };

            y += 36;
            AddRowLabel(_contourCard, "表面高度 (mm)", 20, y, 136);
            _surfaceHeightBox = AddText(_contourCard, "0", 160, y, 168);

            AddRowLabel(_contourCard, "加工深度 (mm)", 352, y, 136);
            _machiningDepthBox = AddText(_contourCard, "25", 492, y, 168);

            y += 36;
            AddRowLabel(_contourCard, "侧面角度 (度)", 20, y, 136);
            _sideAngleBox = AddText(_contourCard, "0", 160, y, 168);

            AddRowLabel(_contourCard, "加工余量 (mm)", 352, y, 136);
            _allowanceBox = AddText(_contourCard, "0", 492, y, 168);

            Label tip = MakeLabel("提示：半径补偿设为“关闭”时，侧面角度与加工余量将自动归零并禁用。", 20, y + 42, 640, 26);
            tip.Tag = "muted";
            _contourCard.Controls.Add(tip);

            page.Resize += delegate { LayoutSingleCardPage(page, _contourCard); };
        }

        private void BuildToolPage(TabPage page)
        {
            AddPageHeader(page, "刀具与加工策略", "选择精雕刀具库中的刀具，并配置逼近方式、走刀方向与精度。");

            _toolSelectCard = CreateSectionCard(page, "刀具选择", 58, 144);
            int y = 34;
            AddRowLabel(_toolSelectCard, "刀具组", 20, y, 120);
            _toolGroupCombo = new ModernComboBox();
            _toolGroupCombo.ItemHeight = S(20);
            _toolGroupCombo.SetBounds(S(144), S(y), S(236), S(26));
            _toolGroupCombo.DropDownStyle = ComboBoxStyle.DropDown;
            _toolGroupCombo.SelectedIndexChanged += OnToolGroupChanged;
            _toolSelectCard.Controls.Add(_toolGroupCombo);

            y += 32;
            AddRowLabel(_toolSelectCard, "刀具名称", 20, y, 120);
            _toolNameCombo = new ModernComboBox();
            _toolNameCombo.ItemHeight = S(20);
            _toolNameCombo.SetBounds(S(144), S(y), S(236), S(26));
            _toolNameCombo.DropDownStyle = ComboBoxStyle.DropDown;
            _toolNameCombo.SelectedIndexChanged += OnToolChanged;
            _toolSelectCard.Controls.Add(_toolNameCombo);

            _applyToolDefaultsBtn = MakeButton("应用刀具默认转速/进给", 396, y, 216, 26, UiButtonVariant.Secondary, OnApplyToolDefaultsClicked);
            _toolSelectCard.Controls.Add(_applyToolDefaultsBtn);

            _toolGeometryLabel = MakeLabel("真实刀具库尚未加载，可直接填写刀具组与刀具名称。", 144, 98, 516, 40);
            _toolGeometryLabel.Tag = "muted";
            _toolSelectCard.Controls.Add(_toolGeometryLabel);

            _toolStrategyCard = CreateSectionCard(page, "走刀与精度", 214, 108);
            y = 36;
            AddRowLabel(_toolStrategyCard, "逼近方式", 20, y, 120);
            _approachMethodCombo = AddDropDown(_toolStrategyCard, ApproachMethod.Values, 144, y, 176);

            AddRowLabel(_toolStrategyCard, "加工精度 (mm)", 348, y, 140);
            _machiningPrecisionBox = AddText(_toolStrategyCard, "0.01", 492, y, 168);

            y += 34;
            AddRowLabel(_toolStrategyCard, "走刀方向", 20, y, 120);
            _cuttingDirectionCombo = AddDropDown(_toolStrategyCard, CuttingDirection.Values, 144, y, 176);

            AddRowLabel(_toolStrategyCard, "加工顺序", 348, y, 140);
            _machiningOrderCombo = AddDropDown(_toolStrategyCard, MachiningOrder.Values, 492, y, 168);

            PopulateToolChoicesFromLibrary();
            page.Resize += delegate { LayoutTwoCardPage(page, _toolSelectCard, _toolStrategyCard); };
        }

        private void BuildCuttingPage(TabPage page)
        {
            AddPageHeader(page, "切削用量参数", "统一双列对齐配置主轴转速、进给速度、分层切深与进刀方式。");
            _cuttingCard = CreateSectionCard(page, "转速、进给与切深", 58, 222);

            int lblW = 144;
            int y = 38;
            AddRowLabel(_cuttingCard, "主轴转速 (r/min)", 20, y, lblW);
            _spindleSpeedBox = AddText(_cuttingCard, "16000", 168, y, 152);

            AddRowLabel(_cuttingCard, "进给速度", 348, y, lblW);
            _feedSpeedBox = AddText(_cuttingCard, "6", 496, y, 156);

            y += 36;
            AddRowLabel(_cuttingCard, "吃刀深度 (mm)", 20, y, lblW);
            _cutDepthBox = AddText(_cuttingCard, "1", 168, y, 152);

            AddRowLabel(_cuttingCard, "开槽深度 (mm)", 348, y, lblW);
            _slotDepthBox = AddText(_cuttingCard, "0", 496, y, 156);

            y += 36;
            AddRowLabel(_cuttingCard, "路径间距 (mm)", 20, y, lblW);
            _pathSpacingBox = AddText(_cuttingCard, "0.5", 168, y, 152);

            AddRowLabel(_cuttingCard, "下刀角度 (度)", 348, y, lblW);
            _rampingAngleBox = AddText(_cuttingCard, "0.5", 496, y, 156);

            y += 36;
            AddRowLabel(_cuttingCard, "进刀方式", 20, y, lblW);
            _rampingModeCombo = AddDropDown(_cuttingCard, RampingMode.Values, 168, y, 152);

            Label tip = MakeLabel("校验规则：吃刀深度不能大于第 1 页“轮廓切割”的加工深度。", 20, y + 40, 636, 26);
            tip.Tag = "muted";
            _cuttingCard.Controls.Add(tip);

            page.Resize += delegate { LayoutSingleCardPage(page, _cuttingCard); };
        }

        private void BuildPathPage(TabPage page)
        {
            AddPageHeader(page, "加工路径与进刀", "配置路径半径补偿选项、切割方向及进刀过渡几何参数。");

            _pathCompCard = CreateSectionCard(page, "路径补偿与方向", 56, 104);
            int y = 34;
            AddRowLabel(_pathCompCard, "路径半径补偿", 20, y, 136);
            _pathRadiusCompCombo = AddDropDown(_pathCompCard, RadiusCompensation.Values, 160, y, 160);
            _pathRadiusCompCombo.SelectedIndexChanged += delegate { OnPathRadiusCompChanged(); };

            _defineCompCheck = new ModernCheckBox();
            _defineCompCheck.Text = "定义补偿值";
            _defineCompCheck.SetBounds(S(348), S(y), S(138), S(26));
            _defineCompCheck.CheckedChanged += delegate { OnDefineCompChanged(); };
            _pathCompCard.Controls.Add(_defineCompCheck);

            _compValueBox = AddText(_pathCompCard, "0", 492, y, 160);

            y += 34;
            _retainCurveHeightCheck = new ModernCheckBox();
            _retainCurveHeightCheck.Text = "保留曲线高度";
            _retainCurveHeightCheck.SetBounds(S(160), S(y), S(160), S(26));
            _pathCompCard.Controls.Add(_retainCurveHeightCheck);

            _cutFromBottomCheck = new ModernCheckBox();
            _cutFromBottomCheck.Text = "从下向上切割";
            _cutFromBottomCheck.SetBounds(S(348), S(y), S(160), S(26));
            _pathCompCard.Controls.Add(_cutFromBottomCheck);

            _pathApproachCard = CreateSectionCard(page, "进刀过渡设置", 170, 164);
            y = 34;
            AddRowLabel(_pathApproachCard, "进刀方式", 20, y, 136);
            _approachStyleCombo = AddDropDown(_pathApproachCard, ApproachStyle.Values, 160, y, 160);
            _approachStyleCombo.SelectedIndexChanged += delegate { OnApproachStyleChanged(); };

            AddRowLabel(_pathApproachCard, "直线长度 (mm)", 348, y, 136);
            _approachLineLenBox = AddText(_pathApproachCard, "2", 492, y, 160);

            y += 34;
            AddRowLabel(_pathApproachCard, "圆弧半径 (mm)", 20, y, 136);
            _approachArcRadiusBox = AddText(_pathApproachCard, "3", 160, y, 160);

            AddRowLabel(_pathApproachCard, "圆弧角度 (度)", 348, y, 136);
            _approachArcAngleBox = AddText(_pathApproachCard, "90", 492, y, 160);

            y += 34;
            AddRowLabel(_pathApproachCard, "计算失败时", 20, y, 136);
            _approachFailureCombo = AddDropDown(_pathApproachCard, ApproachFailure.Values, 160, y, 160);

            AddRowLabel(_pathApproachCard, "进刀位置", 348, y, 136);
            _approachPositionCombo = AddDropDown(_pathApproachCard, ApproachPosition.Values, 492, y, 160);

            Label tip = MakeLabel("提示：配合“Alt+左键设起点”使用时，建议精雕模板进刀位置设为“轮廓起点”。", 20, 133, 636, 24);
            tip.Tag = "muted";
            _pathApproachCard.Controls.Add(tip);

            page.Resize += delegate { LayoutTwoCardPage(page, _pathCompCard, _pathApproachCard); };
        }

        private void BuildVerifyPage(TabPage page)
        {
            _verifyTitleLabel = MakeLabel("方案参数核对预览", 16, 10, 660, 22);
            _verifyTitleLabel.Tag = "title";
            _verifyNoteLabel = MakeLabel("", 16, 32, 660, 20);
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
            _pageCards.Add(_verifyCard);
            page.Resize += delegate { LayoutVerifyPage(); };
            LayoutVerifyPage();
        }

        private void LayoutPageHeaders(TabPage page, int innerW)
        {
            if (page == null || page.IsDisposed) return;
            for (int i = 0; i < page.Controls.Count; i++)
            {
                Label lbl = page.Controls[i] as Label;
                if (lbl != null)
                {
                    string tag = lbl.Tag as string;
                    if (tag == "title" || tag == "muted")
                    {
                        lbl.Width = innerW;
                    }
                }
            }
        }

        private void LayoutSingleCardPage(TabPage page, SurfaceCard card)
        {
            if (page == null || page.IsDisposed || card == null || card.IsDisposed) return;
            int cw = page.ClientSize.Width;
            if (cw <= S(64)) return;
            int padX = S(16);
            int innerW = Math.Max(S(120), cw - padX * 2);
            LayoutPageHeaders(page, innerW);
            card.Left = padX;
            card.Width = innerW;
        }

        private void LayoutTwoCardPage(TabPage page, SurfaceCard topCard, SurfaceCard bottomCard)
        {
            if (page == null || page.IsDisposed) return;
            int cw = page.ClientSize.Width;
            if (cw <= S(64)) return;
            int padX = S(16);
            int innerW = Math.Max(S(120), cw - padX * 2);
            LayoutPageHeaders(page, innerW);
            if (topCard != null && !topCard.IsDisposed)
            {
                topCard.Left = padX;
                topCard.Width = innerW;
            }
            if (bottomCard != null && !bottomCard.IsDisposed)
            {
                bottomCard.Left = padX;
                bottomCard.Width = innerW;
            }
        }

        private void LayoutAllPageCards()
        {
            LayoutSingleCardPage(_pageContour, _contourCard);
            LayoutTwoCardPage(_pageTool, _toolSelectCard, _toolStrategyCard);
            LayoutSingleCardPage(_pageCutting, _cuttingCard);
            LayoutTwoCardPage(_pagePath, _pathCompCard, _pathApproachCard);
            LayoutVerifyPage();
        }

        private void LayoutVerifyPage()
        {
            if (_pageVerify == null || _pageVerify.IsDisposed || _verifyCard == null || _verifyCard.IsDisposed) return;
            int cw = _pageVerify.ClientSize.Width;
            int ch = _pageVerify.ClientSize.Height;
            if (cw <= S(64) || ch <= S(96)) return;
            int padX = S(16);
            int topY = S(58);
            int innerW = Math.Max(S(120), cw - padX * 2);
            if (_verifyTitleLabel != null) _verifyTitleLabel.SetBounds(padX, S(10), innerW, S(22));
            if (_verifyNoteLabel != null) _verifyNoteLabel.SetBounds(padX, S(32), innerW, S(20));
            _verifyCard.SetBounds(padX, topY, innerW, Math.Max(S(80), ch - topY - S(14)));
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
            if (_statusBannerCard != null)
            {
                int bx = _syncBtn.Right + S(10);
                _statusBannerCard.SetBounds(bx, y2, Math.Max(S(100), w - pad - bx), rowH);
            }
        }

        private Label MakeLabel(string text, int x, int y, int w, int h)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.SetBounds(S(x), S(y), S(w), S(h));
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            return lbl;
        }

        private void AddRowLabel(Control parent, string text, int x, int y, int w)
        {
            parent.Controls.Add(MakeLabel(text, x, y, w, 26));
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
