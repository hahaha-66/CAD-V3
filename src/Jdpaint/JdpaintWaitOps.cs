using System;
using System.Diagnostics;
using System.Globalization;

namespace PureCS.Jdpaint
{
    public delegate bool JdpaintWaitPredicate();

    public sealed class JdpaintWaitOptions
    {
        private IntPtr _guardHwnd;
        private double _timeoutSeconds;
        private double _pollSeconds = 0.02;
        private string _actionName = string.Empty;
        private double _progressIntervalSeconds;
        private JdpaintLogCallback _progressLog;

        public IntPtr GuardHwnd
        {
            get { return _guardHwnd; }
            set { _guardHwnd = value; }
        }

        public double TimeoutSeconds
        {
            get { return _timeoutSeconds; }
            set { _timeoutSeconds = value; }
        }

        public double PollSeconds
        {
            get { return _pollSeconds; }
            set { _pollSeconds = value; }
        }

        public string ActionName
        {
            get { return _actionName; }
            set { _actionName = value ?? string.Empty; }
        }

        public double ProgressIntervalSeconds
        {
            get { return _progressIntervalSeconds; }
            set { _progressIntervalSeconds = value; }
        }

        public JdpaintLogCallback ProgressLog
        {
            get { return _progressLog; }
            set { _progressLog = value; }
        }
    }

    public static class JdpaintWaitOps
    {
        public static bool WaitUntil(JdpaintWaitPredicate predicate, JdpaintWaitOptions options)
        {
            JdpaintWaitOptions effective = options ?? new JdpaintWaitOptions();
            string action = string.IsNullOrEmpty(effective.ActionName) ? "等待精雕响应" : effective.ActionName;
            string cancelMessage = "已中断：" + action;
            double safeTimeout = effective.TimeoutSeconds > 0.0 ? effective.TimeoutSeconds : 0.0;
            double safePoll = effective.PollSeconds > 0.0 ? effective.PollSeconds : 0.02;
            double lastProgress = 0.0;
            Stopwatch sw = Stopwatch.StartNew();

            while (true)
            {
                JdpaintCancelState.Check(cancelMessage);

                if (effective.GuardHwnd != IntPtr.Zero && !Win32Input.IsWindow(effective.GuardHwnd))
                {
                    throw new WindowError(string.Format(
                        CultureInfo.InvariantCulture,
                        "精雕窗口已关闭，已停止{0}（主窗句柄=0x{1:X}）。",
                        action,
                        effective.GuardHwnd.ToInt64()));
                }

                if (predicate == null)
                {
                    return false;
                }

                if (predicate())
                {
                    return true;
                }

                double elapsed = sw.Elapsed.TotalSeconds;
                double remaining = safeTimeout - elapsed;
                if (remaining <= 0.0)
                {
                    return false;
                }

                if (effective.ProgressLog != null &&
                    effective.ProgressIntervalSeconds > 0.0 &&
                    (elapsed - lastProgress) >= effective.ProgressIntervalSeconds)
                {
                    lastProgress = elapsed;
                    try
                    {
                        effective.ProgressLog(string.Format(
                            CultureInfo.InvariantCulture,
                            "仍在{0}（已等待 {1:0.0} 秒）",
                            action,
                            elapsed));
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.wait_ops.progress_log", ex);
                    }
                }

                double waitSec = safePoll < remaining ? safePoll : remaining;
                if (JdpaintCancelState.Sleep(waitSec))
                {
                    JdpaintCancelState.Check(cancelMessage);
                }
            }
        }

        public static string CaptureWindowDiagnostics(IntPtr mainHwnd)
        {
            string mainPart;
            if (mainHwnd == IntPtr.Zero)
            {
                mainPart = "主窗=无";
            }
            else
            {
                try
                {
                    bool alive = Win32Input.IsWindow(mainHwnd);
                    bool enabled = alive && Win32Input.IsEnabled(mainHwnd);
                    uint pid = alive ? Win32Input.WindowPid(mainHwnd) : 0U;
                    mainPart = string.Format(
                        CultureInfo.InvariantCulture,
                        "主窗句柄=0x{0:X}, 存活={1}, 可用={2}, PID={3}",
                        mainHwnd.ToInt64(),
                        alive ? "是" : "否",
                        enabled ? "是" : "否",
                        pid);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.wait_ops.diag_main", ex);
                    mainPart = string.Format(
                        CultureInfo.InvariantCulture,
                        "主窗句柄=0x{0:X}（状态读取失败）",
                        mainHwnd.ToInt64());
                }
            }

            string fgPart;
            try
            {
                IntPtr fgHwnd = Win32Defs.GetForegroundWindow();
                if (fgHwnd == IntPtr.Zero)
                {
                    fgPart = "前台窗=无";
                }
                else
                {
                    uint fgPid = Win32Input.WindowPid(fgHwnd);
                    string fgTitle = Win32Input.WindowText(fgHwnd);
                    if (fgTitle.Length > 80)
                    {
                        fgTitle = fgTitle.Substring(0, 80) + "...";
                    }
                    fgPart = string.Format(
                        CultureInfo.InvariantCulture,
                        "前台窗句柄=0x{0:X}, PID={1}, 标题=\"{2}\"",
                        fgHwnd.ToInt64(),
                        fgPid,
                        fgTitle);
                }
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.wait_ops.diag_fg", ex);
                fgPart = "前台窗=读取失败";
            }

            return mainPart + "；" + fgPart;
        }

        public static string BuildTimeoutMessage(string actionName, double elapsedSeconds, IntPtr mainHwnd)
        {
            string label = string.IsNullOrEmpty(actionName) ? "等待精雕响应" : actionName;
            double safeElapsed = elapsedSeconds < 0.0 ? 0.0 : elapsedSeconds;
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}超时（已等待 {1:0.0} 秒）。{2}",
                label,
                safeElapsed,
                CaptureWindowDiagnostics(mainHwnd));
        }

        public static void SafeCancelIfAlive(IntPtr mainHwnd)
        {
            if (mainHwnd == IntPtr.Zero)
            {
                return;
            }
            try
            {
                if (!Win32Input.IsWindow(mainHwnd))
                {
                    return;
                }
                Win32Defs.PostMessageW(mainHwnd, Win32Defs.WM_CANCELMODE, UIntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.wait_ops.safe_cancel", ex);
            }
        }
    }
}
