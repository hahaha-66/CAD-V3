using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using PureCS.App;
using PureCS.Contracts;

namespace PureCS.Ui
{
    /// <summary>
    /// Minimal near-sighted-friendly narrow-bar main window shell.
    /// 3-segment layout:
    /// - Header bar: connection dot + bold title | dock [左|中|右] + theme [深/浅]
    /// - Dual primary tab bar: [轮廓切割] | [精雕刀路]
    /// - Workspace stack: CadHomeGrid (1-8 strips + inline editors) / JdpaintHomePanel
    /// - Single unified bottom bar: idle [设置][日志][排错] + status; running progress + [取消 (Esc)]
    /// Zero AutoCAD / Infra.Cad / Jdpaint dependencies. Compatible with C# 2.0 / .NET 2.0.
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
        private readonly string _displayTitle = VersionInfo.FormatDisplayTitle(Application.ExecutablePath);
        private Dictionary<string, object> _settings;
        private ThemePalette _pal;
        private string _activePage = PAGE_CUT;
        private string _statusRole = STATUS_INFO;
        private string _statusFullText = "就绪 · 按1~8";
        private bool _cadConnected = false;
        private string _cadStatusText = "AutoCAD 未连接";
        private bool _busy = false;
        private FaultAdvice _lastFaultAdvice = null;
        private float _dpiScale = 1.0f;
        private ToolTip _toolTip;

        private int S(int px) { return Win32WindowHelper.ScalePx(px, _dpiScale); }

        // Top header bar
        private Panel _headerBar;
        private Panel _connDotPanel;
        private Label _titleLabel;
        private Panel _connPillPanel;
        private Panel _dockSlot;
        private RoundedButton _dockLeftBtn;
        private RoundedButton _dockCenterBtn;
        private RoundedButton _dockRightBtn;
        private RoundedButton _themeToggleBtn;
        private Panel _headerDivider;

        // Primary dual tab bar
        private Panel _tabBar;
        private Panel _tabSlot;
        private RoundedButton _tabCutBtn;
        private RoundedButton _tabJdpaintBtn;
        private Panel _tabDivider;

        // Workspace
        private Panel _pageStackHost;
        private CadHomeGrid _cadHomeGrid;
        private Panel _jdpaintHostPanel;
        private Label _jdpaintPlaceholderLabel;

        // Unified bottom bar (idle + running)
        private Panel _bottomDivider;
        private Panel _bottomBar;
        private RoundedButton _settingsBtn;
        private RoundedButton _logBtn;
        private RoundedButton _advisorBtn;
        private Label _bottomStatusLabel;
        private RoundedButton _cancelBtn;

        // Secondary large windows (centered on screen work area)
        private LogViewerForm _logViewer;
        private SettingsForm _settingsForm;
        private FaultAdvisorForm _faultAdvisorForm;
        private string _cleanHotkeyStatusText = "● 未初始化";
        private string _cleanHotkeyStatusLevel = "muted";
        private bool _cadThemeDirty = false;
        private bool _jdpaintThemeDirty = false;
        private string _lastAppliedFontScale = null;
        private Control _jdpaintHomeControl = null;
        private Timer _themeSaveTimer;
        private bool _themeSavePending;
        private int _themeSaveVersion;
        private readonly object _themeSaveLock = new object();
        private bool _isWindowsShutDown;

        public event EventHandler ShuttingDown;

        public event EventHandler<TaskCardActionEventArgs> CadTaskRequested;
        public event EventHandler JdpaintRetryRequested;
        public event EventHandler CancelRequested;
        public event EventHandler<LocateHandlesEventArgs> LocateHandlesRequested;
        public event EventHandler<SettingsSavedEventArgs> SettingsSaved;
        public event EventHandler RestoreImpurityRequested;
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

            string savedTheme = GetSettingStr("ui_theme", ThemePalette.MODE_LIGHT);
            string savedFont = GetSettingStr("ui_font_scale", ThemePalette.DEFAULT_FONT_SCALE);
            ThemePalette.SetActiveMode(savedTheme);
            ThemePalette.SetActiveFontScale(savedFont);
            _pal = ThemePalette.Current;
            _dpiScale = Win32WindowHelper.GetSystemDpiScale();
            _toolTip = new ToolTip();
            _toolTip.InitialDelay = 380;
            _toolTip.ReshowDelay = 160;

