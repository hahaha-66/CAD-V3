using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    /// <summary>
    /// Event arguments emitted when SettingsForm persists updated settings.
    /// </summary>
    public sealed class SettingsSavedEventArgs : EventArgs
    {
        public readonly Dictionary<string, object> Settings;
        public readonly bool Closed;

        public SettingsSavedEventArgs(Dictionary<string, object> settings, bool closed)
        {
            Settings = settings != null
                ? SettingsForm.CloneSettingsDict(settings)
                : SettingsSchema.DefaultGuiSettings();
            Closed = closed;
        }
    }

    /// <summary>
    /// Unified 13-page non-modal settings window shared by CAD (3 general + 8 tasks) and JDPaint (2 pages).
    /// Mirrored 1:1 from V2 src/ui/settings/ and DESIGN.md:
    /// - Group 1: 通用设置 (1.1 选图反馈, 1.2 界面字号, 1.3 界面主题)
    /// - Group 2: 轮廓切割 (2.1 闭合多段线 .. 2.8 净图隔离)
    /// - Group 3: 精雕 (3.1 设起点并生成刀路, 3.2 精雕模板库)
    /// Default 1020x640 (min 900x540, FitToWorkArea safe for small screens), scrollable nav & pages, zero hover bounce.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class SettingsForm : Form
    {
        public const int PAGE_COUNT = 13;

        private sealed class NavRowPanel : Panel
        {
            public bool Selected;
            public bool Hovered;
            public bool Selectable;
            public int CornerRadius = 6;
            public int BarWidth = 3;
            public ThemePalette Palette;

            public NavRowPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                DoubleBuffered = true;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette pal = Palette != null ? Palette : ThemePalette.Current;
                Color outer = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : pal.RailBg;
                using (SolidBrush br = new SolidBrush(outer)) { e.Graphics.FillRectangle(br, ClientRectangle); }
                if (Width <= 4 || Height <= 4 || (!Selected && !(Selectable && Hovered))) return;
                UiDrawHelper.ConfigureHighQuality(e.Graphics);
                Rectangle pill = new Rectangle(0, 1, Width - 1, Math.Max(2, Height - 3));
                UiDrawHelper.FillRoundedRect(e.Graphics, Selected ? pal.RailActBg : pal.RailHover, pill, CornerRadius);
            }
        }

        private sealed class SearchClearButton : Panel
        {
            public bool Hovered;
            public ThemePalette Palette;

            public SearchClearButton()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                DoubleBuffered = true;
                Cursor = Cursors.Hand;
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hovered = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hovered = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                ThemePalette pal = Palette != null ? Palette : ThemePalette.Current;
                Color bg = (Parent != null && Parent.BackColor.A == 255) ? Parent.BackColor : pal.InputBg;
                using (SolidBrush br = new SolidBrush(bg)) { e.Graphics.FillRectangle(br, ClientRectangle); }
                UiDrawHelper.ConfigureHighQuality(e.Graphics);
                float cx = Width * 0.5f;
                float cy = Height * 0.5f;
                float r = 4.0f;
                using (Pen pen = new Pen(Hovered ? pal.Text : pal.Muted, 1.4f))
                {
                    pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                    pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    e.Graphics.DrawLine(pen, cx - r, cy - r, cx + r, cy + r);
                    e.Graphics.DrawLine(pen, cx + r, cy - r, cx - r, cy + r);
                }
            }
        }

        private sealed class NavEntry
        {
            public bool IsGroup;
            public bool FilteredVisible = true;
            public string Number;
            public string Title;
            public int PageIndex;
            public string Keywords;
            public NavRowPanel RowPanel;
            public Label NumLabel;
            public Label TitleLabel;
            public Panel DirtyDot;
        }

        private sealed class ColorSwatchBinding
        {
            public ComboBox Combo;
            public PillPanel Swatch;
            public Label SwatchText;
        }

        private ThemePalette _pal;
        private Dictionary<string, object> _workingSettings;
        private Dictionary<string, object> _snapshotSettings;
        private bool _allowClose = false;
        private bool _suppressDirtyEvents = false;
        private bool _themeDirty;
        private int _currentPageIndex = 0;

        private readonly List<NavEntry> _navEntries = new List<NavEntry>();
        private readonly List<string> _pageKeys = new List<string>();
        private readonly List<Panel> _pageHosts = new List<Panel>();
        private readonly Dictionary<Panel, MethodInvoker> _pageRelayouts = new Dictionary<Panel, MethodInvoker>();
        private readonly Dictionary<Panel, int> _pageBuiltCtrlX = new Dictionary<Panel, int>();
        private readonly Dictionary<Panel, int> _pageBuiltLabelW = new Dictionary<Panel, int>();
        private readonly bool[] _pageBuilt = new bool[PAGE_COUNT];
        private readonly bool[] _pageThemeDirty = new bool[PAGE_COUNT];
        private readonly bool[] _pageFontDirty = new bool[PAGE_COUNT];
        private string _lastAppliedFontScale = null;
        private readonly List<ColorSwatchBinding> _swatches = new List<ColorSwatchBinding>();

        // Shell controls
        private Panel _headerBar;
        private Label _headerTitle;
        private Panel _autosaveWrap;
        private PillPanel _autosavePill;
        private Label _autosaveLabel;
        private Panel _headerDivider;
        private Panel _validationBar;
        private Label _validationLabel;
        private Panel _bodyRow;
        private Panel _navContainer;
        private const int EM_SETCUEBANNER = 0x1501;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private ModernTextBoxHost _navSearchHost;
        private TextBox _navSearchBox;
        private SearchClearButton _navSearchClearBtn;
        private Panel _navScrollPanel;
        private Panel _navDivider;
        private Panel _pageStackPanel;
        private Panel _footerDivider;
        private Panel _footerBar;
        private RoundedButton _resetAllBtn;
        private RoundedButton _resetTabBtn;
        private RoundedButton _doneBtn;

        public event EventHandler<SettingsSavedEventArgs> SettingsSaved;
        public event EventHandler RestoreImpurityRequested;
        public event EventHandler JdpaintRedetectMethodRequested;
        public event EventHandler JdpaintChooseMethodRequested;

        public SettingsForm(Dictionary<string, object> initialSettings)
        {
            _pal = ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _workingSettings = CloneSettingsDict(initialSettings != null ? initialSettings : SettingsSchema.DefaultGuiSettings());
            EnsureDefaultKeys(_workingSettings);
            _snapshotSettings = CloneSettingsDict(_workingSettings);

            Text = "参数设置";
            AppIconHelper.Apply(this);
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            ShowInTaskbar = false;
            Win32WindowHelper.FitToWorkArea(this, null, ThemePalette.SETTINGS_WIN_DEFAULT_W, ThemePalette.SETTINGS_WIN_DEFAULT_H, ThemePalette.SETTINGS_WIN_MIN_W, ThemePalette.SETTINGS_WIN_MIN_H);
            Win32WindowHelper.EnableDoubleBuffer(this);

            InitAutoSaveTimer();
            InitPageCatalog();
            BuildShell();
            BuildNavItems();
            BuildPageHosts();
            SelectPage(0);
            ApplyTheme(_pal);

            KeyDown += OnFormKeyDown;
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public int PageCount
        {
            get { return _pageKeys.Count; }
        }

        public int CurrentPageIndex
        {
            get { return _currentPageIndex; }
        }

        public string[] PageKeys
        {
            get { return _pageKeys.ToArray(); }
        }

        public void AllowRealClose()
        {
            _allowClose = true;
        }

        public void UpdateCleanImpurityHotkeyStatus(string statusText, string statusLevel)
        {
            _cleanHotkeyStatusText = string.IsNullOrEmpty(statusText) ? "● 未初始化" : statusText;
            _cleanHotkeyStatusLevel = string.IsNullOrEmpty(statusLevel) ? "muted" : statusLevel;
            if (_pageBuilt[10])
            {
                ApplyCleanHotkeyStatusVisuals();
            }
        }

        private void InitPageCatalog()
        {
            _pageKeys.Clear();
            _pageKeys.Add("general.pick");   // 0: 1.1 选图反馈
            _pageKeys.Add("general.font");   // 1: 1.2 界面字号
            _pageKeys.Add("general.theme");  // 2: 1.3 界面主题
            _pageKeys.Add("bh");             // 3: 2.1 闭合多段线
            _pageKeys.Add("inset");          // 4: 2.2 图形内缩
            _pageKeys.Add("cut");            // 5: 2.3 手动切割
            _pageKeys.Add("align");          // 6: 2.4 水平对齐
            _pageKeys.Add("layout");         // 7: 2.5 排版对齐
            _pageKeys.Add("dimension");      // 8: 2.6 标注尺寸
            _pageKeys.Add("overlap");        // 9: 2.7 删除重叠
            _pageKeys.Add("clean_impurity"); // 10: 2.8 净图隔离
            _pageKeys.Add("jdp.hotkey");     // 11: 3.1 设起点并生成刀路
            _pageKeys.Add("jdp.method");     // 12: 3.2 精雕模板库
        }

        private void BuildShell()
        {
            // Header
            _headerBar = new Panel();
            _headerBar.Dock = DockStyle.Top;
            _headerBar.Height = S(48);
            _headerBar.Padding = new Padding(S(16), 0, S(16), 0);

            _autosaveWrap = new Panel();
            _autosaveWrap.Dock = DockStyle.Right;
            _autosaveWrap.Width = S(132);

            _autosavePill = new PillPanel();
            _autosavePill.CornerRadius = S(12);
            _autosavePill.Padding = new Padding(S(9), S(3), S(9), S(3));
            _autosavePill.Palette = _pal;
            _autosavePill.SetBounds(0, S(11), S(112), S(26));

            _autosaveLabel = new Label();
            _autosaveLabel.Dock = DockStyle.Fill;
            _autosaveLabel.Text = "已自动保存";
            _autosaveLabel.TextAlign = ContentAlignment.MiddleCenter;
            _autosavePill.Controls.Add(_autosaveLabel);
            _autosaveWrap.Controls.Add(_autosavePill);
            _autosaveWrap.Resize += delegate { PositionAutosavePill(); };

            _headerTitle = new Label();
            _headerTitle.Dock = DockStyle.Fill;
            _headerTitle.Text = "参数设置";
            _headerTitle.TextAlign = ContentAlignment.MiddleLeft;

            _headerBar.Controls.Add(_headerTitle);
            _headerBar.Controls.Add(_autosaveWrap);

            _headerDivider = new Panel();
            _headerDivider.Dock = DockStyle.Top;
            _headerDivider.Height = 1;

            // Footer
            _footerBar = new Panel();
            _footerBar.Dock = DockStyle.Bottom;
            _footerBar.Height = S(52);
            _footerBar.Padding = new Padding(S(14), S(10), S(14), S(10));

            _resetAllBtn = MakeActionButton("恢复全部默认", false, 114);
            _resetAllBtn.Dock = DockStyle.Left;
            _resetAllBtn.Click += delegate { ResetAllSettings(); };

            Panel fGap = new Panel();
            fGap.Dock = DockStyle.Left;
            fGap.Width = S(8);

            _resetTabBtn = MakeActionButton("恢复本页默认", false, 114);
            _resetTabBtn.Dock = DockStyle.Left;
            _resetTabBtn.Click += delegate { ResetCurrentTab(); };

            _doneBtn = MakeActionButton("完成", true, 96);
            _doneBtn.Dock = DockStyle.Right;
            _doneBtn.Click += delegate { SaveAndClose(); };

            _footerBar.Controls.Add(_resetTabBtn);
            _footerBar.Controls.Add(fGap);
            _footerBar.Controls.Add(_resetAllBtn);
            _footerBar.Controls.Add(_doneBtn);

            _footerDivider = new Panel();
            _footerDivider.Dock = DockStyle.Bottom;
            _footerDivider.Height = 1;

            // Validation message bar
            _validationBar = new Panel();
            _validationBar.Dock = DockStyle.Top;
            _validationBar.Height = S(30);
            _validationBar.Padding = new Padding(S(14), S(4), S(14), S(4));
            _validationBar.Visible = false;

            _validationLabel = new Label();
            _validationLabel.Dock = DockStyle.Fill;
            _validationLabel.TextAlign = ContentAlignment.MiddleLeft;
            _validationLabel.AutoEllipsis = false;
            _validationBar.Controls.Add(_validationLabel);

            // Body row: Left nav + Divider + Right page stack
            _bodyRow = new Panel();
            _bodyRow.Dock = DockStyle.Fill;

            _navContainer = new Panel();
            _navContainer.Dock = DockStyle.Left;
            _navContainer.Width = S(214);
            _navContainer.Padding = new Padding(S(10), S(10), S(8), S(10));

            _navSearchHost = new ModernTextBoxHost();
            _navSearchHost.Dock = DockStyle.Top;
            _navSearchHost.CornerRadius = S(6);
            _navSearchHost.Height = S(30);
            _navSearchHost.Padding = new Padding(S(9), S(5), S(6), S(5));
            _navSearchBox = _navSearchHost.InnerTextBox;
            _navSearchBox.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
            _navSearchClearBtn = new SearchClearButton();
            _navSearchClearBtn.Dock = DockStyle.Right;
            _navSearchClearBtn.Width = S(20);
            _navSearchClearBtn.Palette = _pal;
            _navSearchClearBtn.Visible = false;
            _navSearchClearBtn.Click += delegate
            {
                _navSearchBox.Text = "";
                _navSearchBox.Focus();
            };
            _navSearchHost.Controls.Add(_navSearchClearBtn);
            _navSearchClearBtn.SendToBack();
            _navSearchBox.HandleCreated += delegate
            {
                SendMessage(_navSearchBox.Handle, EM_SETCUEBANNER, IntPtr.Zero, "搜索设置项…");
            };
            _navSearchBox.TextChanged += delegate
            {
                _navSearchClearBtn.Visible = (_navSearchBox.Text.Length > 0);
                FilterNavItems(_navSearchBox.Text);
            };
            _navSearchHost.TabIndex = 9;

            Panel searchSpacer = new Panel();
            searchSpacer.Dock = DockStyle.Top;
            searchSpacer.Height = S(8);

            _navScrollPanel = new Panel();
            _navScrollPanel.Dock = DockStyle.Fill;
            _navScrollPanel.AutoScroll = true;
            _navScrollPanel.Resize += delegate { LayoutNavEntries(); };
            Win32WindowHelper.EnableDoubleBuffer(_navScrollPanel);

            _navContainer.Controls.Add(_navScrollPanel);
            _navContainer.Controls.Add(searchSpacer);
            _navContainer.Controls.Add(_navSearchHost);

            _navDivider = new Panel();
            _navDivider.Dock = DockStyle.Left;
            _navDivider.Width = 1;

            _pageStackPanel = new Panel();
            _pageStackPanel.Dock = DockStyle.Fill;
            _pageStackPanel.Padding = new Padding(S(14), S(10), S(6), S(8));
            Win32WindowHelper.EnableDoubleBuffer(_pageStackPanel);

            _bodyRow.Controls.Add(_pageStackPanel);
            _bodyRow.Controls.Add(_navDivider);
            _bodyRow.Controls.Add(_navContainer);

            Controls.Add(_bodyRow);
            Controls.Add(_validationBar);
            Controls.Add(_footerDivider);
            Controls.Add(_footerBar);
            Controls.Add(_headerDivider);
            Controls.Add(_headerBar);
        }

        private void BuildNavItems()
        {
            _navEntries.Clear();
            Win32WindowHelper.ClearAndDisposeChildren(_navScrollPanel);

            AddNavEntry(true, "1", "通用设置", -1, "");
            AddNavEntry(false, "1.1", "选图反馈", 0, "通用 选图 反馈 虚线 变色 高亮");
            AddNavEntry(false, "1.2", "界面字号", 1, "通用 字号 字体 放大 标准 护眼");
            AddNavEntry(false, "1.3", "界面主题", 2, "通用 主题 浅色 深色 配色 外观");

            AddNavEntry(true, "2", "轮廓切割", -1, "");
            AddNavEntry(false, "2.1", "闭合多段线", 3, "闭合 多段线 颜色 合并");
            AddNavEntry(false, "2.2", "图形内缩", 4, "内缩 偏移 距离 颜色 图层");
            AddNavEntry(false, "2.3", "手动切割", 5, "手动 切割 留量 余量 图层");
            AddNavEntry(false, "2.4", "水平对齐", 6, "水平 对齐 偏移 补号 编号 数量");
            AddNavEntry(false, "2.5", "排版对齐", 7, "排版 板材 尺寸 策略 复制 特征 材质 数量 客户 图框");
            AddNavEntry(false, "2.6", "标注尺寸", 8, "标注 尺寸 小数 字高 偏移 颜色 切割线");
            AddNavEntry(false, "2.7", "删除重叠", 9, "删除 重叠 确认 清理");
            AddNavEntry(false, "2.8", "净图隔离", 10, "净图 隔离 杂质 快捷键 Alt+Q 删除 询问");

            AddNavEntry(true, "3", "精雕", -1, "");
            AddNavEntry(false, "3.1", "设起点并生成刀路", 11, "精雕 起点 刀路 触发键 快捷键 Alt 路径");
            AddNavEntry(false, "3.2", "精雕模板库", 12, "精雕 模板 模板库 Method 方案 路径");

            LayoutNavEntries();
        }

        private void AddNavEntry(bool isGroup, string number, string title, int pageIndex, string keywords)
        {
            NavEntry entry = new NavEntry();
            entry.IsGroup = isGroup;
            entry.FilteredVisible = true;
            entry.Number = number;
            entry.Title = title;
            entry.PageIndex = pageIndex;
            entry.Keywords = (keywords ?? "") + " " + number + " " + title;

            int initW = S(192);
            NavRowPanel row = new NavRowPanel();
            row.Size = new Size(initW, S(isGroup ? 25 : 29));
            row.Cursor = pageIndex >= 0 ? Cursors.Hand : Cursors.Default;
            row.Selectable = (pageIndex >= 0);
            row.CornerRadius = S(6);
            row.BarWidth = S(3);
            row.Palette = _pal;
            row.Tag = entry;

            Label numLbl = new Label();
            numLbl.Text = number;
            numLbl.SetBounds(S(isGroup ? 8 : 14), 0, S(isGroup ? 18 : 28), row.Height);
            numLbl.TextAlign = ContentAlignment.MiddleLeft;
            numLbl.BackColor = Color.Transparent;
            numLbl.Tag = entry;

            Label titleLbl = new Label();
            titleLbl.Text = title;
            titleLbl.SetBounds(S(isGroup ? 28 : 44), 0, initW - S(isGroup ? 42 : 58), row.Height);
            titleLbl.TextAlign = ContentAlignment.MiddleLeft;
            titleLbl.AutoEllipsis = true;
            titleLbl.BackColor = Color.Transparent;
            titleLbl.Tag = entry;

            Panel dirtyDot = new Panel();
            dirtyDot.SetBounds(initW - S(12), (row.Height - S(6)) / 2, S(6), S(6));
            dirtyDot.Visible = false;

            row.Controls.Add(dirtyDot);
            row.Controls.Add(titleLbl);
            row.Controls.Add(numLbl);

            if (pageIndex >= 0)
            {
                row.Click += OnNavItemClick;
                numLbl.Click += OnNavItemClick;
                titleLbl.Click += OnNavItemClick;
                EventHandler onEnter = delegate { row.Hovered = true; row.Invalidate(); };
                EventHandler onLeave = delegate
                {
                    if (!row.ClientRectangle.Contains(row.PointToClient(Cursor.Position)))
                    {
                        row.Hovered = false;
                        row.Invalidate();
                    }
                };
                row.MouseEnter += onEnter; numLbl.MouseEnter += onEnter; titleLbl.MouseEnter += onEnter;
                row.MouseLeave += onLeave; numLbl.MouseLeave += onLeave; titleLbl.MouseLeave += onLeave;
            }

            entry.RowPanel = row;
            entry.NumLabel = numLbl;
            entry.TitleLabel = titleLbl;
            entry.DirtyDot = dirtyDot;
            _navEntries.Add(entry);
            _navScrollPanel.Controls.Add(row);
        }

        private void LayoutNavEntries()
        {
            if (_navScrollPanel == null || _navScrollPanel.IsDisposed) return;
            int totalH = 0;
            bool firstGroup = true;
            for (int i = 0; i < _navEntries.Count; i++)
            {
                NavEntry e = _navEntries[i];
                if (!e.FilteredVisible) continue;
                if (e.IsGroup && !firstGroup) totalH += S(4);
                if (e.IsGroup) firstGroup = false;
                totalH += e.RowPanel.Height + S(e.IsGroup ? 2 : 1);
            }
            bool needsVScroll = (_navScrollPanel.Height > 0 && totalH > _navScrollPanel.Height);
            int availW = _navScrollPanel.Width > S(40) ? _navScrollPanel.Width : (_navContainer.Width - _navContainer.Padding.Horizontal);
            int w = Math.Max(S(140), availW - (needsVScroll ? SystemInformation.VerticalScrollBarWidth + S(2) : S(2)));
            int scrollY = _navScrollPanel.AutoScrollPosition.Y;
            int y = 0;
            firstGroup = true;
            for (int i = 0; i < _navEntries.Count; i++)
            {
                NavEntry e = _navEntries[i];
                if (!e.FilteredVisible) continue;
                if (e.IsGroup && !firstGroup) y += S(4);
                if (e.IsGroup) firstGroup = false;
                e.RowPanel.SetBounds(0, y + scrollY, w, e.RowPanel.Height);
                int titleX = e.NumLabel.Right + S(2);
                e.TitleLabel.SetBounds(titleX, 0, Math.Max(S(60), w - titleX - S(14)), e.RowPanel.Height);
                e.DirtyDot.Left = Math.Max(S(20), w - S(11));
                y += e.RowPanel.Height + S(e.IsGroup ? 2 : 1);
            }
            _navScrollPanel.AutoScrollMinSize = new Size(0, totalH);
        }

        private void FilterNavItems(string query)
        {
            string q = (query ?? "").Trim().ToLowerInvariant();
            for (int i = 0; i < _navEntries.Count; i++)
            {
                NavEntry e = _navEntries[i];
                if (e.IsGroup && e.PageIndex < 0)
                {
                    e.FilteredVisible = (q.Length == 0);
                }
                else if (q.Length == 0)
                {
                    e.FilteredVisible = true;
                }
                else
                {
                    e.FilteredVisible = e.Keywords.ToLowerInvariant().IndexOf(q, StringComparison.Ordinal) >= 0;
                }
            }
            if (q.Length > 0)
            {
                for (int i = 0; i < _navEntries.Count; i++)
                {
                    NavEntry g = _navEntries[i];
                    if (!(g.IsGroup && g.PageIndex < 0)) continue;
                    bool hasMatch = false;
                    for (int j = i + 1; j < _navEntries.Count; j++)
                    {
                        if (_navEntries[j].IsGroup) break;
                        if (_navEntries[j].FilteredVisible)
                        {
                            hasMatch = true;
                            break;
                        }
                    }
                    g.FilteredVisible = hasMatch;
                }
            }
            for (int i = 0; i < _navEntries.Count; i++)
            {
                _navEntries[i].RowPanel.Visible = _navEntries[i].FilteredVisible;
            }
            _navScrollPanel.AutoScrollPosition = Point.Empty;
            LayoutNavEntries();
        }

        private void OnNavItemClick(object sender, EventArgs e)
        {
            Control c = sender as Control;
            if (c == null) return;
            NavEntry entry = c.Tag as NavEntry;
            if (entry != null && entry.PageIndex >= 0)
            {
                SelectPage(entry.PageIndex);
            }
        }

        private void BuildPageHosts()
        {
            _pageHosts.Clear();
            Win32WindowHelper.ClearAndDisposeChildren(_pageStackPanel);
            for (int i = 0; i < PAGE_COUNT; i++)
            {
                Panel page = new Panel();
                page.Dock = DockStyle.Fill;
                page.AutoScroll = true;
                page.Visible = false;
                page.Padding = new Padding(S(4), S(2), S(12), S(14));
                Win32WindowHelper.EnableDoubleBuffer(page);
                Panel pageRef = page;
                page.Resize += delegate { LayoutPageControls(pageRef); };
                _pageHosts.Add(page);
                _pageStackPanel.Controls.Add(page);
                _pageBuilt[i] = false;
            }
        }

        private void EnsurePageBuilt(int index)
        {
            if (index < 0 || index >= PAGE_COUNT || _pageBuilt[index]) return;
            Panel host = _pageHosts[index];
            _suppressDirtyEvents = true;
            try
            {
                switch (index)
                {
                    case 0: BuildPageGeneralPick(host); break;
                    case 1: BuildPageGeneralFont(host); break;
                    case 2: BuildPageGeneralTheme(host); break;
                    case 3: BuildPageBh(host); break;
                    case 4: BuildPageInset(host); break;
                    case 5: BuildPageCut(host); break;
                    case 6: BuildPageAlign(host); break;
                    case 7: BuildPageLayout(host); break;
                    case 8: BuildPageDimension(host); break;
                    case 9: BuildPageOverlap(host); break;
                    case 10: BuildPageCleanImpurity(host); break;
                    case 11: BuildPageJdpaintHotkey(host); break;
                    case 12: BuildPageJdpaintMethod(host); break;
                }
                _pageBuilt[index] = true;
                _pageThemeDirty[index] = false;
                _pageFontDirty[index] = false;
                host.BackColor = _pal.Bg;
                ApplyThemeToContainer(host, _pal);
                if (index == 10)
                {
                    ApplyCleanHotkeyStatusVisuals();
                }
                LayoutPageControls(host);
                RefreshSwatchesForPage(index);
            }
            finally
            {
                _suppressDirtyEvents = false;
            }
        }

        public void SelectPage(int index)
        {
            if (index < 0) index = 0;
            if (index >= PAGE_COUNT) index = PAGE_COUNT - 1;
            if (_currentPageIndex != index)
            {
                FlushPendingAutoSave();
                ClearAllInputErrors();
            }
            EnsurePageBuilt(index);
            _currentPageIndex = index;
            for (int i = 0; i < _pageHosts.Count; i++)
            {
                _pageHosts[i].Visible = (i == index);
            }
            if (_pageThemeDirty[index] || _pageFontDirty[index])
            {
                using (Win32WindowHelper.FreezeRedraw(_pageHosts[index]))
                {
                    _pageHosts[index].SuspendLayout();
                    try
                    {
                        if (_pageThemeDirty[index])
                        {
                            _pageHosts[index].BackColor = _pal.Bg;
                            ApplyThemeToContainer(_pageHosts[index], _pal);
                            if (index == 10)
                            {
                                ApplyCleanHotkeyStatusVisuals();
                            }
                            RefreshSwatchesForPage(index);
                            _pageThemeDirty[index] = false;
                        }
                        if (_pageFontDirty[index])
                        {
                            LayoutPageControls(_pageHosts[index]);
                            _pageFontDirty[index] = false;
                        }
                    }
                    finally
                    {
                        _pageHosts[index].ResumeLayout(false);
                    }
                }
            }
            else
            {
                LayoutPageControls(_pageHosts[index]);
            }
            UpdateNavSelectionVisuals(true);
        }

        public bool SelectPageByKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (string.Equals(key, "general", StringComparison.OrdinalIgnoreCase))
            {
                key = "general.pick";
            }
            for (int i = 0; i < _pageKeys.Count; i++)
            {
                if (string.Equals(_pageKeys[i], key, StringComparison.OrdinalIgnoreCase))
                {
                    SelectPage(i);
                    return true;
                }
            }
            return false;
        }

        private void UpdateNavSelectionVisuals()
        {
            UpdateNavSelectionVisuals(false);
        }

        private void UpdateNavSelectionVisuals(bool updateFonts)
        {
            Font groupFont = updateFonts ? ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null) : null;
            for (int i = 0; i < _navEntries.Count; i++)
            {
                NavEntry e = _navEntries[i];
                bool isSelected = (e.PageIndex == _currentPageIndex && e.PageIndex >= 0);
                e.RowPanel.Palette = _pal;
                e.RowPanel.Selected = isSelected;
                e.RowPanel.BackColor = _pal.RailBg;
                if (e.IsGroup && e.PageIndex < 0)
                {
                    e.NumLabel.BackColor = Color.Transparent;
                    e.NumLabel.ForeColor = _pal.Muted;
                    e.TitleLabel.BackColor = Color.Transparent;
                    e.TitleLabel.ForeColor = _pal.Muted;
                    if (updateFonts) { e.NumLabel.Font = groupFont; e.TitleLabel.Font = groupFont; }
                }
                else
                {
                    Color fg = isSelected ? _pal.RailActFg : (e.IsGroup ? _pal.Text : _pal.TextSecondary);
                    e.NumLabel.BackColor = Color.Transparent;
                    e.NumLabel.ForeColor = fg;
                    e.TitleLabel.BackColor = Color.Transparent;
                    e.TitleLabel.ForeColor = fg;
                    if (updateFonts)
                    {
                        Font itemFont = ThemePalette.CreateFont("small", e.IsGroup ? 9.0f : 8.9f, (isSelected || e.IsGroup) ? FontStyle.Bold : FontStyle.Regular, null);
                        e.NumLabel.Font = itemFont;
                        e.TitleLabel.Font = itemFont;
                    }
                    e.DirtyDot.BackColor = _pal.Warning;
                }
                e.RowPanel.Invalidate();
            }
        }

        public void LoadFromSettings(Dictionary<string, object> settings)
        {
            _workingSettings = CloneSettingsDict(settings != null ? settings : SettingsSchema.DefaultGuiSettings());
            EnsureDefaultKeys(_workingSettings);
            _snapshotSettings = CloneSettingsDict(_workingSettings);

            _suppressDirtyEvents = true;
            try
            {
                if (_pageBuilt[0]) SyncPageGeneralPick();
                if (_pageBuilt[1]) SyncPageGeneralFont();
                if (_pageBuilt[2]) SyncPageGeneralTheme();
                if (_pageBuilt[3]) SyncPageBh();
                if (_pageBuilt[4]) SyncPageInset();
                if (_pageBuilt[5]) SyncPageCut();
                if (_pageBuilt[6]) SyncPageAlign();
                if (_pageBuilt[7]) SyncPageLayout();
                if (_pageBuilt[8]) SyncPageDimension();
                if (_pageBuilt[9]) SyncPageOverlap();
                if (_pageBuilt[10]) SyncPageCleanImpurity();
                if (_pageBuilt[11]) SyncPageJdpaintHotkey();
                if (_pageBuilt[12]) SyncPageJdpaintMethod();
                RefreshAllSwatches();
                SetValidationError("");
                ClearDirtyDots();
                SetAutoSaveBadge("已自动保存", "saved");
            }
            finally
            {
                _suppressDirtyEvents = false;
            }
        }

        /// <summary>
        /// Collects all current values from built pages merged over the lossless working settings dictionary.
        /// </summary>
        public Dictionary<string, object> CollectSettings()
        {
            Dictionary<string, object> outDict = CloneSettingsDict(_workingSettings);
            if (_pageBuilt[0]) CollectPageGeneralPick(outDict);
            if (_pageBuilt[1]) CollectPageGeneralFont(outDict);
            if (_pageBuilt[2]) CollectPageGeneralTheme(outDict);
            if (_pageBuilt[3]) CollectPageBh(outDict);
            if (_pageBuilt[4]) CollectPageInset(outDict);
            if (_pageBuilt[5]) CollectPageCut(outDict);
            if (_pageBuilt[6]) CollectPageAlign(outDict);
            if (_pageBuilt[7]) CollectPageLayout(outDict);
            if (_pageBuilt[8]) CollectPageDimension(outDict);
            if (_pageBuilt[9]) CollectPageOverlap(outDict);
            if (_pageBuilt[10]) CollectPageCleanImpurity(outDict);
            if (_pageBuilt[11]) CollectPageJdpaintHotkey(outDict);
            if (_pageBuilt[12]) CollectPageJdpaintMethod(outDict);
            return outDict;
        }

        private void ResetCurrentTab()
        {
            string label = "当前页";
            for (int i = 0; i < _navEntries.Count; i++)
            {
                if (_navEntries[i].PageIndex == _currentPageIndex)
                {
                    label = "“" + _navEntries[i].Number + " " + _navEntries[i].Title + "”";
                    break;
                }
            }
            DialogResult res = MessageBox.Show(
                this,
                "确定将 " + label + " 的参数恢复为默认值吗？",
                "恢复本页默认参数",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes) return;

            string key = _pageKeys[_currentPageIndex];
            Dictionary<string, object> defaults = SettingsSchema.DefaultGuiSettings();
            if (key == "general.pick" || key == "general")
            {
                _workingSettings["pick_highlight_mode"] = defaults["pick_highlight_mode"];
                _workingSettings["pick_highlight_color"] = defaults["pick_highlight_color"];
            }
            else if (key == "general.font")
            {
                string defFont = ThemePalette.NormalizeFontScale(Convert.ToString(defaults["ui_font_scale"]));
                _workingSettings["ui_font_scale"] = defFont;
                ThemePalette.SetActiveFontScale(defFont);
            }
            else if (key == "general.theme")
            {
                string defTheme = ThemePalette.NormalizeMode(Convert.ToString(defaults["ui_theme"]));
                _workingSettings["ui_theme"] = defTheme;
                ThemePalette.SetActiveMode(defTheme);
            }
            else if (key == "jdp.hotkey")
            {
                _workingSettings["jdpaint_click_enabled"] = true;
                _workingSettings["jdpaint_trigger_key"] = "Alt";
            }
            else if (key == "jdp.method")
            {
                _workingSettings["jdpaint_method_library_path"] = "";
            }
            else
            {
                CopyTaskKeys(defaults, _workingSettings, key);
            }
            LoadFromSettings(_workingSettings);
            MarkDirty();
        }

        private void ResetAllSettings()
        {
            DialogResult res = MessageBox.Show(
                this,
                "确定将全部轮廓切割参数与精雕触发键恢复为默认值吗？\n（不影响界面主题、字号与手动指定的精雕库路径）",
                "恢复全部默认参数",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes) return;

            Dictionary<string, object> defaults = SettingsSchema.DefaultGuiSettings();
            defaults["ui_theme"] = GetStr("ui_theme", ThemePalette.ActiveMode);
            defaults["ui_font_scale"] = GetStr("ui_font_scale", ThemePalette.ActiveFontScale);
            defaults["task_card_order"] = CloneValue(_workingSettings["task_card_order"]);
            defaults["jdpaint_tool_library_path"] = GetStr("jdpaint_tool_library_path", "");
            defaults["jdpaint_method_library_path"] = GetStr("jdpaint_method_library_path", "");
            defaults["jdpaint_exe_path"] = GetStr("jdpaint_exe_path", "");
            defaults["jdpaint_click_enabled"] = true;
            defaults["jdpaint_trigger_key"] = "Alt";
            LoadFromSettings(defaults);
            MarkDirty();
        }

        private static ComboBox FindDroppedDownCombo(Control root)
        {
            if (root == null || root.IsDisposed || !root.Visible) return null;
            for (int i = 0; i < root.Controls.Count; i++)
            {
                Control c = root.Controls[i];
                ComboBox cb = c as ComboBox;
                if (cb != null && cb.Visible && cb.Enabled && cb.DroppedDown)
                {
                    return cb;
                }
                if (c.HasChildren)
                {
                    ComboBox found = FindDroppedDownCombo(c);
                    if (found != null) return found;
                }
            }
            return null;
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                ComboBox openCombo = FindDroppedDownCombo(this);
                if (openCombo != null)
                {
                    openCombo.DroppedDown = false;
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                    return;
                }
                e.SuppressKeyPress = true;
                SaveAndClose();
            }
            else if (e.Control && (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0))
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                SelectPage(0);
            }
            else if (e.Control && e.KeyCode == Keys.S)
            {
                e.SuppressKeyPress = true;
                string err;
                ApplyAndSave(out err);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                SaveAndClose();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LayoutNavEntries();
            if (_currentPageIndex >= 0 && _currentPageIndex < _pageHosts.Count)
            {
                LayoutPageControls(_pageHosts[_currentPageIndex]);
            }
            UpdateAutosaveLabelWidth();
            if (_doneBtn != null && !_doneBtn.IsDisposed) ActiveControl = _doneBtn;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_validationBar != null && !_validationBar.IsDisposed && _validationBar.Visible)
            {
                UpdateValidationBarHeight();
            }
            if (_navScrollPanel != null && !_navScrollPanel.IsDisposed)
            {
                LayoutNavEntries();
            }
            if (_currentPageIndex >= 0 && _currentPageIndex < _pageHosts.Count && _pageBuilt[_currentPageIndex])
            {
                LayoutPageControls(_pageHosts[_currentPageIndex]);
            }
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (IsDisposed) return;
            _themeDirty = false;
            _pal = palette != null ? palette : ThemePalette.Current;
            if (_workingSettings != null)
            {
                _workingSettings["ui_theme"] = _pal.Mode;
            }
            string curFontScale = ThemePalette.ActiveFontScale;
            bool fontChanged = (_lastAppliedFontScale == null || _lastAppliedFontScale != curFontScale);
            _lastAppliedFontScale = curFontScale;

            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    BackColor = _pal.Bg;
                    _headerBar.BackColor = _pal.HeadBg;
                    _headerTitle.ForeColor = _pal.HeadFg;
                    if (fontChanged)
                    {
                        _headerTitle.Font = ThemePalette.CreateFont("dialog_title", 12.5f, FontStyle.Bold, null);
                        _autosaveLabel.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);
                        UpdateAutosaveLabelWidth();
                        _validationLabel.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
                    }
                    RefreshAutoSaveBadgeColor();
                    _headerDivider.BackColor = _pal.Divider;

                    _validationBar.BackColor = _pal.DangerSoft;
                    _validationLabel.ForeColor = _pal.Danger;

                    _bodyRow.BackColor = _pal.Bg;
                    _navContainer.BackColor = _pal.RailBg;
                    _navSearchHost.ApplyTheme(_pal);
                    if (_navSearchClearBtn != null && !_navSearchClearBtn.IsDisposed)
                    {
                        _navSearchClearBtn.Palette = _pal;
                        _navSearchClearBtn.BackColor = _pal.InputBg;
                        _navSearchClearBtn.Invalidate();
                    }
                    _navScrollPanel.BackColor = _pal.RailBg;
                    _navDivider.BackColor = _pal.Divider;
                    _pageStackPanel.BackColor = _pal.Bg;
                    _autosaveWrap.BackColor = _pal.HeadBg;
                    _autosavePill.Palette = _pal;

                    _footerDivider.BackColor = _pal.Divider;
                    _footerBar.BackColor = _pal.HeadBg;
                    StyleActionButton(_resetAllBtn, false);
                    StyleActionButton(_resetTabBtn, false);
                    StyleActionButton(_doneBtn, true);

                    UpdateNavSelectionVisuals(fontChanged);
                    for (int i = 0; i < _pageHosts.Count; i++)
                    {
                        if (!_pageBuilt[i]) continue;
                        if (i == _currentPageIndex)
                        {
                            _pageHosts[i].BackColor = _pal.Bg;
                            ApplyThemeToContainer(_pageHosts[i], _pal);
                            if (i == 10)
                            {
                                ApplyCleanHotkeyStatusVisuals();
                            }
                            if (fontChanged)
                            {
                                LayoutPageControls(_pageHosts[i]);
                                _pageFontDirty[i] = false;
                            }
                            _pageThemeDirty[i] = false;
                        }
                        else
                        {
                            _pageThemeDirty[i] = true;
                            if (fontChanged)
                            {
                                _pageFontDirty[i] = true;
                            }
                        }
                    }
                    RefreshSwatchesForPage(_currentPageIndex);
                    if (_pageBuilt[1]) SyncGeneralFontSegButtons();
                    if (_pageBuilt[2]) SyncGeneralThemeSegButtons();
                    Win32WindowHelper.ApplyTitleBarTheme(this, _pal.IsDark);
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        public void RefreshFonts()
        {
            if (IsDisposed) return;
            _lastAppliedFontScale = ThemePalette.ActiveFontScale;
            using (Win32WindowHelper.FreezeRedraw(this))
            {
                SuspendLayout();
                try
                {
                    _headerTitle.Font = ThemePalette.CreateFont("dialog_title", 12.5f, FontStyle.Bold, null);
                    _autosaveLabel.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Bold, null);
                    _validationLabel.Font = ThemePalette.CreateFont("small", 9.0f, FontStyle.Bold, null);
                    UpdateAutosaveLabelWidth();
                    UpdateNavSelectionVisuals(true);
                    for (int i = 0; i < _pageHosts.Count; i++)
                    {
                        if (!_pageBuilt[i]) continue;
                        if (i == _currentPageIndex)
                        {
                            LayoutPageControls(_pageHosts[i]);
                            _pageFontDirty[i] = false;
                        }
                        else
                        {
                            _pageFontDirty[i] = true;
                        }
                    }
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && _themeDirty && !IsDisposed)
            {
                _themeDirty = false;
                ApplyTheme(ThemePalette.Current);
            }
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing) return;
            if (!IsHandleCreated)
            {
                _themeDirty = true;
                return;
            }
            Win32WindowHelper.PostUiSafe(this, delegate
            {
                if (!Visible || !IsHandleCreated)
                {
                    _themeDirty = true;
                    return;
                }
                ApplyTheme(ThemePalette.Current);
            });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { RefreshFonts(); });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeAutoSaveTimer();
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
            }
            base.Dispose(disposing);
        }
    }
}
