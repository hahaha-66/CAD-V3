using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using PureCS.Contracts;
using PureCS.Jdpaint;

namespace PureCS.Ui.Jdpaint
{
    public sealed partial class JdpaintWorkspaceController
    {
        private string _lastFollowedExePath = "";
        private string _manualPinnedForExePath = "";
        private bool _pendingManualPinOnFirstProbe;
        private bool _followingRunningJdpaint;
        private int _redetectRunning;
        private int _manualSelectionGeneration;

        public bool FollowingRunningJdpaint
        {
            get { return _followingRunningJdpaint; }
        }

        private List<string> GetEffectiveMthCandidates(bool allowShallowDiskScan)
        {
            if (_followingRunningJdpaint)
            {
                if (!string.IsNullOrEmpty(_activeMthPath) && File.Exists(_activeMthPath))
                {
                    List<string> single = new List<string>(1);
                    single.Add(_activeMthPath);
                    return single;
                }
                return MethodLibrary.GetMthCandidates(_library, allowShallowDiskScan, true);
            }
            return MethodLibrary.GetMthCandidates(_library, allowShallowDiskScan);
        }

        // ==================== Floating Bar Config ====================
        public void SetFloatingBarEnabled(bool enabled, bool save)
        {
            _config.FloatingBarEnabled = enabled;
            if (save) SaveTemplateConfigIfChanged();
            RaiseStateChanged();
        }

        public void SaveFloatingBarPosition(int x, int y)
        {
            _config.FloatingBarX = x;
            _config.FloatingBarY = y;
            SaveTemplateConfigIfChanged();
        }

        private void SaveTemplateConfigIfChanged()
        {
            string sig = ComputeConfigSignature(_config);
            if (sig != null && sig == _lastTemplateConfigSig) return;
            try
            {
                PathTemplate.SaveConfig(_config, _templateConfigPath);
                _lastTemplateConfigSig = ComputeConfigSignature(_config);
            }
            catch (Exception error)
            {
                Trace.TraceWarning("SaveTemplateConfigIfChanged failed: " + error.Message);
                EmitLog(ChineseErrorFormatter.Format("保存精雕模板配置失败：", error));
            }
        }

        private static string ComputeConfigSignature(TemplateConfig cfg)
        {
            if (cfg == null) return null;
            Dictionary<string, object> d = cfg.ToDict();
            d.Remove("updated");
            try
            {
                return PureCS.Infra.Storage.MiniJson.Serialize(d, false, true, 0);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ComputeConfigSignature failed: " + ex.Message);
                return null;
            }
        }

        // ==================== Hotkey & Click-to-Startpoint ====================
        public bool SetDirectClickMode(bool enabled, string reason)
        {
            if (enabled)
            {
                if (_closing || _hotkeyPaused || !_config.ClickStartpointEnabled || string.IsNullOrEmpty(_selectedTemplate))
                {
                    string denyReason = _closing ? "插件正在关闭"
                        : (_hotkeyPaused ? "起点触发已暂停"
                        : (!_config.ClickStartpointEnabled ? "起点触发已禁用" : "尚未选择精雕模板"));
                    if (_directClickMode)
                    {
                        SetDirectClickMode(false, _closing ? "dispose" : (_hotkeyPaused ? "paused" : (!_config.ClickStartpointEnabled ? "disabled" : "template_empty")));
                    }
                    EmitLog("[左键直点] 无法开启：" + denyReason + "。");
                    RaiseStateChanged();
                    return false;
                }

                IntPtr jdMain = StartpointClick.CachedJdpaintMainWindow();
                if (jdMain == IntPtr.Zero)
                {
                    jdMain = StartpointClick.FindJdpaintMainWindow();
                }
                if (jdMain == IntPtr.Zero || !Win32Defs.IsWindow(jdMain))
                {
                    EmitLog("[左键直点] 无法开启：未检测到精雕 JDPaint 5.21 主窗口。");
                    RaiseStateChanged();
                    return false;
                }

                if (_clickMonitor == null || !_clickMonitor.Running)
                {
                    if (!ApplyClickStartpointSetting(false, false) || _clickMonitor == null || !_clickMonitor.Running)
                    {
                        EmitLog("[左键直点] 无法开启：点击监视器未能启动。");
                        RaiseStateChanged();
                        return false;
                    }
                }

                _directClickMode = true;
                _directClickEnabledAtTicks = DateTime.UtcNow.Ticks;
                _clickMonitor.DirectClickMode = true;

                try
                {
                    if (!StartpointClick.IsJdpaintProcessForeground())
                    {
                        Win32Input.ActivateWindow(jdMain);
                    }
                }
                catch (Exception ex)
                {
                    Trace.TraceInformation("SetDirectClickMode ActivateWindow warning: " + ex.Message);
                    EmitLog(ChineseErrorFormatter.Format("[左键直点] 激活精雕主窗口失败（请手动切回精雕画布）：", ex));
                }
                _directClickEnabledAtTicks = DateTime.UtcNow.Ticks;

                EmitLog("[左键直点] 已开启：在精雕画布直接单击左键即可设起点并生成刀路（按 Esc 或切离精雕自动关闭）。");
                RaiseStateChanged();
                return true;
            }

            bool wasActive = _directClickMode;
            _directClickMode = false;
            _directClickEnabledAtTicks = 0;
            if (_clickMonitor != null)
            {
                _clickMonitor.DirectClickMode = false;
            }
            if (wasActive)
            {
                EmitLog("[左键直点] " + FormatDirectExitReason(reason));
                RaiseStateChanged();
            }
            return false;
        }

