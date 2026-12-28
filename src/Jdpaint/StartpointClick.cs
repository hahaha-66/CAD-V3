using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PureCS.Jdpaint
{
    public sealed class StartpointCanvasHit
    {
        private readonly IntPtr _canvasHwnd;
        private readonly int _clientX;
        private readonly int _clientY;

        public IntPtr CanvasHwnd { get { return _canvasHwnd; } }
        public int ClientX { get { return _clientX; } }
        public int ClientY { get { return _clientY; } }

        public StartpointCanvasHit(IntPtr canvasHwnd, int clientX, int clientY)
        {
            _canvasHwnd = canvasHwnd;
            _clientX = clientX;
            _clientY = clientY;
        }
    }

    public sealed class StartpointResult
    {
        private readonly bool _ok;
        private readonly string _message;

        public bool Ok { get { return _ok; } }
        public string Message { get { return _message; } }

        public StartpointResult(bool ok, string message)
        {
            _ok = ok;
            _message = message ?? string.Empty;
        }
    }

    public sealed class StartpointMonitorStartResult
    {
        private readonly bool _ok;
        private readonly string _canonicalKey;
        private readonly string _message;

        public bool Ok { get { return _ok; } }
        public string CanonicalKey { get { return _canonicalKey; } }
        public string Message { get { return _message; } }

        public StartpointMonitorStartResult(bool ok, string canonicalKey, string message)
        {
            _ok = ok;
            _canonicalKey = canonicalKey ?? string.Empty;
            _message = message ?? string.Empty;
        }
    }

    public delegate void StartpointClickCallback(int x, int y);
    public delegate bool StartpointBoolCallback();
    public delegate void StartpointStatusCallback(string message);

    /// <summary>
    /// Low-level JDPaint 5.21 startpoint clicker and mouse-hook trigger monitor.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/startpoint_click.py (Part 1).
    /// </summary>
    public static partial class StartpointClick
    {
        // Public constants
        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:32-55
        public const string DEFAULT_TRIGGER_KEY = "Alt";
        public const int CMD_SELECT_TOOL = 40900;
        public const int CMD_NODE_EDIT_TOOL = 40901;
        public const int BTN_INSERT_NODE = 1525;
        public const int BTN_SET_STARTPOINT = 1537;

        public static readonly string[] TRIGGER_KEY_OPTIONS = new string[]
        {
            "Alt", "Ctrl", "Shift", "Space", "CapsLock", "Tab",
            "Enter", "Esc", "Backspace",
            "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
            "Up", "Down", "Left", "Right",
            "F1", "F2", "F3", "F4", "F5", "F6",
            "F7", "F8", "F9", "F10", "F11", "F12",
            "A", "B", "C", "D", "E", "F", "G", "H", "I", "J",
            "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T",
            "U", "V", "W", "X", "Y", "Z",
            "0", "1", "2", "3", "4", "5", "6", "7", "8", "9",
            "Num0", "Num1", "Num2", "Num3", "Num4",
            "Num5", "Num6", "Num7", "Num8", "Num9",
            "`", "-", "=", "[", "]", "\\", ";", "'", ",", ".", "/"
        };

        private static readonly uint _currentPid = Win32Defs.GetCurrentProcessId();
        private const string CANVAS_CLASS = "JDPCLASS_V5X";

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:217-230
        private static readonly Dictionary<string, bool> _excludedCanvasClasses;
        private static readonly string[] _controlTitleMarkers = new string[] { "工具条", "导航工作条" };
        private static readonly Dictionary<string, string> _triggerKeyAliases;
        private static readonly Dictionary<string, int> _vkTriggerKeyMap;

        private sealed class CachedJdpaintEntry
        {
            public IntPtr Main;
            public IntPtr Canvas;
            public uint Pid;

            public CachedJdpaintEntry(IntPtr main, IntPtr canvas, uint pid)
            {
                Main = main;
                Canvas = canvas;
                Pid = pid;
            }
        }

        private static volatile CachedJdpaintEntry _lastJdpaintCache;

        static StartpointClick()
        {
            _excludedCanvasClasses = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            string[] excluded = new string[]
            {
                "toolbarwindow32", "button", "edit", "static", "combobox",
                "listbox", "systreeview32", "msctls_statusbar32", "#32770",
                "afxcontrolbar70"
            };
            for (int i = 0; i < excluded.Length; i++)
            {
                _excludedCanvasClasses[excluded[i]] = true;
            }

            _triggerKeyAliases = new Dictionary<string, string>(StringComparer.Ordinal);
            _triggerKeyAliases["alt"] = "Alt";
            _triggerKeyAliases["alt_l"] = "Alt";
            _triggerKeyAliases["alt_r"] = "Alt";
            _triggerKeyAliases["menu"] = "Alt";
            _triggerKeyAliases["ctrl"] = "Ctrl";
            _triggerKeyAliases["control"] = "Ctrl";
            _triggerKeyAliases["control_l"] = "Ctrl";
            _triggerKeyAliases["control_r"] = "Ctrl";
            _triggerKeyAliases["shift"] = "Shift";
            _triggerKeyAliases["shift_l"] = "Shift";
            _triggerKeyAliases["shift_r"] = "Shift";
            _triggerKeyAliases["`"] = "`";
            _triggerKeyAliases["~"] = "`";
            _triggerKeyAliases["grave"] = "`";
            _triggerKeyAliases["asciitilde"] = "`";
            _triggerKeyAliases["space"] = "Space";
            _triggerKeyAliases["spacebar"] = "Space";
            _triggerKeyAliases["空格"] = "Space";
            _triggerKeyAliases["capslock"] = "CapsLock";
            _triggerKeyAliases["caps_lock"] = "CapsLock";
            _triggerKeyAliases["caps"] = "CapsLock";
            _triggerKeyAliases["tab"] = "Tab";
            _triggerKeyAliases["enter"] = "Enter";
            _triggerKeyAliases["return"] = "Enter";
            _triggerKeyAliases["esc"] = "Esc";
            _triggerKeyAliases["escape"] = "Esc";
            _triggerKeyAliases["backspace"] = "Backspace";
            _triggerKeyAliases["insert"] = "Insert";
            _triggerKeyAliases["delete"] = "Delete";
            _triggerKeyAliases["home"] = "Home";
            _triggerKeyAliases["end"] = "End";
            _triggerKeyAliases["pageup"] = "PageUp";
            _triggerKeyAliases["prior"] = "PageUp";
            _triggerKeyAliases["pagedown"] = "PageDown";
            _triggerKeyAliases["next"] = "PageDown";
            _triggerKeyAliases["up"] = "Up";
            _triggerKeyAliases["down"] = "Down";
            _triggerKeyAliases["left"] = "Left";
            _triggerKeyAliases["right"] = "Right";
            _triggerKeyAliases["minus"] = "-";
            _triggerKeyAliases["underscore"] = "-";
            _triggerKeyAliases["equal"] = "=";
            _triggerKeyAliases["plus"] = "=";
            _triggerKeyAliases["bracketleft"] = "[";
            _triggerKeyAliases["braceleft"] = "[";
            _triggerKeyAliases["bracketright"] = "]";
            _triggerKeyAliases["braceright"] = "]";
            _triggerKeyAliases["backslash"] = "\\";
            _triggerKeyAliases["bar"] = "\\";
            _triggerKeyAliases["semicolon"] = ";";
            _triggerKeyAliases["colon"] = ";";
            _triggerKeyAliases["apostrophe"] = "'";
            _triggerKeyAliases["quotedbl"] = "'";
            _triggerKeyAliases["comma"] = ",";
            _triggerKeyAliases["less"] = ",";
            _triggerKeyAliases["period"] = ".";
            _triggerKeyAliases["greater"] = ".";
            _triggerKeyAliases["slash"] = "/";
            _triggerKeyAliases["question"] = "/";

            for (int fn = 1; fn <= 12; fn++)
            {
                _triggerKeyAliases["f" + fn] = "F" + fn;
            }
            for (int dn = 0; dn < 10; dn++)
            {
                _triggerKeyAliases["num" + dn] = "Num" + dn;
                _triggerKeyAliases["kp_" + dn] = "Num" + dn;
            }

            _vkTriggerKeyMap = new Dictionary<string, int>(StringComparer.Ordinal);
            _vkTriggerKeyMap["Alt"] = Win32Defs.VK_MENU;
            _vkTriggerKeyMap["Ctrl"] = 0x11;
            _vkTriggerKeyMap["Shift"] = 0x10;
            _vkTriggerKeyMap["Space"] = 0x20;
            _vkTriggerKeyMap["CapsLock"] = 0x14;
            _vkTriggerKeyMap["Tab"] = 0x09;
            _vkTriggerKeyMap["Enter"] = 0x0D;
            _vkTriggerKeyMap["Esc"] = 0x1B;
            _vkTriggerKeyMap["Backspace"] = 0x08;
            _vkTriggerKeyMap["Insert"] = 0x2D;
            _vkTriggerKeyMap["Delete"] = 0x2E;
            _vkTriggerKeyMap["Home"] = 0x24;
            _vkTriggerKeyMap["End"] = 0x23;
            _vkTriggerKeyMap["PageUp"] = 0x21;
            _vkTriggerKeyMap["PageDown"] = 0x22;
            _vkTriggerKeyMap["Up"] = 0x26;
            _vkTriggerKeyMap["Down"] = 0x28;
            _vkTriggerKeyMap["Left"] = 0x25;
            _vkTriggerKeyMap["Right"] = 0x27;
            _vkTriggerKeyMap["`"] = 0xC0;
            _vkTriggerKeyMap["-"] = 0xBD;
            _vkTriggerKeyMap["="] = 0xBB;
            _vkTriggerKeyMap["["] = 0xDB;
            _vkTriggerKeyMap["]"] = 0xDD;
            _vkTriggerKeyMap["\\"] = 0xDC;
            _vkTriggerKeyMap[";"] = 0xBA;
            _vkTriggerKeyMap["'"] = 0xDE;
            _vkTriggerKeyMap[","] = 0xBC;
            _vkTriggerKeyMap["."] = 0xBE;
            _vkTriggerKeyMap["/"] = 0xBF;

            for (int fn = 1; fn <= 12; fn++)
            {
                _vkTriggerKeyMap["F" + fn] = 0x6F + fn;
            }
            for (int dn = 0; dn < 10; dn++)
            {
                _vkTriggerKeyMap["Num" + dn] = 0x60 + dn;
            }
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:346-365 (normalize_trigger_key)
        public static string NormalizeTriggerKey(string keyName)
        {
            if (keyName == null)
            {
                return DEFAULT_TRIGGER_KEY;
            }
            string raw = keyName.Trim();
            if (raw.Length == 0)
            {
                return DEFAULT_TRIGGER_KEY;
            }
            if (_vkTriggerKeyMap.ContainsKey(raw))
            {
                return raw;
            }
            string lowered = raw.ToLowerInvariant();
            string alias;
            if (_triggerKeyAliases.TryGetValue(lowered, out alias))
            {
                return alias;
            }
            if (raw.Length == 1)
            {
                char ch = char.ToUpperInvariant(raw[0]);
                if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
                {
                    return ch.ToString();
                }
                string s = ch.ToString();
                if (_vkTriggerKeyMap.ContainsKey(s))
                {
                    return s;
                }
            }
            return DEFAULT_TRIGGER_KEY;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:368-381 (keysym_to_trigger_key)
        public static string KeysymToTriggerKey(string keysym, int keycode)
        {
            string cand = NormalizeTriggerKey(keysym);
            if (cand != DEFAULT_TRIGGER_KEY ||
                (!string.IsNullOrEmpty(keysym) &&
                 (keysym == "Alt" || keysym == "alt" || keysym == "Alt_L" || keysym == "Alt_R")))
            {
                return cand;
            }
            if ((keycode >= 0x41 && keycode <= 0x5A) || (keycode >= 0x30 && keycode <= 0x39))
            {
                return ((char)keycode).ToString();
            }
            foreach (KeyValuePair<string, int> kv in _vkTriggerKeyMap)
            {
                if (kv.Value == keycode)
                {
                    return kv.Key;
                }
            }
            return DEFAULT_TRIGGER_KEY;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:384-393 (trigger_key_to_vk)
        public static int TriggerKeyToVk(string keyName)
        {
            string canonical = NormalizeTriggerKey(keyName);
            int vk;
            if (_vkTriggerKeyMap.TryGetValue(canonical, out vk))
            {
                return vk;
            }
            if (canonical.Length == 1)
            {
                char ch = canonical[0];
                if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
                {
                    return (int)ch;
                }
            }
            return 0;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:396-416 (is_trigger_key_pressed)
        public static bool IsTriggerKeyPressed(int vkCode)
        {
            int[] keys;
            if (vkCode == Win32Defs.VK_MENU)
            {
                keys = new int[] { Win32Defs.VK_MENU, Win32Defs.VK_LMENU, Win32Defs.VK_RMENU };
            }
            else if (vkCode == 0x11)
            {
                keys = new int[] { 0x11, 0xA2, 0xA3 };
            }
            else if (vkCode == 0x10)
            {
                keys = new int[] { 0x10, 0xA0, 0xA1 };
            }
            else
            {
                keys = new int[] { vkCode };
            }
            for (int i = 0; i < keys.Length; i++)
            {
                try
                {
                    if ((Win32Defs.GetAsyncKeyState(keys[i]) & 0x8000) != 0)
                    {
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.is_trigger_key_pressed", ex);
                }
            }
            return false;
        }

        public static bool IsExcludedCanvasClass(string className)
        {
            return !string.IsNullOrEmpty(className) && _excludedCanvasClasses.ContainsKey(className);
        }

        public static bool HasControlTitleMarker(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return false;
            }
            for (int i = 0; i < _controlTitleMarkers.Length; i++)
            {
                if (title.IndexOf(_controlTitleMarkers[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:517-525 (_title_matches_jdpaint)
        public static bool TitleMatchesJdpaint(string title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return false;
            }
            string lowered = title.ToLowerInvariant();
            if (lowered.IndexOf("jdpaint", StringComparison.Ordinal) >= 0 ||
                lowered.IndexOf("surfmill", StringComparison.Ordinal) >= 0)
            {
                return true;
            }
            return title.IndexOf("精雕", StringComparison.Ordinal) >= 0;
        }

        // Pure helper matching startpoint_click.py:600-635 canvas validation checks.
        public static bool IsValidCanvasCandidate(string className, string title)
        {
            if (!string.Equals(className, CANVAS_CLASS, StringComparison.Ordinal))
            {
                return false;
            }
            if (HasControlTitleMarker(title))
            {
                return false;
            }
            return true;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:423-426 (_window_text)
        private static string WindowTextInternal(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return string.Empty;
            }
            StringBuilder buffer = new StringBuilder(512);
            Win32Defs.InternalGetWindowText(hwnd, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:429-432 (_class_name)
        private static string ClassNameInternal(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
            {
                return string.Empty;
            }
            StringBuilder buffer = new StringBuilder(256);
            Win32Defs.GetClassNameW(hwnd, buffer, buffer.Capacity);
            return buffer.ToString();
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:435-436 (_is_visible)
        private static bool IsVisibleInternal(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && Win32Defs.IsWindowVisible(hwnd);
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:439-444 (_window_rect)
        private static Win32Defs.RECT WindowRectInternal(IntPtr hwnd)
        {
            Win32Defs.RECT rect;
            if (!Win32Defs.GetWindowRect(hwnd, out rect))
            {
                return new Win32Defs.RECT(0, 0, 0, 0);
            }
            return rect;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:447-456 (_enum_top_windows)
        private static List<IntPtr> EnumTopWindows()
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

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:459-468 (_enum_child_windows)
        private static List<IntPtr> EnumChildWindows(IntPtr parent)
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

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:471-474 (_get_window_pid)
        private static uint GetWindowPid(IntPtr hwnd)
        {
            uint pid;
            Win32Defs.GetWindowThreadProcessId(hwnd, out pid);
            return pid;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:477-488 (_find_canvas)
        private static IntPtr FindCanvas(IntPtr mainHwnd)
        {
            IntPtr found = IntPtr.Zero;
            Win32Defs.EnumWindowsProc cb = delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (ClassNameInternal(hwnd) == CANVAS_CLASS && IsVisibleInternal(hwnd))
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

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:495-514 (_is_valid_cached_jdpaint)
        private static bool IsValidCachedJdpaint(CachedJdpaintEntry entry)
        {
            if (entry == null || entry.Main == IntPtr.Zero || entry.Canvas == IntPtr.Zero)
            {
                return false;
            }
            if (!Win32Defs.IsWindow(entry.Main) || !IsVisibleInternal(entry.Main))
            {
                return false;
            }
            if (!Win32Defs.IsWindow(entry.Canvas) || !IsVisibleInternal(entry.Canvas))
            {
                return false;
            }
            uint pid = GetWindowPid(entry.Main);
            if (pid == 0 || pid == _currentPid || pid != entry.Pid)
            {
                return false;
            }
            if (!TitleMatchesJdpaint(WindowTextInternal(entry.Main)))
            {
                return false;
            }
            return ClassNameInternal(entry.Canvas) == CANVAS_CLASS;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:528-538 (cached_jdpaint_main_window)
        public static IntPtr CachedJdpaintMainWindow()
        {
            CachedJdpaintEntry cache = _lastJdpaintCache;
            if (cache != null && IsValidCachedJdpaint(cache))
            {
                return cache.Main;
            }
            return IntPtr.Zero;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:541-593 (find_jdpaint_main_window)
        public static IntPtr FindJdpaintMainWindow()
        {
            CachedJdpaintEntry cache = _lastJdpaintCache;
            IntPtr foreground = Win32Defs.GetForegroundWindow();
            if (foreground != IntPtr.Zero)
            {
                List<IntPtr> candidates = new List<IntPtr>(2);
                candidates.Add(foreground);
                IntPtr root = Win32Defs.GetAncestor(foreground, Win32Defs.GA_ROOT);
                if (root != IntPtr.Zero && root != foreground)
                {
                    candidates.Add(root);
                }
                for (int i = 0; i < candidates.Count; i++)
                {
                    IntPtr candidate = candidates[i];
                    uint pid = GetWindowPid(candidate);
                    if (pid == _currentPid)
                    {
                        continue;
                    }
                    if (cache != null && candidate == cache.Main && IsValidCachedJdpaint(cache))
                    {
                        return candidate;
                    }
                    if (!TitleMatchesJdpaint(WindowTextInternal(candidate)))
                    {
                        continue;
                    }
                    IntPtr canvas = FindCanvas(candidate);
                    if (canvas != IntPtr.Zero)
                    {
                        _lastJdpaintCache = new CachedJdpaintEntry(candidate, canvas, pid);
                        return candidate;
                    }
                }
            }

            if (cache != null && IsValidCachedJdpaint(cache))
            {
                return cache.Main;
            }

            int bestFg = -1;
            long bestArea = -1;
            IntPtr bestMain = IntPtr.Zero;
            IntPtr bestCanvas = IntPtr.Zero;
            uint bestPid = 0;

            List<IntPtr> tops = EnumTopWindows();
            for (int i = 0; i < tops.Count; i++)
            {
                IntPtr hwnd = tops[i];
                if (!IsVisibleInternal(hwnd))
                {
                    continue;
                }
                uint pid = GetWindowPid(hwnd);
                if (pid == _currentPid)
                {
                    continue;
                }
                if (!TitleMatchesJdpaint(WindowTextInternal(hwnd)))
                {
                    continue;
                }
                IntPtr canvas = FindCanvas(hwnd);
                if (canvas == IntPtr.Zero)
                {
                    continue;
                }
                Win32Defs.RECT rect = WindowRectInternal(hwnd);
                long w = rect.right > rect.left ? (long)(rect.right - rect.left) : 0;
                long h = rect.bottom > rect.top ? (long)(rect.bottom - rect.top) : 0;
                long area = w * h;
                int fg = hwnd == foreground ? 1 : 0;
                if (bestMain == IntPtr.Zero || fg > bestFg || (fg == bestFg && area > bestArea))
                {
                    bestFg = fg;
                    bestArea = area;
                    bestMain = hwnd;
                    bestCanvas = canvas;
                    bestPid = pid;
                }
            }

            if (bestMain != IntPtr.Zero)
            {
                _lastJdpaintCache = new CachedJdpaintEntry(bestMain, bestCanvas, bestPid);
                return bestMain;
            }
            _lastJdpaintCache = null;
            return IntPtr.Zero;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:596-632 (find_jdpaint_canvas_at_point)
        public static StartpointCanvasHit FindJdpaintCanvasAtPoint(IntPtr mainHwnd, int screenX, int screenY)
        {
            if (mainHwnd == IntPtr.Zero || !Win32Defs.IsWindow(mainHwnd))
            {
                return new StartpointCanvasHit(IntPtr.Zero, 0, 0);
            }
            IntPtr hit = Win32Defs.WindowFromPoint(new Win32Defs.POINT(screenX, screenY));
            if (hit == IntPtr.Zero)
            {
                return new StartpointCanvasHit(IntPtr.Zero, 0, 0);
            }
            if (Win32Defs.GetAncestor(hit, Win32Defs.GA_ROOT) != mainHwnd)
            {
                return new StartpointCanvasHit(IntPtr.Zero, 0, 0);
            }
            string classValue = ClassNameInternal(hit);
            string title = WindowTextInternal(hit);
            if (!IsValidCanvasCandidate(classValue, title))
            {
                return new StartpointCanvasHit(IntPtr.Zero, 0, 0);
            }
            Win32Defs.POINT clientPoint = new Win32Defs.POINT(screenX, screenY);
            if (!Win32Defs.ScreenToClient(hit, ref clientPoint))
            {
                return new StartpointCanvasHit(IntPtr.Zero, 0, 0);
            }
            Win32Defs.RECT rect;
            if (!Win32Defs.GetClientRect(hit, out rect))
            {
                return new StartpointCanvasHit(IntPtr.Zero, 0, 0);
            }
            if (!(rect.left <= clientPoint.x && clientPoint.x < rect.right &&
                  rect.top <= clientPoint.y && clientPoint.y < rect.bottom))
            {
                return new StartpointCanvasHit(IntPtr.Zero, 0, 0);
            }
            return new StartpointCanvasHit(hit, clientPoint.x, clientPoint.y);
        }
    }
}
