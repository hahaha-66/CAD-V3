using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using PureCS.Contracts;
using PureCS.Jdpaint;

namespace PureCS.App.Host
{
    public delegate void CadHotkeyTriggerHandler(string taskId);
    public delegate void CadHotkeyStatusChangedHandler(string statusText, string statusLevel);

    /// <summary>
    /// Manages the global AutoCAD-scoped hotkey for Task 8 (clean_impurity).
    /// Mirrored 1:1 from V2 src/gui_cad_hotkeys.py.
    /// Compatible with C# 2.0 / .NET Framework 2.0 and Windows XP SP3.
    /// </summary>
    public sealed class CadHotkeyController : IDisposable
    {
        public const string CleanImpurityTaskId = "clean_impurity";
        public const int CleanImpurityHotkeyId = 1091;

        public const string LevelOk = "ok";
        public const string LevelMuted = "muted";
        public const string LevelDanger = "danger";

        private readonly object _sync = new object();
        private HotkeyManager _hotkeyManager;
        private HotkeyManager _stoppingManager;
        private string _currentCanonical = "";
        private bool _isRegistered = false;
        private string _statusText = "● 未初始化";
        private string _statusLevel = LevelMuted;
        private volatile bool _disposed = false;

        public event CadHotkeyTriggerHandler Triggered;
        public event CadHotkeyStatusChangedHandler StatusChanged;

        public string CurrentCanonical
        {
            get { lock (_sync) { return _currentCanonical; } }
        }

        public bool IsRegistered
        {
            get { lock (_sync) { return _isRegistered; } }
        }

        public string StatusText
        {
            get { lock (_sync) { return _statusText; } }
        }

        public string StatusLevel
        {
            get { lock (_sync) { return _statusLevel; } }
        }

        public void ApplySettings(Dictionary<string, object> settings)
        {
            string statusText = null;
            string statusLevel = null;
            HotkeyManager oldMgr = null;
            HotkeyManager mgrToStart = null;
            string cadText = null;

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                string rawCadHotkey = ReadCleanImpurityHotkey(settings);
                cadText = SettingsSchema.NormalizeCleanImpurityHotkey(rawCadHotkey);
                cadText = (cadText ?? "").Trim();

                if (cadText.Length == 0)
                {
                    oldMgr = DetachManagerUnlocked();
                    _currentCanonical = "";
                    _isRegistered = false;
                    _statusText = "● 已停用";
                    _statusLevel = LevelMuted;
                    statusText = _statusText;
                    statusLevel = _statusLevel;
                }
                else
                {
                    ParsedHotkey cadParsed = HotkeyManager.ParseHotkey(cadText);
                    string jdCanonical = ReadJdpaintCanonicalHotkey(settings);

                    if (!string.IsNullOrEmpty(cadParsed.Canonical) &&
                        !string.IsNullOrEmpty(jdCanonical) &&
                        string.Equals(cadParsed.Canonical, jdCanonical, StringComparison.OrdinalIgnoreCase))
                    {
                        oldMgr = DetachManagerUnlocked();
                        _currentCanonical = "";
                        _isRegistered = false;
                        _statusText = "● 冲突：快捷键 " + cadParsed.Canonical + " 与精雕全局热键重复，请更换按键";
                        _statusLevel = LevelDanger;
                        statusText = _statusText;
                        statusLevel = _statusLevel;
                    }
                    else if (_isRegistered &&
                             _hotkeyManager != null &&
                             _hotkeyManager.IsActive &&
                             !string.IsNullOrEmpty(cadParsed.Canonical) &&
                             string.Equals(_currentCanonical, cadParsed.Canonical, StringComparison.OrdinalIgnoreCase))
                    {
                        statusText = _statusText;
                        statusLevel = _statusLevel;
                    }
                    else
                    {
                        oldMgr = DetachManagerUnlocked();
                        _isRegistered = false;
                        mgrToStart = new HotkeyManager(
                            OnRawTriggered,
                            HotkeyManager.IsAutocadForeground,
                            CleanImpurityHotkeyId,
                            OnManagerError);
                    }
                }
            }

            if (oldMgr != null)
            {
                StopManager(oldMgr);
            }