        private static string FormatDirectExitReason(string reason)
        {
            if (reason == "esc") return "已按 Esc 键关闭。";
            if (reason == "leave_jdpaint") return "已切离精雕窗口，自动关闭。";
            if (reason == "button") return "已手动关闭。";
            if (reason == "jdpaint_closed") return "精雕窗口已关闭，自动复位。";
            if (reason == "floating_hidden") return "悬浮窗已隐藏/关闭，自动复位。";
            if (reason == "paused") return "已暂停触发，自动复位。";
            if (reason == "disabled") return "起点触发已禁用，自动复位。";
            if (reason == "template_empty") return "模板为空，自动复位。";
            if (reason == "dispose") return "已随退出自动复位。";
            return "已关闭。";
        }

        public void ToggleHotkeyPause()
        {
            if (_busy) return;
            _hotkeyPaused = !_hotkeyPaused;
            if (_hotkeyPaused)
            {
                SetDirectClickMode(false, "paused");
                StopMonitors();
                EmitLog("设起点触发已临时暂停。");
            }
            else
            {
                ApplyClickStartpointSetting(false, true);
                if (_hotkeyManager != null && _config.ClickStartpointEnabled && !_closing)
                {
                    StartHotkeyMonitor(null);
                }
            }
            RaiseStateChanged();
        }

        public bool ApplyClickStartpointSetting(bool save, bool announce)
        {
            string key = StartpointClick.NormalizeTriggerKey(_config.ClickStartpointKey);
            _config.ClickStartpointKey = key;
            if (save) SaveTemplateConfigIfChanged();

            if (!_config.ClickStartpointEnabled || _hotkeyPaused || _closing)
            {
                SetDirectClickMode(false, _closing ? "dispose" : (_hotkeyPaused ? "paused" : "disabled"));
                StopMonitors();
                if (announce)
                {
                    EmitLog(!_config.ClickStartpointEnabled
                        ? "[点击设起点] 已关闭。"
                        : "[点击设起点] 已暂停。");
                }
                RaiseStateChanged();
                return false;
            }

            if (_clickMonitor == null)
            {
                _clickMonitor = new StartPointClickMonitor(
                    OnStartpointClicked,
                    HotkeyManager.IsJdpaintForeground,
                    CanClickStartpointTrigger,
                    delegate(string msg) { EmitLog("[点击设起点] " + msg); });
                _clickMonitor.SetDirectExitCallback(delegate(string exitReason)
                {
                    PostUi(delegate { SetDirectClickMode(false, exitReason); });
                });
            }
            StartpointMonitorStartResult res = _clickMonitor.Start(key);
            if (res.Ok)
            {
                _config.ClickStartpointKey = res.CanonicalKey;
                _clickMonitor.DirectClickMode = _directClickMode;
                if (announce)
                {
                    EmitLog("[点击设起点] 已开启（触发键：" + res.CanonicalKey + "）。");
                }
                RaiseStateChanged();
                return true;
            }
            EmitLog("[点击设起点] 启动失败：" + res.Message);
            RaiseStateChanged();
            return false;
        }

        public void SetClickStartpointConfig(bool enabled, string triggerKey, bool startMonitor)
        {
            _config.ClickStartpointEnabled = enabled;
            _config.ClickStartpointKey = StartpointClick.NormalizeTriggerKey(triggerKey);
            SaveTemplateConfigIfChanged();
            if (startMonitor)
            {
                ApplyClickStartpointSetting(false, true);
            }
            else
            {
                RaiseStateChanged();
            }
        }

        private bool CanClickStartpointTrigger()
        {
            return !_hotkeyPaused && !_closing && !_busy && _config.ClickStartpointEnabled;
        }

        private void OnStartpointClicked(int sx, int sy)
        {
            PostUi(delegate { HandleClickStartpoint(sx, sy); });
        }

