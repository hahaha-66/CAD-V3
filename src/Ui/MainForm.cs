using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using PureCS.App;
using PureCS.Contracts;

namespace PureCS.Ui
{
    /// <summary>
    /// Unified Pure C# main window shell.
    /// Integrates:
    /// - Minimal top header bar (brand logo, product title, version badge, CAD dot, sort toggle)
    /// - Left SideRail (轮廓切割 / 精雕 switcher + 排错 / 日志 / 设置 utility buttons)
    /// - Pre-mounted page stack (CadHomeGrid + reserved JDPaint host panel for Stage 4)
    /// - Clickable 4-color bottom status strip (opens standalone LogViewerForm)
    /// Exposes task/cancel/locate/settings events with ZERO AutoCAD / Infra.Cad dependencies.
    /// Fits 800x600 work area (min 760x540). Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public sealed partial class MainForm : Form
    {
        public const string PAGE_CUT = "cut";
        public const string PAGE_SAMECOLOR = "samecolor";

        public const string STATUS_INFO = "info";
        public const string STATUS_SUCCESS = "success";
        public const string STATUS_WARNING = "warning";
        public const string STATUS_DANGER = "danger";
        public const string STATUS_RUNNING = "running";

        private readonly SettingsService _settingsService;
        private Dictionary<string, object> _settings;
        private ThemePalette _pal;
        private string _activePage = PAGE_CUT;
        private string _statusRole = STATUS_INFO;
        private bool _cadConnected = false;
        private bool _busy = false;
        private FaultAdvice _lastFaultAdvice = null;
        private float _dpiScale = 1.0f;

        private int S(int px)
        {
            return Win32WindowHelper.ScalePx(px, _dpiScale);
        }

        private Panel _headerBar;
        private Panel _logoBox;
        private Label _titleLabel;
        private Panel _versionBadge;
        private Panel _cadStatusPill;
        private string _cadStatusText = "AutoCAD 未连接";
        private Font _versionFont;
        private Font _cadStatusFont;
        private RoundedButton _sortToggleBtn;
        private RoundedButton _resetOrderBtn;
        private Panel _headerDivider;

        private Panel _mainShell;
        private SideRail _sideRail;
        private Panel _pageStackHost;
        private CadHomeGrid _cadHomeGrid;
        private Panel _jdpaintHostPanel;
        private Label _jdpaintPlaceholderLabel;

        private Panel _statusDivider;
        private Panel _statusStrip;
        private Panel _statusAccentBar;
        private Label _statusDotLabel;
        private Label _statusTextLabel;
        private Label _statusLogHintLabel;

        private LogViewerForm _logViewer;
        private SettingsForm _settingsForm;
        private FaultAdvisorForm _faultAdvisorForm;
        private QuickParamDialog _activeQuickParamDialog;
        private string _lastDismissedQuickParamTaskId = null;
        private int _lastDismissedQuickParamTick = 0;
        private string _cleanHotkeyStatusText = "● 未初始化";
        private string _cleanHotkeyStatusLevel = "muted";
        private bool _cadThemeDirty = false;
        private bool _jdpaintThemeDirty = false;
        private string _lastAppliedFontScale = null;
        private Control _jdpaintHomeControl = null;
        private System.Reflection.MethodInfo _jdpaintApplyThemeMethod = null;
        private bool _jdpaintApplyThemeResolved = false;

        public event EventHandler<TaskCardActionEventArgs> CadTaskRequested;
        public event EventHandler JdpaintRetryRequested;
        public event EventHandler CancelRequested;
        public event EventHandler<LocateHandlesEventArgs> LocateHandlesRequested;
        public event EventHandler<SettingsSavedEventArgs> SettingsSaved;
        public event EventHandler RestoreImpurityRequested;
        public event EventHandler JdpaintRedetectLibraryRequested;
        public event EventHandler JdpaintChooseLibraryRequested;
        public event EventHandler JdpaintRedetectMethodRequested;
        public event EventHandler JdpaintChooseMethodRequested;

        public MainForm()
            : this(null, null)
        {
        }

        public MainForm(SettingsService settingsService, Dictionary<string, object> initialSettings)
        {
            _settingsService = settingsService;
            _settings = LoadInitialSettings(settingsService, initialSettings);

            // Sync persisted theme & font scale before building child controls
            string savedTheme = GetSettingStr("ui_theme", ThemePalette.MODE_LIGHT);
            string savedFont = GetSettingStr("ui_font_scale", ThemePalette.DEFAULT_FONT_SCALE);
            ThemePalette.SetActiveMode(savedTheme);
            ThemePalette.SetActiveFontScale(savedFont);
            _pal = ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();

            Text = "CAD插件 " + VersionInfo.VERSION;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            ShowInTaskbar = true;
            int initMinW = (ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_STANDARD) ? 900 : 940;
            int initMinH = (ThemePalette.ActiveFontScale == ThemePalette.FONT_SCALE_STANDARD) ? 580 : 600;
            Win32WindowHelper.FitToWorkArea(this, null, 1020, 640, initMinW, initMinH);
            ApplyAdaptiveMinSize(false);
            Win32WindowHelper.EnableDoubleBuffer(this);

            BuildLayout();
            InitDockAndFocus();
            ApplyCardOrderFromSettings();
            RefreshQuickParamChips();

            string lastPage = GetSettingStr("last_page", PAGE_CUT);
            SwitchPage(lastPage == PAGE_SAMECOLOR ? PAGE_SAMECOLOR : PAGE_CUT);
            ApplyTheme(_pal);

            KeyDown += OnMainKeyDown;
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        public string ActivePage { get { return _activePage; } }
        public CadHomeGrid CadGrid { get { return _cadHomeGrid; } }
        public Panel JdpaintHostPanel { get { return _jdpaintHostPanel; } }
        public SideRail Rail { get { return _sideRail; } }
        public SettingsForm SettingsWindow { get { return _settingsForm; } }
        public LogViewerForm LogWindow { get { return _logViewer; } }
        public QuickParamDialog ActiveQuickParamDialog { get { return _activeQuickParamDialog; } }
        public bool IsBusy { get { return _busy; } }
        public bool IsSettingsDialogOpen { get { return _settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible; } }

        public void UpdateCleanImpurityHotkeyStatus(string statusText, string statusLevel)
        {
            _cleanHotkeyStatusText = string.IsNullOrEmpty(statusText) ? "● 未初始化" : statusText;
            _cleanHotkeyStatusLevel = string.IsNullOrEmpty(statusLevel) ? "muted" : statusLevel;
            if (_settingsForm != null && !_settingsForm.IsDisposed)
                _settingsForm.UpdateCleanImpurityHotkeyStatus(_cleanHotkeyStatusText, _cleanHotkeyStatusLevel);
        }

        private static Dictionary<string, object> LoadInitialSettings(SettingsService service, Dictionary<string, object> provided)
        {
            Dictionary<string, object> merged = SettingsSchema.DefaultGuiSettings();
            Dictionary<string, object> loaded = provided != null ? provided : (service != null ? service.Load() : null);
            if (loaded != null)
            {
                foreach (KeyValuePair<string, object> kv in loaded) merged[kv.Key] = kv.Value;
            }
            return merged;
        }

        private string GetSettingStr(string key, string fallback)
        {
            object raw;
            return (_settings != null && _settings.TryGetValue(key, out raw) && raw != null)
                ? Convert.ToString(raw, CultureInfo.InvariantCulture)
                : fallback;
        }

        private bool GetSettingBool(string key, bool fallback)
        {
            object raw;
            if (_settings != null && _settings.TryGetValue(key, out raw) && raw != null)
            {
                if (raw is bool) return (bool)raw;
                string s = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
                if (s == "true" || s == "1" || s == "yes") return true;
                if (s == "false" || s == "0" || s == "no") return false;
            }
            return fallback;
        }

        private void ApplyAdaptiveMinSize(bool growIfTooSmall)
        {
            if (IsDisposed) return;
            string scale = ThemePalette.ActiveFontScale;
            int baseW = (scale == ThemePalette.FONT_SCALE_STANDARD) ? 900 : 940;
            int baseH = (scale == ThemePalette.FONT_SCALE_STANDARD) ? 580 : 600;
            Rectangle wa = Win32WindowHelper.GetWorkArea(this);
            int margin = S(8);
            int maxW = Math.Max(480, wa.Width - margin * 2);
            int maxH = Math.Max(360, wa.Height - margin * 2);
            int minW = Math.Min(S(baseW), maxW);
            int minH = Math.Min(S(baseH), maxH);
            if (MinimumSize.Width != minW || MinimumSize.Height != minH)
            {
                MinimumSize = new Size(minW, minH);
            }
            if (growIfTooSmall && WindowState == FormWindowState.Normal)
            {
                int newW = Math.Min(Math.Max(Width, minW), maxW);
                int newH = Math.Min(Math.Max(Height, minH), maxH);
                if (newW != Width || newH != Height)
                {
                    Size = new Size(newW, newH);
                }
            }
        }

        private void BuildLayout()
        {
            // 1. Minimal Top Header Bar (no standalone theme toggle; theme lives in SettingsForm 1.3)
            _headerBar = new Panel();
            _headerBar.Dock = DockStyle.Top;
            _headerBar.Height = S(46);
            Win32WindowHelper.EnableDoubleBuffer(_headerBar);
            _headerBar.Resize += delegate { LayoutHeaderRight(); };

            _logoBox = new Panel();
            _logoBox.SetBounds(S(12), S(9), S(28), S(28));
            _logoBox.Paint += delegate(object s, PaintEventArgs e)
            {
                VectorIcons.DrawBrandLogo(e.Graphics, new RectangleF(0, 0, _logoBox.Width, _logoBox.Height), _pal);
            };

            _titleLabel = new Label();
            _titleLabel.Text = "CAD插件";
            _titleLabel.SetBounds(S(48), 0, S(94), S(46));
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;

            _versionBadge = new Panel();
            _versionBadge.SetBounds(S(142), S(12), S(74), S(22));
            Win32WindowHelper.EnableDoubleBuffer(_versionBadge);
            _versionBadge.Paint += OnVersionBadgePaint;

            _resetOrderBtn = new RoundedButton();
            _resetOrderBtn.Text = "恢复排序";
            _resetOrderBtn.Variant = UiButtonVariant.Secondary;
            _resetOrderBtn.CornerRadius = S(7);
            _resetOrderBtn.Visible = false;
            _resetOrderBtn.Click += delegate { _cadHomeGrid.ResetCardOrder(); };

            _sortToggleBtn = new RoundedButton();
            _sortToggleBtn.Text = "排序";
            _sortToggleBtn.Variant = UiButtonVariant.Secondary;
            _sortToggleBtn.CornerRadius = S(7);
            _sortToggleBtn.Click += delegate { ToggleSortEditMode(); };

            _cadStatusPill = new Panel();
            Win32WindowHelper.EnableDoubleBuffer(_cadStatusPill);
            _cadStatusPill.Paint += OnCadStatusPillPaint;

            _headerBar.Controls.Add(_logoBox);
            _headerBar.Controls.Add(_titleLabel);
            _headerBar.Controls.Add(_versionBadge);
            _headerBar.Controls.Add(_cadStatusPill);
            _headerBar.Controls.Add(_sortToggleBtn);
            _headerBar.Controls.Add(_resetOrderBtn);
            LayoutHeaderRight();

            _headerDivider = new Panel();
            _headerDivider.Dock = DockStyle.Top;
            _headerDivider.Height = 1;

            // 2. Clickable bottom status strip (4-color semantic indicator -> LogViewerForm)
            _statusStrip = new Panel();
            _statusStrip.Dock = DockStyle.Bottom;
            _statusStrip.Height = S(28);
            _statusStrip.Cursor = Cursors.Hand;
            _statusStrip.Click += delegate { OpenLogViewer(false); };
            Win32WindowHelper.EnableDoubleBuffer(_statusStrip);

            _statusAccentBar = new Panel();
            _statusAccentBar.Dock = DockStyle.Left;
            _statusAccentBar.Width = S(4);
            _statusAccentBar.Cursor = Cursors.Hand;
            _statusAccentBar.Click += delegate { OpenLogViewer(false); };

            _statusDotLabel = new Label();
            _statusDotLabel.Dock = DockStyle.Left;
            _statusDotLabel.Width = S(22);
            _statusDotLabel.Text = "●";
            _statusDotLabel.TextAlign = ContentAlignment.MiddleCenter;
            _statusDotLabel.Cursor = Cursors.Hand;
            _statusDotLabel.Click += delegate { OpenLogViewer(false); };

            _statusLogHintLabel = new Label();
            _statusLogHintLabel.Dock = DockStyle.Right;
            _statusLogHintLabel.Width = S(104);
            _statusLogHintLabel.Text = "查看运行日志";
            _statusLogHintLabel.TextAlign = ContentAlignment.MiddleRight;
            _statusLogHintLabel.Padding = new Padding(0, 0, S(12), 0);
            _statusLogHintLabel.Cursor = Cursors.Hand;
            _statusLogHintLabel.Click += delegate { OpenLogViewer(false); };

            _statusTextLabel = new Label();
            _statusTextLabel.Dock = DockStyle.Fill;
            _statusTextLabel.Text = "就绪。原图安全保护已启用，所有任务均不自动保存图纸。";
            _statusTextLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusTextLabel.AutoEllipsis = true;
            _statusTextLabel.Cursor = Cursors.Hand;
            _statusTextLabel.Click += delegate { OpenLogViewer(false); };

            _statusStrip.Controls.Add(_statusTextLabel);
            _statusStrip.Controls.Add(_statusLogHintLabel);
            _statusStrip.Controls.Add(_statusDotLabel);
            _statusStrip.Controls.Add(_statusAccentBar);

            _statusDivider = new Panel();
            _statusDivider.Dock = DockStyle.Bottom;
            _statusDivider.Height = 1;

            // 3. Main shell: Left SideRail + Page Stack
            _mainShell = new Panel();
            _mainShell.Dock = DockStyle.Fill;
            Win32WindowHelper.EnableDoubleBuffer(_mainShell);

            _sideRail = new SideRail();
            _sideRail.ShowThemeToggle = false;
            _sideRail.ShowAdvisorButton = true;
            _sideRail.PageSelected += OnSideRailPageSelected;
            _sideRail.FaultAdvisorRequested += delegate { OpenFaultAdvisor(); };
            _sideRail.LogRequested += delegate { OpenLogViewer(false); };
            _sideRail.SettingsRequested += delegate { OpenActiveSettings(); };

            _pageStackHost = new Panel();
            _pageStackHost.Dock = DockStyle.Fill;
            Win32WindowHelper.EnableDoubleBuffer(_pageStackHost);

            _cadHomeGrid = new CadHomeGrid();
            _cadHomeGrid.Dock = DockStyle.Fill;
            _cadHomeGrid.TaskRequested += OnCadTaskRequested;
            _cadHomeGrid.SettingsRequested += OnCadCardSettingsRequested;
            _cadHomeGrid.QuickParamRequested += OnCadQuickParamRequested;
            _cadHomeGrid.OrderChanged += OnCadOrderChanged;
            _cadHomeGrid.CancelRequested += delegate { RaiseCancelRequested(); };

            _jdpaintHostPanel = new Panel();
            _jdpaintHostPanel.Dock = DockStyle.Fill;
            _jdpaintHostPanel.Visible = false;
            Win32WindowHelper.EnableDoubleBuffer(_jdpaintHostPanel);

            _jdpaintPlaceholderLabel = new Label();
            _jdpaintPlaceholderLabel.Dock = DockStyle.Fill;
            _jdpaintPlaceholderLabel.TextAlign = ContentAlignment.MiddleCenter;
            _jdpaintPlaceholderLabel.Text = "精雕 5.21 同色刀路工作区（等待挂载精雕首页模块）";
            _jdpaintHostPanel.Controls.Add(_jdpaintPlaceholderLabel);

            _pageStackHost.Controls.Add(_cadHomeGrid);
            _pageStackHost.Controls.Add(_jdpaintHostPanel);

            _mainShell.Controls.Add(_pageStackHost);
            _mainShell.Controls.Add(_sideRail);

            Controls.Add(_mainShell);
            Controls.Add(_statusDivider);
            Controls.Add(_statusStrip);
            Controls.Add(_headerDivider);
            Controls.Add(_headerBar);
        }

        /// <summary>
        /// Mounts the JDPaint home control into the reserved container panel (used by Stage 4).
        /// </summary>
        public void SetJdpaintHomeControl(Control control)
        {
            if (_jdpaintPlaceholderLabel != null && _jdpaintHostPanel.Controls.Contains(_jdpaintPlaceholderLabel))
            {
                _jdpaintHostPanel.Controls.Remove(_jdpaintPlaceholderLabel);
            }
            if (control != null && _jdpaintHostPanel.Controls.Contains(control))
            {
                _jdpaintHostPanel.Controls.Remove(control);
            }
            Win32WindowHelper.ClearAndDisposeChildren(_jdpaintHostPanel);
            _jdpaintHomeControl = control;
            _jdpaintApplyThemeMethod = null;
            _jdpaintApplyThemeResolved = false;
            if (control != null)
            {
                control.Dock = DockStyle.Fill;
                _jdpaintHostPanel.Controls.Add(control);
                _jdpaintThemeDirty = false;
            }
            else if (_jdpaintPlaceholderLabel != null)
            {
                _jdpaintHostPanel.Controls.Add(_jdpaintPlaceholderLabel);
            }
        }

        private void ApplyJdpaintControlTheme(ThemePalette pal)
        {
            if (_jdpaintHomeControl == null || _jdpaintHomeControl.IsDisposed) return;
            if (!_jdpaintApplyThemeResolved)
            {
                _jdpaintApplyThemeMethod = _jdpaintHomeControl.GetType().GetMethod(
                    "ApplyTheme",
                    new Type[] { typeof(ThemePalette) });
                _jdpaintApplyThemeResolved = true;
            }
            if (_jdpaintApplyThemeMethod != null)
            {
                _jdpaintApplyThemeMethod.Invoke(_jdpaintHomeControl, new object[] { pal });
            }
        }

        public void SwitchPage(string pageKey)
        {
            string norm = (pageKey == PAGE_SAMECOLOR) ? PAGE_SAMECOLOR : PAGE_CUT;
            if (_busy && norm != _activePage) return;
            _activePage = norm;
            _sideRail.ActivePage = norm;
            _cadHomeGrid.Visible = (norm == PAGE_CUT);
            _jdpaintHostPanel.Visible = (norm == PAGE_SAMECOLOR);
            _sortToggleBtn.Visible = (norm == PAGE_CUT);
            _resetOrderBtn.Visible = (norm == PAGE_CUT && _cadHomeGrid.EditMode);
            LayoutHeaderRight();
            _settings["last_page"] = norm;

            if (norm == PAGE_CUT && _cadThemeDirty)
            {
                _cadThemeDirty = false;
                _cadHomeGrid.ApplyTheme(_pal);
            }
            else if (norm == PAGE_SAMECOLOR && _jdpaintThemeDirty)
            {
                _jdpaintThemeDirty = false;
                ApplyJdpaintControlTheme(_pal);
            }
        }

        private void ToggleSortEditMode()
        {
            bool next = !_cadHomeGrid.EditMode;
            _cadHomeGrid.EditMode = next;
            _sortToggleBtn.Text = next ? "完成排序" : "排序";
            _resetOrderBtn.Visible = (next && _activePage == PAGE_CUT);
            StyleHeaderButtons(false);
            LayoutHeaderRight();
        }

        private void LayoutHeaderRight()
        {
            if (_headerBar == null || _headerBar.IsDisposed) return;
            int right = _headerBar.ClientSize.Width - S(12);
            int btnH = S(28);
            int btnY = (_headerBar.Height - btnH) / 2;
            bool showSort = (_activePage == PAGE_CUT);
            bool showReset = (showSort && _cadHomeGrid != null && _cadHomeGrid.EditMode);
            if (_resetOrderBtn != null && showReset)
            {
                int rw = S(76);
                right -= rw;
                _resetOrderBtn.SetBounds(right, btnY, rw, btnH);
                right -= S(6);
            }
            if (_sortToggleBtn != null && showSort)
            {
                int sw = _cadHomeGrid != null && _cadHomeGrid.EditMode ? S(78) : S(60);
                right -= sw;
                _sortToggleBtn.SetBounds(right, btnY, sw, btnH);
                right -= S(10);
            }
            if (_cadStatusPill != null)
            {
                Font f = _cadStatusFont != null ? _cadStatusFont : ThemePalette.CreateFont("small", 8.6f, FontStyle.Bold, null);
                int maxW = Math.Max(S(110), right - (_versionBadge != null ? _versionBadge.Right + S(12) : S(220)));
                Size measured = TextRenderer.MeasureText(_cadStatusText ?? "", f);
                int pillW = Math.Min(maxW, Math.Max(S(126), measured.Width + S(30)));
                int pillH = S(24);
                _cadStatusPill.SetBounds(right - pillW, (_headerBar.Height - pillH) / 2, pillW, pillH);
                _cadStatusPill.Invalidate();
            }
        }

        private void OnVersionBadgePaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiDrawHelper.ConfigureHighQuality(g);
            Rectangle r = new Rectangle(0, 0, Math.Max(1, _versionBadge.Width - 1), Math.Max(1, _versionBadge.Height - 1));
            int rad = Math.Max(4, r.Height / 2);
            UiDrawHelper.FillRoundedRect(g, _pal.HeadBadgeBg, r, rad);
            UiDrawHelper.DrawRoundedRect(g, _pal.BrandBlueBorder, r, rad, 1.0f);
            Font f = _versionFont != null ? _versionFont : ThemePalette.CreateFont("small", 8.0f, FontStyle.Bold, null);
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, VersionInfo.VERSION, f, r, _pal.HeadBadgeFg, flags);
        }

