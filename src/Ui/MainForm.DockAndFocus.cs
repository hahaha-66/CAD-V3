using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    public sealed partial class MainForm
    {
        private Win32WindowHelper.HostWindowRectProvider _cadRectProvider;
        private string _windowDockMode = SettingsSchema.DEFAULT_UI_WINDOW_DOCK;
        private bool _isUiSmoke = false;
        private bool _minimizedByJdpaint = false;

        public string WindowDockMode
        {
            get { return _windowDockMode; }
        }

        public void SetUiSmokeMode(bool isUiSmoke)
        {
            _isUiSmoke = isUiSmoke;
        }

        public void SetCadWindowRectProvider(Win32WindowHelper.HostWindowRectProvider provider)
        {
            _cadRectProvider = provider;
        }

        private void InitDockAndFocus()
        {
            SyncWindowDockFromSettings();
            Resize += OnDockFormResize;
            Shown += OnDockFormShown;
        }

        private void DetachDockAndFocusEvents()
        {
            Resize -= OnDockFormResize;
            Shown -= OnDockFormShown;
        }

        private void SyncWindowDockFromSettings()
        {
            string raw = GetSettingStr("ui_window_dock", SettingsSchema.DEFAULT_UI_WINDOW_DOCK);
            _windowDockMode = SettingsSchema.NormalizeWindowDock(raw);
            if (_settings != null)
            {
                _settings["ui_window_dock"] = _windowDockMode;
            }
        }

        public void ApplyWindowDock(string dockMode, bool saveSettings)
        {
            string normalized = SettingsSchema.NormalizeWindowDock(dockMode);
            _windowDockMode = normalized;
            if (_settings != null)
            {
                _settings["ui_window_dock"] = normalized;
            }
            UpdateDockButtonVisuals();
            if (saveSettings && _settingsService != null && _settings != null)
            {
                if (!_settingsService.Save(_settings))
                {
                    SetStatus("停靠位置已切换，但写入磁盘失败。", STATUS_WARNING);
                }
            }
            if (WindowState == FormWindowState.Normal && !_isUiSmoke)
            {
                RepositionToDock();
            }
        }

        public void RepositionToDock()
        {
            if (IsDisposed) return;
            Rectangle anchor = Rectangle.Empty;
            bool hasAnchor = false;
            Win32WindowHelper.HostWindowRectProvider provider = _cadRectProvider;
            if (provider != null)
            {
                try
                {
                    hasAnchor = provider(out anchor);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("RepositionToDock CAD rect provider failed: " + ex.Message);
                    hasAnchor = false;
                    anchor = Rectangle.Empty;
                }
            }
            Win32WindowHelper.ApplyDockPosition(this, _windowDockMode, anchor, hasAnchor);
        }

        public void ReturnToFrontAfterCadTask()
        {
            if (IsDisposed || _isUiSmoke || _minimizedByJdpaint) return;
            if (IsHandleCreated && InvokeRequired)
            {
                Win32WindowHelper.PostUiSafe(this, delegate { ReturnToFrontAfterCadTask(); });
                return;
            }
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            RepositionToDock();
            Win32WindowHelper.BringWindowToFrontSafe(this);
        }

        public void OnJdpaintWindowPresenceChanged(bool opened)
        {
            if (IsDisposed) return;
            if (IsHandleCreated && InvokeRequired)
            {
                Win32WindowHelper.PostUiSafe(this, delegate { OnJdpaintWindowPresenceChanged(opened); });
                return;
            }
            if (opened)
            {
                if (!_isUiSmoke && Visible && WindowState != FormWindowState.Minimized)
                {
                    _minimizedByJdpaint = true;
                    WindowState = FormWindowState.Minimized;
                }
                return;
            }

            if (_minimizedByJdpaint)
            {
                _minimizedByJdpaint = false;
                if (!_isUiSmoke)
                {
                    if (WindowState == FormWindowState.Minimized)
                    {
                        WindowState = FormWindowState.Normal;
                    }
                    RepositionToDock();
                    Win32WindowHelper.BringWindowToFrontSafe(this);
                }
            }
        }

        private void OnDockFormShown(object sender, EventArgs e)
        {
            if (!_isUiSmoke && WindowState == FormWindowState.Normal)
            {
                RepositionToDock();
            }
        }

        private void OnDockFormResize(object sender, EventArgs e)
        {
            if (WindowState != FormWindowState.Minimized && _minimizedByJdpaint)
            {
                _minimizedByJdpaint = false;
            }
        }
    }
}
