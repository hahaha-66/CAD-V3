using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/win32_input.py:83-84 (WindowError)
    public class WindowError : Exception
    {
        public WindowError(string message)
            : base(message)
        {
        }

        public WindowError(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    // V2 Source: src/jdpaint_samecolor/win32_input.py:87-94 (WindowInfo)
    public sealed class WindowInfo
    {
        private readonly IntPtr _main;
        private readonly IntPtr _canvas;
        private readonly string _title;
        private readonly uint _pid;

        public IntPtr Main { get { return _main; } }
        public IntPtr Canvas { get { return _canvas; } }
        public string Title { get { return _title; } }
        public uint Pid { get { return _pid; } }

        public WindowInfo(IntPtr main, IntPtr canvas, string title, uint pid)
        {
            _main = main;
            _canvas = canvas;
            _title = title ?? string.Empty;
            _pid = pid;
        }
    }

    /// <summary>
    /// Safe Win32 discovery and input helpers for JDPaint 5.21.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/win32_input.py (Part 1).
    /// </summary>
    public static partial class Win32Input
    {
        private static readonly uint _currentPid = Win32Defs.GetCurrentProcessId();
        private static volatile WindowInfo _lastMainWindowCache;

        // V2 Source: src/jdpaint_samecolor/win32_input.py:97-103 (initialize_dpi_awareness)
        public static void InitializeDpiAwareness()
        {
            try
            {
                Win32Defs.TrySetProcessDPIAware();
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.initialize_dpi_awareness", ex);
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:106-129 (system_dpi_scale)
        public static double SystemDpiScale()
        {
            int dpi = 96;
            try
            {
                uint sysDpi;
                if (Win32Defs.TryGetDpiForSystem(out sysDpi) && sysDpi > 0)
                {
                    dpi = (int)sysDpi;
                }
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.system_dpi_scale.sys", ex);
                dpi = 96;
            }
            if (dpi <= 0)
            {
                dpi = 96;
            }
            if (dpi == 96)
            {
                IntPtr screenDc = Win32Defs.GetDC(IntPtr.Zero);
                if (screenDc != IntPtr.Zero)
                {
                    try
                    {
                        int cap = Win32Defs.GetDeviceCaps(screenDc, Win32Defs.LOGPIXELSX);
                        dpi = cap > 0 ? cap : 96;
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.win32_input.system_dpi_scale.dc", ex);
                        dpi = 96;
                    }
                    finally
                    {
                        Win32Defs.ReleaseDC(IntPtr.Zero, screenDc);
                    }
                }
            }
            double scale = (double)dpi / 96.0;
            return scale < 1.0 ? 1.0 : scale;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:132-139 (work_area)
        public static Win32Defs.RECT WorkArea()
        {
            Win32Defs.RECT rect = new Win32Defs.RECT();
            if (!Win32Defs.SystemParametersInfoW(Win32Defs.SPI_GETWORKAREA, 0, ref rect, 0))
            {
                throw new InvalidOperationException("无法读取 Windows 桌面工作区。");
            }
            return rect;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:142-149 (_internal_window_text)
        public static string InternalWindowText(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return string.Empty;
            }
            StringBuilder buffer = new StringBuilder(512);
            try
            {
                Win32Defs.InternalGetWindowText(hwnd, buffer, buffer.Capacity);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.internal_window_text", ex);
                return string.Empty;
            }
            return buffer.ToString();
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:152-175 (window_text)
        public static string WindowText(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return string.Empty;
            }
            if (WindowPid(hwnd) == _currentPid)
            {
                return InternalWindowText(hwnd);
            }
            UIntPtr res;
            try
            {
                IntPtr ok = Win32Defs.SendMessageTimeoutW(
                    hwnd,
                    Win32Defs.WM_GETTEXTLENGTH,
                    UIntPtr.Zero,
                    IntPtr.Zero,
                    Win32Defs.SMTO_ABORTIFHUNG,
                    250,
                    out res);
                if (ok == IntPtr.Zero || res.ToUInt64() == 0)
                {
                    return string.Empty;
                }
                int length = res.ToUInt64() > 65535 ? 65535 : (int)res.ToUInt64();
                int charCap = length + 1;
                IntPtr buf = Marshal.AllocHGlobal(charCap * 2);
                try
                {
                    Marshal.WriteInt16(buf, 0);
                    UIntPtr copied;
                    ok = Win32Defs.SendMessageTimeoutW(
                        hwnd,
                        Win32Defs.WM_GETTEXT,
                        new UIntPtr((uint)charCap),
                        buf,
                        Win32Defs.SMTO_ABORTIFHUNG,
                        250,
                        out copied);
                    if (ok == IntPtr.Zero)
                    {
                        return string.Empty;
                    }
                    return Marshal.PtrToStringUni(buf) ?? string.Empty;
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.window_text", ex);
                return string.Empty;
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:178-181 (class_name)
        public static string ClassName(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return string.Empty;
            }
            StringBuilder buffer = new StringBuilder(512);
            Win32Defs.GetClassNameW(hwnd, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:184-187 (window_pid)
        public static uint WindowPid(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return 0;
            }
            uint pid;
            Win32Defs.GetWindowThreadProcessId(hwnd, out pid);
            return pid;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:190-191 (window_thread_id)
        public static uint WindowThreadId(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return 0;
            }
            return Win32Defs.GetWindowThreadProcessId(hwnd, IntPtr.Zero);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:194-208 (focused_window)
        public static IntPtr FocusedWindow(IntPtr container)
        {
            uint threadId = WindowThreadId(container);
            if (threadId == 0)
            {
                return IntPtr.Zero;
            }
            Win32Defs.GUITHREADINFO info = new Win32Defs.GUITHREADINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(Win32Defs.GUITHREADINFO));
            if (!Win32Defs.GetGUIThreadInfo(threadId, ref info))
            {
                return IntPtr.Zero;
            }
            return info.hwndFocus;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:211-236 (input_channel_state)
        public static string InputChannelState(IntPtr container)
        {
            if (container == IntPtr.Zero || !Win32Defs.IsWindow(container))
            {
                return "目标窗口已关闭";
            }
            IntPtr foreground = Win32Defs.GetForegroundWindow();
            IntPtr focus = FocusedWindow(container);
            return string.Format(
                "前台窗口={0}；精雕键盘焦点={1}；目标窗口={2}；主窗口可用={3}",
                DescribeWindow(foreground),
                DescribeWindow(focus),
                DescribeWindow(container),
                IsEnabled(container) ? "是" : "否");
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:224-231 (describe)
        private static string DescribeWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return "无";
            }
            try
            {
                string title = InternalWindowText(hwnd);
                if (string.IsNullOrEmpty(title))
                {
                    title = ClassName(hwnd);
                }
                return string.Format(
                    "{0}(id={1},hwnd={2})",
                    title,
                    GetControlId(hwnd),
                    hwnd.ToInt64());
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.describe_window", ex);
                return "hwnd=" + hwnd.ToInt64();
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:239-260 (wait_for_focus)
        public static void WaitForFocus(IntPtr container, IntPtr target, double timeout)
        {
            WaitUntil(
                delegate
                {
                    IntPtr focus = FocusedWindow(container);
                    if (focus == IntPtr.Zero)
                    {
                        return false;
                    }
                    if (focus == target || BelongsTo(focus, target))
                    {
                        return true;
                    }
                    if (ClassName(container) == "ComboBox" &&
                        (focus == container || BelongsTo(focus, container)))
                    {
                        return true;
                    }
                    if (ClassName(focus) == "ComboBox" &&
                        Win32Defs.GetParent(target) == focus)
                    {
                        return true;
                    }
                    return false;
                },
                timeout,
                0.05,
                "点击输入框后，键盘焦点没有进入该控件。",
                false);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:263-264 (is_window)
        public static bool IsWindow(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && Win32Defs.IsWindow(hwnd);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:267-268 (is_visible)
        public static bool IsVisible(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && Win32Defs.IsWindowVisible(hwnd);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:271-272 (is_enabled)
        public static bool IsEnabled(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && Win32Defs.IsWindowEnabled(hwnd);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:275-281 (window_rect)
        public static Win32Defs.RECT WindowRect(IntPtr hwnd)
        {
            Win32Defs.RECT value;
            if (!Win32Defs.GetWindowRect(hwnd, out value))
            {
                throw new WindowError("读取窗口位置失败：" + Marshal.GetLastWin32Error());
            }
            return value;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:284-293 (top_windows)
        public static List<IntPtr> TopWindows()
        {
            List<IntPtr> found = new List<IntPtr>();
            Win32Defs.EnumWindowsProc cb = delegate(IntPtr hwnd, IntPtr lParam)
            {
                found.Add(hwnd);
                return true;
            };
            Win32Defs.EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return found;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:296-305 (child_windows)
        public static List<IntPtr> ChildWindows(IntPtr parent)
        {
            List<IntPtr> found = new List<IntPtr>();
            Win32Defs.EnumWindowsProc cb = delegate(IntPtr hwnd, IntPtr lParam)
            {
                found.Add(hwnd);
                return true;
            };
            Win32Defs.EnumChildWindows(parent, cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return found;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:308-309 (get_control_id)
        public static int GetControlId(IntPtr hwnd)
        {
            return Win32Defs.GetDlgCtrlID(hwnd);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:312-323 (_find_canvas)
        private static IntPtr FindCanvas(IntPtr mainHwnd)
        {
            IntPtr found = IntPtr.Zero;
            Win32Defs.EnumWindowsProc cb = delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (ClassName(hwnd) == "JDPCLASS_V5X" && IsVisible(hwnd))
                {
                    found = hwnd;
                    return false;
                }
                return true;
            };
            Win32Defs.EnumChildWindows(mainHwnd, cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return found;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:330-351 (_cached_main_window)
        private static WindowInfo CachedMainWindow(uint preferredPid)
        {
            WindowInfo entry = _lastMainWindowCache;
            if (entry == null)
            {
                return null;
            }
            if (entry.Main == IntPtr.Zero || entry.Canvas == IntPtr.Zero)
            {
                return null;
            }
            if (!Win32Defs.IsWindow(entry.Main) || !IsVisible(entry.Main))
            {
                return null;
            }
            if (!Win32Defs.IsWindow(entry.Canvas) || !IsVisible(entry.Canvas))
            {
                return null;
            }
            uint pid = WindowPid(entry.Main);
            if (pid == 0 || pid == _currentPid || pid != entry.Pid)
            {
                return null;
            }
            if (preferredPid != 0 && pid != preferredPid)
            {
                return null;
            }
            string title = InternalWindowText(entry.Main);
            if (!TitleIsJdpaint521(title))
            {
                return null;
            }
            if (ClassName(entry.Canvas) != "JDPCLASS_V5X")
            {
                return null;
            }
            return new WindowInfo(entry.Main, entry.Canvas, title, pid);
        }

        public static bool TitleIsJdpaint521(string title)
        {
            return !string.IsNullOrEmpty(title) &&
                title.IndexOf("JDPaint 5.21", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private sealed class WindowCandidate
        {
            public int IsForeground;
            public long Area;
            public IntPtr Main;
            public IntPtr Canvas;
            public string Title;
            public uint Pid;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:354-400 (find_main_window)
        public static WindowInfo FindMainWindow(uint preferredPid)
        {
            IntPtr foreground = Win32Defs.GetForegroundWindow();
            WindowInfo cached = CachedMainWindow(preferredPid);
            if (cached != null)
            {
                if (foreground == IntPtr.Zero || cached.Main == foreground)
                {
                    return cached;
                }
                uint fgPid = WindowPid(foreground);
                if (fgPid == _currentPid || !TitleIsJdpaint521(InternalWindowText(foreground)))
                {
                    return cached;
                }
            }

            List<WindowCandidate> candidates = new List<WindowCandidate>();
            List<IntPtr> tops = TopWindows();
            for (int i = 0; i < tops.Count; i++)
            {
                IntPtr hwnd = tops[i];
                if (!IsVisible(hwnd))
                {
                    continue;
                }
                uint pid = WindowPid(hwnd);
                if (pid == _currentPid)
                {
                    continue;
                }
                if (preferredPid != 0 && pid != preferredPid)
                {
                    continue;
                }
                string title = InternalWindowText(hwnd);
                if (!TitleIsJdpaint521(title))
                {
                    continue;
                }
                IntPtr canvas = FindCanvas(hwnd);
                if (canvas == IntPtr.Zero)
                {
                    continue;
                }
                Win32Defs.RECT rect = WindowRect(hwnd);
                long w = rect.right > rect.left ? (long)(rect.right - rect.left) : 0;
                long h = rect.bottom > rect.top ? (long)(rect.bottom - rect.top) : 0;
                WindowCandidate c = new WindowCandidate();
                c.IsForeground = hwnd == foreground ? 1 : 0;
                c.Area = w * h;
                c.Main = hwnd;
                c.Canvas = canvas;
                c.Title = title;
                c.Pid = pid;
                candidates.Add(c);
            }

            if (candidates.Count == 0)
            {
                if (cached != null)
                {
                    return cached;
                }
                _lastMainWindowCache = null;
                throw new WindowError(
                    "没有找到 JDPaint 5.21 主窗口。\n" +
                    "请先打开 JDPaint 5.21 Ultimate 和目标图纸。\n" +
                    JdpaintWaitOps.CaptureWindowDiagnostics(IntPtr.Zero));
            }

            candidates.Sort(delegate(WindowCandidate a, WindowCandidate b)
            {
                int cmp = b.IsForeground.CompareTo(a.IsForeground);
                if (cmp != 0) return cmp;
                cmp = b.Area.CompareTo(a.Area);
                if (cmp != 0) return cmp;
                cmp = b.Main.ToInt64().CompareTo(a.Main.ToInt64());
                if (cmp != 0) return cmp;
                cmp = b.Canvas.ToInt64().CompareTo(a.Canvas.ToInt64());
                if (cmp != 0) return cmp;
                cmp = string.CompareOrdinal(b.Title, a.Title);
                if (cmp != 0) return cmp;
                return b.Pid.CompareTo(a.Pid);
            });

            WindowCandidate chosen = candidates[0];
            WindowInfo info = new WindowInfo(chosen.Main, chosen.Canvas, chosen.Title, chosen.Pid);
            _lastMainWindowCache = info;
            return info;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:403-421 (wait_main_window)
        public static WindowInfo WaitMainWindow(uint preferredPid, double timeout, bool ignoreCancel)
        {
            Stopwatch sw = Stopwatch.StartNew();
            WindowError lastError = null;
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (!ignoreCancel && JdpaintCancelState.Requested())
                {
                    throw new JdpaintCancelledException("用户中断了精雕操作");
                }
                try
                {
                    return FindMainWindow(preferredPid);
                }
                catch (WindowError error)
                {
                    lastError = error;
                    if (JdpaintCancelState.Sleep(0.05) && !ignoreCancel)
                    {
                        throw new JdpaintCancelledException("用户中断了精雕操作");
                    }
                }
            }
            if (lastError != null)
            {
                throw lastError;
            }
            throw new WindowError("没有找到 JDPaint 5.21 主窗口。");
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:424-433 (ensure_same_drawing)
        public static void EnsureSameDrawing(WindowInfo window)
        {
            if (window == null || !Win32Defs.IsWindow(window.Main))
            {
                throw new WindowError("JDPaint 主窗口已经关闭。");
            }
            string currentTitle = WindowText(window.Main);
            if (!string.Equals(currentTitle, window.Title, StringComparison.Ordinal))
            {
                throw new WindowError(string.Format(
                    "精雕图纸在操作过程中发生变化，已停止。\n操作前：{0}\n当前：{1}",
                    window.Title,
                    currentTitle));
            }
            if (WindowPid(window.Main) != window.Pid)
            {
                throw new WindowError("精雕进程已经变化，已停止。");
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:436-474 (activate_window)
        public static void ActivateWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !Win32Defs.IsWindow(hwnd))
            {
                throw new WindowError("目标窗口已经关闭。");
            }
            if (Win32Defs.IsIconic(hwnd))
            {
                Win32Defs.ShowWindow(hwnd, Win32Defs.SW_RESTORE);
                Stopwatch restoreSw = Stopwatch.StartNew();
                while (Win32Defs.IsIconic(hwnd) && restoreSw.Elapsed.TotalSeconds < 0.25)
                {
                    if (JdpaintCancelState.Sleep(0.02))
                    {
                        break;
                    }
                }
            }
            IntPtr foreground = Win32Defs.GetForegroundWindow();
            if (foreground == hwnd)
            {
                return;
            }
            uint currentTid = Win32Defs.GetCurrentThreadId();
            uint targetTid = Win32Defs.GetWindowThreadProcessId(hwnd, IntPtr.Zero);
            uint fgTid = foreground != IntPtr.Zero
                ? Win32Defs.GetWindowThreadProcessId(foreground, IntPtr.Zero)
                : 0;
            bool attachedTarget = false;
            bool attachedFg = false;
            if (targetTid != 0 && targetTid != currentTid)
            {
                attachedTarget = Win32Defs.AttachThreadInput(currentTid, targetTid, true);
            }
            if (fgTid != 0 && fgTid != currentTid && fgTid != targetTid)
            {
                attachedFg = Win32Defs.AttachThreadInput(currentTid, fgTid, true);
            }
            try
            {
                Win32Defs.BringWindowToTop(hwnd);
                Win32Defs.SetForegroundWindow(hwnd);
                Stopwatch fgSw = Stopwatch.StartNew();
                while (Win32Defs.GetForegroundWindow() != hwnd)
                {
                    if (fgSw.Elapsed.TotalSeconds >= 0.25)
                    {
                        break;
                    }
                    if (JdpaintCancelState.Sleep(0.02))
                    {
                        break;
                    }
                }
            }
            finally
            {
                if (attachedFg)
                {
                    Win32Defs.AttachThreadInput(currentTid, fgTid, false);
                }
                if (attachedTarget)
                {
                    Win32Defs.AttachThreadInput(currentTid, targetTid, false);
                }
            }
            if (Win32Defs.GetForegroundWindow() != hwnd)
            {
                throw new WindowError(
                    "无法把精雕窗口切换到前台。请关闭其他全屏窗口后重试。\n" +
                    JdpaintWaitOps.CaptureWindowDiagnostics(hwnd));
            }
        }
    }
}
