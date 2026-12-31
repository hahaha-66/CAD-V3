using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using PureCS.App;
using PureCS.App.Host;
using PureCS.Contracts;
using PureCS.Jdpaint;
using PureCS.Ui;
using PureCS.Ui.Jdpaint;

namespace PureCS.Host
{
    /// <summary>
    /// Host assembly coordinator wiring MainForm + SettingsService + AppStateMachine +
    /// AcadComLauncher + JdpaintWorkspaceController + JdpaintHomePanel + log tailing.
    /// Compatible with C# 2.0 / .NET 2.0 and Windows XP SP3.
    /// </summary>
    internal sealed class HostCoordinator : IDisposable
    {
        private const int PROBE_INTERVAL_MS = 4000;
        private const int LOG_TAIL_INTERVAL_MS = 350;
        private const int CAD_DISCONNECT_RESET_THRESHOLD = 2;
        private const long MaxHostLogBytes = 2L * 1024L * 1024L;
        private static readonly object _hostLogLock = new object();

        private static readonly string[] StatusMarkerPrefixes = new string[]
        {
            "BH_STATUS=",
            "NS_STATUS=",
            "QG_STATUS=",
            "DQ_STATUS=",
            "PB_STATUS=",
            "BZ_STATUS=",
            "QC_STATUS=",
            "JT_STATUS=",
            "JTH_STATUS="
        };

        private readonly string _settingsPath;
        private readonly string _schemePath;
        private readonly string _templateConfigPath;
        private readonly string _engineLogPath;

        private SettingsService _settingsService;
        private AppStateMachine _stateMachine;
        private AcadComLauncher _acadLauncher;
        private MainForm _mainForm;
        private JdpaintWorkspaceController _jdpaintController;
        private JdpaintHomePanel _jdpaintHomePanel;
        private CadHotkeyController _cadHotkeyController;

        private System.Windows.Forms.Timer _probeTimer;
        private System.Windows.Forms.Timer _logTailTimer;
        private long _logTailOffset = 0;
        private int _probeRunning = 0;
        private int _cadDisconnectStreak = 0;
        private volatile bool _disposing = false;
        private bool _disposed = false;
        private volatile bool _hasUnfinishedBackgroundThreads = false;
        private volatile bool _windowsShutDown = false;
        private bool _liveServicesEnabled = false;
        private bool _liveServicesStarted = false;
        private string _activeTaskId = "";
        private string _activeCommand = "";
        private string _lastEngineSummaryLine = "";

        internal HostCoordinator()
            : this(null, null, null, null)
        {
        }

        internal HostCoordinator(
            string settingsPath,
            string schemePath,
            string templateConfigPath,
            string engineLogPath)
        {
            _settingsPath = string.IsNullOrEmpty(settingsPath)
                ? AcadComLauncher.GetSettingsPath()
                : settingsPath;
            _schemePath = schemePath;
            _templateConfigPath = templateConfigPath;
            _engineLogPath = string.IsNullOrEmpty(engineLogPath)
                ? AcadComLauncher.GetLogPath()
                : engineLogPath;
        }

        internal MainForm MainForm { get { return _mainForm; } }
        internal SettingsService SettingsService { get { return _settingsService; } }
        internal AppStateMachine StateMachine { get { return _stateMachine; } }
        internal AcadComLauncher AcadLauncher { get { return _acadLauncher; } }
        internal JdpaintWorkspaceController JdpaintController { get { return _jdpaintController; } }
        internal JdpaintHomePanel JdpaintHome { get { return _jdpaintHomePanel; } }
        public bool HasUnfinishedBackgroundThreads { get { return _hasUnfinishedBackgroundThreads; } }