            if (mgrToStart != null)
            {
                bool disposedNow = false;
                lock (_sync)
                {
                    if (_disposed)
                    {
                        disposedNow = true;
                    }
                    else
                    {
                        if (_hotkeyManager != null)
                        {
                            oldMgr = DetachManagerUnlocked();
                        }
                        else
                        {
                            oldMgr = null;
                        }
                        _hotkeyManager = mgrToStart;
                    }
                }
                if (disposedNow)
                {
                    mgrToStart.MarkShuttingDown();
                    return;
                }
                if (oldMgr != null)
                {
                    StopManager(oldMgr);
                }

                HotkeyStartResult res = mgrToStart.Start(cadText);
                HotkeyManager failedMgr = null;
                bool supersededOrDisposed = false;
                lock (_sync)
                {
                    if (_disposed || _hotkeyManager != mgrToStart)
                    {
                        supersededOrDisposed = true;
                        if (_hotkeyManager == mgrToStart)
                        {
                            _hotkeyManager = null;
                        }
                    }
                    else if (res.Success)
                    {
                        _currentCanonical = res.Canonical;
                        _isRegistered = true;
                        _statusText = "● 已就绪：" + res.Canonical + "（在 AutoCAD 窗口中直接按此键触发）";
                        _statusLevel = LevelOk;
                        statusText = _statusText;
                        statusLevel = _statusLevel;
                    }
                    else
                    {
                        failedMgr = DetachManagerUnlocked();
                        _currentCanonical = res.Canonical ?? "";
                        _isRegistered = false;
                        string reason = string.IsNullOrEmpty(res.Message)
                            ? "可能已被其他软件占用，请换键"
                            : res.Message;
                        _statusText = "● 注册失败：" + reason;
                        _statusLevel = LevelDanger;
                        statusText = _statusText;
                        statusLevel = _statusLevel;
                    }
                }

                if (supersededOrDisposed)
                {
                    StopManager(mgrToStart);
                    return;
                }
                if (failedMgr != null)
                {
                    StopManager(failedMgr);
                }
            }

            RaiseStatusChanged(statusText, statusLevel);
        }

        /// <summary>
        /// Computes preview status from settings without calling Win32 RegisterHotKey.
        /// Used in offline/smoke modes.
        /// </summary>
        public void SetPreviewStatus(Dictionary<string, object> settings)
        {
            string statusText;
            string statusLevel;

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                string cadText = SettingsSchema.NormalizeCleanImpurityHotkey(ReadCleanImpurityHotkey(settings));
                cadText = (cadText ?? "").Trim();
                if (cadText.Length == 0)
                {
                    _currentCanonical = "";
                    _isRegistered = false;
                    _statusText = "● 已停用";
                    _statusLevel = LevelMuted;
                }
                else
                {
                    ParsedHotkey cadParsed = HotkeyManager.ParseHotkey(cadText);
                    string jdCanonical = ReadJdpaintCanonicalHotkey(settings);
                    if (!string.IsNullOrEmpty(cadParsed.Canonical) &&
                        !string.IsNullOrEmpty(jdCanonical) &&
                        string.Equals(cadParsed.Canonical, jdCanonical, StringComparison.OrdinalIgnoreCase))
                    {
                        _currentCanonical = "";
                        _isRegistered = false;
                        _statusText = "● 冲突：快捷键 " + cadParsed.Canonical + " 与精雕全局热键重复，请更换按键";
                        _statusLevel = LevelDanger;
                    }
                    else if (string.IsNullOrEmpty(cadParsed.Canonical))
                    {
                        _currentCanonical = "";
                        _isRegistered = false;
                        _statusText = "● 注册失败：无法识别按键“" + cadText + "”，请换键";
                        _statusLevel = LevelDanger;
                    }
                    else
                    {
                        _currentCanonical = cadParsed.Canonical;
                        _isRegistered = false;
                        _statusText = "● 预览（未监听）：" + cadParsed.Canonical + "（在 AutoCAD 窗口中直接按此键触发）";
                        _statusLevel = LevelMuted;
                    }
                }
                statusText = _statusText;
                statusLevel = _statusLevel;
            }

