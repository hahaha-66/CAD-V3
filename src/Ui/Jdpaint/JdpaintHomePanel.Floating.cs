using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using PureCS.Jdpaint;

namespace PureCS.Ui.Jdpaint
{
    public delegate void JdpaintPresenceChangedHandler(bool jdpaintOpened);

    public sealed partial class JdpaintHomePanel
    {
        private const int FLOATING_POLL_INITIAL_MS = 200;
        private const int FLOATING_POLL_INTERVAL_MS = 1200;
        private const int STATUS_PROBE_EVERY_TICKS = 3;
        private const int DIRECT_FOCUS_POLL_MS = 300;
        private const long DIRECT_GRACE_TICKS = TimeSpan.TicksPerMillisecond * 650;

        private System.Windows.Forms.Timer _floatingPollTimer;
        private System.Windows.Forms.Timer _directFocusTimer;
        private int _floatingPollTicks = 0;
        private int _floatingBarProbeRunning = 0;
        private bool _floatingPollActive = false;
        private bool _isUiSmoke = false;
        private bool _hasPolledJdpaintPresence = false;
        private bool _lastJdpaintWindowOpen = false;

        public event JdpaintPresenceChangedHandler JdpaintWindowPresenceChanged;

        public void SetUiSmokeMode(bool isUiSmoke)
        {
            _isUiSmoke = isUiSmoke;
        }

        /// <summary>
        /// Starts the lightweight 1200ms floating-bar visibility &amp; JDPaint status poll timer (live mode only).
        /// Mirrored 1:1 from V2 floating_bar_mixin.py:_start_floating_bar_poll / _floating_bar_poll_tick.
        /// </summary>
        public void StartFloatingBarPoll()
        {
            if (IsDisposed || _floatingPollActive) return;
            _floatingPollActive = true;
            _floatingPollTicks = 0;
            if (_floatingPollTimer == null)
            {
                _floatingPollTimer = new System.Windows.Forms.Timer();
                _floatingPollTimer.Tick += OnFloatingPollTick;
            }
            _floatingPollTimer.Interval = FLOATING_POLL_INITIAL_MS;
            _floatingPollTimer.Start();
        }

        public void StopFloatingBarPoll()
        {
            _floatingPollActive = false;
            if (_floatingPollTimer != null)
            {
                try
                {
                    _floatingPollTimer.Stop();
                    _floatingPollTimer.Dispose();
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("StopFloatingBarPoll error: " + ex.Message);
                }
                _floatingPollTimer = null;
            }
        }

