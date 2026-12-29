using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PureCS.Jdpaint
{
    // V2 Source: src/cancel_state.py:10-12 (CancelledError)
    public class JdpaintCancelledException : Exception
    {
        public JdpaintCancelledException(string message)
            : base(message)
        {
        }
    }

    // V2 Source: src/cancel_state.py:1-59 (cancel_state)
    public static class JdpaintCancelState
    {
        public delegate bool Predicate();

        private static readonly ManualResetEvent _event = new ManualResetEvent(false);

        // V2 Source: src/cancel_state.py:15-16 (clear)
        public static void Clear()
        {
            _event.Reset();
        }

        // V2 Source: src/cancel_state.py:19-20 (request)
        public static void Request()
        {
            _event.Set();
        }

        // V2 Source: src/cancel_state.py:23-24 (requested)
        public static bool Requested()
        {
            return _event.WaitOne(0, false);
        }

        // V2 Source: src/cancel_state.py:27-30 (check)
        public static void Check(string message)
        {
            if (_event.WaitOne(0, false))
            {
                throw new JdpaintCancelledException(
                    string.IsNullOrEmpty(message) ? "任务已中断" : message);
            }
        }

        // V2 Source: src/cancel_state.py:33-39 (sleep)
        public static bool Sleep(double seconds)
        {
            if (seconds <= 0.0)
            {
                return _event.WaitOne(0, false);
            }
            int ms = (int)Math.Ceiling(seconds * 1000.0);
            if (ms < 0)
            {
                ms = 0;
            }
            return _event.WaitOne(ms, false);
        }

        // V2 Source: src/cancel_state.py:42-59 (wait_until)
        public static bool WaitUntil(Predicate predicate, double timeout, double poll)
        {
            double safeTimeout = timeout > 0.0 ? timeout : 0.0;
            double safePoll = poll > 0.0 ? poll : 0.025;
            Stopwatch sw = Stopwatch.StartNew();
            while (true)
            {
                if (_event.WaitOne(0, false))
                {
                    return false;
                }
                if (predicate != null && predicate())
                {
                    return true;
                }
                double remaining = safeTimeout - sw.Elapsed.TotalSeconds;
                if (remaining <= 0.0)
                {
                    return predicate != null && predicate();
                }
                double waitSec = safePoll < remaining ? safePoll : remaining;
                int waitMs = (int)Math.Ceiling(waitSec * 1000.0);
                if (waitMs < 1)
                {
                    waitMs = 1;
                }
                if (_event.WaitOne(waitMs, false))
                {
                    return false;
                }
            }
        }
    }

    internal static class Win32DebugLog
    {
        private static readonly object _sync = new object();
        private static readonly Dictionary<string, long> _lastTicks =
            new Dictionary<string, long>(StringComparer.Ordinal);
        private static readonly long _throttleTicks = Stopwatch.Frequency * 60L;

        internal static void DebugThrottled(string key, Exception ex)
        {
            if (ex == null)
            {
                return;
            }
            DebugThrottled(key, ex.GetType().Name + ": " + ex.Message);
        }

        internal static void DebugThrottled(string key, string message)
        {
            string safeKey = key ?? "jdpaint.win32";
            long now = Stopwatch.GetTimestamp();
            bool shouldEmit = false;
            lock (_sync)
            {
                long prev;
                if (!_lastTicks.TryGetValue(safeKey, out prev) || (now - prev) >= _throttleTicks)
                {
                    _lastTicks[safeKey] = now;
                    shouldEmit = true;
                }
            }
            if (shouldEmit)
            {
                Trace.WriteLine("[" + safeKey + "] " + (message ?? string.Empty));
            }
        }
    }

    // V2 Source: src/jdpaint_samecolor/_win32_defs.py:1-253
    public static class Win32Defs
    {
        // Delegates matching Win32 callback signatures
        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:13-14 (EnumWindowsProc)
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:55-64 (WINEVENTPROC)
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate void WinEventProc(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime);

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:99-100 (HOOKPROC)
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate IntPtr LowLevelMouseHookProc(
            int nCode,
            UIntPtr wParam,
            IntPtr lParam);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate IntPtr LowLevelKeyboardHookProc(
            int nCode,
            IntPtr wParam,
            IntPtr lParam);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private delegate bool SetProcessDPIAwareDelegate();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint GetDpiForSystemDelegate();

        // Standard Win32 x86 POINT (8 bytes)
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int x;
            public int y;

            public POINT(int xValue, int yValue)
            {
                x = xValue;
                y = yValue;
            }
        }

        // Standard Win32 x86 RECT (16 bytes)
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;

            public RECT(int leftValue, int topValue, int rightValue, int bottomValue)
            {
                left = leftValue;
                top = topValue;
                right = rightValue;
                bottom = bottomValue;
            }
        }

        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:107-115 (MOUSEINPUT)
        // Exact Win32 x86 size: 24 bytes
        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:118-125 (KEYBDINPUT)
        // Exact Win32 x86 size: 16 bytes
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:128-133 (HARDWAREINPUT)
        // Exact Win32 x86 size: 8 bytes
        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:136-141 (INPUT_UNION)
        // Exact Win32 x86 size: 24 bytes
        [StructLayout(LayoutKind.Explicit)]
        public struct INPUT_UNION
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;

            [FieldOffset(0)]
            public KEYBDINPUT ki;

            [FieldOffset(0)]
            public HARDWAREINPUT hi;
        }

        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:144-149 (INPUT)
        // Exact Win32 x86 size: 28 bytes
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUT_UNION value;
        }

        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:152-163 (GUITHREADINFO)
        // Exact Win32 x86 size: 48 bytes
        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public uint cbSize;
            public uint flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }

        // Standard Win32 x86 MSG (28 bytes)
        [StructLayout(LayoutKind.Sequential)]
        public struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public UIntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public POINT pt;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:89-96 (MSLLHOOKSTRUCT)
        // Exact Win32 x86 size: 24 bytes
        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        // Standard Win32 x86 KBDLLHOOKSTRUCT (20 bytes)
        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:206-253 (constants)
        public const uint INPUT_MOUSE = 0;
        public const uint INPUT_KEYBOARD = 1;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint KEYEVENTF_UNICODE = 0x0004;
        public const int SW_RESTORE = 9;
        public const uint BM_GETCHECK = 0x00F0;
        public const uint BM_CLICK = 0x00F5;
        public const uint WM_SETTEXT = 0x000C;
        public const uint WM_GETTEXT = 0x000D;
        public const uint WM_GETTEXTLENGTH = 0x000E;
        public const uint WM_QUIT = 0x0012;
        public const uint WM_CANCELMODE = 0x001F;
        public const uint WM_NCHITTEST = 0x0084;
        public const uint WM_KEYDOWN = 0x0100;
        public const uint WM_SYSKEYDOWN = 0x0104;
        public const uint WM_COMMAND = 0x0111;
        public const uint WM_LBUTTONDOWN = 0x0201;
        public const uint WM_LBUTTONUP = 0x0202;
        public const uint WM_HOTKEY = 0x0312;
        public const uint CBN_EDITCHANGE = 0x0005;
        public const uint EN_CHANGE = 0x0300;
        public const uint SMTO_BLOCK = 0x0001;
        public const uint SMTO_ABORTIFHUNG = 0x0002;
        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const uint GA_ROOT = 2;
        public const uint SPI_GETWORKAREA = 0x0030;
        public const uint PM_REMOVE = 0x0001;
        public const uint QS_ALLINPUT = 0x04FF;

        public const int VK_BACK = 0x08;
        public const int VK_TAB = 0x09;
        public const int VK_RETURN = 0x0D;
        public const int VK_SHIFT = 0x10;
        public const int VK_CONTROL = 0x11;
        public const int VK_MENU = 0x12;
        public const int VK_ESCAPE = 0x1B;
        public const int VK_END = 0x23;
        public const int VK_HOME = 0x24;
        public const int VK_LEFT = 0x25;
        public const int VK_UP = 0x26;
        public const int VK_RIGHT = 0x27;
        public const int VK_DOWN = 0x28;
        public const int VK_A = 0x41;
        public const int VK_V = 0x56;
        public const int VK_LSHIFT = 0xA0;
        public const int VK_RSHIFT = 0xA1;
        public const int VK_LCONTROL = 0xA2;
        public const int VK_RCONTROL = 0xA3;
        public const int VK_LMENU = 0xA4;
        public const int VK_RMENU = 0xA5;

        public const uint CF_TEXT = 1;
        public const uint CF_UNICODETEXT = 13;

        // Standard non-text formats (images, metafiles, files, audio, etc.)
        public static readonly uint[] NonTextClipboardFormats = new uint[]
        {
            2, 3, 4, 5, 6, 8, 9, 10, 11, 12, 14, 15, 17
        };

        public const uint GMEM_MOVEABLE = 0x0002;
        public const int LOGPIXELSX = 88;

        public const int WH_KEYBOARD_LL = 13;
        public const int WH_MOUSE_LL = 14;
        public const uint LLKHF_INJECTED = 0x00000010;
        public const uint LLMHF_INJECTED = 0x00000001;
        public const uint MK_LBUTTON = 0x0001;
        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const int ERROR_HOTKEY_ALREADY_REGISTERED = 1409;

        // user32.dll imports
        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:17-103
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern int InternalGetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowEnabled(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetParent(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr lpdwProcessId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetDlgCtrlID(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeoutW(
            IntPtr hWnd,
            uint msg,
            UIntPtr wParam,
            IntPtr lParam,
            uint fuFlags,
            uint uTimeout,
            out UIntPtr lpdwResult);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessageW(IntPtr hWnd, uint msg, UIntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetLastActivePopup(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetClipCursor(out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern int GetWindowLongW(IntPtr hWnd, int nIndex);

        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:166-203
        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EmptyClipboard();

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetClipboardData(uint uFormat);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint EnumClipboardFormats(uint format);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        // Hotkey & hook imports
        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:16-71
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PeekMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern int GetMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr DispatchMessageW(ref MSG lpMsg);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostThreadMessageW(uint idThread, uint msg, UIntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint MsgWaitForMultipleObjects(
            uint nCount,
            IntPtr pHandles,
            [MarshalAs(UnmanagedType.Bool)] bool fWaitAll,
            uint dwMilliseconds,
            uint dwWakeMask);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern short VkKeyScanW(char ch);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWinEventHook(
            uint eventMin,
            uint eventMax,
            IntPtr hmodWinEventProc,
            WinEventProc lpfnWinEventProc,
            uint idProcess,
            uint idThread,
            uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:124-133
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetWindowsHookExW(int idHook, LowLevelMouseHookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetWindowsHookExW(int idHook, LowLevelKeyboardHookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, UIntPtr wParam, IntPtr lParam);

        // kernel32.dll imports
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint GetCurrentProcessId();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint GetCurrentThreadId();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        public static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GlobalFree(IntPtr hMem);

        // gdi32.dll imports
        [DllImport("gdi32.dll", SetLastError = true)]
        public static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        private static readonly object _dpiExportsLock = new object();
        private static bool _dpiExportsResolved;
        private static SetProcessDPIAwareDelegate _setProcessDpiAwareFn;
        private static GetDpiForSystemDelegate _getDpiForSystemFn;

        private static void EnsureOptionalDpiExports()
        {
            if (_dpiExportsResolved)
            {
                return;
            }
            lock (_dpiExportsLock)
            {
                if (_dpiExportsResolved)
                {
                    return;
                }
                IntPtr mod = GetModuleHandleW("user32.dll");
                if (mod != IntPtr.Zero)
                {
                    IntPtr setProc = GetProcAddress(mod, "SetProcessDPIAware");
                    if (setProc != IntPtr.Zero)
                    {
                        _setProcessDpiAwareFn = (SetProcessDPIAwareDelegate)
                            Marshal.GetDelegateForFunctionPointer(setProc, typeof(SetProcessDPIAwareDelegate));
                    }
                    IntPtr getProc = GetProcAddress(mod, "GetDpiForSystem");
                    if (getProc != IntPtr.Zero)
                    {
                        _getDpiForSystemFn = (GetDpiForSystemDelegate)
                            Marshal.GetDelegateForFunctionPointer(getProc, typeof(GetDpiForSystemDelegate));
                    }
                }
                _dpiExportsResolved = true;
            }
        }

        // Dynamic XP-safe optional user32 exports (Vista+ / Win10+)
        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:85-102
        public static bool TrySetProcessDPIAware()
        {
            EnsureOptionalDpiExports();
            if (_setProcessDpiAwareFn == null)
            {
                return false;
            }
            return _setProcessDpiAwareFn();
        }

        // V2 Source: src/jdpaint_samecolor/_win32_defs.py:97-101
        public static bool TryGetDpiForSystem(out uint dpi)
        {
            dpi = 96;
            EnsureOptionalDpiExports();
            if (_getDpiForSystemFn == null)
            {
                return false;
            }
            dpi = _getDpiForSystemFn();
            return dpi > 0;
        }
    }
}