        internal void Initialize(bool startLiveServices)
        {
            _liveServicesEnabled = startLiveServices;
            _liveServicesStarted = startLiveServices;

            // 1. Register JDPaint toolpath wizard bridge immediately so template/wizard ops work end-to-end.
            ToolpathWizardBridge.Register();

            // 2. Initialize services & state machine.
            _settingsService = new SettingsService(_settingsPath);
            _stateMachine = new AppStateMachine("cad");
            _stateMachine.AddListener(OnAppStateChanged);
            _acadLauncher = new AcadComLauncher(OnHostLog);

            Dictionary<string, object> loadedSettings = _settingsService.Load();

            // 3. Create MainForm with loaded settings.
            _mainForm = new MainForm(_settingsService, loadedSettings);
            _mainForm.SetUiSmokeMode(!startLiveServices);
            _mainForm.SetCadWindowRectProvider(new Win32WindowHelper.HostWindowRectProvider(_acadLauncher.TryGetMainWindowRect));
            _mainForm.CadTaskRequested += OnCadTaskRequested;
            _mainForm.JdpaintRetryRequested += OnJdpaintRetryRequested;
            _mainForm.CancelRequested += OnCancelRequested;
            _mainForm.LocateHandlesRequested += OnLocateHandlesRequested;
            _mainForm.SettingsSaved += OnSettingsSaved;
            _mainForm.RestoreImpurityRequested += OnRestoreImpurityRequested;
            _mainForm.ShuttingDown += OnMainFormShuttingDown;
            _mainForm.FormClosed += OnMainFormClosed;
            if (_mainForm.Rail != null)
            {
                _mainForm.Rail.PageSelected += OnMainFormPageSelected;
            }
            if (_mainForm.JdpaintHostPanel != null)
            {
                _mainForm.JdpaintHostPanel.VisibleChanged += OnMainFormPageHostChanged;
            }
            SyncActivePageFromMainForm();

            // 4. Mount JDPaint workspace controller + home panel.
            _jdpaintController = new JdpaintWorkspaceController(_schemePath, _templateConfigPath, null);
            _jdpaintController.LogMessage += OnJdpaintLogMessage;
            _jdpaintController.BusyChanged += OnJdpaintBusyChanged;
            _jdpaintController.AttachMainForm(_mainForm);
            _jdpaintController.Initialize(startLiveServices);
            SyncJdpaintSettingsFromHost(loadedSettings, true);

            _jdpaintHomePanel = new JdpaintHomePanel(_jdpaintController);
            _jdpaintHomePanel.SetUiSmokeMode(!startLiveServices);
            _jdpaintHomePanel.AttachHostMainForm(_mainForm);
            _jdpaintHomePanel.SettingsTabRequested += OnJdpaintSettingsTabRequested;
            _jdpaintHomePanel.JdpaintWindowPresenceChanged += _mainForm.OnJdpaintWindowPresenceChanged;
            _mainForm.SetJdpaintHomeControl(_jdpaintHomePanel);

            // Sync log tail pointer to current EOF so startup never replays stale historical task markers.
            _logTailOffset = GetFileLengthSafe(_engineLogPath);

            // 5. Initialize Task 8 global hotkey controller.
            _cadHotkeyController = new CadHotkeyController();
            _cadHotkeyController.Triggered += OnCadHotkeyTriggered;
            _cadHotkeyController.StatusChanged += OnCadHotkeyStatusChanged;
            if (startLiveServices)
            {
                _cadHotkeyController.ApplySettings(loadedSettings);
                WriteHostLog("任务 8 全局热键：" + _cadHotkeyController.StatusText);
            }
            else
            {
                _cadHotkeyController.SetPreviewStatus(loadedSettings);
            }

            // 6. Log startup diagnostics.
            WriteHostLog("宿主初始化完成（版本 " + VersionInfo.VERSION + "，live=" + (startLiveServices ? "true" : "false") + "）。");
            if (_settingsService.Warnings.Count > 0)
            {
                for (int i = 0; i < _settingsService.Warnings.Count; i++)
                {
                    AppendMainLog("[设置提示] " + _settingsService.Warnings[i]);
                }
            }

            // 6. Start lightweight probe + log tail + JDPaint hotkey/floating-bar poll only in live desktop mode.
            if (startLiveServices)
            {
                _probeTimer = new System.Windows.Forms.Timer();
                _probeTimer.Interval = PROBE_INTERVAL_MS;
                _probeTimer.Tick += OnProbeTimerTick;
                _probeTimer.Start();

                _logTailTimer = new System.Windows.Forms.Timer();
                _logTailTimer.Interval = LOG_TAIL_INTERVAL_MS;
                _logTailTimer.Tick += OnLogTailTimerTick;
                _logTailTimer.Start();

                TriggerAutoCadProbeAsync();
                _jdpaintController.StartHotkeyMonitor(null);
                _jdpaintHomePanel.StartFloatingBarPoll();
                _jdpaintController.RefreshJdpaintStatusAsync(false);
            }
        }

        private void OnAppStateChanged(string eventName, Dictionary<string, object> snapshot)
        {
            if (_disposing || _mainForm == null || _mainForm.IsDisposed) return;
            if (eventName == "page_changed" || eventName == "samecolor_busy")
            {
                Trace.TraceInformation("HostCoordinator state event: " + eventName);
            }
        }

        private void OnJdpaintSettingsTabRequested(object sender, JdpaintSettingsTabEventArgs e)
        {
            if (_mainForm == null || _mainForm.IsDisposed) return;
            if (!_mainForm.OpenSettingsByKey(e.TabKey))
            {
                _mainForm.OpenSettingsByKey("jdp.hotkey");
            }
        }

        private void OnSettingsSaved(object sender, SettingsSavedEventArgs e)
        {
            if (e == null || e.Settings == null) return;
            bool ok = _settingsService.Save(e.Settings);
            if (!ok)
            {
                string rawErr = _settingsService.LastSaveError != null ? _settingsService.LastSaveError.Message : "";
                if (_settingsService.LastSaveError != null)
                {
                    WriteHostLog("SAVE_SETTINGS_FAILED: " + _settingsService.LastSaveError.ToString());
                }
                string msg = _settingsService.LastSaveError != null
                    ? ChineseErrorFormatter.Format("", _settingsService.LastSaveError)
                    : "未知写入错误";
                if (rawErr.Length > 0 && rawErr != msg)
                {
                    Trace.TraceWarning("SaveSettings raw error: " + rawErr);
                }
                AppendMainLog("[警告] 保存设置失败：" + msg);
                SetMainStatus("设置保存失败：" + msg, MainForm.STATUS_WARNING);
                return;
            }
            WriteHostLog("已原子保存参数设置到：" + _settingsService.SettingsPath);
            SyncJdpaintSettingsFromHost(e.Settings, false);
            if (_liveServicesStarted && _cadHotkeyController != null)
            {
                _cadHotkeyController.ApplySettings(e.Settings);
                WriteHostLog("任务 8 全局热键更新：" + _cadHotkeyController.StatusText);
            }
        }

