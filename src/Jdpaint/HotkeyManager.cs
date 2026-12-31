using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PureCS.Jdpaint
{
    public delegate void HotkeyCallback();
    public delegate bool ForegroundCheckCallback();
    public delegate void HotkeyErrorCallback(bool isError, string message);

    public sealed class HotkeyModifierOption
    {
        private readonly string _name;
        private readonly uint _mask;

        public string Name { get { return _name; } }
        public uint Mask { get { return _mask; } }

        public HotkeyModifierOption(string name, uint mask)
        {
            _name = name;
            _mask = mask;
        }
    }

    public sealed class ParsedHotkey
    {
        private readonly uint _modifiers;
        private readonly uint _vk;
        private readonly string _canonical;

        public uint Modifiers { get { return _modifiers; } }
        public uint Vk { get { return _vk; } }
        public string Canonical { get { return _canonical; } }

        public ParsedHotkey(uint modifiers, uint vk, string canonical)
        {
            _modifiers = modifiers;
            _vk = vk;
            _canonical = canonical ?? string.Empty;
        }
    }

    public sealed class HotkeyStartResult
    {
        private readonly bool _success;
        private readonly string _canonical;
        private readonly string _message;

        public bool Success { get { return _success; } }
        public string Canonical { get { return _canonical; } }
        public string Message { get { return _message; } }

        public HotkeyStartResult(bool success, string canonical, string message)
        {
            _success = success;
            _canonical = canonical ?? string.Empty;
            _message = message ?? string.Empty;
        }
    }

    /// <summary>
    /// Global hotkey manager for JDPaint consecutive toolpath generation.
    /// Uses standard Win32 RegisterHotKey API compatible with Windows XP SP3.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/hotkey_manager.py.
    /// </summary>
    // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:1-554
    public sealed class HotkeyManager : IDisposable
    {
        private sealed class HotkeyWorkerState
        {
            public readonly ManualResetEvent StopEvent = new ManualResetEvent(false);
            public readonly ManualResetEvent ReadyEvent = new ManualResetEvent(false);
            private int _refs = 2;

            public void Release()
            {
                if (Interlocked.Decrement(ref _refs) == 0)
                {
                    StopEvent.Close();
                    ReadyEvent.Close();
                }
            }
        }
        // Modifiers
        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:74-86
        public const uint MOD_ALT = 0x0001U;
        public const uint MOD_CONTROL = 0x0002U;
        public const uint MOD_SHIFT = 0x0004U;
        public const uint MOD_WIN = 0x0008U;
        public const uint POLL_INTERVAL_MS = 150U;

        private static readonly uint _currentPid = Win32Defs.GetCurrentProcessId();

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:143-184 (VK_MAP)
        public static readonly Dictionary<string, uint> VkMap;

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:187-208 (VK_NAME_MAP)
        public static readonly Dictionary<uint, string> VkNameMap;

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:210-215 (COMMON_MODIFIERS)
        public static readonly HotkeyModifierOption[] CommonModifiers;

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:217-227 (COMMON_KEYS)
        public static readonly string[] CommonKeys;

        static HotkeyManager()
        {
            VkMap = new Dictionary<string, uint>(StringComparer.Ordinal);
            // Function keys
            VkMap["F1"] = 0x70U; VkMap["F2"] = 0x71U; VkMap["F3"] = 0x72U; VkMap["F4"] = 0x73U;
            VkMap["F5"] = 0x74U; VkMap["F6"] = 0x75U; VkMap["F7"] = 0x76U; VkMap["F8"] = 0x77U;
            VkMap["F9"] = 0x78U; VkMap["F10"] = 0x79U; VkMap["F11"] = 0x7AU; VkMap["F12"] = 0x7BU;
            // Digits
            VkMap["0"] = 0x30U; VkMap["1"] = 0x31U; VkMap["2"] = 0x32U; VkMap["3"] = 0x33U; VkMap["4"] = 0x34U;
            VkMap["5"] = 0x35U; VkMap["6"] = 0x36U; VkMap["7"] = 0x37U; VkMap["8"] = 0x38U; VkMap["9"] = 0x39U;
            // Letters
            VkMap["A"] = 0x41U; VkMap["B"] = 0x42U; VkMap["C"] = 0x43U; VkMap["D"] = 0x44U; VkMap["E"] = 0x45U;
            VkMap["F"] = 0x46U; VkMap["G"] = 0x47U; VkMap["H"] = 0x48U; VkMap["I"] = 0x49U; VkMap["J"] = 0x4AU;
            VkMap["K"] = 0x4BU; VkMap["L"] = 0x4CU; VkMap["M"] = 0x4DU; VkMap["N"] = 0x4EU; VkMap["O"] = 0x4FU;
            VkMap["P"] = 0x50U; VkMap["Q"] = 0x51U; VkMap["R"] = 0x52U; VkMap["S"] = 0x53U; VkMap["T"] = 0x54U;
            VkMap["U"] = 0x55U; VkMap["V"] = 0x56U; VkMap["W"] = 0x57U; VkMap["X"] = 0x58U; VkMap["Y"] = 0x59U;
            VkMap["Z"] = 0x5AU;
            // Numpad
            VkMap["小键盘0"] = 0x60U; VkMap["小键盘1"] = 0x61U; VkMap["小键盘2"] = 0x62U; VkMap["小键盘3"] = 0x63U;
            VkMap["小键盘4"] = 0x64U; VkMap["小键盘5"] = 0x65U; VkMap["小键盘6"] = 0x66U; VkMap["小键盘7"] = 0x67U;
            VkMap["小键盘8"] = 0x68U; VkMap["小键盘9"] = 0x69U;
            VkMap["NUM0"] = 0x60U; VkMap["NUM1"] = 0x61U; VkMap["NUM2"] = 0x62U; VkMap["NUM3"] = 0x63U;
            VkMap["NUM4"] = 0x64U; VkMap["NUM5"] = 0x65U; VkMap["NUM6"] = 0x66U; VkMap["NUM7"] = 0x67U;
            VkMap["NUM8"] = 0x68U; VkMap["NUM9"] = 0x69U;
            VkMap["小键盘+"] = 0x6BU; VkMap["NUM+"] = 0x6BU; VkMap["NUMPAD+"] = 0x6BU;
            VkMap["小键盘-"] = 0x6DU; VkMap["NUM-"] = 0x6DU; VkMap["NUMPAD-"] = 0x6DU;
            VkMap["小键盘*"] = 0x6AU; VkMap["NUM*"] = 0x6AU; VkMap["NUMPAD*"] = 0x6AU;
            VkMap["小键盘/"] = 0x6FU; VkMap["NUM/"] = 0x6FU; VkMap["NUMPAD/"] = 0x6FU;
            VkMap["小键盘."] = 0x6EU; VkMap["NUM."] = 0x6EU;
            VkMap["小键盘ENTER"] = 0x0DU; VkMap["NUMENTER"] = 0x0DU;
            // Navigation and editing
            VkMap["空格"] = 0x20U; VkMap["SPACE"] = 0x20U;
            VkMap["TAB"] = 0x09U; VkMap["回车"] = 0x0DU; VkMap["ENTER"] = 0x0DU;
            VkMap["INSERT"] = 0x2DU; VkMap["DELETE"] = 0x2EU; VkMap["DEL"] = 0x2EU;
            VkMap["HOME"] = 0x24U; VkMap["END"] = 0x23U;
            VkMap["PAGEUP"] = 0x21U; VkMap["PAGEDOWN"] = 0x22U;
            VkMap["PAUSE"] = 0x13U; VkMap["SCROLLLOCK"] = 0x91U;
            // Symbols
            VkMap["`"] = 0xC0U; VkMap["~"] = 0xC0U;
            VkMap["-"] = 0xBDU; VkMap["="] = 0xBBU;
            VkMap["["] = 0xDBU; VkMap["]"] = 0xDDU;
            VkMap["\\"] = 0xDCU; VkMap[";"] = 0xBAU;
            VkMap["'"] = 0xDEU; VkMap[","] = 0xBCU;
            VkMap["."] = 0xBEU; VkMap["/"] = 0xBFU;

            VkNameMap = new Dictionary<uint, string>();
            foreach (KeyValuePair<string, uint> kv in VkMap)
            {
                string existing;
                if (!VkNameMap.TryGetValue(kv.Value, out existing) || kv.Key.Length < existing.Length)
                {
                    VkNameMap[kv.Value] = kv.Key;
                }
            }
            // Explicit display overrides
            VkNameMap[0x70U] = "F1";
            VkNameMap[0x71U] = "F2";
            VkNameMap[0x72U] = "F3";
            VkNameMap[0x73U] = "F4";
            VkNameMap[0x74U] = "F5";
            VkNameMap[0x75U] = "F6";
            VkNameMap[0x76U] = "F7";
            VkNameMap[0x77U] = "F8";
            VkNameMap[0x78U] = "F9";
            VkNameMap[0x79U] = "F10";
            VkNameMap[0x7AU] = "F11";
            VkNameMap[0x7BU] = "F12";
            VkNameMap[0x6BU] = "小键盘+";
            VkNameMap[0x6DU] = "小键盘-";
            VkNameMap[0x6AU] = "小键盘*";
            VkNameMap[0x6FU] = "小键盘/";
            VkNameMap[0x20U] = "空格";

            CommonModifiers = new HotkeyModifierOption[]
            {
                new HotkeyModifierOption("无", 0U),
                new HotkeyModifierOption("Ctrl", MOD_CONTROL),
                new HotkeyModifierOption("Alt", MOD_ALT),
                new HotkeyModifierOption("Shift", MOD_SHIFT)
            };

            CommonKeys = new string[]
            {
                "F9", "F8", "F7", "F6", "F5", "F10", "F11", "F12",
                "小键盘+", "小键盘-", "小键盘*", "小键盘/",
                "1", "2", "3", "4", "5", "6", "7", "8", "9", "0",
                "A", "B", "C", "D", "E", "F", "G", "H", "I", "J",
                "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T",
                "U", "V", "W", "X", "Y", "Z",
                "空格", "Tab", "Insert", "Delete", "Home", "End",
                "PageUp", "PageDown"
            };
        }

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:90-116 (is_jdpaint_foreground)
        public static bool IsJdpaintForeground()
        {
            try
            {
                IntPtr hwnd = Win32Defs.GetForegroundWindow();
                if (hwnd == IntPtr.Zero)
                {
                    return false;
                }
                uint pid;
                Win32Defs.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == _currentPid || pid == 0)
                {
                    return false;
                }
                IntPtr root = Win32Defs.GetAncestor(hwnd, Win32Defs.GA_ROOT);
                IntPtr[] candidates = new IntPtr[] { hwnd, root };
                for (int i = 0; i < candidates.Length; i++)
                {
                    IntPtr candidate = candidates[i];
                    if (candidate == IntPtr.Zero)
                    {
                        continue;
                    }
                    StringBuilder buf = new StringBuilder(260);
                    Win32Defs.InternalGetWindowText(candidate, buf, 256);
                    if (TitleMatchesJdpaintForeground(buf.ToString()))
                    {
                        return true;
                    }
                }
                return false;
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.is_jdpaint_foreground", ex);
                return false;
            }
        }

        // Pure helper matching hotkey_manager.py:111-112 title check.
        public static bool TitleMatchesJdpaintForeground(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return false;
            }
            string lower = title.ToLowerInvariant();
            return lower.IndexOf("jdpaint", StringComparison.Ordinal) >= 0 ||
                title.IndexOf("精雕", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("surfmill", StringComparison.Ordinal) >= 0;
        }

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:119-140 (is_autocad_foreground)
        public static bool IsAutocadForeground()
        {
            try
            {
                IntPtr hwnd = Win32Defs.GetForegroundWindow();
                if (hwnd == IntPtr.Zero)
                {
                    return false;
                }
                uint pid;
                Win32Defs.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == _currentPid || pid == 0)
                {
                    return false;
                }
                IntPtr root = Win32Defs.GetAncestor(hwnd, Win32Defs.GA_ROOT);
                IntPtr[] candidates = new IntPtr[] { hwnd, root };
                for (int i = 0; i < candidates.Length; i++)
                {
                    IntPtr candidate = candidates[i];
                    if (candidate == IntPtr.Zero)
                    {
                        continue;
                    }
                    StringBuilder buf = new StringBuilder(260);
                    Win32Defs.InternalGetWindowText(candidate, buf, 256);
                    if (TitleMatchesAutocadForeground(buf.ToString()))
                    {
                        return true;
                    }
                }
                return false;
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.is_autocad_foreground", ex);
                return false;
            }
        }

        // Pure helper matching hotkey_manager.py:135-136 title check.
        public static bool TitleMatchesAutocadForeground(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return false;
            }
            return title.ToLowerInvariant().IndexOf("autocad", StringComparison.Ordinal) >= 0;
        }

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:230-258 (split_hotkey_parts)
        public static List<string> SplitHotkeyParts(string raw)
        {
            string trimmed = (raw ?? string.Empty).Trim();
            if (trimmed == "+" || trimmed == "＋")
            {
                List<string> plusOnly = new List<string>(1);
                plusOnly.Add("+");
                return plusOnly;
            }
            string s = trimmed;
            string[] numpadAddVariants = new string[]
            {
                "小键盘+", "NUM+", "Num+", "num+", "NUMPAD+", "Numpad+", "numpad+"
            };
            for (int i = 0; i < numpadAddVariants.Length; i++)
            {
                s = s.Replace(numpadAddVariants[i], "__NUMPAD_ADD__");
            }
            if ((s.EndsWith("+", StringComparison.Ordinal) || s.EndsWith("＋", StringComparison.Ordinal)) && s.Length > 1)
            {
                s = s.Substring(0, s.Length - 1) + "__PLUS_KEY__";
            }
            string[] rawTokens = s.Split('+');
            List<string> results = new List<string>(rawTokens.Length);
            for (int i = 0; i < rawTokens.Length; i++)
            {
                string t = rawTokens[i].Trim();
                if (t.Length == 0)
                {
                    continue;
                }
                if (t == "__NUMPAD_ADD__")
                {
                    results.Add("小键盘+");
                }
                else if (t == "__PLUS_KEY__")
                {
                    results.Add("+");
                }
                else
                {
                    results.Add(t);
                }
            }
            return results;
        }

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:261-313 (parse_hotkey)
        public static ParsedHotkey ParseHotkey(string hotkeyStr)
        {
            if (string.IsNullOrEmpty(hotkeyStr))
            {
                return new ParsedHotkey(0U, 0U, string.Empty);
            }
            string raw = hotkeyStr.Replace("＋", "+").Replace("－", "-");
            List<string> parts = SplitHotkeyParts(raw);
            if (parts.Count == 0)
            {
                return new ParsedHotkey(0U, 0U, string.Empty);
            }

            uint mod = 0U;
            string keyPart = null;
            List<string> modNames = new List<string>();

            for (int i = 0; i < parts.Count; i++)
            {
                string p = parts[i];
                string up = p.ToUpperInvariant();
                if (up == "CTRL" || up == "CONTROL")
                {
                    if ((mod & MOD_CONTROL) == 0)
                    {
                        mod |= MOD_CONTROL;
                        modNames.Add("Ctrl");
                    }
                }
                else if (up == "ALT")
                {
                    if ((mod & MOD_ALT) == 0)
                    {
                        mod |= MOD_ALT;
                        modNames.Add("Alt");
                    }
                }
                else if (up == "SHIFT")
                {
                    if ((mod & MOD_SHIFT) == 0)
                    {
                        mod |= MOD_SHIFT;
                        modNames.Add("Shift");
                    }
                }
                else if (up == "WIN" || up == "WINDOWS")
                {
                    if ((mod & MOD_WIN) == 0)
                    {
                        mod |= MOD_WIN;
                        modNames.Add("Win");
                    }
                }
                else
                {
                    keyPart = p;
                }
            }

            if (string.IsNullOrEmpty(keyPart))
            {
                return new ParsedHotkey(0U, 0U, string.Empty);
            }

            string upKey = keyPart.ToUpperInvariant();
            uint vk = 0U;
            if (!VkMap.TryGetValue(upKey, out vk))
            {
                VkMap.TryGetValue(keyPart, out vk);
            }
            if (vk == 0U && keyPart.Length == 1)
            {
                short scan = Win32Defs.VkKeyScanW(keyPart[0]);
                if (scan != -1)
                {
                    vk = (uint)(scan & 0xFF);
                }
            }
            if (vk == 0U)
            {
                return new ParsedHotkey(0U, 0U, string.Empty);
            }

            string keyDisplay;
            if (!VkNameMap.TryGetValue(vk, out keyDisplay))
            {
                keyDisplay = upKey;
            }
            modNames.Add(keyDisplay);
            string canonical = string.Join("+", modNames.ToArray());
            return new ParsedHotkey(mod, vk, canonical);
        }

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:316-329 (format_hotkey)
        public static string FormatHotkey(uint mod, uint vk)
        {
            List<string> parts = new List<string>();
            if ((mod & MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((mod & MOD_ALT) != 0) parts.Add("Alt");
            if ((mod & MOD_SHIFT) != 0) parts.Add("Shift");
            if ((mod & MOD_WIN) != 0) parts.Add("Win");
            string keyName;
            if (!VkNameMap.TryGetValue(vk, out keyName))
            {
                keyName = string.Format("0x{0:X}", vk);
            }
            parts.Add(keyName);
            return string.Join("+", parts.ToArray());
        }

        // Instance members
        private readonly HotkeyCallback _callback;
        private readonly ForegroundCheckCallback _foregroundFn;
        private readonly HotkeyErrorCallback _onError;
        private readonly int _hotkeyId;
        private readonly object _lock = new object();

        private Thread _thread;
        private Thread _stoppingThread;
        private uint _threadId;
        private volatile bool _running;
        private volatile bool _registered;
        private volatile bool _shuttingDown;
        private HotkeyWorkerState _workerState;
        private HotkeyWorkerState _stoppingState;
        private string _currentCanonical = string.Empty;
        private uint _currentMod;
        private uint _currentVk;
        private string _lastError = string.Empty;

        public bool IsActive
        {
            get { return _running && _currentVk != 0U; }
        }

        public bool Registered { get { return _registered; } }
        public int HotkeyId { get { return _hotkeyId; } }
        public string CurrentCanonical { get { return _currentCanonical; } }
        public uint CurrentMod { get { return _currentMod; } }
        public uint CurrentVk { get { return _currentVk; } }
        public string LastError { get { return _lastError; } }

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:335-350 (__init__)
        public HotkeyManager(
            HotkeyCallback callback,
            ForegroundCheckCallback foregroundFn,
            int hotkeyId,
            HotkeyErrorCallback onError)
        {
            _callback = callback;
            _foregroundFn = foregroundFn != null ? foregroundFn : IsJdpaintForeground;
            _onError = onError;
            _hotkeyId = hotkeyId;
        }

        public HotkeyManager(HotkeyCallback callback)
            : this(callback, null, 1088, null)
        {
        }

        public void MarkShuttingDown()
        {
            _shuttingDown = true;
        }

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:355-531 (start)
        public HotkeyStartResult Start(string hotkeyStr)
        {
            if (_shuttingDown)
            {
                lock (_lock)
                {
                    _lastError = "热键管理器已关闭";
                    return new HotkeyStartResult(false, string.Empty, _lastError);
                }
            }
            Stop();
            ParsedHotkey parsed = ParseHotkey(hotkeyStr);
            if (parsed.Vk == 0U)
            {
                lock (_lock)
                {
                    _lastError = "不支持或无法识别按键：“" + (string.IsNullOrEmpty(hotkeyStr) ? "空" : hotkeyStr) + "”";
                    return new HotkeyStartResult(false, string.Empty, _lastError);
                }
            }

            uint mod = parsed.Modifiers;
            uint vk = parsed.Vk;
            string canonical = parsed.Canonical;

            HotkeyWorkerState workerState;
            ManualResetEvent stopEvent;
            ManualResetEvent readyEvt;
            bool success = false;
            string errMsg = string.Empty;
            Thread worker = null;

            while (true)
            {
                Thread staleThread = null;
                uint staleTid = 0U;
                HotkeyWorkerState staleState = null;
                lock (_lock)
                {
                    if (_thread != null || _workerState != null)
                    {
                        _running = false;
                        staleThread = _thread;
                        _thread = null;
                        staleTid = _threadId;
                        _threadId = 0U;
                        staleState = _workerState;
                        _workerState = null;
                        _currentCanonical = string.Empty;
                        _currentMod = 0U;
                        _currentVk = 0U;
                    }
                    else
                    {
                        if (_shuttingDown)
                        {
                            _lastError = "热键管理器已关闭";
                            return new HotkeyStartResult(false, string.Empty, _lastError);
                        }
                        _running = true;
                        workerState = new HotkeyWorkerState();
                        stopEvent = workerState.StopEvent;
                        readyEvt = workerState.ReadyEvent;
                        _workerState = workerState;

                        Thread created = null;
                        created = new Thread(delegate()
                        {
                            uint myTid = 0U;
                            try
                            {
                                // Create message queue for this thread before exposing thread_id.
                                Win32Defs.MSG msg;
                                Win32Defs.PeekMessageW(out msg, IntPtr.Zero, 0, 0, Win32Defs.PM_REMOVE);
                                myTid = Win32Defs.GetCurrentThreadId();
                                lock (_lock)
                                {
                                    if (_thread == created)
                                    {
                                        _threadId = myTid;
                                    }
                                }

                                bool ok = Win32Defs.RegisterHotKey(IntPtr.Zero, _hotkeyId, mod, vk);
                                if (!ok)
                                {
                                    int errCode = Marshal.GetLastWin32Error();
                                    if (errCode == Win32Defs.ERROR_HOTKEY_ALREADY_REGISTERED)
                                    {
                                        errMsg = "快捷键“" + canonical + "”已被其他程序占用，请更换按键。";
                                    }
                                    else
                                    {
                                        errMsg = string.Format("注册快捷键“{0}”失败（错误码 {1}）。", canonical, errCode);
                                    }
                                    success = false;
                                    readyEvt.Set();
                                    return;
                                }

                                success = true;
                                bool registered = true;
                                _registered = true;
                                bool reregisterErrReported = false;

                                HotkeyCallback syncFn = delegate()
                                {
                                    bool wantReg = _foregroundFn();
                                    if (wantReg && !registered)
                                    {
                                        if (Win32Defs.RegisterHotKey(IntPtr.Zero, _hotkeyId, mod, vk))
                                        {
                                            registered = true;
                                            _registered = true;
                                            if (reregisterErrReported)
                                            {
                                                reregisterErrReported = false;
                                                _lastError = string.Empty;
                                                if (_onError != null)
                                                {
                                                    try
                                                    {
                                                        _onError(false, "快捷键“" + canonical + "”已恢复就绪");
                                                    }
                                                    catch (Exception ex)
                                                    {
                                                        Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.on_error.recover", ex);
                                                    }
                                                }
                                            }
                                        }
                                        else
                                        {
                                            int errCode = Marshal.GetLastWin32Error();
                                            string msgErr;
                                            if (errCode == Win32Defs.ERROR_HOTKEY_ALREADY_REGISTERED)
                                            {
                                                msgErr = "切回目标窗口时快捷键“" + canonical + "”被其他程序占用，请更换按键。";
                                            }
                                            else
                                            {
                                                msgErr = string.Format(
                                                    "切回目标窗口时重新注册快捷键“{0}”失败（错误码 {1}）。",
                                                    canonical, errCode);
                                            }
                                            _lastError = msgErr;
                                            if (!reregisterErrReported)
                                            {
                                                reregisterErrReported = true;
                                                if (_onError != null)
                                                {
                                                    try
                                                    {
                                                        _onError(true, msgErr);
                                                    }
                                                    catch (Exception ex)
                                                    {
                                                        Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.on_error.fail", ex);
                                                    }
                                                }
                                            }
                                        }
                                    }
                                    else if (!wantReg && registered)
                                    {
                                        Win32Defs.UnregisterHotKey(IntPtr.Zero, _hotkeyId);
                                        registered = false;
                                        _registered = false;
                                    }
                                };

                                IntPtr hook = IntPtr.Zero;
                                Win32Defs.WinEventProc hookProc = null;
                                bool useHook = false;
                                try
                                {
                                    hookProc = delegate(
                                        IntPtr hookHandle,
                                        uint eventType,
                                        IntPtr hwnd,
                                        int idObject,
                                        int idChild,
                                        uint eventThread,
                                        uint eventTime)
                                    {
                                        try
                                        {
                                            syncFn();
                                        }
                                        catch (Exception ex)
                                        {
                                            Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.winevent", ex);
                                        }
                                    };
                                    hook = Win32Defs.SetWinEventHook(
                                        Win32Defs.EVENT_SYSTEM_FOREGROUND,
                                        Win32Defs.EVENT_SYSTEM_FOREGROUND,
                                        IntPtr.Zero,
                                        hookProc,
                                        0U,
                                        0U,
                                        Win32Defs.WINEVENT_OUTOFCONTEXT);
                                    useHook = hook != IntPtr.Zero;
                                }
                                catch (Exception ex)
                                {
                                    Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.set_winevent_hook", ex);
                                    hook = IntPtr.Zero;
                                    hookProc = null;
                                    useHook = false;
                                }

                                // Immediately unregister if target window is not foreground.
                                syncFn();
                                readyEvt.Set();

                                while (!stopEvent.WaitOne(0, false))
                                {
                                    if (useHook)
                                    {
                                        while (Win32Defs.PeekMessageW(out msg, IntPtr.Zero, 0, 0, Win32Defs.PM_REMOVE))
                                        {
                                            if (msg.message == Win32Defs.WM_QUIT)
                                            {
                                                stopEvent.Set();
                                                break;
                                            }
                                            if (msg.message == Win32Defs.WM_HOTKEY && (int)msg.wParam.ToUInt64() == _hotkeyId)
                                            {
                                                if (_foregroundFn() && _callback != null)
                                                {
                                                    try
                                                    {
                                                        _callback();
                                                    }
                                                    catch (Exception ex)
                                                    {
                                                        Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.callback", ex);
                                                    }
                                                }
                                            }
                                            else
                                            {
                                                Win32Defs.TranslateMessage(ref msg);
                                                Win32Defs.DispatchMessageW(ref msg);
                                            }
                                        }
                                        if (stopEvent.WaitOne(0, false))
                                        {
                                            break;
                                        }
                                        if (Win32Defs.MsgWaitForMultipleObjects(0U, IntPtr.Zero, false, 80U, Win32Defs.QS_ALLINPUT) == 0xFFFFFFFFU)
                                        {
                                            break;
                                        }
                                        continue;
                                    }
                                    syncFn();
                                    while (Win32Defs.PeekMessageW(out msg, IntPtr.Zero, 0, 0, Win32Defs.PM_REMOVE))
                                    {
                                        if (msg.message == Win32Defs.WM_QUIT)
                                        {
                                            stopEvent.Set();
                                            break;
                                        }
                                        if (msg.message == Win32Defs.WM_HOTKEY && (int)msg.wParam.ToUInt64() == _hotkeyId)
                                        {
                                            if (_foregroundFn() && _callback != null)
                                            {
                                                try
                                                {
                                                    _callback();
                                                }
                                                catch (Exception ex)
                                                {
                                                    Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.callback.poll", ex);
                                                }
                                            }
                                        }
                                    }
                                    if (stopEvent.WaitOne(0, false))
                                    {
                                        break;
                                    }
                                    Win32Defs.MsgWaitForMultipleObjects(0U, IntPtr.Zero, false, POLL_INTERVAL_MS, Win32Defs.QS_ALLINPUT);
                                }

                                if (registered)
                                {
                                    Win32Defs.UnregisterHotKey(IntPtr.Zero, _hotkeyId);
                                }
                                _registered = false;
                                if (hook != IntPtr.Zero)
                                {
                                    try
                                    {
                                        Win32Defs.UnhookWinEvent(hook);
                                    }
                                    catch (Exception ex)
                                    {
                                        Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.unhook_winevent", ex);
                                    }
                                }
                                GC.KeepAlive(hookProc);
                            }
                            finally
                            {
                                if (myTid != 0U)
                                {
                                    lock (_lock)
                                    {
                                        if (_threadId == myTid)
                                        {
                                            _threadId = 0U;
                                        }
                                    }
                                }
                                try
                                {
                                    readyEvt.Set();
                                }
                                catch (Exception ex)
                                {
                                    Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.ready_set", ex);
                                }
                                finally
                                {
                                    workerState.Release();
                                }
                            }
                        });

                        created.IsBackground = true;
                        worker = created;
                        _thread = worker;
                        worker.Start();
                        break;
                    }
                }
                SignalStopEvent(staleState);
                PostQuitMessage(staleTid);
                if (staleThread != null && staleThread.IsAlive && staleThread != Thread.CurrentThread)
                {
                    staleThread.Join(1000);
                }
                if (staleState != null)
                {
                    staleState.Release();
                }
            }

            bool signaled = readyEvt.WaitOne(2000, false);

            if (signaled && success)
            {
                bool stillCurrent;
                lock (_lock)
                {
                    stillCurrent = (_thread == worker && _running);
                    if (stillCurrent)
                    {
                        _currentCanonical = canonical;
                        _currentMod = mod;
                        _currentVk = vk;
                        _lastError = string.Empty;
                    }
                }
                if (stillCurrent)
                {
                    return new HotkeyStartResult(true, canonical, "快捷键“" + canonical + "”已就绪");
                }
                bool needCleanup;
                lock (_lock)
                {
                    needCleanup = (_thread == worker);
                }
                if (needCleanup)
                {
                    Stop();
                }
                string cancelledMsg = "注册快捷键“" + canonical + "”已取消。";
                lock (_lock)
                {
                    _lastError = cancelledMsg;
                }
                return new HotkeyStartResult(false, canonical, cancelledMsg);
            }

            bool needStop;
            lock (_lock)
            {
                needStop = (_thread == worker);
            }
            if (needStop)
            {
                Stop();
            }
            string failMsg = errMsg;
            if (!signaled && string.IsNullOrEmpty(failMsg))
            {
                failMsg = "注册快捷键“" + canonical + "”超时。";
            }
            lock (_lock)
            {
                _lastError = failMsg;
            }
            return new HotkeyStartResult(false, canonical, failMsg);
        }

        // V2 Source: src/jdpaint_samecolor/hotkey_manager.py:533-536 (stop)
        public void BeginStop()
        {
            uint tid;
            HotkeyWorkerState state;
            HotkeyWorkerState oldStoppingState = null;
            lock (_lock)
            {
                _running = false;
                tid = _threadId;
                _threadId = 0U;
                Thread t = _thread;
                _thread = null;
                state = _workerState;
                _workerState = null;
                _currentCanonical = string.Empty;
                _currentMod = 0U;
                _currentVk = 0U;
                if (t != null || state != null)
                {
                    oldStoppingState = _stoppingState;
                    _stoppingThread = t;
                    _stoppingState = state;
                }
            }
            SignalStopEvent(oldStoppingState);
            if (oldStoppingState != null)
            {
                oldStoppingState.Release();
            }
            SignalStopEvent(state);
            PostQuitMessage(tid);
        }

        public bool WaitStopped(int timeoutMs)
        {
            Thread t;
            HotkeyWorkerState state;
            lock (_lock)
            {
                t = _stoppingThread;
                _stoppingThread = null;
                state = _stoppingState;
                _stoppingState = null;
            }
            if (t != null && t.IsAlive && t != Thread.CurrentThread)
            {
                t.Join(timeoutMs > 0 ? timeoutMs : 0);
            }
            if (state != null)
            {
                state.Release();
            }
            return t == null || !t.IsAlive;
        }

        public void Stop()
        {
            BeginStop();
            WaitStopped(1000);
        }

        public void Dispose()
        {
            Stop();
        }

        private static void SignalStopEvent(HotkeyWorkerState state)
        {
            if (state == null)
            {
                return;
            }
            try
            {
                state.StopEvent.Set();
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.stop_event", ex);
            }
        }

        private static void PostQuitMessage(uint tid)
        {
            if (tid == 0U)
            {
                return;
            }
            try
            {
                Win32Defs.PostThreadMessageW(tid, Win32Defs.WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.hotkey_manager.post_quit", ex);
            }
        }
    }
}
