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
    /// Embedded JDPaint 5.21 home workspace panel mounted into MainForm via SetJdpaintHomeControl.
    /// Noise-reduced modern layout:
    /// - 2 compact top vector-icon task cards (108px, shadow, rounded, deduplicated chip bar)
    /// - Grouped SurfaceCard control strip with single lightweight accent button
    /// - Borderless 2x2 SurfaceCard process summary grid + calm empty state
    /// - Auto-hiding busy/error run bar so idle state shows only MainForm's global status bar
    /// Compatible with Windows XP (800x600 safe) and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class JdpaintHomePanel : UserControl
    {
        private const int OUTER_PAD = 12;
        private const int CARD_GAP = 12;
        private const int CARDS_HEIGHT = 108;

        private readonly JdpaintWorkspaceController _controller;
        private readonly float _dpiScale;
        private ThemePalette _pal;
        private string _lastAppliedFontScale = null;
        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private float Sf(float px) { return px * _dpiScale; }

        private JdpaintFloatingBarForm _floatingBar;
        private JdpaintSchemeEditorForm _schemeEditor;
        private MainForm _hostMainForm;

        private Panel _cardsRow;
        private JdpaintTaskCard _cardGenerate;
        private JdpaintTaskCard _cardFloatingBar;

        private SurfaceCard _controlStrip;
        private Color _connDotColor = Color.Gray;
        private int _connDotCenterY = 20;
        private bool _drawGroupDivider = false;
        private int _groupDividerX = 0;
        private int _groupDividerTop = 8;
        private int _groupDividerBottom = 30;
        private Label _connTextLabel;
        private RoundedButton _probeBtn;
        private RoundedButton _hotkeyToggleBtn;
        private RoundedButton _refreshTplBtn;
        private RoundedButton _calibrateBtn;
        private RoundedButton _schemeEditorBtn;
        private RoundedButton _settingsBtn;

        private Panel _previewSection;
        private Panel _previewHeader;
        private Label _previewTitleLabel;
        private Panel _previewTplPill;
        private string _previewTplName = "";
        private Label _previewCountLabel;
        private Panel _previewBody;
        private TableLayoutPanel _previewTable;
        private ToolTip _previewTip;

        private Panel _runBarDivider;
        private Panel _runBar;
        private Label _runStatusLabel;
        private RoundedButton _cancelBtn;

        private ContextMenuStrip _templateMenu;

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
            Padding = new Padding(S(OUTER_PAD), S(OUTER_PAD), S(OUTER_PAD), 0);

            BuildLayout();
            SyncFromController();
            RebuildPreviewUi(_controller.LastPreview);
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
        public string GenerateCardChipText { get { return _cardGenerate != null ? _cardGenerate.ChipText : ""; } }
        public string FloatingBarCardBadgeText { get { return _cardFloatingBar != null ? _cardFloatingBar.RightBadgeText : ""; } }
        public string ConnectionText { get { return _connTextLabel != null ? _connTextLabel.Text : ""; } }

        public void AttachHostMainForm(MainForm mainForm)
        {
            _hostMainForm = mainForm;
            _controller.AttachMainForm(mainForm);
        }

        private void BuildLayout()
        {
            _previewTip = new ToolTip();

            // Transient bottom run bar (hidden when idle to avoid double bottom bars)
            _runBar = new Panel();
            _runBar.Dock = DockStyle.Bottom;
            _runBar.Height = S(34);
            _runBar.Padding = new Padding(S(8), S(4), S(6), S(4));
            _runBar.Visible = false;
            Win32WindowHelper.EnableDoubleBuffer(_runBar);

            _cancelBtn = MakeStripButton("取消任务", UiButtonVariant.Danger, delegate { _controller.RequestCancel(); });
            _cancelBtn.Dock = DockStyle.Right;
            _cancelBtn.Width = S(84);
            _cancelBtn.Visible = false;

            _runStatusLabel = MakeLabel(_controller.RunStatusText, null, ContentAlignment.MiddleLeft, _pal.InfoFg, _pal.StatusBg, null);
            _runStatusLabel.Dock = DockStyle.Fill;
            _runStatusLabel.AutoEllipsis = true;
            _runBar.Controls.Add(_runStatusLabel);
            _runBar.Controls.Add(_cancelBtn);

            _runBarDivider = MakeTopSpacer(1);
            _runBarDivider.Dock = DockStyle.Bottom;
            _runBarDivider.Visible = false;

            // Top row: 2 compact side-by-side vector-icon cards (108px)
            _cardsRow = new Panel();
            _cardsRow.Dock = DockStyle.Top;
            _cardsRow.Height = S(CARDS_HEIGHT);
            _cardsRow.Resize += delegate { RelayoutCards(); };
            Win32WindowHelper.EnableDoubleBuffer(_cardsRow);

            _cardGenerate = new JdpaintTaskCard("generate", "1", "设起点并生成刀路", "toolpath", true);
            _cardGenerate.CardClicked += delegate { OnGenerateCardClicked(); };
            _cardGenerate.GearClicked += delegate { RaiseSettingsTab("jdp.hotkey"); };
            _cardGenerate.ChipClicked += delegate(object s, JdpaintChipClickEventArgs e) { OpenTemplateQuickMenu(e.ScreenBounds); };

            _cardFloatingBar = new JdpaintTaskCard("floating_bar", "2", "模板悬浮窗", "template_list", false);
            _cardFloatingBar.CardClicked += delegate { ToggleFloatingBar(true); };
            _cardFloatingBar.GearClicked += delegate { RaiseSettingsTab("jdp.method"); };

            _cardsRow.Controls.Add(_cardGenerate);
            _cardsRow.Controls.Add(_cardFloatingBar);

            // Control strip: light SurfaceCard with status indicator + 2 logical button groups
            _controlStrip = new SurfaceCard();
            _controlStrip.Dock = DockStyle.Top;
            _controlStrip.Height = S(40);
            _controlStrip.CornerRadius = S(8);
            _controlStrip.ShowShadow = false;
            _controlStrip.Resize += delegate { LayoutControlStrip(); };
            _controlStrip.Paint += OnControlStripPaint;

            _connDotColor = _pal.Hint;
            _connTextLabel = MakeLabel("未检测到窗口", null, ContentAlignment.MiddleLeft, _pal.Muted, _pal.CardBg, null);
            _connTextLabel.AutoEllipsis = true;

            _probeBtn = MakeStripButton("检测", UiButtonVariant.Ghost, delegate { _controller.RefreshJdpaintStatusAsync(true); });
            _hotkeyToggleBtn = MakeStripButton("暂停触发", UiButtonVariant.Secondary, delegate { _controller.ToggleHotkeyPause(); });
            _refreshTplBtn = MakeStripButton("刷新模板", UiButtonVariant.Ghost, delegate { _controller.ReadNativeTemplates(false, false); });
            _calibrateBtn = MakeStripButton("核对精雕", UiButtonVariant.Soft, delegate { _controller.CalibrateNativeTemplate(); });
            _schemeEditorBtn = MakeStripButton("方案编辑", UiButtonVariant.Ghost, delegate { OpenSchemeEditor(); });
            _settingsBtn = MakeStripButton("精雕设置", UiButtonVariant.Ghost, delegate { RaiseSettingsTab("jdp.hotkey"); });

            _controlStrip.Controls.AddRange(new Control[] {
                _connTextLabel, _probeBtn, _hotkeyToggleBtn, _refreshTplBtn, _calibrateBtn, _schemeEditorBtn, _settingsBtn
            });

            // Lower section: borderless header + 2x2 SurfaceCard process summary grid
            _previewSection = new Panel();
            _previewSection.Dock = DockStyle.Fill;
            Win32WindowHelper.EnableDoubleBuffer(_previewSection);

            _previewHeader = new Panel();
            _previewHeader.Dock = DockStyle.Top;
            _previewHeader.Height = S(30);
            _previewHeader.Resize += delegate { LayoutPreviewHeader(); };
            Win32WindowHelper.EnableDoubleBuffer(_previewHeader);

            _previewTitleLabel = MakeLabel("当前方案工艺摘要", null, ContentAlignment.MiddleLeft, _pal.Text, _pal.Bg, null);
            _previewTitleLabel.AutoSize = true;

            _previewTplPill = new Panel();
            _previewTplPill.Height = S(20);
            _previewTplPill.Visible = false;
            _previewTplPill.Paint += OnTemplatePillPaint;
            Win32WindowHelper.EnableDoubleBuffer(_previewTplPill);

            _previewCountLabel = MakeLabel("", null, ContentAlignment.MiddleRight, _pal.Muted, _pal.Bg, null);
            _previewCountLabel.Dock = DockStyle.Right;
            _previewCountLabel.Width = S(120);
            _previewCountLabel.AutoEllipsis = true;

            _previewHeader.Controls.Add(_previewCountLabel);
            _previewHeader.Controls.Add(_previewTplPill);
            _previewHeader.Controls.Add(_previewTitleLabel);

            _previewBody = new Panel();
            _previewBody.Dock = DockStyle.Fill;
            _previewBody.AutoScroll = true;
            _previewBody.Padding = new Padding(0, S(2), 0, S(8));
            Win32WindowHelper.EnableDoubleBuffer(_previewBody);

            _previewTable = new TableLayoutPanel();
            _previewTable.Dock = DockStyle.Top;
            _previewTable.AutoSize = true;
            _previewTable.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _previewTable.ColumnCount = 2;
            _previewTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50.0f));
            _previewTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50.0f));

            _previewBody.Controls.Add(_previewTable);
            _previewSection.Controls.Add(_previewBody);
            _previewSection.Controls.Add(_previewHeader);

            Controls.Add(_previewSection);
            Controls.Add(MakeTopSpacer(S(10)));
            Controls.Add(_controlStrip);
            Controls.Add(MakeTopSpacer(S(8)));
            Controls.Add(_cardsRow);
            Controls.Add(_runBarDivider);
            Controls.Add(_runBar);

            LayoutControlStrip();
            LayoutPreviewHeader();
            RelayoutCards();
        }

        private static Panel MakeTopSpacer(int height)
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Top;
            p.Height = height;
            return p;
        }

        private static Label MakeLabel(string text, string tag, ContentAlignment align, Color fg, Color bg, Font font)
        {
            Label lbl = new Label();
            lbl.Text = text ?? "";
            if (tag != null) lbl.Tag = tag;
            lbl.TextAlign = align;
            lbl.ForeColor = fg;
            lbl.BackColor = bg;
            if (font != null) lbl.Font = font;
            return lbl;
        }

        private RoundedButton MakeStripButton(string text, UiButtonVariant variant, EventHandler onClick)
        {
            RoundedButton btn = new RoundedButton();
            btn.Text = text;
            btn.Variant = variant;
            btn.CornerRadius = S(6);
            btn.Click += onClick;
            return btn;
        }

        private void OnControlStripPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            SmoothingMode oldSmooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                int dotD = S(8);
                using (SolidBrush db = new SolidBrush(_connDotColor))
                {
                    g.FillEllipse(db, S(10), _connDotCenterY - dotD / 2, dotD, dotD);
                }
                if (_drawGroupDivider && _groupDividerBottom > _groupDividerTop)
                {
                    using (Pen pen = new Pen(_pal.Divider, 1.0f))
                    {
                        g.DrawLine(pen, _groupDividerX, _groupDividerTop, _groupDividerX, _groupDividerBottom);
                    }
                }
            }
            finally { g.SmoothingMode = oldSmooth; }
        }

        private void OnTemplatePillPaint(object sender, PaintEventArgs e)
        {
            if (string.IsNullOrEmpty(_previewTplName) || _previewTplPill.Width <= 4) return;
            Graphics g = e.Graphics;
            UiDrawHelper.ConfigureHighQuality(g);
            Rectangle r = new Rectangle(0, 0, _previewTplPill.Width - 1, _previewTplPill.Height - 1);
            UiDrawHelper.FillRoundedRect(g, _pal.AccentSoft, r, S(5));
            UiDrawHelper.DrawRoundedRect(g, _pal.InfoBorder, r, S(5), 1.0f);
            Font pf = ThemePalette.CreateFont("small", 8.0f, FontStyle.Bold, null);
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, _previewTplName, pf, r, _pal.InfoFg, flags);
        }

        private void LayoutPreviewHeader()
        {
            if (_previewHeader == null || _previewTitleLabel == null) return;
            int h = _previewHeader.Height;
            int titleW = _previewTitleLabel.PreferredWidth;
            _previewTitleLabel.Location = new Point(S(4), Math.Max(0, (h - _previewTitleLabel.PreferredHeight) / 2));

            if (!string.IsNullOrEmpty(_previewTplName))
            {
                Font pf = ThemePalette.CreateFont("small", 8.0f, FontStyle.Bold, null);
                int measured = TextRenderer.MeasureText(_previewTplName, pf, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                int maxPillW = Math.Max(S(60), _previewHeader.ClientSize.Width - titleW - S(150));
                int pillH = S(20);
                _previewTplPill.SetBounds(S(12) + titleW, (h - pillH) / 2, Math.Min(maxPillW, measured + S(16)), pillH);
                _previewTplPill.Visible = true;
                _previewTplPill.Invalidate();
            }
            else { _previewTplPill.Visible = false; }
        }

        private void LayoutControlStrip()
        {
            if (_controlStrip == null || _probeBtn == null) return;
            int padX = S(10), topY = S(7), gapX = S(4), divGap = S(13), rowGapY = S(6);
            int btnH = S(26), dotSlotW = S(14), labelH = S(24);
            int stripW = _controlStrip.ClientSize.Width > 0 ? _controlStrip.ClientSize.Width : _controlStrip.Width;
            int maxRight = stripW > S(40) ? (stripW - padX) : S(800);
            int connTextX = padX + dotSlotW;

            RoundedButton[] btns = new RoundedButton[] { _probeBtn, _hotkeyToggleBtn, _refreshTplBtn, _calibrateBtn, _schemeEditorBtn, _settingsBtn };
            int[] minWidths = new int[] { 46, 68, 68, 68, 68, 68 };
            int[] btnWidths = new int[btns.Length];
            int totalBtnW = divGap;
            for (int i = 0; i < btns.Length; i++)
            {
                int w = S(minWidths[i]);
                if (btns[i].Font != null)
                {
                    int measured = TextRenderer.MeasureText(btns[i].Text ?? "", btns[i].Font).Width + S(14);
                    if (measured > w) w = measured;
                }
                btnWidths[i] = w;
                totalBtnW += w + ((i > 0 && i != 2) ? gapX : 0);
            }

            int desiredConnW = S(142), minConnW = S(108);
            int availForConn = maxRight - connTextX - S(6) - totalBtnW;

            if (availForConn >= minConnW || stripW <= S(40))
            {
                int connW = (stripW > S(40) && availForConn < desiredConnW) ? Math.Max(minConnW, availForConn) : desiredConnW;
                int labelY = (S(40) - labelH) / 2;
                _connTextLabel.SetBounds(connTextX, labelY, connW, labelH);
                _connDotCenterY = labelY + labelH / 2;

                int x = Math.Max(connTextX + connW + S(4), maxRight - totalBtnW);
                for (int i = 0; i < btns.Length; i++)
                {
                    if (i == 2)
                    {
                        _drawGroupDivider = true;
                        _groupDividerX = x + divGap / 2;
                        _groupDividerTop = topY + S(4);
                        _groupDividerBottom = topY + btnH - S(4);
                        x += divGap;
                    }
                    btns[i].SetBounds(x, topY, btnWidths[i], btnH);
                    x += btnWidths[i] + ((i == 1) ? 0 : gapX);
                }
                if (_controlStrip.Height != S(40)) _controlStrip.Height = S(40);
            }
            else
            {
                _drawGroupDivider = false;
                _connTextLabel.SetBounds(connTextX, S(6), Math.Max(S(80), maxRight - connTextX), labelH);
                _connDotCenterY = S(6) + labelH / 2;

                int rowY = S(6) + labelH + rowGapY;
                int x = padX;
                for (int i = 0; i < btns.Length; i++)
                {
                    if (x > padX && x + btnWidths[i] > maxRight) { x = padX; rowY += btnH + rowGapY; }
                    btns[i].SetBounds(x, rowY, btnWidths[i], btnH);
                    x += btnWidths[i] + gapX;
                }
                int targetH = rowY + btnH + S(8);
                if (_controlStrip.Height != targetH) _controlStrip.Height = targetH;
            }
            _controlStrip.Invalidate();
        }

        private void RelayoutCards()
        {
            int gap = S(CARD_GAP), h = S(CARDS_HEIGHT);
            int availW = _cardsRow.ClientSize.Width >= S(100) ? _cardsRow.ClientSize.Width : S(640);
            int cardW = (availW - gap) / 2;
            _cardGenerate.SetBounds(0, 0, cardW, h);
            _cardFloatingBar.SetBounds(cardW + gap, 0, availW - cardW - gap, h);
        }

        private void OnGenerateCardClicked()
        {
            if (_controller.IsBusy) { _controller.EmitLog("[精雕生成] 当前有精雕任务正在执行，已忽略重复点击。"); return; }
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
            Form owner = _hostMainForm != null ? _hostMainForm : FindForm();
            Win32WindowHelper.PresentSmooth(editor, owner, !editor.Visible, _pal.IsDark);
        }

        private void OpenTemplateQuickMenu(Rectangle chipScreenRect)
        {
            if (_controller.IsBusy) return;
            if (_templateMenu == null) _templateMenu = new ContextMenuStrip();
            _templateMenu.Items.Clear();

            List<string> labels = _controller.NativeTemplateLabels;
            string current = _controller.SelectedTemplate;
            if (labels.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("暂未读取到精雕模板（点此打开设置）");
                empty.Click += delegate { RaiseSettingsTab("jdp.method"); };
                _templateMenu.Items.Add(empty);
            }
            else
            {
                for (int i = 0; i < labels.Count; i++)
                {
                    string name = labels[i];
                    ToolStripMenuItem item = new ToolStripMenuItem(name);
                    item.Checked = (name == current);
                    item.Click += delegate { _controller.SetSelectedTemplate(name, true); };
                    _templateMenu.Items.Add(item);
                }
            }
            _templateMenu.Show(chipScreenRect.Left, chipScreenRect.Bottom + 2);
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
            string shownTpl = tpl.Length > 18 ? (tpl.Substring(0, 18) + "…") : tpl;
            string hkBadge = !enabled ? "未开启" : (paused ? "已暂停" : (_controller.EffectiveTriggerKey + "+左键"));
            string badgeKind = !enabled ? "disabled" : (paused ? "paused" : "enabled");

            _cardGenerate.SetState(hkBadge, badgeKind, !string.IsNullOrEmpty(shownTpl) ? ("模板：" + shownTpl) : "点击切换模板", _controller.IsBusy);

            bool barOn = _controller.FloatingBarEnabled;
            _cardFloatingBar.SetState(barOn ? "已开启" : "已关闭", barOn ? "success" : "disabled",
                barOn ? "吸附精雕窗口旁 · 点击收起" : "已关闭 · 点击重新开启", false);

            _hotkeyToggleBtn.Text = paused ? "恢复触发" : "暂停触发";
            bool idle = !_controller.IsBusy;
            _hotkeyToggleBtn.Enabled = idle;
            _refreshTplBtn.Enabled = idle;
            _calibrateBtn.Enabled = idle;
            _schemeEditorBtn.Enabled = idle;
            _probeBtn.Enabled = idle;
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

        private static string ExtractTemplateLabel(string title)
        {
            string s = (title ?? "").Trim();
            int idx = s.IndexOf('：');
            if (idx < 0) idx = s.IndexOf(':');
            return (idx >= 0 && idx + 1 < s.Length) ? s.Substring(idx + 1).Trim() : s;
        }

        private static bool IsHighlightKey(string key)
        {
            return key == "加工深度" || key == "名义直径" || key == "切削直径" ||
                key == "主轴转速" || key == "进给速度" || key == "吃刀深度" || key == "补偿值";
        }

        private void RebuildPreviewUi(JdpaintTemplatePreviewSnapshot snap)
        {
            if (snap == null) return;
            _previewTplName = ExtractTemplateLabel(snap.Title);
            string tipText = (snap.Title ?? "") + (string.IsNullOrEmpty(snap.Note) ? "" : ("\r\n" + snap.Note));
            _previewTip.SetToolTip(_previewTplPill, tipText);
            _previewTip.SetToolTip(_previewTitleLabel, tipText);

            int groupCount = (snap.Groups != null) ? snap.Groups.Count : 0;
            _previewCountLabel.Text = groupCount > 0 ? (groupCount.ToString(CultureInfo.InvariantCulture) + " 组参数") : "未加载";
            LayoutPreviewHeader();

            _previewTable.SuspendLayout();
            Win32WindowHelper.ClearAndDisposeChildren(_previewTable);
            _previewTable.RowStyles.Clear();

            if (groupCount == 0)
            {
                _previewTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                SurfaceCard emptyCard = new SurfaceCard();
                emptyCard.Tag = "preview_empty_card";
                emptyCard.Dock = DockStyle.Fill;
                emptyCard.ShowShadow = false;
                emptyCard.CornerRadius = S(9);
                emptyCard.Margin = new Padding(S(4), S(6), S(4), S(4));
                emptyCard.Padding = new Padding(S(16), S(28), S(16), S(28));
                emptyCard.AutoSize = true;

                Label emptyTitle = MakeLabel("暂无工艺参数明细", "preview_empty_title", ContentAlignment.MiddleCenter,
                    _pal.Text, _pal.CardBg, ThemePalette.CreateFont("section", 9.6f, FontStyle.Bold, null));
                emptyTitle.Dock = DockStyle.Top;
                emptyTitle.Height = S(24);

                Label emptyHint = MakeLabel("请在「方案编辑」中配置 4 页参数，或在「精雕设置」中选择 Method.mth 加载模板。",
                    "preview_empty_hint", ContentAlignment.MiddleCenter, _pal.Muted, _pal.CardBg,
                    ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null));
                emptyHint.Dock = DockStyle.Top;
                emptyHint.Height = S(24);

                emptyCard.Controls.Add(emptyHint);
                emptyCard.Controls.Add(emptyTitle);
                emptyCard.ApplyTheme(_pal);
                _previewTable.SetColumnSpan(emptyCard, 2);
                _previewTable.Controls.Add(emptyCard, 0, 0);
            }
            else
            {
                int rowCount = (groupCount + 1) / 2;
                for (int r = 0; r < rowCount; r++) _previewTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                for (int i = 0; i < groupCount; i++) _previewTable.Controls.Add(BuildPreviewGroupCard(snap.Groups[i]), i % 2, i / 2);
            }
            _previewTable.ResumeLayout();
        }

        private SurfaceCard BuildPreviewGroupCard(TemplateDetailGroup grp)
        {
            SurfaceCard box = new SurfaceCard();
            box.Tag = "preview_card";
            box.Dock = DockStyle.Fill;
            box.CornerRadius = S(9);
            box.ShowShadow = true;
            box.Margin = new Padding(S(4));
            box.Padding = new Padding(S(12), S(8), S(12), S(12));
            box.AutoSize = true;
            box.ApplyTheme(_pal);

            TableLayoutPanel grid = new TableLayoutPanel();
            grid.Tag = "preview_grid";
            grid.Dock = DockStyle.Top;
            grid.AutoSize = true;
            grid.Padding = new Padding(0, S(5), 0, 0);
            grid.BackColor = _pal.CardBg;
            grid.ColumnCount = 2;
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44.0f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56.0f));

            Font regularFont = ThemePalette.CreateFont("small", 8.4f, FontStyle.Regular, null);
            Font boldFont = ThemePalette.CreateFont("small", 8.4f, FontStyle.Bold, null);
            for (int r = 0; r < grp.Rows.Length; r++)
            {
                string keyText = grp.Rows[r].Key;
                bool accentVal = IsHighlightKey(keyText);
                Label k = MakeLabel(keyText, "preview_key", ContentAlignment.MiddleLeft, _pal.Muted, _pal.CardBg, regularFont);
                k.Dock = DockStyle.Fill;
                k.AutoSize = true;
                k.Margin = new Padding(0, S(2), S(4), S(2));

                Label v = MakeLabel(grp.Rows[r].Value, accentVal ? "preview_val_accent" : "preview_val",
                    ContentAlignment.MiddleRight, accentVal ? _pal.Accent : _pal.Text, _pal.CardBg, accentVal ? boldFont : regularFont);
                v.Dock = DockStyle.Fill;
                v.AutoSize = true;
                v.Margin = new Padding(S(4), S(2), 0, S(2));

                grid.Controls.Add(k, 0, r);
                grid.Controls.Add(v, 1, r);
            }

            Panel divider = MakeTopSpacer(1);
            divider.Tag = "preview_divider";
            divider.BackColor = _pal.Divider;

            Label title = MakeLabel(grp.Section, "preview_section", ContentAlignment.MiddleLeft,
                _pal.Accent, _pal.CardBg, ThemePalette.CreateFont("small", 8.9f, FontStyle.Bold, null));
            title.Dock = DockStyle.Top;
            title.Height = S(22);

            box.Controls.Add(grid);
            box.Controls.Add(divider);
            box.Controls.Add(title);
            return box;
        }

        private void ApplyPreviewThemeInPlace(bool updateFonts)
        {
            if (_previewSection == null || _previewSection.IsDisposed) return;
            _previewSection.BackColor = _pal.Bg;
            _previewHeader.BackColor = _pal.Bg;
            _previewTitleLabel.ForeColor = _pal.Text;
            _previewTitleLabel.BackColor = _pal.Bg;
            _previewCountLabel.ForeColor = _pal.Muted;
            _previewCountLabel.BackColor = _pal.Bg;
            if (updateFonts)
            {
                _previewTitleLabel.Font = ThemePalette.CreateFont("section", 9.6f, FontStyle.Bold, null);
                _previewCountLabel.Font = ThemePalette.CreateFont("small", 8.3f, FontStyle.Regular, null);
            }
            LayoutPreviewHeader();
            _previewTplPill.Invalidate();

            _previewBody.BackColor = _pal.Bg;
            if (_previewTable != null && !_previewTable.IsDisposed)
            {
                _previewTable.BackColor = _pal.Bg;
                Font secFont = updateFonts ? ThemePalette.CreateFont("small", 8.9f, FontStyle.Bold, null) : null;
                Font emptyTitleFont = updateFonts ? ThemePalette.CreateFont("section", 9.6f, FontStyle.Bold, null) : null;
                Font itemFont = updateFonts ? ThemePalette.CreateFont("small", 8.4f, FontStyle.Regular, null) : null;
                Font accentFont = updateFonts ? ThemePalette.CreateFont("small", 8.4f, FontStyle.Bold, null) : null;
                ApplyPreviewControlsTheme(_previewTable, secFont, emptyTitleFont, itemFont, accentFont);
            }
        }

        private void ApplyPreviewControlsTheme(Control parent, Font secFont, Font emptyTitleFont, Font itemFont, Font accentFont)
        {
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control c = parent.Controls[i];
                string role = c.Tag as string;
                if (role == "preview_card" || role == "preview_empty_card")
                {
                    SurfaceCard sc = c as SurfaceCard;
                    if (sc != null) sc.ApplyTheme(_pal);
                }
                else if (role == "preview_grid") c.BackColor = _pal.CardBg;
                else if (role == "preview_divider") c.BackColor = _pal.Divider;
                else if (role == "preview_section" || role == "preview_empty_title" || role == "preview_empty_hint" ||
                         role == "preview_key" || role == "preview_val" || role == "preview_val_accent")
                {
                    c.BackColor = _pal.CardBg;
                    if (role == "preview_section" || role == "preview_val_accent") c.ForeColor = _pal.Accent;
                    else if (role == "preview_key" || role == "preview_empty_hint") c.ForeColor = _pal.Muted;
                    else c.ForeColor = _pal.Text;

                    if (role == "preview_section" && secFont != null) c.Font = secFont;
                    else if (role == "preview_empty_title" && emptyTitleFont != null) c.Font = emptyTitleFont;
                    else if (role == "preview_val_accent" && accentFont != null) c.Font = accentFont;
                    else if (itemFont != null) c.Font = itemFont;
                }
                if (c.HasChildren) ApplyPreviewControlsTheme(c, secFont, emptyTitleFont, itemFont, accentFont);
            }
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
                    string sel = e.SelectionCount.HasValue ? (" · 已选 " + e.SelectionCount.Value.ToString(CultureInfo.InvariantCulture) + " 个") : "";
                    _connTextLabel.Text = "已连接" + sel;
                    Color fg = (!e.SelectionCount.HasValue || e.SelectionCount.Value > 0) ? _pal.Success : _pal.Warning;
                    _connDotColor = fg;
                    _connTextLabel.ForeColor = fg;
                }
                else
                {
                    _connTextLabel.Text = "未检测到窗口";
                    _connDotColor = _pal.Hint;
                    _connTextLabel.ForeColor = _pal.Muted;
                }
                _controlStrip.Invalidate();
            });
        }

        private void OnControllerPreviewUpdated(object sender, EventArgs e)
        {
            if (!IsDisposed) InvokeUiSafe(delegate { RebuildPreviewUi(_controller.LastPreview); });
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
                    _cardsRow.BackColor = _pal.Bg;
                    _cardGenerate.ApplyTheme(_pal);
                    _cardFloatingBar.ApplyTheme(_pal);

                    _controlStrip.ApplyTheme(_pal);
                    _connDotColor = _controller.IsConnected ? _pal.Success : _pal.Hint;
                    _connTextLabel.BackColor = _pal.CardBg;
                    _connTextLabel.ForeColor = _controller.IsConnected ? _pal.Success : _pal.Muted;
                    if (fontChanged) _connTextLabel.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);

                    RoundedButton[] btns = new RoundedButton[] { _probeBtn, _hotkeyToggleBtn, _refreshTplBtn, _calibrateBtn, _schemeEditorBtn, _settingsBtn };
                    Font btnFont = fontChanged ? ThemePalette.CreateFont("small", 8.4f, FontStyle.Bold, null) : null;
                    for (int i = 0; i < btns.Length; i++)
                    {
                        if (fontChanged) btns[i].Font = btnFont;
                        btns[i].ApplyTheme(_pal);
                    }
                    if (fontChanged) LayoutControlStrip();
                    _controlStrip.Invalidate();

                    ApplyPreviewThemeInPlace(fontChanged);

                    _runBarDivider.BackColor = _pal.Divider;
                    _runBar.BackColor = _pal.StatusBg;
                    if (fontChanged)
                    {
                        _runStatusLabel.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Regular, null);
                        _cancelBtn.Font = ThemePalette.CreateFont("small", 8.3f, FontStyle.Bold, null);
                    }
                    ApplyRunStatusColor(_controller.RunStatusLevel);
                    _cancelBtn.ApplyTheme(_pal);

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
                if (_templateMenu != null) { _templateMenu.Dispose(); _templateMenu = null; }
                if (_previewTip != null) { _previewTip.Dispose(); _previewTip = null; }
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// Compact custom-painted JDPaint home task card (108px height, soft dual shadow,
        /// ClearType text, zero hover bounce, pure vector chevron chip).
        /// </summary>
        private sealed class JdpaintTaskCard : Control
        {
            private readonly string _cardKey, _numberText, _titleText, _iconKey;
            private readonly bool _chipEditable;
            private readonly float _dpiScale;
            private ThemePalette _pal = ThemePalette.Current;
            private string _rightBadgeText = "", _badgeKind = "enabled", _chipText = "";
            private bool _busy, _hovered, _pressed, _gearHovered, _chipHovered;
            private Rectangle _gearRect = Rectangle.Empty, _chipRect = Rectangle.Empty;

            private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
            private float Sf(float px) { return px * _dpiScale; }

            public event EventHandler CardClicked;
            public event EventHandler GearClicked;
            public event EventHandler<JdpaintChipClickEventArgs> ChipClicked;

            public JdpaintTaskCard(string cardKey, string numberText, string titleText, string iconKey, bool chipEditable)
            {
                _dpiScale = Win32WindowHelper.GetSystemDpiScale();
                _cardKey = cardKey; _numberText = numberText; _titleText = titleText; _iconKey = iconKey; _chipEditable = chipEditable;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                DoubleBuffered = true;
            }

            public string CardKey { get { return _cardKey; } }
            public string ChipText { get { return _chipText; } }
            public string RightBadgeText { get { return _rightBadgeText; } }

            public void SetState(string badgeText, string badgeKind, string chipText, bool busy)
            {
                _rightBadgeText = badgeText ?? "";
                _badgeKind = string.IsNullOrEmpty(badgeKind) ? "disabled" : badgeKind;
                _chipText = chipText ?? "";
                _busy = busy;
                Cursor = busy ? Cursors.Arrow : Cursors.Hand;
                Invalidate();
            }

            public void ApplyTheme(ThemePalette palette) { _pal = palette != null ? palette : ThemePalette.Current; Invalidate(); }

            protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e)
            {
                _hovered = false; _pressed = false; _gearHovered = false; _chipHovered = false;
                Invalidate(); base.OnMouseLeave(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                bool g = _hovered && !_busy && _gearRect.Contains(e.Location);
                bool c = _chipEditable && !_busy && _chipRect.Contains(e.Location);
                if (g != _gearHovered || c != _chipHovered) { _gearHovered = g; _chipHovered = c; Invalidate(); }
                base.OnMouseMove(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && !_busy) { _pressed = true; Invalidate(); }
                base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                bool wasPressed = _pressed;
                _pressed = false;
                Invalidate();
                if (!wasPressed || _busy || e.Button != MouseButtons.Left) return;
                if (_gearRect.Contains(e.Location)) { EventHandler gh = GearClicked; if (gh != null) gh(this, EventArgs.Empty); return; }
                if (_chipEditable && _chipRect.Contains(e.Location))
                {
                    EventHandler<JdpaintChipClickEventArgs> ch = ChipClicked;
                    if (ch != null) ch(this, new JdpaintChipClickEventArgs(RectangleToScreen(_chipRect)));
                    return;
                }
                EventHandler h = CardClicked;
                if (h != null) h(this, EventArgs.Empty);
            }

            private void ResolveBadgeColors(out Color bg, out Color fg, out Color bd)
            {
                if (_badgeKind == "enabled") { bg = _pal.AccentSoft; fg = _pal.InfoFg; bd = _pal.InfoBorder; }
                else if (_badgeKind == "success") { bg = _pal.SuccessSoft; fg = _pal.Success; bd = _pal.SuccessBorder; }
                else if (_badgeKind == "paused") { bg = _pal.WarningSoft; fg = _pal.Warning; bd = _pal.WarningBorder; }
                else { bg = _pal.SurfaceAlt; fg = _pal.Muted; bd = _pal.CardBorder; }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Parent != null ? Parent.BackColor : _pal.Bg);
                int w = Width, h = Height;
                if (w < S(60) || h < S(60)) return;

                UiDrawHelper.ConfigureHighQuality(g);
                Color fill = _pal.CardBg, border = _pal.CardBorder;
                if (_busy) border = _pal.RunningBorder;
                else if (_pressed) { fill = _pal.CardPress; border = _pal.CardPressBorder; }
                else if (_hovered) { fill = _pal.CardHover; border = _pal.CardHoverBorder; }

                int radius = S(10);
                Rectangle cardRect = new Rectangle(0, 0, w - 1, h - 3);
                UiDrawHelper.DrawSoftCardShadow(g, cardRect, radius, _pal.IsDark);
                UiDrawHelper.FillRoundedRect(g, fill, cardRect, radius);
                UiDrawHelper.DrawRoundedRect(g, border, cardRect, radius, 1.0f);

                Color stripeCol = _busy ? _pal.RunningBorder : ((_cardKey == "generate") ? _pal.BrandBlue : _pal.AuxAccent);
                UiDrawHelper.FillRoundedRect(g, stripeCol, new Rectangle(2, S(14), 3, Math.Max(8, h - S(30))), 1);

                TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                TextFormatFlags leftFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

                Rectangle numRect = new Rectangle(S(13), S(10), S(22), S(18));
                UiDrawHelper.FillRoundedRect(g, _pal.NumBg, numRect, S(5));
                UiDrawHelper.DrawRoundedRect(g, _pal.NumBorder, numRect, S(5), 1.0f);
                TextRenderer.DrawText(g, _numberText, ThemePalette.CreateFont("card_badge", 8.2f, FontStyle.Bold, null), numRect, _pal.NumFg, centerFlags);

                // Fixed top-right hover gear slot (zero shift on hover)
                _gearRect = new Rectangle(w - S(32), S(8), S(22), S(22));
                if (_hovered && !_busy)
                {
                    Color gBg = _gearHovered ? _pal.GearHoverBg : fill;
                    if (_gearHovered) UiDrawHelper.FillRoundedRect(g, gBg, _gearRect, S(5));
                    VectorIcons.DrawGearIcon(g, _gearRect.X + _gearRect.Width * 0.5f, _gearRect.Y + _gearRect.Height * 0.5f,
                        Sf(6.8f), Sf(4.6f), Sf(2.0f), _gearHovered ? _pal.GearHoverFg : _pal.GearFg, gBg);
                }

                if (!string.IsNullOrEmpty(_rightBadgeText))
                {
                    Color bBg, bFg, bBd;
                    ResolveBadgeColors(out bBg, out bFg, out bBd);
                    Font bf = ThemePalette.CreateFont("small", 7.9f, FontStyle.Bold, null);
                    int bw = Math.Max(S(46), TextRenderer.MeasureText(_rightBadgeText, bf, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width + S(14));
                    Rectangle br = new Rectangle(_gearRect.Left - S(5) - bw, S(10), bw, S(18));
                    UiDrawHelper.FillRoundedRect(g, bBg, br, S(9));
                    UiDrawHelper.DrawRoundedRect(g, bBd, br, S(9), 1.0f);
                    TextRenderer.DrawText(g, _rightBadgeText, bf, br, bFg, centerFlags);
                }

                Color icoAcc = (_cardKey == "generate") ? _pal.BrandBlue : _pal.AuxAccent;
                Color icoSoft = (_cardKey == "generate") ? _pal.BrandBlueSoft : _pal.AuxSoft;
                VectorIcons.DrawTaskIcon(g, _iconKey, Sf(13), Sf(35), Sf(32), icoAcc, icoSoft, _pal);

                Rectangle titleRect = new Rectangle(S(54), S(35), Math.Max(S(40), w - S(68)), S(32));
                TextRenderer.DrawText(g, _titleText, ThemePalette.CreateFont("card_title", 11.2f, FontStyle.Bold, null), titleRect, _pal.Text, leftFlags);

                _chipRect = new Rectangle(S(13), h - S(32), Math.Max(S(60), w - S(26)), S(22));
                Color cBg = _chipEditable ? (_chipHovered ? _pal.QChipHoverBg : _pal.QChipBg) : _pal.SurfaceAlt;
                Color cBd = _chipEditable ? (_chipHovered ? _pal.QChipHoverBorder : _pal.QChipBorder) : _pal.Divider;
                Color cFg = _chipEditable ? _pal.QChipFg : _pal.Muted;
                UiDrawHelper.FillRoundedRect(g, cBg, _chipRect, S(6));
                UiDrawHelper.DrawRoundedRect(g, cBd, _chipRect, S(6), 1.0f);

                Rectangle chipTextRect = new Rectangle(_chipRect.X + S(9), _chipRect.Y, Math.Max(S(20), _chipRect.Width - S(16) - (_chipEditable ? S(22) : 0)), _chipRect.Height);
                TextRenderer.DrawText(g, _chipText, ThemePalette.CreateFont("card_chip", 8.4f, FontStyle.Regular, null), chipTextRect, cFg, leftFlags);

                if (_chipEditable)
                {
                    UiDrawHelper.DrawChevronDown(g, new Rectangle(_chipRect.Right - S(22), _chipRect.Y, S(18), _chipRect.Height), cFg);
                }
            }
        }
    }
}