        private void OnCadHotkeyStatusChanged(string statusText, string statusLevel)
        {
            PostUi(delegate
            {
                if (!_disposing && _mainForm != null && !_mainForm.IsDisposed)
                {
                    _mainForm.UpdateCleanImpurityHotkeyStatus(statusText, statusLevel);
                }
            });
        }

        private void OnCadHotkeyTriggered(string taskId)
        {
            PostUi(delegate
            {
                if (_disposing || _mainForm == null || _mainForm.IsDisposed)
                {
                    WriteHostLog("[快捷键] 主窗口已关闭，跳过触发：" + (taskId ?? ""));
                    return;
                }
                if (_mainForm.IsSettingsDialogOpen)
                {
                    WriteHostLog("[快捷键] 参数设置窗口打开期间，跳过触发：" + (taskId ?? ""));
                    return;
                }
                if (_stateMachine.CadBusy || _mainForm.IsBusy || (_jdpaintController != null && _jdpaintController.IsBusy))
                {
                    AppendMainLog("[快捷键] 当前有任务正在运行，请稍候。");
                    return;
                }
                AppendMainLog("[快捷键触发] 启动任务 8（一键净图隔离）");
                OnCadTaskRequested(this, new TaskCardActionEventArgs(taskId, System.Drawing.Rectangle.Empty));
            });
        }

        private void OnJdpaintLogMessage(object sender, JdpaintLogEventArgs e)
        {
            if (e == null || string.IsNullOrEmpty(e.Message)) return;
            WriteHostLog(e.Message);
        }

        private void OnJdpaintBusyChanged(object sender, JdpaintBusyEventArgs e)
        {
            if (_disposing || e == null || _stateMachine == null) return;
            _stateMachine.SetSamecolorBusy(e.Busy);
        }

        private void OnMainFormPageSelected(object sender, SideRailEventArgs e)
        {
            SyncActivePageFromMainForm();
        }

        private void OnMainFormPageHostChanged(object sender, EventArgs e)
        {
            SyncActivePageFromMainForm();
        }

        private void SyncActivePageFromMainForm()
        {
            if (_disposing || _mainForm == null || _mainForm.IsDisposed || _stateMachine == null) return;
            string pageKey = _mainForm.ActivePage == MainForm.PAGE_SAMECOLOR ? "samecolor" : "cad";
            _stateMachine.SetActivePage(pageKey, true);
        }

        private void OnJdpaintRetryRequested(object sender, EventArgs e)
        {
            if (_disposing || _jdpaintController == null) return;
            if (_jdpaintController.IsBusy) return;
            _jdpaintController.GenerateToolpaths("card");
        }

        private void SyncJdpaintSettingsFromHost(Dictionary<string, object> settings, bool isInitialLoad)
        {
            if (settings == null || _jdpaintController == null) return;

            object raw;
            if (settings.TryGetValue("jdpaint_tool_library_path", out raw) && raw != null)
            {
                string toolPath = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim();
                string currentToolPath = _jdpaintController.Library != null ? (_jdpaintController.Library.Path ?? "") : "";
                if (!string.IsNullOrEmpty(toolPath) &&
                    !string.Equals(toolPath, currentToolPath, StringComparison.OrdinalIgnoreCase))
                {
                    _jdpaintController.SelectToolLibraryPath(toolPath);
                }
            }

            if (settings.TryGetValue("jdpaint_method_library_path", out raw) && raw != null)
            {
                string mthPath = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim();
                string currentMthPath = _jdpaintController.ActiveMthPath ?? "";
                if (!string.IsNullOrEmpty(mthPath) &&
                    !string.Equals(mthPath, currentMthPath, StringComparison.OrdinalIgnoreCase))
                {
                    _jdpaintController.SelectMethodLibraryPath(mthPath);
                }
            }

            bool hasClickEnabled = settings.ContainsKey("jdpaint_click_enabled");
            bool hasTriggerKey = settings.ContainsKey("jdpaint_trigger_key");
            if (!isInitialLoad || hasClickEnabled || hasTriggerKey)
            {
                bool clickEnabled = _jdpaintController.ClickStartpointEnabled;
                if (hasClickEnabled && settings["jdpaint_click_enabled"] != null)
                {
                    object val = settings["jdpaint_click_enabled"];
                    if (val is bool) clickEnabled = (bool)val;
                    else
                    {
                        string text = Convert.ToString(val, CultureInfo.InvariantCulture).Trim();
                        clickEnabled = !(text.Length == 0 || text == "0" || string.Equals(text, "false", StringComparison.OrdinalIgnoreCase));
                    }
                }
                string triggerKey = _jdpaintController.EffectiveTriggerKey;
                if (hasTriggerKey && settings["jdpaint_trigger_key"] != null)
                {
                    string rawKey = Convert.ToString(settings["jdpaint_trigger_key"], CultureInfo.InvariantCulture).Trim();
                    if (!string.IsNullOrEmpty(rawKey)) triggerKey = rawKey;
                }
                _jdpaintController.SetClickStartpointConfig(clickEnabled, triggerKey, _liveServicesEnabled);
            }

            if (settings.TryGetValue("jdpaint_selected_method", out raw) && raw != null)
            {
                string selectedMethod = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim();
                if (!string.IsNullOrEmpty(selectedMethod) &&
                    selectedMethod != (_jdpaintController.SelectedTemplate ?? ""))
                {
                    _jdpaintController.SetSelectedTemplate(selectedMethod, true);
                }
            }
        }