            RaiseStatusChanged(statusText, statusLevel);
        }

        private static string ReadCleanImpurityHotkey(Dictionary<string, object> settings)
        {
            if (settings != null && settings.ContainsKey("clean_impurity_hotkey"))
            {
                object raw = settings["clean_impurity_hotkey"];
                if (raw == null)
                {
                    return "";
                }
                return Convert.ToString(raw, CultureInfo.InvariantCulture);
            }
            return SettingsSchema.CLEAN_IMPURITY_DEFAULT_HOTKEY;
        }

        private static string ReadJdpaintCanonicalHotkey(Dictionary<string, object> settings)
        {
            if (settings == null || !settings.ContainsKey("jdpaint_trigger_key"))
            {
                return "";
            }
            object raw = settings["jdpaint_trigger_key"];
            if (raw == null)
            {
                return "";
            }
            string jdText = Convert.ToString(raw, CultureInfo.InvariantCulture).Trim();
            if (jdText.Length == 0)
            {
                return "";
            }
            ParsedHotkey jdParsed = HotkeyManager.ParseHotkey(jdText);
            return jdParsed.Canonical ?? "";
        }

        private void OnRawTriggered()
        {
            if (_disposed)
            {
                return;
            }
            if (!HotkeyManager.IsAutocadForeground())
            {
                return;
            }
            CadHotkeyTriggerHandler handler = Triggered;
            if (handler != null)
            {
                try
                {
                    handler(CleanImpurityTaskId);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("CadHotkeyController Triggered handler error: " + ex.Message);
                }
            }
        }

        private void OnManagerError(bool isError, string message)
        {
            string statusText;
            string statusLevel;

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
                if (isError)
                {
                    _isRegistered = false;
                    string reason = string.IsNullOrEmpty(message)
                        ? "可能已被其他软件占用，请换键"
                        : message;
                    _statusText = "● 注册失败：" + reason;
                    _statusLevel = LevelDanger;
                    Trace.TraceWarning("CadHotkeyController registration warning: " + reason);
                }
                else
                {
                    _isRegistered = true;
                    _statusText = "● 已就绪：" + _currentCanonical + "（在 AutoCAD 窗口中直接按此键触发）";
                    _statusLevel = LevelOk;
                    Trace.TraceInformation("CadHotkeyController recovered: " + _currentCanonical);
                }
                statusText = _statusText;
                statusLevel = _statusLevel;
            }

            RaiseStatusChanged(statusText, statusLevel);
        }

        private void RaiseStatusChanged(string statusText, string statusLevel)
        {
            CadHotkeyStatusChangedHandler handler = StatusChanged;
            if (handler != null)
            {
                try
                {
                    handler(statusText, statusLevel);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("CadHotkeyController StatusChanged handler error: " + ex.Message);
                }
            }
        }

        private HotkeyManager DetachManagerUnlocked()
        {
            HotkeyManager mgr = _hotkeyManager;
            _hotkeyManager = null;
            return mgr;
        }

        private static void StopManager(HotkeyManager mgr)
        {
            if (mgr != null)
            {
                try
                {
                    mgr.MarkShuttingDown();
                    mgr.Stop();
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("CadHotkeyController HotkeyManager.Stop failed: " + ex.Message);
                }
            }
        }

        public void BeginStop()
        {
            HotkeyManager mgr;
            lock (_sync)
            {
                _disposed = true;
                _isRegistered = false;
                mgr = DetachManagerUnlocked();
                if (mgr != null && _stoppingManager == null)
                {
                    _stoppingManager = mgr;
                }
            }
            if (mgr != null)
            {
                try
                {
                    mgr.MarkShuttingDown();
                    mgr.BeginStop();
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("CadHotkeyController HotkeyManager.BeginStop failed: " + ex.Message);
                }
            }
        }

        public bool WaitStopped(int timeoutMs)
        {
            HotkeyManager mgr;
            lock (_sync)
            {
                mgr = _stoppingManager;
                _stoppingManager = null;
            }
            if (mgr == null)
            {
                return true;
            }
            try
            {
                return mgr.WaitStopped(timeoutMs);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("CadHotkeyController HotkeyManager.WaitStopped failed: " + ex.Message);
                return false;
            }
        }

        public void Dispose()
        {
            BeginStop();
            WaitStopped(500);
        }
    }
}