        private void OnFloatingPollTick(object sender, EventArgs e)
        {
            if (IsDisposed || !_floatingPollActive)
            {
                StopFloatingBarPoll();
                return;
            }
            if (_floatingPollTimer != null && _floatingPollTimer.Interval != FLOATING_POLL_INTERVAL_MS)
            {
                _floatingPollTimer.Interval = FLOATING_POLL_INTERVAL_MS;
            }

            _floatingPollTicks++;
            bool onStatusTick = (_floatingPollTicks == 1 || (_floatingPollTicks % STATUS_PROBE_EVERY_TICKS) == 0);
            bool activeView = _lastJdpaintWindowOpen || Visible;

            // Non-intrusive Method.mth timestamp check (mirrors V2 _sync_from_mth_if_changed).
            if (!_controller.IsBusy && activeView)
            {
                _controller.SyncFromMthIfChanged();
            }

            // Refresh JDPaint connection indicator roughly every 3.6s (matches V2 3500ms poll).
            if (onStatusTick)
            {
                _controller.RefreshJdpaintStatusAsync(false);
            }

            if (_isUiSmoke)
            {
                HideFloatingBar();
                return;
            }

            // Always probe JDPaint main window presence regardless of FloatingBarEnabled.
            IntPtr cached = IntPtr.Zero;
            try
            {
                cached = StartpointClick.CachedJdpaintMainWindow();
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("CachedJdpaintMainWindow probe error: " + ex.Message);
                cached = IntPtr.Zero;
            }
            if (cached != IntPtr.Zero)
            {
                HandleJdpaintPresenceProbeResult(true);
                return;
            }

            // Throttle window probing to every 3.6s when JDPaint is closed and JDPaint page is hidden.
            if (!activeView && !onStatusTick)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref _floatingBarProbeRunning, 1, 0) != 0)
            {
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                bool opened = false;
                try
                {
                    opened = (StartpointClick.FindJdpaintMainWindow() != IntPtr.Zero);
                }
                catch (Exception ex)
                {
                    Trace.TraceInformation("FindJdpaintMainWindow poll error: " + ex.Message);
                    opened = false;
                }
                finally
                {
                    Interlocked.Exchange(ref _floatingBarProbeRunning, 0);
                }
                if (IsDisposed || !_floatingPollActive) return;
                InvokeUiSafe(delegate { HandleJdpaintPresenceProbeResult(opened); });
            });
        }

        private void HandleJdpaintPresenceProbeResult(bool opened)
        {
            if (IsDisposed || !_floatingPollActive || _isUiSmoke) return;

            bool firstPoll = !_hasPolledJdpaintPresence;
            bool prevOpen = _lastJdpaintWindowOpen;
            _hasPolledJdpaintPresence = true;
            _lastJdpaintWindowOpen = opened;

            if (opened && !prevOpen)
            {
                _controller.SetFloatingBarEnabled(true, false);
                SyncFloatingBarVisibility(true);
                RaiseJdpaintWindowPresenceChanged(true);
                return;
            }

            if (!opened && (prevOpen || firstPoll))
            {
                _controller.SetDirectClickMode(false, "jdpaint_closed");
                HideFloatingBar();
                if (prevOpen)
                {
                    RaiseJdpaintWindowPresenceChanged(false);
                }
                return;
            }

            if (!opened || !_controller.FloatingBarEnabled)
            {
                HideFloatingBar();
                return;
            }

            if (_floatingBar != null && !_floatingBar.IsDisposed && _floatingBar.Visible)
            {
                return;
            }

            SyncFloatingBarVisibility(true);
        }

        private void RaiseJdpaintWindowPresenceChanged(bool opened)
        {
            JdpaintPresenceChangedHandler handler = JdpaintWindowPresenceChanged;
            if (handler != null)
            {
                handler(opened);
            }
        }

        public JdpaintFloatingBarForm EnsureFloatingBar()
        {
            if (_floatingBar == null || _floatingBar.IsDisposed)
            {
                _floatingBar = new JdpaintFloatingBarForm(
                    _controller.Config.FloatingBarX,
                    _controller.Config.FloatingBarY);
                _floatingBar.TemplateSelected += delegate(object s, JdpaintTemplateSelectedEventArgs e)
                {
                    _controller.SetSelectedTemplate(e.TemplateName, true);
                };
                _floatingBar.DirectClickToggleRequested += delegate
                {
                    _controller.SetDirectClickMode(!_controller.IsDirectClickMode, "button");
                };
                _floatingBar.CloseRequested += delegate
                {
                    _controller.SetFloatingBarEnabled(false, true);
                    HideFloatingBar();
                    SyncFromController();
                };
                _floatingBar.PositionChanged += delegate(object s, JdpaintPositionEventArgs e)
                {
                    _controller.SaveFloatingBarPosition(e.X, e.Y);
                };
                SyncFloatingBarState();
            }
            return _floatingBar;
        }

        private void HideFloatingBar()
        {
            _controller.SetDirectClickMode(false, "floating_hidden");
            StopDirectFocusTimer();
            if (_floatingBar == null || _floatingBar.IsDisposed) return;
            try
            {
                if (_floatingBar.Visible)
                {
                    _floatingBar.Hide();
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("HideFloatingBar error: " + ex.Message);
            }
        }

        /// <summary>
        /// Synchronizes floating-bar visibility 1:1 with V2 floating_bar_mixin.py:sync_floating_bar_visibility.
        /// Shows the bar ONLY when FloatingBarEnabled is true AND JDPaint 5.21 is running.
        /// </summary>
        public bool SyncFloatingBarVisibility(bool? jdpaintOpen)
        {
            if (IsDisposed) return false;
            if (InvokeRequired)
            {
                InvokeUiSafe(delegate { SyncFloatingBarVisibility(jdpaintOpen); });
                return false;
            }
            if (!_controller.FloatingBarEnabled)
            {
                HideFloatingBar();
                return false;
            }
            bool opened;
            if (jdpaintOpen.HasValue)
            {
                opened = jdpaintOpen.Value;
            }
            else
            {
                try
                {
                    opened = (StartpointClick.FindJdpaintMainWindow() != IntPtr.Zero);
                }
                catch (Exception ex)
                {
                    Trace.TraceInformation("SyncFloatingBarVisibility find window error: " + ex.Message);
                    opened = false;
                }
            }
            if (!opened)
            {
                HideFloatingBar();
                return false;
            }
            JdpaintFloatingBarForm bar = EnsureFloatingBar();
            SyncFloatingBarState();
            if (!bar.Visible)
            {
                bar.ShowNoActivate();
            }
            return true;
        }

        public bool ToggleFloatingBar(bool showWindow)
        {
            bool next = !_controller.FloatingBarEnabled;
            _controller.SetFloatingBarEnabled(next, true);
            if (!next)
            {
                HideFloatingBar();
                _controller.EmitLog("模板悬浮窗已关闭。");
            }
            else if (showWindow)
            {
                bool shown = SyncFloatingBarVisibility(null);
                if (shown)
                {
                    _controller.EmitLog("模板悬浮窗已开启并显示。");
                    _controller.SetRunStatus("模板悬浮窗已开启并显示在桌面侧边。", JdpaintWorkspaceController.STATUS_SUCCESS);
                }
                else
                {
                    _controller.EmitLog("模板悬浮窗已开启；当前未检测到 JDPaint 5.21 窗口，启动精雕后将自动显示。");
                    _controller.SetRunStatus("模板悬浮窗已开启：未检测到 JDPaint 5.21 窗口，启动精雕后将自动显示。", JdpaintWorkspaceController.STATUS_INFO);
                }
            }
            SyncFromController();
            EventHandler h = FloatingBarToggled;
            if (h != null) h(this, EventArgs.Empty);
            return next;
        }

        private void SyncFloatingBarState()
        {
            UpdateDirectFocusTimer();
            if (_floatingBar == null || _floatingBar.IsDisposed) return;
            _floatingBar.SetChoices(_controller.NativeTemplateLabels, _controller.SelectedTemplate);
            _floatingBar.SetTriggerStatus(
                _controller.ClickStartpointEnabled,
                _controller.IsHotkeyPaused,
                _controller.EffectiveTriggerKey);
            _floatingBar.SetDirectClickMode(_controller.IsDirectClickMode);
        }

        private void UpdateDirectFocusTimer()
        {
            if (!_controller.IsDirectClickMode || IsDisposed)
            {
                StopDirectFocusTimer();
                return;
            }
            if (_directFocusTimer == null)
            {
                _directFocusTimer = new System.Windows.Forms.Timer();
                _directFocusTimer.Interval = DIRECT_FOCUS_POLL_MS;
                _directFocusTimer.Tick += OnDirectFocusTick;
            }
            if (!_directFocusTimer.Enabled)
            {
                _directFocusTimer.Start();
            }
        }

        private void StopDirectFocusTimer()
        {
            if (_directFocusTimer != null)
            {
                try
                {
                    _directFocusTimer.Stop();
                    _directFocusTimer.Dispose();
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("StopDirectFocusTimer error: " + ex.Message);
                }
                _directFocusTimer = null;
            }
        }

        private void OnDirectFocusTick(object sender, EventArgs e)
        {
            if (IsDisposed || !_controller.IsDirectClickMode)
            {
                StopDirectFocusTimer();
                return;
            }
            if (_controller.IsBusy)
            {
                return;
            }
            long enabledAt = _controller.DirectClickEnabledAtTicks;
            if (enabledAt > 0 && (DateTime.UtcNow.Ticks - enabledAt) < DIRECT_GRACE_TICKS)
            {
                return;
            }
            if (_floatingBar != null && !_floatingBar.IsDisposed)
            {
                if (_floatingBar.IsTemplateDropDownOpen)
                {
                    return;
                }
                IntPtr fg = Win32Defs.GetForegroundWindow();
                if (fg != IntPtr.Zero && _floatingBar.IsHandleCreated && fg == _floatingBar.Handle)
                {
                    return;
                }
            }
            if (StartpointClick.IsJdpaintProcessForeground())
            {
                return;
            }
            _controller.SetDirectClickMode(false, "leave_jdpaint");
            StopDirectFocusTimer();
        }

        private void InvokeUiSafe(MethodInvoker action)
        {
            if (action == null || IsDisposed) return;
            if (InvokeRequired)
            {
                if (!IsHandleCreated) return;
                try
                {
                    BeginInvoke(action);
                }
                catch (ObjectDisposedException ex)
                {
                    Trace.TraceInformation("InvokeUiSafe skipped disposed control: " + ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    Trace.TraceInformation("InvokeUiSafe skipped invalid handle: " + ex.Message);
                }
                return;
            }
            action();
        }
    }
}
