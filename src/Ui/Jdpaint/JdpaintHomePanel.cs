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

        public JdpaintSettingsTabEventArgs(string tabKey)
        {
            TabKey = tabKey ?? "";
        }
    }

    public sealed class JdpaintChipClickEventArgs : EventArgs
    {
        public readonly Rectangle ScreenBounds;

        public JdpaintChipClickEventArgs(Rectangle screenBounds)
        {
            ScreenBounds = screenBounds;
        }
    }

    /// <summary>
    /// Embedded JDPaint 5.21 home workspace panel mounted into MainForm via SetJdpaintHomeControl.
    /// Features:
    /// - 2 side-by-side Scheme-B large vector-icon task cards (1 设起点并生成刀路, 2 模板悬浮窗)
    /// - Zero hover bounce, zero flicker, zero task subtitles
    /// - Template status bar + connection probe + hotkey pause/resume switch
    /// - Compact 4-group template parameter preview card
    /// - Full light/dark dual theme & font scale sync
    /// Mirrored 1:1 from V2 home_ui_mixin.py, home_cards_theme_mixin.py, jdpaint_ui_builder.py.
    /// Compatible with Windows XP (800x600 safe) and C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class JdpaintHomePanel : UserControl
    {
        private const int OUTER_PAD = 12;
        private const int CARD_GAP = 12;
        private const int CARDS_HEIGHT = 128;

        private readonly JdpaintWorkspaceController _controller;
        private readonly float _dpiScale;
        private ThemePalette _pal;
        private string _lastAppliedFontScale = null;
        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
        private JdpaintFloatingBarForm _floatingBar;
        private JdpaintSchemeEditorForm _schemeEditor;
        private MainForm _hostMainForm;

        private Panel _cardsRow;
        private JdpaintTaskCard _cardGenerate;
        private JdpaintTaskCard _cardFloatingBar;

        private Panel _controlStrip;
        private Label _connDotLabel;
        private Label _connTextLabel;
        private Button _probeBtn;
        private Button _hotkeyToggleBtn;
        private Button _refreshTplBtn;
        private Button _calibrateBtn;
        private Button _schemeEditorBtn;
        private Button _settingsBtn;

        private Panel _previewCard;
        private Panel _previewHeader;
        private Label _previewTitleLabel;
        private Label _previewNoteLabel;
        private Panel _previewBody;
        private TableLayoutPanel _previewTable;

        private Panel _runBarDivider;
        private Panel _runBar;
        private Label _runStatusLabel;
        private Button _cancelBtn;

        private ContextMenuStrip _templateMenu;

        public event EventHandler<JdpaintSettingsTabEventArgs> SettingsTabRequested;
        public event EventHandler FloatingBarToggled;

        public JdpaintHomePanel(JdpaintWorkspaceController controller)
        {
            if (controller == null) throw new ArgumentNullException("controller");
            _controller = controller;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _pal = ThemePalette.Current;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true);
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            Padding = new Padding(S(OUTER_PAD), S(OUTER_PAD), S(OUTER_PAD), 0);

            BuildLayout();
            SyncFromController();
            RebuildPreviewUi(_controller.LastPreview);
            ApplyTheme(_pal);

            _controller.StateChanged += OnControllerStateChanged;
            _controller.TemplatesChanged += OnControllerTemplatesChanged;
            _controller.RunStatusChanged += OnControllerRunStatusChanged;
            _controller.ConnectionStatusChanged += OnControllerConnectionChanged;
            _controller.BusyChanged += OnControllerBusyChanged;
            _controller.PreviewUpdated += OnControllerPreviewUpdated;
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public JdpaintWorkspaceController Controller
        {
            get { return _controller; }
        }

        public JdpaintFloatingBarForm FloatingBar
        {
            get { return _floatingBar; }
        }

        public JdpaintSchemeEditorForm SchemeEditor
        {
            get { return _schemeEditor; }
        }

        public string GenerateCardChipText
        {
            get { return _cardGenerate != null ? _cardGenerate.ChipText : ""; }
        }

        public string FloatingBarCardBadgeText
        {
            get { return _cardFloatingBar != null ? _cardFloatingBar.RightBadgeText : ""; }
        }

        public string ConnectionText
        {
            get { return _connTextLabel != null ? _connTextLabel.Text : ""; }
        }

        public void AttachHostMainForm(MainForm mainForm)
        {
            _hostMainForm = mainForm;
            _controller.AttachMainForm(mainForm);
        }

        private void BuildLayout()
        {
            // Bottom run bar
            _runBar = new Panel();
            _runBar.Dock = DockStyle.Bottom;
            _runBar.Height = S(32);
            _runBar.Padding = new Padding(S(4), S(3), S(4), S(3));
            Win32WindowHelper.EnableDoubleBuffer(_runBar);

            _cancelBtn = new Button();
            _cancelBtn.Text = "取消任务";
            _cancelBtn.Dock = DockStyle.Right;
            _cancelBtn.Width = S(86);
            _cancelBtn.FlatStyle = FlatStyle.Flat;
            _cancelBtn.FlatAppearance.BorderSize = 1;
            _cancelBtn.Cursor = Cursors.Hand;
            _cancelBtn.Visible = false;
            _cancelBtn.Click += delegate { _controller.RequestCancel(); };

            _runStatusLabel = new Label();
            _runStatusLabel.Dock = DockStyle.Fill;
            _runStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _runStatusLabel.AutoEllipsis = true;
            _runStatusLabel.Text = _controller.RunStatusText;

            _runBar.Controls.Add(_runStatusLabel);
            _runBar.Controls.Add(_cancelBtn);

            _runBarDivider = new Panel();
            _runBarDivider.Dock = DockStyle.Bottom;
            _runBarDivider.Height = 1;

            // Top row: 2 side-by-side large vector-icon cards
            _cardsRow = new Panel();
            _cardsRow.Dock = DockStyle.Top;
            _cardsRow.Height = S(CARDS_HEIGHT);
            _cardsRow.Resize += delegate { RelayoutCards(); };
            Win32WindowHelper.EnableDoubleBuffer(_cardsRow);

            _cardGenerate = new JdpaintTaskCard("generate", "1", "设起点并生成刀路", "toolpath", true);
            _cardGenerate.CardClicked += delegate { OnGenerateCardClicked(); };
            _cardGenerate.GearClicked += delegate { RaiseSettingsTab("jdp.hotkey"); };
            _cardGenerate.ChipClicked += delegate(object s, JdpaintChipClickEventArgs e)
            {
                OpenTemplateQuickMenu(e.ScreenBounds);
            };

            _cardFloatingBar = new JdpaintTaskCard("floating_bar", "2", "模板悬浮窗", "template_list", false);
            _cardFloatingBar.CardClicked += delegate { ToggleFloatingBar(true); };
            _cardFloatingBar.GearClicked += delegate { RaiseSettingsTab("jdp.method"); };

            _cardsRow.Controls.Add(_cardGenerate);
            _cardsRow.Controls.Add(_cardFloatingBar);

            // Control strip: connection + hotkey toggle + quick actions
            _controlStrip = new Panel();
            _controlStrip.Dock = DockStyle.Top;
            _controlStrip.Height = S(40);
            _controlStrip.Padding = new Padding(S(4), S(6), S(4), S(6));
            _controlStrip.Resize += delegate { LayoutControlStrip(); };
            Win32WindowHelper.EnableDoubleBuffer(_controlStrip);

            _connDotLabel = new Label();
            _connDotLabel.Text = "●";
            _connDotLabel.SetBounds(S(4), S(8), S(16), S(24));
            _connDotLabel.TextAlign = ContentAlignment.MiddleCenter;

            _connTextLabel = new Label();
            _connTextLabel.Text = "精雕 5.21：未检测到窗口";
            _connTextLabel.SetBounds(S(20), S(8), S(178), S(24));
            _connTextLabel.TextAlign = ContentAlignment.MiddleLeft;
            _connTextLabel.AutoEllipsis = true;

            _probeBtn = MakeStripButton("检测", 200, 7, 48, 26, delegate
            {
                _controller.RefreshJdpaintStatusAsync(true);
            });
            _hotkeyToggleBtn = MakeStripButton("暂停触发", 254, 7, 74, 26, delegate
            {
                _controller.ToggleHotkeyPause();
            });
            _refreshTplBtn = MakeStripButton("刷新模板", 334, 7, 74, 26, delegate
            {
                _controller.ReadNativeTemplates(false, false);
            });
            _calibrateBtn = MakeStripButton("核对精雕", 414, 7, 74, 26, delegate
            {
                _controller.CalibrateNativeTemplate();
            });
            _schemeEditorBtn = MakeStripButton("方案编辑", 494, 7, 74, 26, delegate
            {
                OpenSchemeEditor();
            });
            _settingsBtn = MakeStripButton("精雕设置", 574, 7, 74, 26, delegate
            {
                RaiseSettingsTab("jdp.hotkey");
            });

            _controlStrip.Controls.Add(_connDotLabel);
            _controlStrip.Controls.Add(_connTextLabel);
            _controlStrip.Controls.Add(_probeBtn);
            _controlStrip.Controls.Add(_hotkeyToggleBtn);
            _controlStrip.Controls.Add(_refreshTplBtn);
            _controlStrip.Controls.Add(_calibrateBtn);
            _controlStrip.Controls.Add(_schemeEditorBtn);
            _controlStrip.Controls.Add(_settingsBtn);

            // Preview card (Fill remaining area)
            _previewCard = new Panel();
            _previewCard.Dock = DockStyle.Fill;
            _previewCard.Padding = new Padding(1);
            Win32WindowHelper.EnableDoubleBuffer(_previewCard);

            _previewHeader = new Panel();
            _previewHeader.Dock = DockStyle.Top;
            _previewHeader.Height = S(52);
            _previewHeader.Padding = new Padding(S(12), S(8), S(12), S(6));

            _previewTitleLabel = new Label();
            _previewTitleLabel.Dock = DockStyle.Top;
            _previewTitleLabel.Height = S(20);
            _previewTitleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _previewTitleLabel.AutoEllipsis = true;

            _previewNoteLabel = new Label();
            _previewNoteLabel.Dock = DockStyle.Fill;
            _previewNoteLabel.TextAlign = ContentAlignment.MiddleLeft;
            _previewNoteLabel.AutoEllipsis = true;

            _previewHeader.Controls.Add(_previewNoteLabel);
            _previewHeader.Controls.Add(_previewTitleLabel);

            _previewBody = new Panel();
            _previewBody.Dock = DockStyle.Fill;
            _previewBody.AutoScroll = true;
            _previewBody.Padding = new Padding(S(10), S(6), S(10), S(8));
            Win32WindowHelper.EnableDoubleBuffer(_previewBody);

            _previewTable = new TableLayoutPanel();
            _previewTable.Dock = DockStyle.Top;
            _previewTable.AutoSize = true;
            _previewTable.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _previewTable.ColumnCount = 2;
            _previewTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50.0f));
            _previewTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50.0f));

            _previewBody.Controls.Add(_previewTable);
            _previewCard.Controls.Add(_previewBody);
            _previewCard.Controls.Add(_previewHeader);

            Panel gapAfterStrip = new Panel();
            gapAfterStrip.Dock = DockStyle.Top;
            gapAfterStrip.Height = S(6);

            Panel gapAfterCards = new Panel();
            gapAfterCards.Dock = DockStyle.Top;
            gapAfterCards.Height = S(6);

            Controls.Add(_previewCard);
            Controls.Add(gapAfterStrip);
            Controls.Add(_controlStrip);
            Controls.Add(gapAfterCards);
            Controls.Add(_cardsRow);
            Controls.Add(_runBarDivider);
            Controls.Add(_runBar);

            LayoutControlStrip();
            RelayoutCards();
        }

        private Button MakeStripButton(string text, int x, int y, int w, int h, EventHandler onClick)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.SetBounds(S(x), S(y), S(w), S(h));
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 1;
            btn.Cursor = Cursors.Hand;
            btn.Click += onClick;
            return btn;
        }

        private void LayoutControlStrip()
        {
            if (_controlStrip == null || _probeBtn == null) return;
            int padX = S(4);
            int topY = S(7);
            int gapX = S(6);
            int rowGapY = S(6);
            int btnH = S(26);
            int dotW = S(16);
            int labelH = S(24);
            int stripW = _controlStrip.ClientSize.Width;
            if (stripW <= 0) stripW = _controlStrip.Width;
            int maxRight = stripW > S(40) ? (stripW - padX) : S(800);

            int connX = padX;
            _connDotLabel.SetBounds(connX, S(8), dotW, labelH);
            connX += dotW;

            Button[] btns = new Button[] { _probeBtn, _hotkeyToggleBtn, _refreshTplBtn, _calibrateBtn, _schemeEditorBtn, _settingsBtn };
            int[] minWidths = new int[] { 48, 74, 74, 74, 74, 74 };
            int[] btnWidths = new int[btns.Length];
            int totalBtnW = 0;
            for (int i = 0; i < btns.Length; i++)
            {
                int w = S(minWidths[i]);
                if (btns[i].Font != null)
                {
                    int measured = TextRenderer.MeasureText(btns[i].Text ?? "", btns[i].Font).Width + S(14);
                    if (measured > w) w = measured;
                }
                btnWidths[i] = w;
                totalBtnW += w;
                if (i > 0) totalBtnW += gapX;
            }

            int desiredConnW = S(178);
            int minConnW = S(150);
            int availForConnOnSingleRow = maxRight - connX - S(4) - totalBtnW;

            if (availForConnOnSingleRow >= minConnW || stripW <= S(40))
            {
                int connW = desiredConnW;
                if (stripW > S(40) && availForConnOnSingleRow < connW)
                {
                    connW = Math.Max(minConnW, availForConnOnSingleRow);
                }
                _connTextLabel.SetBounds(connX, S(8), connW, labelH);
                int x = connX + connW + S(4);
                for (int i = 0; i < btns.Length; i++)
                {
                    btns[i].SetBounds(x, topY, btnWidths[i], btnH);
                    x += btnWidths[i] + gapX;
                }
                int targetH = S(40);
                if (_controlStrip.Height != targetH)
                {
                    _controlStrip.Height = targetH;
                }
            }
            else
            {
                int connW = Math.Max(S(80), maxRight - connX);
                _connTextLabel.SetBounds(connX, S(6), connW, labelH);

                int rowY = S(6) + labelH + rowGapY;
                int x = padX;
                for (int i = 0; i < btns.Length; i++)
                {
                    int w = btnWidths[i];
                    if (x > padX && x + w > maxRight)
                    {
                        x = padX;
                        rowY += btnH + rowGapY;
                    }
                    btns[i].SetBounds(x, rowY, w, btnH);
                    x += w + gapX;
                }
                int targetH = rowY + btnH + S(7);
                if (_controlStrip.Height != targetH)
                {
                    _controlStrip.Height = targetH;
                }
            }
        }

        private void RelayoutCards()
        {
            int gap = S(CARD_GAP);
            int h = S(CARDS_HEIGHT);
            int availW = _cardsRow.ClientSize.Width;
            if (availW < S(100)) availW = S(640);
            int cardW = (availW - gap) / 2;
            _cardGenerate.SetBounds(0, 0, cardW, h);
            _cardFloatingBar.SetBounds(cardW + gap, 0, availW - cardW - gap, h);
        }

        private void OnGenerateCardClicked()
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
            Form owner = _hostMainForm != null ? _hostMainForm : FindForm();
            Win32WindowHelper.PresentSmooth(editor, owner, !editor.Visible, _pal.IsDark);
        }

        private void OpenTemplateQuickMenu(Rectangle chipScreenRect)
        {
            if (_controller.IsBusy) return;
            if (_templateMenu == null)
            {
                _templateMenu = new ContextMenuStrip();
            }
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
                    item.Click += delegate
                    {
                        _controller.SetSelectedTemplate(name, true);
                    };
                    _templateMenu.Items.Add(item);
                }
            }
            _templateMenu.Show(chipScreenRect.Left, chipScreenRect.Bottom + 2);
        }

        private void RaiseSettingsTab(string tabKey)
        {
            EventHandler<JdpaintSettingsTabEventArgs> h = SettingsTabRequested;
            if (h != null)
            {
                h(this, new JdpaintSettingsTabEventArgs(tabKey));
            }
            else if (_hostMainForm != null && !_hostMainForm.IsDisposed)
            {
                _hostMainForm.OpenSettingsByKey(tabKey);
            }
        }

        public void SyncFromController()
        {
            bool enabled = _controller.ClickStartpointEnabled;
            bool paused = _controller.IsHotkeyPaused;
            string key = _controller.EffectiveTriggerKey;
            string tpl = (_controller.SelectedTemplate ?? "").Trim();
            string shownTpl = tpl.Length > 10 ? (tpl.Substring(0, 10) + "…") : tpl;

            string hkBadge;
            string hkSummary;
            string badgeKind;
            if (!enabled)
            {
                hkBadge = "未开启";
                hkSummary = "未开启";
                badgeKind = "disabled";
            }
            else if (paused)
            {
                hkBadge = "已暂停";
                hkSummary = "已暂停";
                badgeKind = "paused";
            }
            else
            {
                hkBadge = key + "+左键";
                hkSummary = key + "+左键";
                badgeKind = "enabled";
            }

            string chipText = !string.IsNullOrEmpty(shownTpl)
                ? (hkSummary + " · 模板：" + shownTpl)
                : (hkSummary + " · 点击切换模板");

            _cardGenerate.SetState(hkBadge, badgeKind, chipText, _controller.IsBusy);

            bool barOn = _controller.FloatingBarEnabled;
            _cardFloatingBar.SetState(
                barOn ? "已开启" : "已关闭",
                barOn ? "enabled" : "disabled",
                barOn ? "悬浮在精雕旁 · 点击卡片收起" : "已关闭 · 点击卡片重新开启",
                false);

            _hotkeyToggleBtn.Text = paused ? "恢复触发" : "暂停触发";
            _hotkeyToggleBtn.Enabled = !_controller.IsBusy;
            _refreshTplBtn.Enabled = !_controller.IsBusy;
            _calibrateBtn.Enabled = !_controller.IsBusy;
            _schemeEditorBtn.Enabled = !_controller.IsBusy;
            _probeBtn.Enabled = !_controller.IsBusy;
            _cancelBtn.Visible = _controller.IsBusy;

            _runStatusLabel.Text = _controller.RunStatusText;
            ApplyRunStatusColor(_controller.RunStatusLevel);
            SyncFloatingBarState();
        }

        private void RebuildPreviewUi(JdpaintTemplatePreviewSnapshot snap)
        {
            if (snap == null) return;
            _previewTitleLabel.Text = snap.Title;
            _previewNoteLabel.Text = snap.Note;

            _previewTable.SuspendLayout();
            Win32WindowHelper.ClearAndDisposeChildren(_previewTable);
            _previewTable.RowStyles.Clear();

            if (snap.Groups == null || snap.Groups.Count == 0)
            {
                Label empty = new Label();
                empty.Tag = "preview_empty";
                empty.Text = "暂无参数明细。请在参数设置中选择 Method.mth 或在“方案编辑”中配置 4 页参数。";
                empty.AutoSize = true;
                empty.Padding = new Padding(4, 12, 4, 12);
                empty.ForeColor = _pal.Muted;
                empty.BackColor = _pal.CardBg;
                _previewTable.SetColumnSpan(empty, 2);
                _previewTable.Controls.Add(empty, 0, 0);
            }
            else
            {
                int rowCount = (snap.Groups.Count + 1) / 2;
                for (int r = 0; r < rowCount; r++)
                {
                    _previewTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                }
                for (int i = 0; i < snap.Groups.Count; i++)
                {
                    TemplateDetailGroup grp = snap.Groups[i];
                    Panel box = BuildPreviewGroupBox(grp);
                    int col = i % 2;
                    int row = i / 2;
                    _previewTable.Controls.Add(box, col, row);
                }
            }
            _previewTable.ResumeLayout();
        }

        private Panel BuildPreviewGroupBox(TemplateDetailGroup grp)
        {
            Panel box = new Panel();
            box.Tag = "preview_box";
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(S(4));
            box.Padding = new Padding(S(10), S(6), S(10), S(8));
            box.AutoSize = true;
            box.BackColor = _pal.SurfaceAlt;

            Label title = new Label();
            title.Tag = "preview_section";
            title.Text = grp.Section;
            title.Dock = DockStyle.Top;
            title.Height = S(20);
            title.ForeColor = _pal.Accent;
            title.BackColor = _pal.SurfaceAlt;
            title.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);

            TableLayoutPanel grid = new TableLayoutPanel();
            grid.Dock = DockStyle.Top;
            grid.AutoSize = true;
            grid.BackColor = _pal.SurfaceAlt;
            grid.ColumnCount = 2;
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88.0f * _dpiScale));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100.0f));

            for (int r = 0; r < grp.Rows.Length; r++)
            {
                Label k = new Label();
                k.Tag = "preview_key";
                k.Text = grp.Rows[r].Key;
                k.AutoSize = true;
                k.ForeColor = _pal.Muted;
                k.BackColor = _pal.SurfaceAlt;
                k.Font = ThemePalette.CreateFont("small", 8.4f, FontStyle.Regular, null);
                k.Margin = new Padding(0, 2, 4, 2);

                Label v = new Label();
                v.Tag = "preview_val";
                v.Text = grp.Rows[r].Value;
                v.AutoSize = true;
                v.ForeColor = _pal.Text;
                v.BackColor = _pal.SurfaceAlt;
                v.Font = ThemePalette.CreateFont("small", 8.4f, FontStyle.Regular, null);
                v.Margin = new Padding(0, 2, 0, 2);

                grid.Controls.Add(k, 0, r);
                grid.Controls.Add(v, 1, r);
            }

            box.Controls.Add(grid);
            box.Controls.Add(title);
            return box;
        }

        private void ApplyPreviewThemeInPlace(bool updateFonts)
        {
            if (_previewCard == null || _previewCard.IsDisposed) return;
            _previewCard.BackColor = _pal.CardBorder;
            _previewHeader.BackColor = _pal.HeadBg;
            _previewTitleLabel.ForeColor = _pal.Text;
            _previewNoteLabel.ForeColor = _pal.Muted;
            if (updateFonts)
            {
                _previewTitleLabel.Font = ThemePalette.CreateFont("section", 9.8f, FontStyle.Bold, null);
                _previewNoteLabel.Font = ThemePalette.CreateFont("small", 8.4f, FontStyle.Regular, null);
            }
            _previewBody.BackColor = _pal.CardBg;
            if (_previewTable != null && !_previewTable.IsDisposed)
            {
                _previewTable.BackColor = _pal.CardBg;
                Font secFont = updateFonts ? ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null) : null;
                Font itemFont = updateFonts ? ThemePalette.CreateFont("small", 8.4f, FontStyle.Regular, null) : null;
                ApplyPreviewControlsTheme(_previewTable, secFont, itemFont);
            }
        }

        private void ApplyPreviewControlsTheme(Control parent, Font secFont, Font itemFont)
        {
            for (int i = 0; i < parent.Controls.Count; i++)
            {
                Control c = parent.Controls[i];
                string role = c.Tag as string;
                if (role == "preview_box" || c is TableLayoutPanel)
                {
                    c.BackColor = _pal.SurfaceAlt;
                }
                else if (role == "preview_section")
                {
                    c.ForeColor = _pal.Accent;
                    c.BackColor = _pal.SurfaceAlt;
                    if (secFont != null) c.Font = secFont;
                }
                else if (role == "preview_key" || role == "preview_val")
                {
                    c.ForeColor = (role == "preview_key") ? _pal.Muted : _pal.Text;
                    c.BackColor = _pal.SurfaceAlt;
                    if (itemFont != null) c.Font = itemFont;
                }
                else if (role == "preview_empty")
                {
                    c.ForeColor = _pal.Muted;
                    c.BackColor = _pal.CardBg;
                }
                if (c.HasChildren) ApplyPreviewControlsTheme(c, secFont, itemFont);
            }
        }

        private void ApplyRunStatusColor(string level)
        {
            if (level == JdpaintWorkspaceController.STATUS_SUCCESS) _runStatusLabel.ForeColor = _pal.Success;
            else if (level == JdpaintWorkspaceController.STATUS_WARNING) _runStatusLabel.ForeColor = _pal.Warning;
            else if (level == JdpaintWorkspaceController.STATUS_DANGER) _runStatusLabel.ForeColor = _pal.Danger;
            else _runStatusLabel.ForeColor = _pal.InfoFg;
        }

        private void OnControllerStateChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            InvokeUiSafe(SyncFromController);
        }

        private void OnControllerTemplatesChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            InvokeUiSafe(SyncFromController);
        }

        private void OnControllerRunStatusChanged(object sender, JdpaintRunStatusEventArgs e)
        {
            if (IsDisposed) return;
            InvokeUiSafe(delegate
            {
                _runStatusLabel.Text = e.Text;
                ApplyRunStatusColor(e.Level);
            });
        }

        private void OnControllerConnectionChanged(object sender, JdpaintConnectionEventArgs e)
        {
            if (IsDisposed) return;
            InvokeUiSafe(delegate
            {
                if (e.Connected)
                {
                    string sel = e.SelectionCount.HasValue
                        ? (" · 已选 " + e.SelectionCount.Value.ToString(CultureInfo.InvariantCulture) + " 个")
                        : "";
                    _connTextLabel.Text = "精雕 5.21：已连接" + sel;
                    Color fg = (!e.SelectionCount.HasValue || e.SelectionCount.Value > 0) ? _pal.Success : _pal.Warning;
                    _connDotLabel.ForeColor = fg;
                    _connTextLabel.ForeColor = fg;
                }
                else
                {
                    _connTextLabel.Text = "精雕 5.21：未检测到窗口";
                    _connDotLabel.ForeColor = _pal.Hint;
                    _connTextLabel.ForeColor = _pal.Muted;
                }
            });
        }

        private void OnControllerBusyChanged(object sender, JdpaintBusyEventArgs e)
        {
            if (IsDisposed) return;
            InvokeUiSafe(SyncFromController);
        }

        private void OnControllerPreviewUpdated(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            InvokeUiSafe(delegate { RebuildPreviewUi(_controller.LastPreview); });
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

                    _controlStrip.BackColor = _pal.Bg;
                    _connDotLabel.ForeColor = _controller.IsConnected ? _pal.Success : _pal.Hint;
                    _connTextLabel.ForeColor = _controller.IsConnected ? _pal.Success : _pal.Muted;
                    if (fontChanged)
                    {
                        _connTextLabel.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Bold, null);
                    }

                    Button[] btns = new Button[] { _probeBtn, _hotkeyToggleBtn, _refreshTplBtn, _calibrateBtn, _schemeEditorBtn, _settingsBtn };
                    Font btnFont = fontChanged ? ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null) : null;
                    for (int i = 0; i < btns.Length; i++)
                    {
                        bool primary = (btns[i] == _calibrateBtn || btns[i] == _hotkeyToggleBtn);
                        btns[i].BackColor = primary ? _pal.BrandBlueSoft : _pal.SurfaceAlt;
                        btns[i].ForeColor = primary ? _pal.BrandBlue : _pal.TextSecondary;
                        btns[i].FlatAppearance.BorderColor = primary ? _pal.BrandBlueBorder : _pal.CardBorder;
                        if (fontChanged)
                        {
                            btns[i].Font = btnFont;
                        }
                    }
                    if (fontChanged)
                    {
                        LayoutControlStrip();
                    }

                    ApplyPreviewThemeInPlace(fontChanged);

                    _runBarDivider.BackColor = _pal.Divider;
                    _runBar.BackColor = _pal.StatusBg;
                    if (fontChanged)
                    {
                        _runStatusLabel.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Regular, null);
                        _cancelBtn.Font = ThemePalette.CreateFont("small", 8.4f, FontStyle.Bold, null);
                    }
                    ApplyRunStatusColor(_controller.RunStatusLevel);
                    _cancelBtn.BackColor = _pal.DangerSoft;
                    _cancelBtn.ForeColor = _pal.Danger;
                    _cancelBtn.FlatAppearance.BorderColor = _pal.DangerBorder;

                    if (_floatingBar != null && !_floatingBar.IsDisposed)
                    {
                        _floatingBar.ApplyTheme(_pal);
                    }
                    if (_schemeEditor != null && !_schemeEditor.IsDisposed)
                    {
                        _schemeEditor.ApplyTheme(_pal);
                    }
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            if (FindForm() is MainForm) return;
            if (IsDisposed) return;
            InvokeUiSafe(delegate { ApplyTheme(ThemePalette.Current); });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            InvokeUiSafe(delegate { ApplyTheme(_pal); });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                StopFloatingBarPoll();
                _controller.StateChanged -= OnControllerStateChanged;
                _controller.TemplatesChanged -= OnControllerTemplatesChanged;
                _controller.RunStatusChanged -= OnControllerRunStatusChanged;
                _controller.ConnectionStatusChanged -= OnControllerConnectionChanged;
                _controller.BusyChanged -= OnControllerBusyChanged;
                _controller.PreviewUpdated -= OnControllerPreviewUpdated;
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;

                if (_floatingBar != null && !_floatingBar.IsDisposed)
                {
                    _floatingBar.Dispose();
                    _floatingBar = null;
                }
                if (_schemeEditor != null && !_schemeEditor.IsDisposed)
                {
                    _schemeEditor.AllowRealClose();
                    _schemeEditor.Dispose();
                    _schemeEditor = null;
                }
                if (_templateMenu != null)
                {
                    _templateMenu.Dispose();
                    _templateMenu = null;
                }
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// Custom-painted Scheme-B JDPaint home task card (zero bounce, zero flicker, vector icon + title + chip).
        /// </summary>
        private sealed class JdpaintTaskCard : Control
        {
            private readonly string _cardKey;
            private readonly string _numberText;
            private readonly string _titleText;
            private readonly string _iconKey;
            private readonly bool _chipEditable;

            private ThemePalette _pal = ThemePalette.Current;
            private string _rightBadgeText = "";
            private string _badgeKind = "enabled";
            private string _chipText = "";
            private bool _busy = false;
            private bool _hovered = false;
            private bool _pressed = false;
            private bool _gearHovered = false;
            private bool _chipHovered = false;

            private Rectangle _gearRect = Rectangle.Empty;
            private Rectangle _chipRect = Rectangle.Empty;
            private readonly float _dpiScale;

            private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }
            private float Sf(float px) { return px * _dpiScale; }

            public event EventHandler CardClicked;
            public event EventHandler GearClicked;
            public event EventHandler<JdpaintChipClickEventArgs> ChipClicked;

            public JdpaintTaskCard(string cardKey, string numberText, string titleText, string iconKey, bool chipEditable)
            {
                _dpiScale = Win32WindowHelper.GetSystemDpiScale();
                _cardKey = cardKey;
                _numberText = numberText;
                _titleText = titleText;
                _iconKey = iconKey;
                _chipEditable = chipEditable;
                Cursor = Cursors.Hand;

                SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.UserPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw,
                    true);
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

            public void ApplyTheme(ThemePalette palette)
            {
                _pal = palette != null ? palette : ThemePalette.Current;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hovered = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hovered = false;
                _pressed = false;
                _gearHovered = false;
                _chipHovered = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                bool g = _hovered && !_busy && _gearRect.Contains(e.Location);
                bool c = _chipEditable && !_busy && _chipRect.Contains(e.Location);
                if (g != _gearHovered || c != _chipHovered)
                {
                    _gearHovered = g;
                    _chipHovered = c;
                    Invalidate();
                }
                base.OnMouseMove(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && !_busy)
                {
                    _pressed = true;
                    Invalidate();
                }
                base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                bool wasPressed = _pressed;
                _pressed = false;
                Invalidate();
                if (!wasPressed || _busy || e.Button != MouseButtons.Left) return;

                if (_gearRect.Contains(e.Location))
                {
                    EventHandler gh = GearClicked;
                    if (gh != null) gh(this, EventArgs.Empty);
                    return;
                }
                if (_chipEditable && _chipRect.Contains(e.Location))
                {
                    EventHandler<JdpaintChipClickEventArgs> ch = ChipClicked;
                    if (ch != null) ch(this, new JdpaintChipClickEventArgs(RectangleToScreen(_chipRect)));
                    return;
                }
                EventHandler h = CardClicked;
                if (h != null) h(this, EventArgs.Empty);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color parentBg = Parent != null ? Parent.BackColor : _pal.Bg;
                g.Clear(parentBg);

                int w = Width;
                int h = Height;
                if (w < S(60) || h < S(60)) return;

                Color fill = _pal.CardBg;
                Color border = _pal.CardBorder;
                if (_busy)
                {
                    border = _pal.RunningBorder;
                }
                else if (_pressed)
                {
                    fill = _pal.CardPress;
                    border = _pal.CardPressBorder;
                }
                else if (_hovered)
                {
                    fill = _pal.CardHover;
                    border = _pal.CardHoverBorder;
                }

                RectangleF shadowRect = new RectangleF(Sf(1), Sf(3), w - Sf(3), h - Sf(4));
                RectangleF cardRect = new RectangleF(Sf(1), Sf(1), w - Sf(3), h - Sf(4));
                using (GraphicsPath shadowPath = VectorIcons.CreateRoundedRectPath(shadowRect, Sf(11.0f)))
                using (SolidBrush sb = new SolidBrush(_pal.CardShadow))
                {
                    g.FillPath(sb, shadowPath);
                }
                using (GraphicsPath cardPath = VectorIcons.CreateRoundedRectPath(cardRect, Sf(11.0f)))
                using (SolidBrush fb = new SolidBrush(fill))
                using (Pen bp = new Pen(border, 1.0f))
                {
                    g.FillPath(fb, cardPath);
                    g.DrawPath(bp, cardPath);
                }

                // Left 3px accent stripe
                Color stripeCol = (_cardKey == "generate") ? _pal.BrandBlue : _pal.AuxAccent;
                if (_busy) stripeCol = _pal.RunningBorder;
                using (SolidBrush stb = new SolidBrush(stripeCol))
                {
                    g.FillRectangle(stb, S(2), S(14), S(3), h - S(28));
                }

                TextFormatFlags centerFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                TextFormatFlags leftEllipsisFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

                // Number badge ("1" / "2")
                Rectangle numRect = new Rectangle(S(14), S(12), S(28), S(20));
                using (GraphicsPath np = VectorIcons.CreateRoundedRectPath(numRect, Sf(5.0f)))
                using (SolidBrush nb = new SolidBrush(_pal.NumBg))
                using (Pen nbp = new Pen(_pal.NumBorder, 1.0f))
                {
                    g.FillPath(nb, np);
                    g.DrawPath(nbp, np);
                }
                Font numFont = ThemePalette.CreateFont("card_badge", 8.6f, FontStyle.Bold, null);
                TextRenderer.DrawText(g, _numberText, numFont, numRect, _pal.NumFg, centerFlags);

                // Status / trigger badge beside number
                if (!string.IsNullOrEmpty(_rightBadgeText))
                {
                    Color bBg = _pal.NumBg;
                    Color bFg = _pal.Muted;
                    Color bBd = _pal.NumBorder;
                    if (_badgeKind == "enabled")
                    {
                        bBg = _pal.AccentSoft;
                        bFg = _pal.InfoFg;
                        bBd = _pal.InfoBorder;
                    }
                    else if (_badgeKind == "paused")
                    {
                        bBg = _pal.WarningSoft;
                        bFg = _pal.Warning;
                        bBd = _pal.WarningBorder;
                    }
                    Font bf = ThemePalette.CreateFont("small", 8.1f, FontStyle.Bold, null);
                    Size sz = TextRenderer.MeasureText(_rightBadgeText, bf, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    int bw = Math.Max(S(48), sz.Width + S(14));
                    Rectangle br = new Rectangle(S(48), S(12), bw, S(20));
                    using (GraphicsPath bp = VectorIcons.CreateRoundedRectPath(br, Sf(5.0f)))
                    using (SolidBrush bbr = new SolidBrush(bBg))
                    using (Pen bpen = new Pen(bBd, 1.0f))
                    {
                        g.FillPath(bbr, bp);
                        g.DrawPath(bpen, bp);
                    }
                    TextRenderer.DrawText(g, _rightBadgeText, bf, br, bFg, centerFlags);
                }

                // Top-right hover gear icon
                _gearRect = new Rectangle(w - S(36), S(10), S(24), S(24));
                if (_hovered && !_busy)
                {
                    Color gBg = _gearHovered ? _pal.GearHoverBg : fill;
                    Color gFg = _gearHovered ? _pal.GearHoverFg : _pal.GearFg;
                    if (_gearHovered)
                    {
                        using (GraphicsPath gp = VectorIcons.CreateRoundedRectPath(_gearRect, Sf(5.0f)))
                        using (SolidBrush gb = new SolidBrush(gBg))
                        {
                            g.FillPath(gb, gp);
                        }
                    }
                    VectorIcons.DrawGearIcon(g, _gearRect.X + _gearRect.Width * 0.5f, _gearRect.Y + _gearRect.Height * 0.5f, Sf(7.2f), Sf(5.0f), Sf(2.2f), gFg, gBg);
                }

                // Vector task icon + Card Title (no subtitles)
                Color icoAcc = (_cardKey == "generate") ? _pal.BrandBlue : _pal.AuxAccent;
                Color icoSoft = (_cardKey == "generate") ? _pal.BrandBlueSoft : _pal.AuxSoft;
                VectorIcons.DrawTaskIcon(g, _iconKey, Sf(14), Sf(42), Sf(42), icoAcc, icoSoft, _pal);

                Rectangle titleRect = new Rectangle(S(66), S(44), Math.Max(S(40), w - S(80)), S(38));
                Font tf = ThemePalette.CreateFont("card_title", 11.8f, FontStyle.Bold, null);
                TextRenderer.DrawText(g, _titleText, tf, titleRect, _pal.Text, leftEllipsisFlags);

                // Bottom chip bar
                _chipRect = new Rectangle(S(14), h - S(32), Math.Max(S(60), w - S(28)), S(23));
                Color cBg = _chipEditable ? (_chipHovered ? _pal.QChipHoverBg : _pal.QChipBg) : _pal.SurfaceAlt;
                Color cBd = _chipEditable ? (_chipHovered ? _pal.QChipHoverBorder : _pal.QChipBorder) : _pal.CardBorder;
                Color cFg = _chipEditable ? _pal.QChipFg : _pal.TextSecondary;
                using (GraphicsPath cp = VectorIcons.CreateRoundedRectPath(_chipRect, Sf(5.0f)))
                using (SolidBrush cbr = new SolidBrush(cBg))
                using (Pen cpen = new Pen(cBd, 1.0f))
                {
                    g.FillPath(cbr, cp);
                    g.DrawPath(cpen, cp);
                }

                int editPillW = _chipEditable ? S(38) : 0;
                Rectangle chipTextRect = new Rectangle(_chipRect.X + S(8), _chipRect.Y, Math.Max(S(20), _chipRect.Width - S(16) - editPillW), _chipRect.Height);
                Font cf = ThemePalette.CreateFont("card_chip", 8.6f, FontStyle.Regular, null);
                TextRenderer.DrawText(g, _chipText, cf, chipTextRect, cFg, leftEllipsisFlags);

                if (_chipEditable)
                {
                    Rectangle pillRect = new Rectangle(_chipRect.Right - S(36), _chipRect.Y + S(3), S(32), _chipRect.Height - S(6));
                    Color epBg = _chipHovered ? _pal.AccentDark : _pal.EditPillBg;
                    using (GraphicsPath pp = VectorIcons.CreateRoundedRectPath(pillRect, Sf(3.0f)))
                    using (SolidBrush pb = new SolidBrush(epBg))
                    {
                        g.FillPath(pb, pp);
                    }
                    Font pf = ThemePalette.CreateFont("small", 7.8f, FontStyle.Bold, null);
                    Rectangle editTxtRect = new Rectangle(pillRect.X, pillRect.Y, Math.Max(S(10), pillRect.Width - S(9)), pillRect.Height);
                    TextRenderer.DrawText(g, "改", pf, editTxtRect, _pal.EditPillFg, centerFlags);
                    VectorIcons.DrawUiIcon(g, "chevron_down", pillRect.Right - Sf(7), pillRect.Y + pillRect.Height * 0.5f, Sf(8.0f), _pal.EditPillFg, Color.Empty, Color.Empty);
                }
            }
        }
    }
}