        private void OnCadStatusPillPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            UiDrawHelper.ConfigureHighQuality(g);
            Color fill = _cadConnected ? _pal.SuccessSoft : _pal.SurfaceAlt;
            Color border = _cadConnected ? _pal.SuccessBorder : _pal.Divider;
            Color fg = _cadConnected ? _pal.Success : _pal.Muted;
            Rectangle r = new Rectangle(0, 0, Math.Max(1, _cadStatusPill.Width - 1), Math.Max(1, _cadStatusPill.Height - 1));
            int rad = Math.Max(4, r.Height / 2);
            UiDrawHelper.FillRoundedRect(g, fill, r, rad);
            UiDrawHelper.DrawRoundedRect(g, border, r, rad, 1.0f);
            int dotSz = S(6);
            using (SolidBrush db = new SolidBrush(fg))
            {
                g.FillEllipse(db, S(10), (r.Height - dotSz) / 2, dotSz, dotSz);
            }
            Font f = _cadStatusFont != null ? _cadStatusFont : ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
            Rectangle txtRect = new Rectangle(S(21), 0, Math.Max(4, r.Width - S(28)), r.Height);
            TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, _cadStatusText ?? "", f, txtRect, fg, flags);
        }

        public void SetCadConnected(bool connected, string drawingName)
        {
            _cadConnected = connected;
            if (connected)
            {
                string suffix = string.IsNullOrEmpty(drawingName) ? "已连接" : drawingName;
                _cadStatusText = "AutoCAD · " + suffix;
            }
            else
            {
                _cadStatusText = "AutoCAD 未连接";
            }
            LayoutHeaderRight();
        }

        public void SetTaskRunning(string taskId, int progressPercent, string message)
        {
            _busy = !string.IsNullOrEmpty(taskId);
            _sideRail.Busy = _busy;
            _cadHomeGrid.SetTaskRunning(taskId, progressPercent, message);
            if (_busy)
            {
                SetStatus(string.IsNullOrEmpty(message) ? ("正在执行任务：" + taskId) : message, STATUS_RUNNING);
            }
        }

        public void SetTaskDone(string taskId, bool done)
        {
            _cadHomeGrid.SetTaskDone(taskId, done);
        }

        public void ClearTaskRunning()
        {
            _busy = false;
            _sideRail.Busy = false;
            _cadHomeGrid.ClearRunning();
        }

        public void SetStatus(string message, string role)
        {
            _statusRole = string.IsNullOrEmpty(role) ? STATUS_INFO : role;
            _statusTextLabel.Text = message ?? "";
            ApplyStatusBarColors();
        }

        public void AppendLog(string line)
        {
            EnsureLogViewer();
            _logViewer.AppendLine(line);
        }

        public void SetFaultAdvice(FaultAdvice advice, bool showImmediately)
        {
            if (IsDisposed) return;
            if (IsHandleCreated && InvokeRequired)
            {
                try
                {
                    BeginInvoke(new MethodInvoker(delegate { SetFaultAdvice(advice, showImmediately); }));
                }
                catch (ObjectDisposedException ex)
                {
                    System.Diagnostics.Trace.TraceInformation("SetFaultAdvice skipped disposed form: " + ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    System.Diagnostics.Trace.TraceInformation("SetFaultAdvice skipped invalid handle: " + ex.Message);
                }
                return;
            }
            _lastFaultAdvice = advice;
            _sideRail.AdvisorHasAlert = (advice != null);
            if (showImmediately && advice != null)
            {
                OpenFaultAdvisor();
            }
        }

        public void OpenLogViewer(bool jumpToLastError)
        {
            EnsureLogViewer();
            _logViewer.ShowAndFocus(this, jumpToLastError);
        }

        public void OpenActiveSettings()
        {
            if (_activePage == PAGE_SAMECOLOR)
            {
                OpenSettingsByKey("jdp.hotkey");
            }
            else
            {
                OpenSettings(0);
            }
        }

        public void OpenSettings(int tabIndex)
        {
            EnsureSettingsForm();
            _settingsForm.LoadFromSettings(_settings);
            _settingsForm.SelectPage(tabIndex);
            Win32WindowHelper.PresentSmooth(_settingsForm, this, !_settingsForm.Visible, _pal.IsDark);
        }

        public bool OpenSettingsByKey(string tabKey)
        {
            EnsureSettingsForm();
            _settingsForm.LoadFromSettings(_settings);
            bool ok = _settingsForm.SelectPageByKey(tabKey);
            Win32WindowHelper.PresentSmooth(_settingsForm, this, !_settingsForm.Visible, _pal.IsDark);
            return ok;
        }

        public void OpenFaultAdvisor()
        {
            FaultAdvice advice = _lastFaultAdvice;
            if (advice == null)
            {
                advice = new FaultAdvice();
                advice.Title = "任务故障排查";
                advice.Severity = "info";
                advice.Reason = "当前暂无异常任务记录。任务出现警告或错误时可在此快速定位问题图元。";
            }
            if (_faultAdvisorForm == null || _faultAdvisorForm.IsDisposed)
            {
                _faultAdvisorForm = new FaultAdvisorForm(advice);
                _faultAdvisorForm.LocateHandlesRequested += delegate(object s, LocateHandlesEventArgs e)
                {
                    EventHandler<LocateHandlesEventArgs> h = LocateHandlesRequested;
                    if (h != null) h(this, e);
                };
                _faultAdvisorForm.RetryRequested += delegate
                {
                    FaultAdvice current = (_faultAdvisorForm != null && !_faultAdvisorForm.IsDisposed && _faultAdvisorForm.Advice != null)
                        ? _faultAdvisorForm.Advice
                        : _lastFaultAdvice;
                    if (current == null || string.IsNullOrEmpty(current.TaskName)) return;
                    if (current.TaskName == "jdpaint_samecolor")
                    {
                        EventHandler jh = JdpaintRetryRequested;
                        if (jh != null) jh(this, EventArgs.Empty);
                        return;
                    }
                    if (!string.IsNullOrEmpty(_cadHomeGrid.RunningTaskId)) return;
                    EventHandler<TaskCardActionEventArgs> h = CadTaskRequested;
                    if (h != null) h(this, new TaskCardActionEventArgs(current.TaskName, Rectangle.Empty));
                };
            }
            else
            {
                _faultAdvisorForm.SetAdvice(advice);
            }
            Win32WindowHelper.PresentSmooth(_faultAdvisorForm, this, !_faultAdvisorForm.Visible, _pal.IsDark);
        }

        public Dictionary<string, object> GetCurrentSettingsSnapshot()
        {
            return SettingsForm.CloneSettingsDict(_settings);
        }

        public void ApplySettings(Dictionary<string, object> settings, bool saveToDisk)
        {
            if (settings == null) return;
            bool orderChanged = !AreCardOrdersEqual(_settings, settings);
            _settings = SettingsForm.CloneSettingsDict(settings);
            SyncWindowDockFromSettings();
            string theme = GetSettingStr("ui_theme", ThemePalette.ActiveMode);
            string fontScale = GetSettingStr("ui_font_scale", ThemePalette.ActiveFontScale);
            ThemePalette.SetActiveMode(theme);
            ThemePalette.SetActiveFontScale(fontScale);
            if (orderChanged)
            {
                ApplyCardOrderFromSettings();
            }
            RefreshQuickParamChips();
            if (saveToDisk && _settingsService != null)
            {
                bool ok = _settingsService.Save(_settings);
                if (!ok)
                {
                    SetStatus("参数已应用，但写入磁盘失败。", STATUS_WARNING);
                }
            }
        }

        private static System.Collections.IEnumerable ReadRawCardOrder(Dictionary<string, object> dict)
        {
            object raw;
            if (dict != null && dict.TryGetValue("task_card_order", out raw))
            {
                return raw as System.Collections.IEnumerable;
            }
            return null;
        }

        private static bool AreCardOrdersEqual(Dictionary<string, object> a, Dictionary<string, object> b)
        {
            List<string> oa = SettingsSchema.NormalizeTaskCardOrder(ReadRawCardOrder(a));
            List<string> ob = SettingsSchema.NormalizeTaskCardOrder(ReadRawCardOrder(b));
            if (oa.Count != ob.Count) return false;
            for (int i = 0; i < oa.Count; i++)
            {
                if (oa[i] != ob[i]) return false;
            }
            return true;
        }

        public void RefreshQuickParamChips()
        {
            // 1. bh (卡 1): always 同色匹配 · 8mm (never closed color name)
            _cadHomeGrid.SetChipText("bh", "同色匹配 · 8mm", Color.Empty);

            // 2. inset (卡 2): <dist>mm · <shortColor>
            string insetDist = GetSettingStr("inset_dist", SettingsSchema.INSET_DEFAULT_MM).Trim();
            if (insetDist.Length == 0) insetDist = SettingsSchema.INSET_DEFAULT_MM;
            string insetColor = GetSettingStr("inset_color", "");
            string shortInsetColor = ShortColorLabel(insetColor, "青色");
            _cadHomeGrid.SetChipText("inset", insetDist + "mm · " + shortInsetColor, Color.Empty);

            // 3. cut (卡 3): 切割留量 <over>mm
            string cutOver = GetSettingStr("cut_over_mm", SettingsSchema.CUT_DEFAULT_OVER_MM).Trim();
            if (cutOver.Length == 0) cutOver = SettingsSchema.CUT_DEFAULT_OVER_MM;
            _cadHomeGrid.SetChipText("cut", "切割留量 " + cutOver + "mm", Color.Empty);

            // 4. align (卡 4): 无号补 <prefix> · 保原图 / 无号不补 · 排末尾
            string alPrefix = GetSettingStr("align_auto_label_prefix", SettingsSchema.ALIGN_AUTO_LABEL_DEFAULT_PREFIX).Trim();
            if (alPrefix.Length == 0) alPrefix = SettingsSchema.ALIGN_AUTO_LABEL_DEFAULT_PREFIX;
            string alMode = SettingsSchema.NormalizeAlignUnlabeledMode(
                GetSettingStr("align_unlabeled_mode", SettingsSchema.ALIGN_UNLABELED_MODE_AUTO));
            string alTxt = (alMode == SettingsSchema.ALIGN_UNLABELED_MODE_AUTO)
                ? ("无号补 " + alPrefix + " · 保原图")
                : "无号不补 · 排末尾";
            _cadHomeGrid.SetChipText("align", alTxt, Color.Empty);

            // 5. layout (卡 5): <材质> · ×<数量> · <客户>
            string lMat = SettingsSchema.NormalizeLayoutMetaValue(GetSettingStr("layout_material", ""));
            string lQty = SettingsSchema.NormalizeLayoutMetaValue(GetSettingStr("layout_quantity", ""));
            string lCus = SettingsSchema.NormalizeLayoutMetaValue(GetSettingStr("layout_customer", ""));
            List<string> layoutParts = new List<string>();
            if (lMat.Length > 0) layoutParts.Add(lMat);
            if (lQty.Length > 0) layoutParts.Add("×" + lQty);
            if (lCus.Length > 0) layoutParts.Add(lCus);
            string layoutSummary;
            if (layoutParts.Count == 0)
            {
                layoutSummary = "未设置";
            }
            else if (lMat.Length == 0 && lCus.Length == 0)
            {
                layoutSummary = "未选材质 · ×" + lQty;
            }
            else
            {
                layoutSummary = string.Join(" · ", layoutParts.ToArray());
            }
            _cadHomeGrid.SetChipText("layout", layoutSummary, Color.Empty);

            // 6. dimension (卡 6): 切线分段/长宽直径 · 整数/<N>位小数
            string dimMode = SettingsSchema.NormalizeDimensionMode(
                GetSettingStr("dimension_mode", SettingsSchema.DIMENSION_MODE_CUTLINE));
            string dimModeTxt = (dimMode == SettingsSchema.DIMENSION_MODE_CUTLINE) ? "切线分段" : "长宽直径";
            string dimDec = GetSettingStr("dimension_decimals", "0").Trim();
            if (dimDec.Length == 0) dimDec = "0";
            string dimPrec = (dimDec == "0") ? "整数" : (dimDec + "位小数");
            _cadHomeGrid.SetChipText("dimension", dimModeTxt + " · " + dimPrec, Color.Empty);

            // 7. overlap (卡 7): 同层同色 · 删前确认 / 同层同色 · 免确认
            bool ovConfirm = GetSettingBool("overlap_confirm", true);
            string ovTxt = ovConfirm ? "同层同色 · 删前确认" : "同层同色 · 免确认";
            _cadHomeGrid.SetChipText("overlap", ovTxt, Color.Empty);

            // 8. clean_impurity (卡 8): 隔离后询问/仅变灰锁定 · <hotkey/无热键>
            bool clPromptDel = GetSettingBool("clean_prompt_delete", true);
            string clModeTxt = clPromptDel ? "隔离后询问" : "仅变灰锁定";
            string rawHk = _settings != null && _settings.ContainsKey("clean_impurity_hotkey")
                ? GetSettingStr("clean_impurity_hotkey", "")
                : SettingsSchema.CLEAN_IMPURITY_DEFAULT_HOTKEY;
            string clHk = SettingsSchema.NormalizeCleanImpurityHotkey(rawHk).Trim();
            string clHkTxt = clHk.Length > 0 ? clHk : "无热键";
            _cadHomeGrid.SetChipText("clean_impurity", clModeTxt + " · " + clHkTxt, Color.Empty);
        }

        private static string ShortColorLabel(string fullLabel, string fallback)
        {
            if (string.IsNullOrEmpty(fullLabel)) return fallback;
            int idx = fullLabel.IndexOf('（');
            if (idx > 0) return fullLabel.Substring(0, idx);
            int idx2 = fullLabel.IndexOf('(');
            if (idx2 > 0) return fullLabel.Substring(0, idx2);
            return fullLabel.Length > 4 ? fullLabel.Substring(0, 4) : fullLabel;
        }

        private void ApplyCardOrderFromSettings()
        {
            object raw;
            if (_settings.TryGetValue("task_card_order", out raw) && raw is System.Collections.IEnumerable)
            {
                List<string> list = new List<string>();
                foreach (object item in (System.Collections.IEnumerable)raw)
                {
                    if (item != null) list.Add(Convert.ToString(item, CultureInfo.InvariantCulture));
                }
                _cadHomeGrid.SetCardOrder(list);
            }
            else
            {
                _cadHomeGrid.SetCardOrder(SettingsSchema.DEFAULT_TASK_CARD_ORDER);
            }
        }

        private void EnsureLogViewer()
        {
            if (_logViewer == null || _logViewer.IsDisposed) _logViewer = new LogViewerForm("CAD插件 " + VersionInfo.VERSION);
        }

        private void EnsureSettingsForm()
        {
            if (_settingsForm == null || _settingsForm.IsDisposed)
            {
                _settingsForm = new SettingsForm(_settings);
                _settingsForm.UpdateCleanImpurityHotkeyStatus(_cleanHotkeyStatusText, _cleanHotkeyStatusLevel);
                _settingsForm.SettingsSaved += OnSettingsFormSaved;
                _settingsForm.RestoreImpurityRequested += delegate { EventHandler h = RestoreImpurityRequested; if (h != null) h(this, EventArgs.Empty); };
                _settingsForm.JdpaintRedetectLibraryRequested += delegate { EventHandler h = JdpaintRedetectLibraryRequested; if (h != null) h(this, EventArgs.Empty); };
                _settingsForm.JdpaintChooseLibraryRequested += delegate { EventHandler h = JdpaintChooseLibraryRequested; if (h != null) h(this, EventArgs.Empty); };
                _settingsForm.JdpaintRedetectMethodRequested += delegate { EventHandler h = JdpaintRedetectMethodRequested; if (h != null) h(this, EventArgs.Empty); };
                _settingsForm.JdpaintChooseMethodRequested += delegate { EventHandler h = JdpaintChooseMethodRequested; if (h != null) h(this, EventArgs.Empty); };
            }
        }

        private void OnSideRailPageSelected(object sender, SideRailEventArgs e) { SwitchPage(e.Key); }

        private void OnCadTaskRequested(object sender, TaskCardActionEventArgs e)
        {
            if (_busy) return;
            EventHandler<TaskCardActionEventArgs> handler = CadTaskRequested;
            if (handler != null) handler(this, e);
        }

        private void OnCadCardSettingsRequested(object sender, TaskCardActionEventArgs e)
        {
            if (!OpenSettingsByKey(e.TaskId)) OpenSettings(0);
        }

        private void CloseActiveQuickParamDialog()
        {
            QuickParamDialog dlg = _activeQuickParamDialog;
            _activeQuickParamDialog = null;
            if (dlg != null && !dlg.IsDisposed)
            {
                dlg.Close();
                if (!dlg.IsDisposed) dlg.Dispose();
            }
        }

        private void OnCadQuickParamRequested(object sender, TaskCardActionEventArgs e)
        {
            if (_busy) return;
            if (_activeQuickParamDialog != null && !_activeQuickParamDialog.IsDisposed)
            {
                string openTaskId = _activeQuickParamDialog.TaskId;
                CloseActiveQuickParamDialog();
                if (openTaskId == e.TaskId) { _lastDismissedQuickParamTaskId = null; return; }
            }
            else if (!string.IsNullOrEmpty(_lastDismissedQuickParamTaskId) && _lastDismissedQuickParamTaskId == e.TaskId)
            {
                int elapsed = unchecked(Environment.TickCount - _lastDismissedQuickParamTick);
                _lastDismissedQuickParamTaskId = null;
                if (elapsed >= 0 && elapsed <= 220) return;
            }
            _lastDismissedQuickParamTaskId = null;

            QuickParamDialog dlg = new QuickParamDialog(e.TaskId, _settings, e.ScreenBounds);
            _activeQuickParamDialog = dlg;
            dlg.ParamsSaved += delegate(object s, QuickParamSavedEventArgs saved)
            {
                foreach (KeyValuePair<string, object> kv in saved.UpdatedValues) _settings[kv.Key] = kv.Value;
                if (_settingsService != null) _settingsService.Save(_settings);
                RefreshQuickParamChips();
                SetStatus("已快捷更新参数（任务 " + saved.TaskId + "）", STATUS_SUCCESS);
                EventHandler<SettingsSavedEventArgs> sh = SettingsSaved;
                if (sh != null) sh(this, new SettingsSavedEventArgs(_settings, false));
            };
            dlg.FormClosed += delegate
            {
                if (dlg.DismissedByDeactivate)
                {
                    _lastDismissedQuickParamTaskId = dlg.TaskId;
                    _lastDismissedQuickParamTick = Environment.TickCount;
                }
                if (_activeQuickParamDialog == dlg) _activeQuickParamDialog = null;
                if (!dlg.IsDisposed) dlg.Dispose();
            };
            dlg.Show(this);
        }

        private void OnCadOrderChanged(object sender, TaskOrderChangedEventArgs e)
        {
            _settings["task_card_order"] = new List<string>(e.Order);
            if (_settingsService != null)
            {
                _settingsService.Save(_settings);
            }
            SetStatus("已更新任务卡排列顺序", STATUS_SUCCESS);
        }

        private void OnSettingsFormSaved(object sender, SettingsSavedEventArgs e)
        {
            ApplySettings(e.Settings, true);
            SetStatus(e.Closed ? "参数设置已保存生效" : "已自动保存参数设置", STATUS_SUCCESS);
            EventHandler<SettingsSavedEventArgs> handler = SettingsSaved;
            if (handler != null) handler(this, e);
        }

        private void RaiseCancelRequested()
        {
            EventHandler handler = CancelRequested;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void OnMainKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.Tab)
            {
                e.SuppressKeyPress = true;
                SwitchPage(_activePage == PAGE_CUT ? PAGE_SAMECOLOR : PAGE_CUT);
                return;
            }
            if (e.Control && e.KeyCode == Keys.Oemcomma)
            {
                e.SuppressKeyPress = true;
                OpenActiveSettings();
                return;
            }
            if (e.KeyCode == Keys.Escape && _busy)
            {
                e.SuppressKeyPress = true;
                RaiseCancelRequested();
                return;
            }
            if (!e.Control && !e.Alt && !e.Shift && _activePage == PAGE_CUT && !_busy)
            {
                int digit = -1;
                if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D8)
                {
                    digit = (int)(e.KeyCode - Keys.D0);
                }
                else if (e.KeyCode >= Keys.NumPad1 && e.KeyCode <= Keys.NumPad8)
                {
                    digit = (int)(e.KeyCode - Keys.NumPad0);
                }
                if (digit >= 1 && digit <= 8)
                {
                    e.SuppressKeyPress = true;
                    _cadHomeGrid.TriggerByDigit(digit);
                }
            }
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

                    _headerBar.BackColor = _pal.HeadBg;
                    _logoBox.BackColor = _pal.HeadBg;
                    _logoBox.Invalidate();
                    _titleLabel.ForeColor = _pal.HeadFg;
                    _versionBadge.BackColor = _pal.HeadBg;
                    _versionBadge.Invalidate();
                    _cadStatusPill.BackColor = _pal.HeadBg;
                    _cadStatusPill.Invalidate();
                    _headerDivider.BackColor = _pal.Divider;

                    StyleHeaderButtons(fontChanged);

                    _mainShell.BackColor = _pal.Bg;
                    _pageStackHost.BackColor = _pal.Bg;
                    _jdpaintHostPanel.BackColor = _pal.Bg;
                    _jdpaintPlaceholderLabel.ForeColor = _pal.Muted;

                    _statusDivider.BackColor = _pal.StatusBorder;
                    _statusStrip.BackColor = _pal.StatusBg;
                    _statusLogHintLabel.ForeColor = _pal.Accent;

                    if (fontChanged)
                    {
                        _titleLabel.Font = ThemePalette.CreateFont("header_title", 12.0f, FontStyle.Bold, null);
                        _versionFont = ThemePalette.CreateFont("small", 8.0f, FontStyle.Bold, null);
                        _cadStatusFont = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
                        _jdpaintPlaceholderLabel.Font = ThemePalette.CreateFont("body", 10.0f, FontStyle.Regular, null);
                        _statusTextLabel.Font = ThemePalette.CreateFont("small", 8.8f, FontStyle.Regular, null);
                        _statusLogHintLabel.Font = ThemePalette.CreateFont("small", 8.5f, FontStyle.Bold, null);
                        LayoutHeaderRight();
                    }
                    ApplyStatusBarColors();

                    _sideRail.ApplyTheme(_pal);
                    if (_activePage == PAGE_CUT)
                    {
                        _cadHomeGrid.ApplyTheme(_pal);
                        _cadThemeDirty = false;
                        _jdpaintThemeDirty = true;
                    }
                    else
                    {
                        ApplyJdpaintControlTheme(_pal);
                        _jdpaintThemeDirty = false;
                        _cadThemeDirty = true;
                    }

                    Win32WindowHelper.ApplyTitleBarTheme(this, _pal.IsDark);
                }
                finally
                {
                    ResumeLayout(false);
                }
            }
        }

        private void StyleHeaderButtons(bool updateFonts)
        {
            bool edit = _cadHomeGrid.EditMode;
            _sortToggleBtn.Variant = edit ? UiButtonVariant.Primary : UiButtonVariant.Secondary;
            _sortToggleBtn.ApplyTheme(_pal);

            _resetOrderBtn.Variant = UiButtonVariant.Secondary;
            _resetOrderBtn.ApplyTheme(_pal);

            if (updateFonts)
            {
                _sortToggleBtn.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Bold, null);
                _resetOrderBtn.Font = ThemePalette.CreateFont("small", 8.6f, FontStyle.Regular, null);
            }
        }

        private void ApplyStatusBarColors()
        {
            Color accent;
            if (_statusRole == STATUS_SUCCESS) accent = _pal.Success;
            else if (_statusRole == STATUS_WARNING) accent = _pal.Warning;
            else if (_statusRole == STATUS_DANGER) accent = _pal.Danger;
            else if (_statusRole == STATUS_RUNNING) accent = _pal.RunningBorder;
            else accent = _pal.Muted;

            _statusAccentBar.BackColor = accent;
            _statusDotLabel.ForeColor = accent;
            _statusTextLabel.ForeColor = (_statusRole == STATUS_INFO) ? _pal.StatusFg : accent;
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(ThemePalette.Current); });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate
            {
                ApplyAdaptiveMinSize(true);
                ApplyTheme(_pal);
            });
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyAdaptiveMinSize(false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            CloseActiveQuickParamDialog();
            if (_logViewer != null && !_logViewer.IsDisposed)
            {
                _logViewer.AllowRealClose();
                _logViewer.Close();
            }
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.AllowRealClose();
                _settingsForm.Close();
            }
            if (_faultAdvisorForm != null && !_faultAdvisorForm.IsDisposed)
            {
                _faultAdvisorForm.Close();
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DetachDockAndFocusEvents();
                CloseActiveQuickParamDialog();
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
            }
            base.Dispose(disposing);
        }
    }
}