        private void HandleClickStartpoint(int sx, int sy)
        {
            if (_hotkeyPaused || _closing || _busy || !_config.ClickStartpointEnabled) return;
            long nowTicks = DateTime.UtcNow.Ticks;
            if (nowTicks - _clickLastTriggerTicks < TimeSpan.TicksPerMillisecond * 500) return;
            _clickLastTriggerTicks = nowTicks;

            string templateName = ResolveExecutionTemplateName();
            SetBusy(true);
            EmitLog("[点击设起点] 正在将点击位置设为图形起点…");

            ThreadPool.QueueUserWorkItem(delegate
            {
                StartpointResult sr = null;
                try
                {
                    sr = StartpointClick.SetStartpointAtScreenPos(
                        sx, sy, IntPtr.Zero,
                        delegate(string msg) { EmitLog("[点击设起点] " + msg); },
                        2.0);
                    EmitLog("[点击设起点] " + (sr != null ? sr.Message : "已完成"));
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("SetStartpointAtScreenPos failed: " + ex.Message);
                    EmitLog(ChineseErrorFormatter.Format("[点击设起点] 设置起点异常：", ex));
                }
                bool ok = (sr != null && sr.Ok);
                PostUi(delegate
                {
                    _lastRunOutcome = ok ? "ok" : "error";
                    SetBusy(false);
                    if (ok && !_closing && !string.IsNullOrEmpty(templateName))
                    {
                        GenerateToolpaths("hotkey");
                    }
                });
            });
        }

        public bool StartHotkeyMonitor(string hotkeyStr)
        {
            if (_closing) return false;
            string hk = string.IsNullOrEmpty(hotkeyStr) ? _config.Hotkey : hotkeyStr.Trim();
            if (string.IsNullOrEmpty(hk)) hk = "F9";
            if (_hotkeyManager == null)
            {
                _hotkeyManager = new HotkeyManager(
                    OnGlobalHotkeyPressed,
                    HotkeyManager.IsJdpaintForeground,
                    1088,
                    delegate(bool isError, string msg)
                    {
                        EmitLog((isError ? "[快捷键警告] " : "[快捷键] ") + msg);
                    });
            }
            HotkeyStartResult res = _hotkeyManager.Start(hk);
            if (res.Success)
            {
                _config.Hotkey = res.Canonical;
                EmitLog("[快捷键] " + res.Message);
                RaiseStateChanged();
                return true;
            }
            EmitLog("[快捷键] 启动失败：" + res.Message);
            RaiseStateChanged();
            return false;
        }

        private void OnGlobalHotkeyPressed()
        {
            if (_hotkeyPaused || _closing) return;
            long nowTicks = DateTime.UtcNow.Ticks;
            if (nowTicks - _hotkeyLastTriggerTicks < TimeSpan.TicksPerMillisecond * 500) return;
            _hotkeyLastTriggerTicks = nowTicks;
            if (_busy)
            {
                _hotkeyPending = 1;
                EmitLog("[快捷键] 上一条刀路仍在计算，已排队等待。");
                return;
            }
            PostUi(delegate { GenerateToolpaths("hotkey"); });
        }

        private void BeginStopMonitors()
        {
            _directClickMode = false;
            _directClickEnabledAtTicks = 0;
            if (_hotkeyManager != null)
            {
                try { _hotkeyManager.BeginStop(); }
                catch (Exception ex) { Trace.TraceWarning("HotkeyManager.BeginStop error: " + ex.Message); }
            }
            if (_clickMonitor != null)
            {
                _clickMonitor.DirectClickMode = false;
                try { _clickMonitor.BeginStop(); }
                catch (Exception ex) { Trace.TraceWarning("StartPointClickMonitor.BeginStop error: " + ex.Message); }
            }
        }

        public void BeginShutdown()
        {
            _closing = true;
            BeginStopMonitors();
        }

        public bool WaitMonitorsStopped(int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            bool hkOk = true;
            bool clickOk = true;
            if (_hotkeyManager != null)
            {
                int remaining = Math.Max(50, timeoutMs - (int)sw.ElapsedMilliseconds);
                try { hkOk = _hotkeyManager.WaitStopped(remaining); }
                catch (Exception ex)
                {
                    hkOk = false;
                    Trace.TraceWarning("HotkeyManager.WaitStopped error: " + ex.Message);
                }
            }
            if (_clickMonitor != null)
            {
                int remaining = Math.Max(50, timeoutMs - (int)sw.ElapsedMilliseconds);
                try { clickOk = _clickMonitor.WaitStopped(remaining); }
                catch (Exception ex)
                {
                    clickOk = false;
                    Trace.TraceWarning("StartPointClickMonitor.WaitStopped error: " + ex.Message);
                }
            }
            if (!(hkOk && clickOk))
            {
                _hasUnfinishedMonitorThreads = true;
            }
            else if (!_closing)
            {
                _hasUnfinishedMonitorThreads = false;
            }
            if (_closing)
            {
                _shutdownWaited = true;
            }
            return !_hasUnfinishedMonitorThreads;
        }

        private void StopMonitors()
        {
            BeginStopMonitors();
            WaitMonitorsStopped(1000);
        }