        private void OnRestoreImpurityRequested(object sender, EventArgs e)
        {
            DispatchCadTask("restore_impurity");
        }

        private void OnCadTaskRequested(object sender, TaskCardActionEventArgs e)
        {
            if (e == null) return;
            DispatchCadTask(e.TaskId);
        }

        internal void DispatchCadTask(string taskId)
        {
            if (_disposing || _mainForm == null || _mainForm.IsDisposed) return;

            string cmd = AcadComLauncher.MapTaskIdToCommand(taskId);
            if (cmd.Length == 0)
            {
                string badMsg = "未映射的任务标识：" + (taskId ?? "");
                AppendMainLog("[警告] " + badMsg);
                SetMainStatus(badMsg, MainForm.STATUS_WARNING);
                return;
            }

            string reason;
            if (!_stateMachine.CanStartCadTask(out reason))
            {
                SetMainStatus(reason, MainForm.STATUS_WARNING);
                return;
            }

            // Persist latest settings snapshot before dispatching to AutoCAD engine.
            Dictionary<string, object> settingsSnap = _mainForm.GetCurrentSettingsSnapshot();
            if (!_settingsService.Save(settingsSnap))
            {
                if (_settingsService.LastSaveError != null)
                {
                    WriteHostLog("DISPATCH_SAVE_SETTINGS_FAILED: " + _settingsService.LastSaveError.ToString());
                }
                string errMsg = _settingsService.LastSaveError != null
                    ? ChineseErrorFormatter.Format("", _settingsService.LastSaveError)
                    : "磁盘写入失败";
                AppendMainLog("[警告] 派发前保存设置失败：" + errMsg);
            }

            // Anchor log tail at current EOF to capture fresh command output cleanly.
            _logTailOffset = GetFileLengthSafe(_engineLogPath);

            try
            {
                _stateMachine.StartCadTask(taskId);
            }
            catch (InvalidStateTransitionError ex)
            {
                Trace.TraceWarning("StartCadTask transition error: " + ex.Message);
                SetMainStatus(ChineseErrorFormatter.Format("", ex), MainForm.STATUS_WARNING);
                return;
            }

            _activeTaskId = taskId;
            _activeCommand = cmd;
            _lastEngineSummaryLine = "";
            _cadDisconnectStreak = 0;
            _mainForm.SetTaskRunning(taskId, 15, "正在连接 AutoCAD 并加载引擎，准备执行 " + cmd + "…");
            AppendMainLog("===== [" + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "] 启动 CAD 任务：" + taskId + " (" + cmd + ") =====");

            if (!_liveServicesEnabled)
            {
                FinishActiveCadTask("error", "当前处于离线自检模式，未启用 AutoCAD 调度。", true);
                return;
            }

            AcadComLauncher launcher = _acadLauncher;
            if (launcher == null)
            {
                FinishActiveCadTask("error", "AutoCAD 调度器已释放，无法发送命令。", true);
                return;
            }

            StartStaBackgroundWork(delegate
            {
                string dispatchError;
                bool ok = launcher.LaunchTaskCommand(cmd, settingsSnap, out dispatchError);
                PostUi(delegate
                {
                    if (_disposing) return;
                    if (!ok)
                    {
                        FinishActiveCadTask("error", dispatchError, true);
                        return;
                    }
                    if (_stateMachine.CadBusy && string.Equals(_activeTaskId, taskId, StringComparison.OrdinalIgnoreCase))
                    {
                        _mainForm.SetTaskRunning(taskId, 60, "已发送命令 " + cmd + "，请在 AutoCAD 窗口完成交互选图…");
                        SetMainStatus("已发送命令 " + cmd + "，请在 AutoCAD 窗口完成交互选图（按 Esc 可取消）。", MainForm.STATUS_RUNNING);
                    }
                });
            });
        }

        private void OnCancelRequested(object sender, EventArgs e)
        {
            if (_disposing) return;

            if (_jdpaintController != null && _jdpaintController.IsBusy)
            {
                _jdpaintController.RequestCancel();
            }

            if (_stateMachine.CadBusy)
            {
                _stateMachine.RequestCancel();
                SetMainStatus("正在向 AutoCAD 发送 Esc 取消当前命令…", MainForm.STATUS_WARNING);
                AcadComLauncher launcher = _acadLauncher;
                if (launcher == null)
                {
                    FinishActiveCadTask("cancelled", "用户已请求取消任务。", false);
                    return;
                }
                StartStaBackgroundWork(delegate
                {
                    string err;
                    bool ok = launcher.CancelCurrentCommand(out err);
                    PostUi(delegate
                    {
                        if (_disposing) return;
                        if (!ok && err.Length > 0)
                        {
                            AppendMainLog("[警告] 取消命令提示：" + err);
                        }
                        FinishActiveCadTask("cancelled", "用户已请求取消任务。", false);
                    });
                });
            }
        }