            Text = _displayTitle;
            AppIconHelper.Apply(this);
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            ShowInTaskbar = true;
            ApplyAdaptiveSize(true, false);
            Win32WindowHelper.EnableDoubleBuffer(this);

            BuildLayout();
            InitDockAndFocus();
            _cadHomeGrid.SyncInlineEditorSettings(_settings);
            ApplyCardOrderFromSettings();
            RefreshQuickParamChips();
            UpdateDockButtonVisuals();

            string lastPage = GetSettingStr("last_page", PAGE_CUT);
            SwitchPage(lastPage == PAGE_SAMECOLOR ? PAGE_SAMECOLOR : PAGE_CUT);
            ApplyTheme(_pal);

            KeyDown += OnMainKeyDown;
            ThemePalette.ThemeChanged += OnGlobalThemeChanged;
            ThemePalette.FontScaleChanged += OnGlobalFontScaleChanged;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                if (Environment.OSVersion.Platform == PlatformID.Win32NT &&
                    Environment.OSVersion.Version.Major >= 6)
                {
                    cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
                }
                return cp;
            }
        }

        public string ActivePage { get { return _activePage; } }
        public CadHomeGrid CadGrid { get { return _cadHomeGrid; } }
        public Panel JdpaintHostPanel { get { return _jdpaintHostPanel; } }
        public SideRail Rail { get { return null; } }
        public SettingsForm SettingsWindow { get { return _settingsForm; } }
        public LogViewerForm LogWindow { get { return _logViewer; } }
        public bool IsBusy { get { return _busy; } }
        public bool IsSettingsDialogOpen { get { return _settingsForm != null && !_settingsForm.IsDisposed && _settingsForm.Visible; } }
        public bool IsWindowsShutDown { get { return _isWindowsShutDown; } }

        public void UpdateCleanImpurityHotkeyStatus(string statusText, string statusLevel)
        {
            _cleanHotkeyStatusText = string.IsNullOrEmpty(statusText) ? "● 未初始化" : statusText;
            _cleanHotkeyStatusLevel = string.IsNullOrEmpty(statusLevel) ? "muted" : statusLevel;
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.UpdateCleanImpurityHotkeyStatus(_cleanHotkeyStatusText, _cleanHotkeyStatusLevel);
            }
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

        private static int GetTierPx(int stdPx, int largePx, int xlargePx)
        {
            string s = ThemePalette.ActiveFontScale;
            if (s == ThemePalette.FONT_SCALE_XLARGE) return xlargePx;
            if (s == ThemePalette.FONT_SCALE_STANDARD) return stdPx;
            return largePx;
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

        private void ApplyAdaptiveSize(bool applyDefaultSize, bool reposition)
        {
            if (IsDisposed) return;
            int defW = GetTierPx(300, 326, 360);
            int defH = GetTierPx(570, 612, 656);
            int minW = GetTierPx(284, 310, 340);
            int minH = GetTierPx(490, 520, 550);

            Rectangle wa = Win32WindowHelper.GetWorkArea(this);
            int margin = S(8);
            int maxW = Math.Max(260, wa.Width - margin * 2);
            int maxH = Math.Max(360, wa.Height - margin * 2);

            int fitMinW = Math.Min(S(minW), maxW);
            int fitMinH = Math.Min(S(minH), maxH);
            if (MinimumSize.Width != fitMinW || MinimumSize.Height != fitMinH)
            {
                MinimumSize = new Size(fitMinW, fitMinH);
            }

            if (WindowState == FormWindowState.Normal)
            {
                if (applyDefaultSize)
                {
                    int w = Math.Min(Math.Max(S(defW), fitMinW), maxW);
                    int h = Math.Min(Math.Max(S(defH), fitMinH), maxH);
                    Size = new Size(w, h);
                }
                else
                {
                    int w = Math.Min(Math.Max(Width, fitMinW), maxW);
                    int h = Math.Min(Math.Max(Height, fitMinH), maxH);
                    if (w != Width || h != Height) Size = new Size(w, h);
                }
            }

            if (reposition && WindowState == FormWindowState.Normal && !_isUiSmoke)
            {
                RepositionToDock();
            }
        }

        private void BuildLayout()
        {
            // 1. Header bar: connection dot + bold title | dock [左|中|右] + theme [深/浅]
            _headerBar = new Panel();
            _headerBar.Dock = DockStyle.Top;
            _headerBar.Height = S(GetTierPx(40, 44, 48));
            _headerBar.Resize += delegate { LayoutHeaderBar(); };
            Win32WindowHelper.EnableDoubleBuffer(_headerBar);

            _connDotPanel = new Panel();
            _connDotPanel.Paint += OnConnDotPaint;
            Win32WindowHelper.EnableDoubleBuffer(_connDotPanel);

            _titleLabel = new Label();
            _titleLabel.Text = "CAD插件";
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _titleLabel.AutoEllipsis = true;

            _connPillPanel = new Panel();
            _connPillPanel.Paint += OnConnPillPaint;
            Win32WindowHelper.EnableDoubleBuffer(_connPillPanel);

            _dockSlot = new Panel();
            _dockSlot.Paint += OnSegSlotPaint;
            Win32WindowHelper.EnableDoubleBuffer(_dockSlot);

            _dockLeftBtn = MakeCompactBtn("左", delegate { ApplyWindowDock("left", true); });
            _dockCenterBtn = MakeCompactBtn("中", delegate { ApplyWindowDock("center", true); });
            _dockRightBtn = MakeCompactBtn("右", delegate { ApplyWindowDock("right", true); });
            _dockLeftBtn.CornerRadius = S(5);
            _dockCenterBtn.CornerRadius = S(5);
            _dockRightBtn.CornerRadius = S(5);
            _dockSlot.Controls.AddRange(new Control[] {
                _dockLeftBtn, _dockCenterBtn, _dockRightBtn
            });

            _themeToggleBtn = MakeCompactBtn(_pal.IsDark ? "浅" : "深", delegate { ToggleThemeAndSave(); });

            _toolTip.SetToolTip(_dockLeftBtn, "贴靠屏幕/CAD 左侧");
            _toolTip.SetToolTip(_dockCenterBtn, "居中停靠");
            _toolTip.SetToolTip(_dockRightBtn, "贴靠屏幕/CAD 右侧");
            _toolTip.SetToolTip(_themeToggleBtn, "切换浅色/深色主题");
            _toolTip.SetToolTip(_connDotPanel, _cadStatusText);
            _toolTip.SetToolTip(_titleLabel, _displayTitle + " · " + _cadStatusText);
            _toolTip.SetToolTip(_connPillPanel, _cadStatusText);

            _headerBar.Controls.AddRange(new Control[] {
                _connDotPanel, _titleLabel, _connPillPanel, _dockSlot, _themeToggleBtn
            });

            _headerDivider = new Panel();
            _headerDivider.Dock = DockStyle.Top;
            _headerDivider.Height = 1;
            _headerDivider.Visible = false;

            // 2. Primary dual tab bar: [轮廓切割] | [精雕刀路]
            _tabBar = new Panel();
            _tabBar.Dock = DockStyle.Top;
            _tabBar.Height = S(GetTierPx(40, 44, 48));
            _tabBar.Resize += delegate { LayoutTabBar(); };
            Win32WindowHelper.EnableDoubleBuffer(_tabBar);

            _tabSlot = new Panel();
            _tabSlot.Paint += OnSegSlotPaint;
            Win32WindowHelper.EnableDoubleBuffer(_tabSlot);

            _tabCutBtn = new RoundedButton();
            _tabCutBtn.Text = "轮廓切割";
            _tabCutBtn.IconName = "cut";
            _tabCutBtn.CornerRadius = S(6);
            _tabCutBtn.Click += delegate { SwitchPage(PAGE_CUT); };

            _tabJdpaintBtn = new RoundedButton();
            _tabJdpaintBtn.Text = "精雕刀路";
            _tabJdpaintBtn.IconName = "samecolor";
            _tabJdpaintBtn.CornerRadius = S(6);
            _tabJdpaintBtn.Click += delegate { SwitchPage(PAGE_SAMECOLOR); };

            _tabSlot.Controls.Add(_tabCutBtn);
            _tabSlot.Controls.Add(_tabJdpaintBtn);
            _tabBar.Controls.Add(_tabSlot);

            _tabDivider = new Panel();
            _tabDivider.Dock = DockStyle.Top;
            _tabDivider.Height = 1;
            _tabDivider.Visible = false;

            // 3. Single unified bottom bar
            _bottomBar = new Panel();
            _bottomBar.Dock = DockStyle.Bottom;
            _bottomBar.Height = S(GetTierPx(40, 44, 48));
            _bottomBar.Resize += delegate { LayoutBottomBar(); };
            Win32WindowHelper.EnableDoubleBuffer(_bottomBar);

            _settingsBtn = MakeCompactBtn("设置", delegate { OpenSettingsByKey("general.pick"); });
            _settingsBtn.IconName = "settings";
            _logBtn = MakeCompactBtn("日志", delegate { OpenLogViewer(false); });
            _logBtn.IconName = "log";
            _advisorBtn = MakeCompactBtn("排错", delegate { OpenFaultAdvisor(); });
            _advisorBtn.IconName = "advisor";

            _cancelBtn = new RoundedButton();
            _cancelBtn.Text = "取消 (Esc)";
            _cancelBtn.Variant = UiButtonVariant.Danger;
            _cancelBtn.CornerRadius = S(6);
            _cancelBtn.Visible = false;
            _cancelBtn.Click += delegate { RaiseCancelRequested(); };

            _bottomStatusLabel = new Label();
            _bottomStatusLabel.Text = _statusFullText;
            _bottomStatusLabel.TextAlign = ContentAlignment.MiddleRight;
            _bottomStatusLabel.AutoEllipsis = true;
            _bottomStatusLabel.Cursor = Cursors.Hand;
            _bottomStatusLabel.Click += delegate { OpenLogViewer(false); };
            _toolTip.SetToolTip(_bottomStatusLabel, _statusFullText + "（点击查看运行日志）");

            _bottomBar.Controls.AddRange(new Control[] {
                _settingsBtn, _logBtn, _advisorBtn, _bottomStatusLabel, _cancelBtn
            });

            _bottomDivider = new Panel();
            _bottomDivider.Dock = DockStyle.Bottom;
            _bottomDivider.Height = 1;

            // 4. Middle workspace stack
            _pageStackHost = new Panel();
            _pageStackHost.Dock = DockStyle.Fill;
            Win32WindowHelper.EnableDoubleBuffer(_pageStackHost);

            _cadHomeGrid = new CadHomeGrid();
            _cadHomeGrid.Dock = DockStyle.Fill;
            _cadHomeGrid.TaskRequested += OnCadTaskRequested;
            _cadHomeGrid.SettingsRequested += OnCadCardSettingsRequested;
            _cadHomeGrid.InlineParamsSaved += OnCadInlineParamsSaved;
            _cadHomeGrid.CancelRequested += delegate { RaiseCancelRequested(); };

            _jdpaintHostPanel = new Panel();
            _jdpaintHostPanel.Dock = DockStyle.Fill;
            _jdpaintHostPanel.Visible = false;
            Win32WindowHelper.EnableDoubleBuffer(_jdpaintHostPanel);

            _jdpaintPlaceholderLabel = new Label();
            _jdpaintPlaceholderLabel.Dock = DockStyle.Fill;
            _jdpaintPlaceholderLabel.TextAlign = ContentAlignment.MiddleCenter;
            _jdpaintPlaceholderLabel.Text = "精雕 5.21 同色刀路工作区";
            _jdpaintHostPanel.Controls.Add(_jdpaintPlaceholderLabel);

            _pageStackHost.Controls.Add(_cadHomeGrid);
            _pageStackHost.Controls.Add(_jdpaintHostPanel);

            Controls.Add(_pageStackHost);
            Controls.Add(_bottomDivider);
            Controls.Add(_bottomBar);
            Controls.Add(_tabDivider);
            Controls.Add(_tabBar);
            Controls.Add(_headerDivider);
            Controls.Add(_headerBar);

            LayoutHeaderBar();
            LayoutTabBar();
            LayoutBottomBar();
        }

        private RoundedButton MakeCompactBtn(string text, EventHandler onClick)
        {
            RoundedButton btn = new RoundedButton();
            btn.Text = text;
            btn.Variant = UiButtonVariant.Secondary;
            btn.CornerRadius = S(6);
            btn.Click += onClick;
            return btn;
        }

        private void ToggleThemeAndSave()
        {
            ThemePalette next = ThemePalette.ToggleMode();
            _settings["ui_theme"] = next.Mode;
            if (_settingsService == null) return;

            System.Threading.Interlocked.Increment(ref _themeSaveVersion);
            _themeSavePending = true;
            if (_themeSaveTimer == null)
            {
                _themeSaveTimer = new Timer();
                _themeSaveTimer.Interval = 350;
                _themeSaveTimer.Tick += OnThemeSaveTimerTick;
            }
            _themeSaveTimer.Stop();
            _themeSaveTimer.Start();
        }

        private void OnThemeSaveTimerTick(object sender, EventArgs e)
        {
            if (_themeSaveTimer != null)
            {
                _themeSaveTimer.Stop();
            }
            if (!_themeSavePending) return;
            _themeSavePending = false;
            if (_settingsService == null) return;

            int version = System.Threading.Interlocked.CompareExchange(ref _themeSaveVersion, 0, 0);
            Dictionary<string, object> snapshot = SettingsForm.CloneSettingsDict(_settings);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                SaveThemeSnapshotBackground(snapshot, version);
            });
        }

        private void SaveThemeSnapshotBackground(Dictionary<string, object> snapshot, int version)
        {
            bool ok = true;
            Exception saveEx = null;
            lock (_themeSaveLock)
            {
                if (version != System.Threading.Interlocked.CompareExchange(ref _themeSaveVersion, 0, 0)) return;
                try
                {
                    if (_settingsService != null)
                    {
                        ok = _settingsService.Save(snapshot);
                        if (!ok)
                        {
                            saveEx = _settingsService.LastSaveError;
                        }
                    }
                }
                catch (Exception ex)
                {
                    ok = false;
                    saveEx = ex;
                }
            }
            if (!ok)
            {
                string detail = saveEx != null ? saveEx.Message : "unknown error";
                System.Diagnostics.Trace.TraceWarning("Theme background save failed: " + detail);
                Win32WindowHelper.PostUiSafe(this, delegate
                {
                    SetStatus("主题已切换，但保存失败。", STATUS_WARNING);
                });
            }
        }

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
            IThemeAwareControl themeAware = _jdpaintHomeControl as IThemeAwareControl;
            if (themeAware != null)
            {
                themeAware.ApplyTheme(pal);
            }
        }

        private string GetIdleStatusText()
        {
            return (_activePage == PAGE_SAMECOLOR) ? "就绪 · Alt+左键" : "就绪 · 按1~8";
        }

        public void SwitchPage(string pageKey)
        {
            string norm = (pageKey == PAGE_SAMECOLOR) ? PAGE_SAMECOLOR : PAGE_CUT;
            if (_busy && norm != _activePage) return;
            _activePage = norm;
            _cadHomeGrid.Visible = (norm == PAGE_CUT);
            _jdpaintHostPanel.Visible = (norm == PAGE_SAMECOLOR);
            _settings["last_page"] = norm;
            UpdateTabVisuals();
            if (!_busy)
            {
                SetStatus(GetIdleStatusText(), STATUS_INFO);
            }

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
            _toolTip.SetToolTip(_connDotPanel, _cadStatusText);
            _toolTip.SetToolTip(_titleLabel, _displayTitle + " · " + _cadStatusText);
            _toolTip.SetToolTip(_connPillPanel, _cadStatusText);
            _connDotPanel.Invalidate();
            _connPillPanel.Invalidate();
            LayoutHeaderBar();
        }

        public void SetTaskRunning(string taskId, int progressPercent, string message)
        {
            _busy = !string.IsNullOrEmpty(taskId);
            _cadHomeGrid.SetTaskRunning(taskId, progressPercent, message);
            LayoutBottomBar();
            if (_busy)
            {
                SetStatus(string.IsNullOrEmpty(message) ? ("执行中：" + taskId) : message, STATUS_RUNNING);
            }
        }

        public void SetTaskDone(string taskId, bool done)
        {
            _cadHomeGrid.SetTaskDone(taskId, done);
        }

        public void ClearTaskRunning()
        {
            _busy = false;
            _cadHomeGrid.ClearRunning();
            LayoutBottomBar();
            SetStatus(GetIdleStatusText(), STATUS_INFO);
        }

        public void SetStatus(string message, string role)
        {
            _statusRole = string.IsNullOrEmpty(role) ? STATUS_INFO : role;
            _statusFullText = message ?? "";
            _bottomStatusLabel.Text = _statusFullText;
            _toolTip.SetToolTip(_bottomStatusLabel, _statusFullText + "（点击查看运行日志）");
            ApplyStatusColors();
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
            _advisorBtn.Variant = (advice != null) ? UiButtonVariant.Soft : UiButtonVariant.Secondary;
            _advisorBtn.ApplyTheme(_pal);
            if (showImmediately && advice != null)
            {
                OpenFaultAdvisor();
            }
        }

        public void OpenLogViewer(bool jumpToLastError)
        {
            EnsureLogViewer();
            _logViewer.ShowAndFocus(null, jumpToLastError);
        }

        public void OpenActiveSettings()
        {
            if (_activePage == PAGE_SAMECOLOR) OpenSettingsByKey("jdp.hotkey");
            else OpenSettingsByKey("general.pick");
        }

        public void OpenSettings(int tabIndex)
        {
            EnsureSettingsForm();
            _settingsForm.LoadFromSettings(_settings);
            _settingsForm.SelectPage(tabIndex);
            Win32WindowHelper.PresentSmooth(_settingsForm, null, !_settingsForm.Visible, _pal.IsDark);
        }

        public bool OpenSettingsByKey(string tabKey)
        {
            EnsureSettingsForm();
            _settingsForm.LoadFromSettings(_settings);
            bool ok = _settingsForm.SelectPageByKey(tabKey);
            Win32WindowHelper.PresentSmooth(_settingsForm, null, !_settingsForm.Visible, _pal.IsDark);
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
            Win32WindowHelper.PresentSmooth(_faultAdvisorForm, null, !_faultAdvisorForm.Visible, _pal.IsDark);
        }

        public Dictionary<string, object> GetCurrentSettingsSnapshot()
        {
            return SettingsForm.CloneSettingsDict(_settings);
        }

        public void ApplySettings(Dictionary<string, object> settings, bool saveToDisk)
        {
            if (settings == null) return;
            _settings = SettingsForm.CloneSettingsDict(settings);
            SyncWindowDockFromSettings();
            UpdateDockButtonVisuals();
            string theme = GetSettingStr("ui_theme", ThemePalette.ActiveMode);
            string fontScale = GetSettingStr("ui_font_scale", ThemePalette.ActiveFontScale);
            ThemePalette.SetActiveMode(theme);
            ThemePalette.SetActiveFontScale(fontScale);
            ApplyCardOrderFromSettings();
            _cadHomeGrid.SyncInlineEditorSettings(_settings);
            RefreshQuickParamChips();
            if (saveToDisk && _settingsService != null && !_settingsService.Save(_settings))
            {
                SetStatus("参数已应用，但写入磁盘失败。", STATUS_WARNING);
            }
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
            _cadHomeGrid.SetCardOrder(SettingsSchema.DEFAULT_TASK_CARD_ORDER);
        }

        private void EnsureLogViewer()
        {
            if (_logViewer == null || _logViewer.IsDisposed)
            {
                _logViewer = new LogViewerForm(_displayTitle);
            }
        }

        private void EnsureSettingsForm()
        {
            if (_settingsForm == null || _settingsForm.IsDisposed)
            {
                _settingsForm = new SettingsForm(_settings);
                _settingsForm.UpdateCleanImpurityHotkeyStatus(_cleanHotkeyStatusText, _cleanHotkeyStatusLevel);
                _settingsForm.SettingsSaved += OnSettingsFormSaved;
                _settingsForm.RestoreImpurityRequested += delegate { EventHandler h = RestoreImpurityRequested; if (h != null) h(this, EventArgs.Empty); };
                _settingsForm.JdpaintRedetectMethodRequested += delegate { EventHandler h = JdpaintRedetectMethodRequested; if (h != null) h(this, EventArgs.Empty); };
                _settingsForm.JdpaintChooseMethodRequested += delegate { EventHandler h = JdpaintChooseMethodRequested; if (h != null) h(this, EventArgs.Empty); };
            }
        }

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

        private void OnCadInlineParamsSaved(object sender, InlineParamsSavedEventArgs e)
        {
            if (e == null || e.UpdatedValues == null) return;
            foreach (KeyValuePair<string, object> kv in e.UpdatedValues)
            {
                _settings[kv.Key] = kv.Value;
            }
            if (_settingsService != null && !_settingsService.Save(_settings))
            {
                SetStatus("参数已更新，但保存失败。", STATUS_WARNING);
            }
            else
            {
                SetStatus("已保存参数", STATUS_SUCCESS);
            }
            RefreshQuickParamChips();
            EventHandler<SettingsSavedEventArgs> sh = SettingsSaved;
            if (sh != null) sh(this, new SettingsSavedEventArgs(_settings, false));
        }

        private void OnSettingsFormSaved(object sender, SettingsSavedEventArgs e)
        {
            ApplySettings(e.Settings, true);
            SetStatus(e.Closed ? "参数已保存生效" : "已自动保存参数", STATUS_SUCCESS);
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
            // Don't hijack digit keys while typing inside inline editor TextBox/ComboBox
            if (ActiveControl is TextBox || ActiveControl is ComboBox) return;
            if (!e.Control && !e.Alt && !e.Shift && _activePage == PAGE_CUT && !_busy)
            {
                int digit = -1;
                if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D8) digit = (int)(e.KeyCode - Keys.D0);
                else if (e.KeyCode >= Keys.NumPad1 && e.KeyCode <= Keys.NumPad8) digit = (int)(e.KeyCode - Keys.NumPad0);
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
                    _connDotPanel.BackColor = _pal.HeadBg;
                    _connDotPanel.Invalidate();
                    _titleLabel.BackColor = _pal.HeadBg;
                    _titleLabel.ForeColor = _pal.HeadFg;
                    _connPillPanel.BackColor = _pal.HeadBg;
                    _connPillPanel.Invalidate();
                    _headerDivider.BackColor = _pal.Divider;
                    _headerDivider.Visible = true;

                    _dockSlot.BackColor = _pal.SegBg;
                    _dockSlot.Invalidate();
                    _themeToggleBtn.Text = _pal.IsDark ? "浅" : "深";
                    _themeToggleBtn.ApplyTheme(_pal);
                    UpdateDockButtonVisuals();

                    _tabBar.BackColor = _pal.HeadBg;
                    _tabSlot.BackColor = _pal.SegBg;
                    _tabSlot.Invalidate();
                    _tabDivider.Visible = false;
                    UpdateTabVisuals();

                    _pageStackHost.BackColor = _pal.Bg;
                    _jdpaintHostPanel.BackColor = _pal.Bg;
                    _jdpaintPlaceholderLabel.ForeColor = _pal.Muted;

                    _bottomDivider.BackColor = _pal.Divider;
                    _bottomBar.BackColor = _pal.RailBg;
                    _bottomStatusLabel.BackColor = _pal.RailBg;
                    _settingsBtn.ApplyTheme(_pal);
                    _logBtn.ApplyTheme(_pal);
                    _advisorBtn.Variant = (_lastFaultAdvice != null) ? UiButtonVariant.Soft : UiButtonVariant.Secondary;
                    _advisorBtn.ApplyTheme(_pal);
                    _cancelBtn.ApplyTheme(_pal);

                    if (fontChanged)
                    {
                        Font titleFont = ThemePalette.CreateFont("header_title", FontStyle.Bold);
                        Font smallBold = ThemePalette.CreateFont("small", FontStyle.Bold);
                        Font tabFont = ThemePalette.CreateFont("header_seg", FontStyle.Bold);
                        Font statusFont = ThemePalette.CreateFont("small", FontStyle.Regular);

                        _titleLabel.Font = titleFont;
                        _dockLeftBtn.Font = smallBold;
                        _dockCenterBtn.Font = smallBold;
                        _dockRightBtn.Font = smallBold;
                        _themeToggleBtn.Font = smallBold;
                        _tabCutBtn.Font = tabFont;
                        _tabJdpaintBtn.Font = tabFont;
                        _settingsBtn.Font = smallBold;
                        _logBtn.Font = smallBold;
                        _advisorBtn.Font = smallBold;
                        _cancelBtn.Font = smallBold;
                        _bottomStatusLabel.Font = statusFont;
                        _jdpaintPlaceholderLabel.Font = ThemePalette.CreateFont("body", FontStyle.Regular);

                        LayoutHeaderBar();
                        LayoutTabBar();
                        LayoutBottomBar();
                    }

                    if (!_busy && _statusRole == STATUS_INFO && (_statusFullText == "就绪 · 按1~8" || _statusFullText == "就绪 · Alt+左键"))
                    {
                        SetStatus(GetIdleStatusText(), STATUS_INFO);
                    }
                    ApplyStatusColors();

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
                }
                finally
                {
                    if (fontChanged)
                    {
                        ResumeLayout(true);
                        PerformLayout();
                    }
                    else
                    {
                        ResumeLayout(false);
                    }
                }
            }

            Win32WindowHelper.ApplyTitleBarTheme(this, _pal.IsDark);
        }

        private void ApplyStatusColors()
        {
            if (_statusRole == STATUS_SUCCESS) _bottomStatusLabel.ForeColor = _pal.Success;
            else if (_statusRole == STATUS_WARNING) _bottomStatusLabel.ForeColor = _pal.Warning;
            else if (_statusRole == STATUS_DANGER) _bottomStatusLabel.ForeColor = _pal.Danger;
            else if (_statusRole == STATUS_RUNNING) _bottomStatusLabel.ForeColor = _pal.RunningFg;
            else _bottomStatusLabel.ForeColor = _pal.Muted;
        }

        private void OnGlobalThemeChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate { ApplyTheme(ThemePalette.Current); });
        }

        private void OnGlobalFontScaleChanged(object sender, EventArgs e)
        {
            Win32WindowHelper.PostUiSafe(this, delegate
            {
                ApplyAdaptiveSize(true, true);
                ApplyTheme(_pal);
            });
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyAdaptiveSize(false, false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _isWindowsShutDown = (e.CloseReason == CloseReason.WindowsShutDown);
            // MainForm 本身不取消关闭；仅在未被其他订阅方取消时触发 ShuttingDown。
            if (!e.Cancel)
            {
                EventHandler shuttingDownHandler = ShuttingDown;
                if (shuttingDownHandler != null)
                {
                    try
                    {
                        shuttingDownHandler(this, EventArgs.Empty);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Trace.TraceWarning("ShuttingDown handler error: " + ex.Message);
                    }
                }
            }
            if (_themeSavePending)
            {
                if (_themeSaveTimer != null)
                {
                    _themeSaveTimer.Stop();
                }
                int lockTimeoutMs = _isWindowsShutDown ? 150 : 800;
                bool lockTaken = System.Threading.Monitor.TryEnter(_themeSaveLock, lockTimeoutMs);
                if (lockTaken)
                {
                    try
                    {
                        System.Threading.Interlocked.Increment(ref _themeSaveVersion);
                        _themeSavePending = false;
                        if (_settingsService != null && !_settingsService.Save(_settings))
                        {
                            Exception err = _settingsService.LastSaveError;
                            System.Diagnostics.Trace.TraceWarning(
                                "Theme flush save on close failed: " + (err != null ? err.Message : "unknown error"));
                        }
                    }
                    finally
                    {
                        System.Threading.Monitor.Exit(_themeSaveLock);
                    }
                }
                else
                {
                    System.Diagnostics.Trace.TraceWarning(
                        "Theme flush save on close skipped: lock busy after " + lockTimeoutMs + "ms (windowsShutDown=" + _isWindowsShutDown + ").");
                }
            }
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
                ThemePalette.ThemeChanged -= OnGlobalThemeChanged;
                ThemePalette.FontScaleChanged -= OnGlobalFontScaleChanged;
                if (_themeSaveTimer != null)
                {
                    _themeSaveTimer.Stop();
                    _themeSaveTimer.Tick -= OnThemeSaveTimerTick;
                    _themeSaveTimer.Dispose();
                    _themeSaveTimer = null;
                }
                if (_toolTip != null)
                {
                    _toolTip.Dispose();
                    _toolTip = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