        // ==================== Live Probe & Background Execution ====================
        public void RefreshJdpaintStatusAsync(bool manual)
        {
            if (_closing || _busy) return;
            if (Interlocked.CompareExchange(ref _probeRunning, 1, 0) != 0) return;
            string activeSnapshot = _activeMthPath;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool connected = false;
                string title = "";
                int? selCount = null;
                string runningExe = "";
                string runningMth = "";
                string runningToolLib = "";
                try
                {
                    WindowInfo w = Win32Input.FindMainWindow(0);
                    if (w != null && Win32Defs.IsWindow(w.Main))
                    {
                        connected = true;
                        title = w.Title ?? "";
                        selCount = PathTemplate.SelectionCount(w, null);
                        uint pid = Win32Input.WindowPid(w.Main);
                        if (pid != 0U)
                        {
                            runningExe = JdpaintPathDiscovery.TryGetProcessExePath((int)pid);
                        }
                        if (string.IsNullOrEmpty(runningExe))
                        {
                            List<string> runningList = JdpaintPathDiscovery.FindRunningJdpaintExePaths();
                            if (runningList != null)
                            {
                                for (int i = 0; i < runningList.Count; i++)
                                {
                                    if (!string.IsNullOrEmpty(runningList[i]))
                                    {
                                        runningExe = runningList[i];
                                        break;
                                    }
                                }
                            }
                        }
                        if (!string.IsNullOrEmpty(runningExe))
                        {
                            runningMth = JdpaintPathDiscovery.ResolveMthForExePath(runningExe);
                            runningToolLib = JdpaintPathDiscovery.ResolveToolLibForExePath(runningExe);
                            if (!string.IsNullOrEmpty(runningMth) &&
                                !JdpaintPathDiscovery.PathsEqual(runningMth, activeSnapshot))
                            {
                                try
                                {
                                    MethodLibrary.ReadMthMethodsCached(runningMth);
                                }
                                catch (Exception preEx)
                                {
                                    Trace.TraceWarning("JDPaint running mth prewarm failed: " + preEx.Message);
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Trace.TraceInformation("JDPaint status probe missed: " + ex.Message);
                    connected = false;
                }
                finally
                {
                    Interlocked.Exchange(ref _probeRunning, 0);
                }
                if (_closing) return;
                PostUi(delegate
                {
                    _connected = connected;
                    _windowTitle = title;
                    _selectionCount = selCount;
                    EventHandler<JdpaintConnectionEventArgs> h = ConnectionStatusChanged;
                    if (h != null) h(this, new JdpaintConnectionEventArgs(connected, title, selCount));
                    ApplyRunningJdpaintFollowOnUi(runningExe, runningMth, runningToolLib);
                    if (manual)
                    {
                        EmitLog(connected
                            ? ("精雕连接检测：已连接（已选 " + (selCount.HasValue ? selCount.Value.ToString(CultureInfo.InvariantCulture) : "未知") + " 个对象）")
                            : "精雕连接检测：未检测到 JDPaint 5.21 窗口");
                    }
                });
            });
        }

        private void ApplyRunningJdpaintFollowOnUi(string runningExe, string runningMth, string runningToolLib)
        {
            if (_closing || _disposed || _busy) return;
            if (Interlocked.CompareExchange(ref _redetectRunning, 0, 0) != 0) return;
            if (string.IsNullOrEmpty(runningExe))
            {
                _followingRunningJdpaint = false;
                _lastFollowedExePath = "";
                JdpaintPathDiscovery.ActiveRunningExePath = "";
                return;
            }

            string normalizedExe = JdpaintPathDiscovery.NormalizeFullPathSafe(runningExe);
            if (string.IsNullOrEmpty(normalizedExe)) normalizedExe = runningExe;
            _lastFollowedExePath = normalizedExe;
            JdpaintPathDiscovery.ActiveRunningExePath = _lastFollowedExePath;

            if (_pendingManualPinOnFirstProbe)
            {
                _manualPinnedForExePath = normalizedExe;
                _pendingManualPinOnFirstProbe = false;
                _followingRunningJdpaint = false;
                return;
            }

            string currentToolLib = (_library != null ? _library.Path : "");
            RunningJdpaintFollowDecision decision = JdpaintPathDiscovery.EvaluateRunningFollow(
                _lastFollowedExePath,
                _manualPinnedForExePath,
                _activeMthPath,
                runningMth,
                currentToolLib,
                runningToolLib);
            if (decision == null) return;

            _manualPinnedForExePath = decision.NextManualPinnedExePath ?? "";
            if (decision.Reason == "manual_pinned_same_exe")
            {
                _followingRunningJdpaint = false;
                return;
            }

            bool switchedToolLib = false;
            if (decision.ShouldSwitchToolLib && !string.IsNullOrEmpty(runningToolLib))
            {
                if (LoadToolLibrary(runningToolLib))
                {
                    switchedToolLib = true;
                    EmitLog("已自动跟随当前运行精雕切换刀具库：" + runningToolLib);
                }
            }

            bool switchedMth = (decision.ShouldSwitchMth && !string.IsNullOrEmpty(runningMth))
                ? SwitchActiveMthPathOnUi(runningMth, true)
                : false;

            _followingRunningJdpaint = !string.IsNullOrEmpty(runningMth) &&
                (switchedMth || JdpaintPathDiscovery.PathsEqual(_activeMthPath, runningMth));

            if (switchedMth)
            {
                EmitLog("已自动跟随当前运行精雕切换模板库：" + runningMth);
            }

            if (switchedToolLib && !switchedMth)
            {
                RaiseStateChanged();
            }
        }

        private bool SwitchActiveMthPathOnUi(string runningMth, bool markFollowing)
        {
            if (string.IsNullOrEmpty(runningMth) || !MethodLibrary.ValidateMthFile(runningMth))
            {
                return false;
            }
            List<string> single = new List<string>(1);
            single.Add(runningMth);
            MthChoicesResult res = MethodLibrary.ReadMthTemplateChoicesWithPath(
                single,
                delegate(string msg) { EmitLog(msg); });
            if (res == null || string.IsNullOrEmpty(res.HitPath) || res.Choices.Count == 0)
            {
                return false;
            }
            ApplyMthChoicesResultOnUi(res, markFollowing);
            return true;
        }

        private void ApplyMthChoicesResultOnUi(MthChoicesResult res, bool markFollowing)
        {
            string hitPath = res.HitPath;
            string stampKey = BuildStampKey(hitPath) ?? "";
            if (!string.IsNullOrEmpty(stampKey))
            {
                lock (_mthCacheLock)
                {
                    if (_mthParseCache.Count >= MTH_PARSE_CACHE_MAX)
                    {
                        _mthParseCache.Clear();
                    }
                    _mthParseCache[stampKey] = res;
                }
            }
            _followingRunningJdpaint = markFollowing;
            _activeMthPath = hitPath;
            _lastMthStampKey = stampKey;
            ApplyNativeChoices(res.Choices);
            _methodSummary = string.Format(
                CultureInfo.InvariantCulture,
                "已加载精雕模板库：{0}（{1} 个模板）",
                hitPath,
                res.Choices.Count);
            _methodStatusLevel = STATUS_SUCCESS;
            InvalidateOrRebuildPreview();
            PushLibraryInfoToSettingsForm();
            RaiseStateChanged();
        }

        private void RecordManualMthPin()
        {
            _manualSelectionGeneration++;
            if (!string.IsNullOrEmpty(_lastFollowedExePath))
            {
                _manualPinnedForExePath = _lastFollowedExePath;
                _pendingManualPinOnFirstProbe = false;
            }
            else
            {
                _pendingManualPinOnFirstProbe = true;
            }
            _followingRunningJdpaint = false;
        }

        private void RedetectMethodLibraryOnUi()
        {
            if (_closing || _disposed) return;
            if (Interlocked.CompareExchange(ref _redetectRunning, 1, 0) != 0) return;

            int startGen = _manualSelectionGeneration;
            ToolLibrary libSnapshot = _library;
            EmitLog("正在重新探测精雕模板库…");

            bool queued = false;
            try
            {
                queued = ThreadPool.QueueUserWorkItem(delegate
                {
                    RunRedetectMethodWorker(libSnapshot, startGen);
                });
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("RedetectMethodLibraryOnUi QueueUserWorkItem failed: " + ex.Message);
                queued = false;
            }
            if (!queued)
            {
                Interlocked.Exchange(ref _redetectRunning, 0);
            }
        }

        private void RunRedetectMethodWorker(ToolLibrary libSnapshot, int startGen)
        {
            MthChoicesResult res = null;
            string foundToolLib = "";
            string detectedExeNorm = "";
            string resolvedMthForExe = "";
            string probeError = "";
            try
            {
                JdpaintPathDiscovery.InvalidateCache();
                string detectedExe = ProbeRunningJdpaintExePath();
                if (!string.IsNullOrEmpty(detectedExe))
                {
                    detectedExeNorm = JdpaintPathDiscovery.NormalizeFullPathSafe(detectedExe);
                    if (string.IsNullOrEmpty(detectedExeNorm)) detectedExeNorm = detectedExe;
                    resolvedMthForExe = JdpaintPathDiscovery.ResolveMthForExePath(detectedExeNorm);
                }

                List<string> baseCands = MethodLibrary.GetMthCandidates(libSnapshot, true, true);
                List<string> candidates = new List<string>();
                if (!string.IsNullOrEmpty(resolvedMthForExe))
                {
                    candidates.Add(resolvedMthForExe);
                }
                if (baseCands != null)
                {
                    for (int i = 0; i < baseCands.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(baseCands[i]) &&
                            !JdpaintPathDiscovery.PathsEqual(baseCands[i], resolvedMthForExe))
                        {
                            candidates.Add(baseCands[i]);
                        }
                    }
                }
                res = MethodLibrary.ReadMthTemplateChoicesWithPath(
                    candidates,
                    delegate(string msg) { EmitLog(msg); });

                if (libSnapshot == null)
                {
                    foundToolLib = ProbeToolLibraryForRedetect(detectedExeNorm);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("RedetectMethodLibraryOnUi worker failed: " + ex.Message);
                probeError = ChineseErrorFormatter.Format("", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _redetectRunning, 0);
            }

            if (_closing || _disposed) return;
            PostUi(delegate
            {
                ApplyRedetectResultOnUi(startGen, res, foundToolLib, detectedExeNorm, resolvedMthForExe, probeError);
            });
        }

        private static string ProbeRunningJdpaintExePath()
        {
            WindowInfo w = Win32Input.FindMainWindow(0);
            if (w != null && Win32Defs.IsWindow(w.Main))
            {
                uint pid = Win32Input.WindowPid(w.Main);
                if (pid != 0U)
                {
                    string byPid = JdpaintPathDiscovery.TryGetProcessExePath((int)pid);
                    if (!string.IsNullOrEmpty(byPid)) return byPid;
                }
            }
            List<string> runningList = JdpaintPathDiscovery.FindRunningJdpaintExePaths();
            if (runningList != null)
            {
                for (int i = 0; i < runningList.Count; i++)
                {
                    if (!string.IsNullOrEmpty(runningList[i])) return runningList[i];
                }
            }
            return "";
        }

        private static string ProbeToolLibraryForRedetect(string detectedExeNorm)
        {
            if (!string.IsNullOrEmpty(detectedExeNorm))
            {
                string exeToolLib = JdpaintPathDiscovery.ResolveToolLibForExePath(detectedExeNorm);
                if (!string.IsNullOrEmpty(exeToolLib) && File.Exists(exeToolLib))
                {
                    return exeToolLib;
                }
            }
            List<string> toolCands = ToolLibraryReader.ToolLibraryCandidates(true);
            for (int i = 0; i < toolCands.Count; i++)
            {
                if (!string.IsNullOrEmpty(toolCands[i]) && File.Exists(toolCands[i]))
                {
                    return toolCands[i];
                }
            }
            return "";
        }

        private void ApplyRedetectResultOnUi(
            int startGen,
            MthChoicesResult res,
            string foundToolLib,
            string detectedExeNorm,
            string resolvedMthForExe,
            string probeError)
        {
            if (_closing || _disposed || _manualSelectionGeneration != startGen) return;
            if (!string.IsNullOrEmpty(probeError))
            {
                EmitLog("重新探测精雕模板库异常：" + probeError);
            }
            bool validHit = res != null && res.Choices.Count > 0 &&
                !string.IsNullOrEmpty(res.HitPath) && MethodLibrary.ValidateMthFile(res.HitPath);
            if (validHit)
            {
                _manualPinnedForExePath = "";
                _pendingManualPinOnFirstProbe = false;
                ClearMthParseCache();
                try
                {
                    ToolLibraryReader.ClearSavedMthPath();
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("Redetect ClearSavedMthPath failed: " + ex.Message);
                }
                if (_library == null && !string.IsNullOrEmpty(foundToolLib))
                {
                    LoadToolLibrary(foundToolLib);
                }
                _lastFollowedExePath = detectedExeNorm;
                JdpaintPathDiscovery.ActiveRunningExePath = detectedExeNorm;
                bool isFollowing = !string.IsNullOrEmpty(resolvedMthForExe) &&
                    JdpaintPathDiscovery.PathsEqual(res.HitPath, resolvedMthForExe);
                ApplyMthChoicesResultOnUi(res, isFollowing);
                EmitLog("重新探测精雕模板库完成：" + res.HitPath + (isFollowing ? "（已恢复自动跟随）" : ""));
                return;
            }

            if (_library == null && !string.IsNullOrEmpty(foundToolLib))
            {
                LoadToolLibrary(foundToolLib);
            }
            EmitLog("未自动探测到其他精雕模板库，已保留当前设置。");
            LoadCachedNativeTemplates();
            UpdateMethodStatus();
            InvalidateOrRebuildPreview();
            PushLibraryInfoToSettingsForm();
            RaiseStateChanged();
        }

        public void ReadNativeTemplates(bool auto, bool forceWindowProbe)
        {
            if (_busy) return;
            MthChoicesResult res = ReadMthChoicesCached();
            if (res.Choices.Count > 0)
            {
                _activeMthPath = res.HitPath;
                ApplyNativeChoices(res.Choices);
                UpdateMethodStatus();
                InvalidateOrRebuildPreview();
                if (!forceWindowProbe)
                {
                    if (!auto)
                    {
                        EmitLog(string.Format(
                            CultureInfo.InvariantCulture,
                            "已从本地模板库刷新 {0} 个精雕模板（未打断精雕窗口）。",
                            res.Choices.Count));
                    }
                    return;
                }
            }

            StartBackgroundTask("probe_templates", delegate
            {
                WindowInfo w = Win32Input.FindMainWindow(0);
                if (w == null || !Win32Defs.IsWindow(w.Main))
                {
                    throw new TemplateError("未检测到 JDPaint 5.21 主窗口。");
                }
                List<TemplateItem> rawItems;
                List<string> probed = PathTemplate.ProbeTemplates(
                    w, 12.0, delegate(string m) { EmitLog(m); }, out rawItems);
                return probed;
            }, delegate(object resultObj)
            {
                List<string> probed = resultObj as List<string>;
                if (probed != null && probed.Count > 0)
                {
                    SetNativeChoiceValues(probed, _selectedTemplate);
                    SetRunStatus("已从精雕刷新 " + probed.Count.ToString(CultureInfo.InvariantCulture) + " 个模板。", STATUS_SUCCESS);
                }
            }, "正在读取精雕路径模板列表…");
        }

        public void CalibrateNativeTemplate()
        {
            if (_busy) return;
            string tplName = ResolveExecutionTemplateName();
            if (string.IsNullOrEmpty(tplName))
            {
                SetRunStatus("请先选择一个精雕模板后再核对。", STATUS_WARNING);
                return;
            }
            if (PathTemplateWizardOps.WizardBridge == null)
            {
                SetRunStatus("当前暂未连接精雕设置窗口，暂时无法核对模板参数。", STATUS_WARNING);
                EmitLog("核对精雕已跳过：未连接精雕设置窗口。");
                return;
            }
            ToolLibrary lib = _library;
            StartBackgroundTask("calibrate_template", delegate
            {
                WindowInfo w = Win32Input.FindMainWindow(0);
                if (w == null || !Win32Defs.IsWindow(w.Main))
                {
                    throw new TemplateError("未检测到 JDPaint 5.21 主窗口。");
                }
                return PathTemplate.ReadTemplateWizardDetails(w, tplName, lib, 20.0, delegate(string m) { EmitLog(m); });
            }, delegate(object resultObj)
            {
                Dictionary<string, object> details = resultObj as Dictionary<string, object>;
                if (details != null)
                {
                    RebuildPreview();
                    SetRunStatus("已从精雕实机核对模板“" + tplName + "”参数（只读，未修改模板）。", STATUS_SUCCESS);
                    EmitLog("[完成] 精雕模板“" + tplName + "”实机参数核对完成。");
                }
            }, "正在从精雕编辑向导只读核对模板“" + tplName + "”…");
        }

        public void GenerateToolpaths(string source)
        {
            if (_busy)
            {
                if (source == "hotkey") EmitLog("[快捷键] 正在处理上一条刀路，请稍候…");
                return;
            }
            string tplName = ResolveExecutionTemplateName();
            if (string.IsNullOrEmpty(tplName))
            {
                ParameterError err = new ParameterError("当前没有选择精雕模板。请从首页“精雕模板”下拉菜单选择，或点“刷新模板”。");
                RaiseFaultAdvice(ChineseErrorFormatter.FormatMessage("", err.Message), false);
                return;
            }
            _lastWorkerSource = string.IsNullOrEmpty(source) ? "card" : source;
            _cancelRequested = false;
            JdpaintCancelState.Clear();
            EmitLog("[精雕生成] 触发来源=" + _lastWorkerSource + "，目标模板=“" + tplName + "”");

            StartBackgroundTask("generate_template", delegate
            {
                WindowInfo w = null;
                IntPtr cachedMain = StartpointClick.CachedJdpaintMainWindow();
                if (cachedMain != IntPtr.Zero && Win32Defs.IsWindow(cachedMain) && Win32Input.IsVisible(cachedMain))
                {
                    string cachedTitle = Win32Input.WindowText(cachedMain);
                    uint cachedPid = Win32Input.WindowPid(cachedMain);
                    if (!string.IsNullOrEmpty(cachedTitle) && Win32Input.TitleIsJdpaint521(cachedTitle) && cachedPid != 0)
                    {
                        WindowInfo candidate = new WindowInfo(cachedMain, IntPtr.Zero, cachedTitle, cachedPid);
                        try
                        {
                            Win32Input.EnsureSameDrawing(candidate);
                            w = candidate;
                        }
                        catch (WindowError ex)
                        {
                            Trace.TraceInformation("Cached JDPaint window invalid, falling back: " + ex.Message);
                            w = null;
                        }
                    }
                }
                if (w == null)
                {
                    w = Win32Input.FindMainWindow(0);
                    if (w == null || !Win32Defs.IsWindow(w.Main))
                    {
                        throw new TemplateError("未检测到 JDPaint 5.21 主窗口，请先打开图纸并选中图形。");
                    }
                    Win32Input.EnsureSameDrawing(w);
                }
                return PathTemplate.ApplyTemplate(
                    w,
                    tplName,
                    240.0,
                    delegate(string m) { EmitLog(m); },
                    delegate { return _cancelRequested || JdpaintCancelState.Requested(); });
            }, delegate(object resultObj)
            {
                TemplateApplyResult res = resultObj as TemplateApplyResult;
                string selText = (res != null && res.Selection.HasValue)
                    ? (res.Selection.Value.ToString(CultureInfo.InvariantCulture) + " 个对象")
                    : "未知";
                SetRunStatus("[完成] 刀路已生成：模板“" + tplName + "”，选择=" + selText, STATUS_SUCCESS);
                EmitLog("[完成] 精雕模板生成完成：模板=" + tplName + "，选择=" + selText);
                if (_hotkeyPending > 0)
                {
                    _hotkeyPending = 0;
                    long nowTicks = DateTime.UtcNow.Ticks;
                    if (nowTicks - _hotkeyLastTriggerTicks >= TimeSpan.TicksPerMillisecond * 500)
                    {
                        _hotkeyLastTriggerTicks = nowTicks;
                        GenerateToolpaths("hotkey");
                    }
                }
            }, "正在精雕中应用模板“" + tplName + "”…");
        }

        public void RequestCancel()
        {
            _cancelRequested = true;
            _hotkeyPending = 0;
            JdpaintCancelState.Request();
            EmitLog("!! 已请求中断精雕任务，正在退出等待并检查残留向导…");
            SetRunStatus("正在中断精雕任务…", STATUS_WARNING);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    WindowInfo win = Win32Input.FindMainWindow(0);
                    if (win == null || !Win32Defs.IsWindow(win.Main)) return;
                    IntPtr dialog = ToolpathWizardBridge.Instance.FindOpenWizard(win);
                    if (dialog != IntPtr.Zero)
                    {
                        IToolpathWizardSession session = ToolpathWizardBridge.Instance.CreateWizardSession(win, dialog);
                        if (session != null)
                        {
                            session.Cancel();
                            EmitLog("  已关闭精雕残留路径向导。");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("RequestCancel wizard close failed: " + ex.Message);
                    EmitLog(ChineseErrorFormatter.Format("  检查或关闭精雕残留路径向导时出错：", ex));
                }
            });
        }

        public string ResolveExecutionTemplateName()
        {
            string name = (_selectedTemplate ?? "").Trim();
            if (!string.IsNullOrEmpty(name)) return name;
            name = (_config.NativeTemplate ?? "").Trim();
            if (!string.IsNullOrEmpty(name)) return name;
            Scheme s = FindScheme(_activeSchemeName);
            if (s != null)
            {
                return !string.IsNullOrEmpty(s.NativeTemplate) ? s.NativeTemplate : s.Name;
            }
            return "";
        }

        private delegate object WorkerBody();
        private delegate void WorkerSuccess(object result);

        private void StartBackgroundTask(string mode, WorkerBody body, WorkerSuccess onSuccess, string statusText)
        {
            _cancelRequested = false;
            JdpaintCancelState.Clear();
            _lastRunOutcome = "ok";
            SetBusy(true);
            SetRunStatus(statusText, STATUS_INFO);

            ThreadPool.QueueUserWorkItem(delegate
            {
                object result = null;
                Exception error = null;
                try
                {
                    result = body();
                }
                catch (Exception ex)
                {
                    error = ex;
                }

                PostUi(delegate
                {
                    if (_closing) return;
                    if (error != null)
                    {
                        _lastRunOutcome = _cancelRequested ? "warning" : "error";
                        SetBusy(false);
                        string fmtErr = ChineseErrorFormatter.Format("", error);
                        string shortErr = FirstLine(fmtErr);
                        Trace.TraceWarning("JDPaint background task (" + mode + ") failed: " + error.Message);
                        EmitLog(ChineseErrorFormatter.Format("执行失败（" + mode + "）：", error));
                        if (mode == "generate_template" && !_cancelRequested)
                        {
                            RaiseFaultAdvice(fmtErr, false);
                        }
                        else
                        {
                            SetRunStatus("执行失败：" + shortErr, STATUS_DANGER);
                        }
                        return;
                    }
                    _lastRunOutcome = "ok";
                    SetBusy(false);
                    if (onSuccess != null) onSuccess(result);
                });
            });
        }

        private void RaiseFaultAdvice(string errorText, bool showDialog)
        {
            string shortErr = FirstLine(ChineseErrorFormatter.FormatMessage("", errorText));
            if (shortErr.Length > 120) shortErr = shortErr.Substring(0, 120) + "...";
            FaultAdvice advice = new FaultAdvice();
            advice.TaskName = "jdpaint_samecolor";
            advice.Title = "精雕同色出刀路：任务执行出错";
            advice.Reason = "精雕刀路生成失败：" + shortErr;
            advice.Steps.Add("确认 JDPaint 5.21 已打开图纸并选中至少 1 个图形；");
            advice.Steps.Add("在参数设置中重新检测精雕模板库与刀具库；");
            advice.Steps.Add("点击下方“查看运行日志”查看详细排查信息。");
            advice.TechnicalDetail = shortErr;
            advice.Severity = "danger";

            SetRunStatus(shortErr + "（点击底部状态条查看详情）", STATUS_DANGER);
            EmitLog("[精雕生成] " + shortErr);

            EventHandler<JdpaintFaultAdviceEventArgs> h = FaultAdviceRaised;
            if (h != null) h(this, new JdpaintFaultAdviceEventArgs(advice, showDialog));
            if (_attachedMainForm != null && !_attachedMainForm.IsDisposed)
            {
                MainForm target = _attachedMainForm;
                PostUi(delegate
                {
                    if (target != null && !target.IsDisposed)
                    {
                        target.SetFaultAdvice(advice, showDialog);
                    }
                });
            }
        }

        private static string FirstLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return "未知错误";
            int idx = text.IndexOf('\n');
            string line = idx >= 0 ? text.Substring(0, idx) : text;
            return line.Trim();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _closing = true;
            _cancelRequested = true;
            SetDirectClickMode(false, "dispose");
            BeginShutdown();
            if (!_shutdownWaited)
            {
                WaitMonitorsStopped(600);
            }
            AttachMainForm(null);
        }
    }
}