        private void OnLocateHandlesRequested(object sender, LocateHandlesEventArgs e)
        {
            if (_disposing || e == null || e.Handles == null || e.Handles.Length == 0) return;
            if (!_liveServicesEnabled)
            {
                AppendMainLog("[提示] 当前离线模式，跳过句柄定位。");
                return;
            }
            AcadComLauncher launcher = _acadLauncher;
            if (launcher == null)
            {
                SetMainStatus("AutoCAD 调度器已释放，无法定位图元。", MainForm.STATUS_WARNING);
                return;
            }
            string[] handlesCopy = (string[])e.Handles.Clone();
            SetMainStatus("正在 AutoCAD 中定位 " + handlesCopy.Length.ToString(CultureInfo.InvariantCulture) + " 个问题图元…", MainForm.STATUS_INFO);
            StartStaBackgroundWork(delegate
            {
                string err;
                bool ok = launcher.FocusHandles(handlesCopy, out err);
                PostUi(delegate
                {
                    if (_disposing) return;
                    if (ok)
                    {
                        SetMainStatus("已在 AutoCAD 中缩放并高亮问题图元。", MainForm.STATUS_SUCCESS);
                    }
                    else
                    {
                        AppendMainLog("[警告] CAD 定位失败：" + err);
                        SetMainStatus("CAD 定位失败：" + err, MainForm.STATUS_WARNING);
                    }
                });
            });
        }

        private void OnProbeTimerTick(object sender, EventArgs e)
        {
            TriggerAutoCadProbeAsync();
        }

        private void TriggerAutoCadProbeAsync()
        {
            if (_disposing || !_liveServicesEnabled) return;
            AcadComLauncher launcher = _acadLauncher;
            if (launcher == null) return;
            if (Interlocked.CompareExchange(ref _probeRunning, 1, 0) != 0) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                bool connected = false;
                string drawingName = "";
                try
                {
                    string err;
                    connected = launcher.ProbeStatus(out drawingName, out err);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("AutoCAD probe failed: " + ex.Message);
                    connected = false;
                }
                finally
                {
                    Interlocked.Exchange(ref _probeRunning, 0);
                }

                PostUi(delegate
                {
                    if (_disposing || _mainForm == null || _mainForm.IsDisposed) return;
                    _mainForm.SetCadConnected(connected, drawingName);
                    if (connected)
                    {
                        _cadDisconnectStreak = 0;
                    }
                    else if (_stateMachine != null && _stateMachine.CadBusy)
                    {
                        _cadDisconnectStreak++;
                        if (_cadDisconnectStreak >= CAD_DISCONNECT_RESET_THRESHOLD)
                        {
                            _cadDisconnectStreak = 0;
                            FinishActiveCadTask("error", "检测到 AutoCAD 已关闭或断开连接，已自动重置任务状态。", false);
                        }
                    }
                    else
                    {
                        _cadDisconnectStreak = 0;
                    }
                });
            });
        }

        private void OnLogTailTimerTick(object sender, EventArgs e)
        {
            PollEngineLogTail();
        }

        internal void PollEngineLogTail()
        {
            if (_disposing || string.IsNullOrEmpty(_engineLogPath)) return;
            try
            {
                if (!File.Exists(_engineLogPath)) return;
                FileInfo info = new FileInfo(_engineLogPath);
                if (info.Length < _logTailOffset)
                {
                    // Log file truncated/rotated.
                    _logTailOffset = 0;
                }
                if (info.Length == _logTailOffset) return;

                string chunk = null;
                using (FileStream fs = new FileStream(_engineLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    fs.Seek(_logTailOffset, SeekOrigin.Begin);
                    int toRead = (int)Math.Min(info.Length - _logTailOffset, 65536L);
                    byte[] buffer = new byte[toRead];
                    int read = fs.Read(buffer, 0, toRead);
                    if (read <= 0) return;

                    int lastLf = -1;
                    for (int i = read - 1; i >= 0; i--)
                    {
                        if (buffer[i] == 0x0A)
                        {
                            lastLf = i;
                            break;
                        }
                    }

                    if (lastLf >= 0)
                    {
                        chunk = Encoding.UTF8.GetString(buffer, 0, lastLf + 1);
                        _logTailOffset += (lastLf + 1);
                    }
                    else if (read >= 65536)
                    {
                        // Defensive consume when a single line exceeds 64KB without LF.
                        Trace.TraceWarning("PollEngineLogTail: single line exceeded 65536 bytes without LF; consuming chunk.");
                        chunk = Encoding.UTF8.GetString(buffer, 0, read);
                        _logTailOffset += read;
                    }
                    else
                    {
                        // Wait for next tick so multi-byte UTF-8 and status lines decode on full line boundaries.
                        return;
                    }
                }

                if (string.IsNullOrEmpty(chunk)) return;
                string[] lines = chunk.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    AppendMainLog(line);
                    InspectEngineLogLine(line);
                }
            }
            catch (IOException ex)
            {
                Trace.TraceWarning("PollEngineLogTail IO error: " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.TraceWarning("PollEngineLogTail access error: " + ex.Message);
            }
        }

        private void InspectEngineLogLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;

            for (int i = 0; i < StatusMarkerPrefixes.Length; i++)
            {
                string prefix = StatusMarkerPrefixes[i];
                int idx = line.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) continue;

                string summary = _lastEngineSummaryLine;
                string statusVal = line.Substring(idx + prefix.Length).Trim().ToUpperInvariant();
                if (statusVal.StartsWith("OK"))
                {
                    string okMsg = summary.Length > 0 ? summary : "任务执行完成。";
                    if (_stateMachine.CadBusy)
                    {
                        FinishActiveCadTask("done", okMsg, false);
                    }
                    else
                    {
                        _lastEngineSummaryLine = "";
                        SetMainStatus(okMsg, MainForm.STATUS_SUCCESS);
                    }
                }
                else if (statusVal.StartsWith("CANCELED") || statusVal.StartsWith("CANCELLED"))
                {
                    if (_stateMachine.CadBusy)
                    {
                        FinishActiveCadTask("cancelled", "任务已在 AutoCAD 中取消。", false);
                    }
                    else
                    {
                        _lastEngineSummaryLine = "";
                        SetMainStatus("任务已取消。", MainForm.STATUS_WARNING);
                    }
                }
                else if (statusVal.StartsWith("FAILED") || statusVal.StartsWith("ERROR"))
                {
                    string taskTitle = GetTaskChineseTitle(_activeTaskId);
                    string rawFail = summary.Length > 0
                        ? (taskTitle + "未成功完成：" + summary)
                        : (taskTitle + "未成功完成，请查看运行日志了解详情。");
                    string failMsg = ChineseErrorFormatter.FormatMessage("", rawFail);
                    if (_stateMachine.CadBusy)
                    {
                        FinishActiveCadTask("error", failMsg, true);
                    }
                    else
                    {
                        _lastEngineSummaryLine = "";
                        SetMainStatus(failMsg, MainForm.STATUS_DANGER);
                    }
                }
                return;
            }

            string captured = TryExtractEngineSummaryLine(line);
            if (captured.Length > 0)
            {
                _lastEngineSummaryLine = captured;
            }

            if (line.IndexOf("[ERROR]", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SetMainStatus("引擎提示错误，点击底部状态条查看日志。", MainForm.STATUS_DANGER);
            }
            else if (line.IndexOf("[WARN]", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                SetMainStatus("引擎提示警告，点击底部状态条查看日志。", MainForm.STATUS_WARNING);
            }
        }

        private static string TryExtractEngineSummaryLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return "";
            if (line.IndexOf("_JSON=", StringComparison.OrdinalIgnoreCase) >= 0) return "";
            if (line.IndexOf("[ERROR]", StringComparison.OrdinalIgnoreCase) >= 0) return "";
            if (line.IndexOf("[WARN]", StringComparison.OrdinalIgnoreCase) >= 0) return "";

            string payload = line;
            int infoIdx = line.IndexOf("] [INFO] ", StringComparison.OrdinalIgnoreCase);
            if (infoIdx >= 0)
            {
                payload = line.Substring(infoIdx + 9);
            }
            if (!payload.StartsWith("  ", StringComparison.Ordinal)) return "";

            string trimmed = payload.Trim();
            if (trimmed.Length == 0) return "";
            if (trimmed.IndexOf("_STATUS=", StringComparison.OrdinalIgnoreCase) >= 0) return "";
            if (!ChineseErrorFormatter.ContainsChinese(trimmed)) return "";
            return trimmed;
        }

        private static string GetTaskChineseTitle(string taskId)
        {
            if (string.IsNullOrEmpty(taskId)) return "当前任务";
            string key = taskId.Trim().ToLowerInvariant();
            if (key == "bh") return "闭合多段线";
            if (key == "inset") return "图形内缩";
            if (key == "cut") return "手动切割";
            if (key == "align") return "水平对齐";
            if (key == "layout") return "排版对齐";
            if (key == "dimension") return "标注尺寸";
            if (key == "overlap") return "删除重叠";
            if (key == "clean_impurity") return "一键净图隔离";
            if (key == "restore_impurity") return "恢复被隔离对象";
            TaskSpec spec = TaskRegistry.GetTaskSpec(taskId, null);
            if (spec != null && !string.IsNullOrEmpty(spec.Title))
            {
                return spec.Title;
            }
            return "CAD 任务";
        }

        private void FinishActiveCadTask(string outcome, string message, bool showFaultDialog)
        {
            string finishedTask = _activeTaskId;
            string finishedCmd = _activeCommand;
            _activeTaskId = "";
            _activeCommand = "";
            _lastEngineSummaryLine = "";
            _cadDisconnectStreak = 0;

            if (_stateMachine.CadBusy)
            {
                try
                {
                    _stateMachine.FinishCadTask(outcome, message);
                }
                catch (InvalidStateTransitionError ex)
                {
                    Trace.TraceWarning("FinishCadTask transition warning: " + ex.Message);
                }
            }

            if (_mainForm == null || _mainForm.IsDisposed) return;
            _mainForm.ClearTaskRunning();

            if (_liveServicesEnabled)
            {
                PostUi(delegate
                {
                    if (!_disposing && _mainForm != null && !_mainForm.IsDisposed)
                    {
                        _mainForm.ReturnToFrontAfterCadTask();
                        WriteHostLog("CAD 任务结束（" + (outcome ?? "") + "），已执行主窗回焦。");
                    }
                });
            }

            if (outcome == "done")
            {
                if (!string.IsNullOrEmpty(finishedTask))
                {
                    _mainForm.SetTaskDone(finishedTask, true);
                }
                SetMainStatus(string.IsNullOrEmpty(message) ? "CAD 任务执行完成。" : message, MainForm.STATUS_SUCCESS);
            }
            else if (outcome == "cancelled")
            {
                SetMainStatus(string.IsNullOrEmpty(message) ? "CAD 任务已取消。" : message, MainForm.STATUS_WARNING);
            }
            else
            {
                string errText = string.IsNullOrEmpty(message)
                    ? "CAD 任务执行失败，请查看运行日志。"
                    : ChineseErrorFormatter.FormatMessage("", message);
                AppendMainLog("[错误] " + errText);
                SetMainStatus(errText, MainForm.STATUS_DANGER);

                FaultAdvice advice = new FaultAdvice();
                advice.TaskName = finishedTask;
                advice.Title = string.IsNullOrEmpty(finishedCmd)
                    ? "CAD 任务调度失败"
                    : ("CAD 任务 " + finishedCmd + " 执行提示");
                advice.Severity = "danger";
                advice.Reason = errText;
                advice.Steps.Add("确认 AutoCAD 2007 已启动并打开了目标图纸；");
                advice.Steps.Add("如 AutoCAD 正停留在其他命令提示中，请先按 Esc 退出；");
                advice.Steps.Add("可点击底部状态条查看完整运行日志。");
                string installed = AcadComLauncher.FindInstalledAutoCadExe();
                if (installed.Length > 0)
                {
                    advice.TechnicalDetail = "检测到的本机 AutoCAD 路径：" + installed + Environment.NewLine + errText;
                }
                else
                {
                    advice.TechnicalDetail = errText;
                }
                _mainForm.SetFaultAdvice(advice, showFaultDialog);
            }
        }

        private void OnHostLog(string message)
        {
            WriteHostLog(message);
            AppendMainLog("[" + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "] [宿主] " + message);
        }

        private void AppendMainLog(string line)
        {
            PostUi(delegate
            {
                if (!_disposing && _mainForm != null && !_mainForm.IsDisposed)
                {
                    _mainForm.AppendLog(line);
                }
            });
        }

        private void SetMainStatus(string text, string role)
        {
            PostUi(delegate
            {
                if (!_disposing && _mainForm != null && !_mainForm.IsDisposed)
                {
                    _mainForm.SetStatus(text, role);
                }
            });
        }

        private void PostUi(MethodInvoker action)
        {
            if (action == null || _disposing) return;
            if (_mainForm == null || _mainForm.IsDisposed || _mainForm.Disposing) return;
            if (_mainForm.IsHandleCreated && _mainForm.InvokeRequired)
            {
                try
                {
                    _mainForm.BeginInvoke(action);
                }
                catch (ObjectDisposedException ex)
                {
                    Trace.TraceInformation("PostUi skipped disposed form: " + ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    Trace.TraceInformation("PostUi skipped invalid handle: " + ex.Message);
                }
                return;
            }
            action();
        }

        private static void StartStaBackgroundWork(ThreadStart work)
        {
            Thread t = new Thread(work);
            t.IsBackground = true;
            try
            {
                t.SetApartmentState(ApartmentState.STA);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("Failed to set STA apartment on worker thread: " + ex.Message);
            }
            t.Start();
        }

        private static long GetFileLengthSafe(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    return new FileInfo(path).Length;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("GetFileLengthSafe failed: " + ex.Message);
            }
            return 0;
        }

        internal static void WriteHostLog(string message)
        {
            lock (_hostLogLock)
            {
                try
                {
                    string logPath = AcadComLauncher.GetHostLogPath();
                    string dir = Path.GetDirectoryName(logPath);
                    if (!Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    if (File.Exists(logPath) && new FileInfo(logPath).Length > MaxHostLogBytes)
                    {
                        string backupPath = logPath + ".1";
                        if (File.Exists(backupPath))
                        {
                            File.Delete(backupPath);
                        }
                        File.Move(logPath, backupPath);
                    }
                    string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "] " + (message ?? "");
                    using (FileStream fs = new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    {
                        byte[] bytes = new UTF8Encoding(false).GetBytes(line + Environment.NewLine);
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush();
                    }
                }
                catch (Exception ex)
                {
                    Trace.TraceError("WriteHostLog failed: " + ex.Message);
                }
            }
        }

        private void OnMainFormShuttingDown(object sender, EventArgs e)
        {
            NotifyShuttingDown(_mainForm != null && _mainForm.IsWindowsShutDown);
        }

        public void NotifyShuttingDown(bool isWindowsShutDown)
        {
            _disposing = true;
            if (isWindowsShutDown)
            {
                _windowsShutDown = true;
            }
            if (_probeTimer != null)
            {
                try { _probeTimer.Stop(); }
                catch (Exception ex) { Trace.TraceWarning("probeTimer stop failed: " + ex.Message); }
            }
            if (_logTailTimer != null)
            {
                try { _logTailTimer.Stop(); }
                catch (Exception ex) { Trace.TraceWarning("logTailTimer stop failed: " + ex.Message); }
            }
            BeginStopBackgroundComponents();
        }

        private void BeginStopBackgroundComponents()
        {
            if (_cadHotkeyController != null)
            {
                try { _cadHotkeyController.BeginStop(); }
                catch (Exception ex) { Trace.TraceWarning("cadHotkeyController.BeginStop failed: " + ex.Message); }
            }
            if (_jdpaintController != null)
            {
                try { _jdpaintController.BeginShutdown(); }
                catch (Exception ex) { Trace.TraceWarning("jdpaintController.BeginShutdown failed: " + ex.Message); }
            }
            if (_acadLauncher != null)
            {
                try { _acadLauncher.BeginStop(); }
                catch (Exception ex) { Trace.TraceWarning("acadLauncher.BeginStop failed: " + ex.Message); }
            }
        }

        private void OnMainFormClosed(object sender, FormClosedEventArgs e)
        {
            Dispose();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _disposing = true;

            if (_probeTimer != null)
            {
                try { _probeTimer.Stop(); _probeTimer.Dispose(); }
                catch (Exception ex) { Trace.TraceWarning("probeTimer dispose failed: " + ex.Message); }
                _probeTimer = null;
            }
            if (_logTailTimer != null)
            {
                try { _logTailTimer.Stop(); _logTailTimer.Dispose(); }
                catch (Exception ex) { Trace.TraceWarning("logTailTimer dispose failed: " + ex.Message); }
                _logTailTimer = null;
            }

            BeginStopBackgroundComponents();

            if (_jdpaintHomePanel != null)
            {
                try
                {
                    _jdpaintHomePanel.SettingsTabRequested -= OnJdpaintSettingsTabRequested;
                    if (_mainForm != null) _jdpaintHomePanel.JdpaintWindowPresenceChanged -= _mainForm.OnJdpaintWindowPresenceChanged;
                    _jdpaintHomePanel.Dispose();
                }
                catch (Exception ex) { Trace.TraceWarning("jdpaintHomePanel dispose failed: " + ex.Message); }
                _jdpaintHomePanel = null;
            }

            if (_mainForm != null)
            {
                try
                {
                    _mainForm.CadTaskRequested -= OnCadTaskRequested;
                    _mainForm.JdpaintRetryRequested -= OnJdpaintRetryRequested;
                    _mainForm.CancelRequested -= OnCancelRequested;
                    _mainForm.LocateHandlesRequested -= OnLocateHandlesRequested;
                    _mainForm.SettingsSaved -= OnSettingsSaved;
                    _mainForm.RestoreImpurityRequested -= OnRestoreImpurityRequested;
                    _mainForm.ShuttingDown -= OnMainFormShuttingDown;
                    _mainForm.FormClosed -= OnMainFormClosed;
                    if (_mainForm.Rail != null) _mainForm.Rail.PageSelected -= OnMainFormPageSelected;
                    if (_mainForm.JdpaintHostPanel != null) _mainForm.JdpaintHostPanel.VisibleChanged -= OnMainFormPageHostChanged;
                }
                catch (Exception ex) { Trace.TraceWarning("mainForm detach failed: " + ex.Message); }
            }

            if (_stateMachine != null) _stateMachine.RemoveListener(OnAppStateChanged);

            CadHotkeyController cadHkRef = _cadHotkeyController;
            JdpaintWorkspaceController jdCtrlRef = _jdpaintController;
            AcadComLauncher acadRef = _acadLauncher;
            _cadHotkeyController = null;
            _jdpaintController = null;
            _acadLauncher = null;

            Stopwatch sw = Stopwatch.StartNew();
            int budgetMs = _windowsShutDown ? 400 : 800;
            bool cadHkOk = true;
            bool jdMonOk = true;
            bool acadOk = true;

            if (cadHkRef != null)
            {
                try
                {
                    cadHkRef.Triggered -= OnCadHotkeyTriggered;
                    cadHkRef.StatusChanged -= OnCadHotkeyStatusChanged;
                    cadHkOk = cadHkRef.WaitStopped(Math.Max(50, budgetMs - (int)sw.ElapsedMilliseconds));
                    cadHkRef.Dispose();
                }
                catch (Exception ex) { cadHkOk = false; Trace.TraceWarning("cadHotkeyController dispose failed: " + ex.Message); }
            }

            if (jdCtrlRef != null)
            {
                try
                {
                    jdCtrlRef.LogMessage -= OnJdpaintLogMessage;
                    jdCtrlRef.BusyChanged -= OnJdpaintBusyChanged;
                    jdMonOk = jdCtrlRef.WaitMonitorsStopped(Math.Max(50, budgetMs - (int)sw.ElapsedMilliseconds));
                    jdCtrlRef.Dispose();
                }
                catch (Exception ex) { jdMonOk = false; Trace.TraceWarning("jdpaintController dispose failed: " + ex.Message); }
            }

            bool acadStaUnfinished = false;
            if (acadRef != null)
            {
                try
                {
                    acadOk = acadRef.WaitStopped(Math.Max(50, budgetMs - (int)sw.ElapsedMilliseconds));
                    acadStaUnfinished = acadRef.HasUnfinishedStaThread;
                }
                catch (Exception ex) { acadOk = false; Trace.TraceWarning("acadLauncher dispose failed: " + ex.Message); }
            }

            _hasUnfinishedBackgroundThreads = !(cadHkOk && jdMonOk && acadOk) || acadStaUnfinished;
            if (_hasUnfinishedBackgroundThreads)
            {
                WriteHostLog("HOST_SHUTDOWN_WARN: background thread still alive after " + budgetMs + "ms (cadHk=" + cadHkOk + ", jdMon=" + jdMonOk + ", acad=" + acadOk + ")");
            }
        }
    }
}
