using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace PureCS.Jdpaint
{
    /// <summary>
    /// Safe Win32 discovery and input helpers for JDPaint 5.21.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/win32_input.py (Part 2).
    /// </summary>
    public static partial class Win32Input
    {
        private static readonly Regex _wsRegex = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly Regex _unitSuffixRegex = new Regex(
            "(?i)(mm|毫米|度|°|转/分|r/min|m/min|%)$",
            RegexOptions.Compiled);
        private static readonly Regex _numberRegex = new Regex(
            @"^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?$",
            RegexOptions.Compiled);

        // V2 Source: src/jdpaint_samecolor/win32_input.py:477-486 (_send_inputs)
        private static void SendInputs(Win32Defs.INPUT[] inputs)
        {
            int count = inputs.Length;
            uint sent = Win32Defs.SendInput((uint)count, inputs, Marshal.SizeOf(typeof(Win32Defs.INPUT)));
            if ((int)sent != count)
            {
                throw new WindowError(string.Format(
                    "SendInput 只发送了 {0}/{1} 个输入事件，错误码：{2}。",
                    sent,
                    count,
                    Marshal.GetLastWin32Error()));
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:489-493 (_mouse_input)
        private static Win32Defs.INPUT MouseInput(uint flags)
        {
            Win32Defs.INPUT value = new Win32Defs.INPUT();
            value.type = Win32Defs.INPUT_MOUSE;
            value.value.mi.dwFlags = flags;
            return value;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:496-502 (_key_input)
        private static Win32Defs.INPUT KeyInput(ushort virtualKey, ushort scanCode, uint flags)
        {
            Win32Defs.INPUT value = new Win32Defs.INPUT();
            value.type = Win32Defs.INPUT_KEYBOARD;
            value.value.ki.wVk = virtualKey;
            value.value.ki.wScan = scanCode;
            value.value.ki.dwFlags = flags;
            return value;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:505-511 (cursor_clip_rect)
        public static bool TryGetCursorClipRect(out Win32Defs.RECT rect)
        {
            return Win32Defs.GetClipCursor(out rect);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:514-548 (move_cursor)
        public static void MoveCursor(int x, int y)
        {
            int actualX = x;
            int actualY = y;
            Stopwatch sw = Stopwatch.StartNew();
            while (true)
            {
                if (!Win32Defs.SetCursorPos(x, y))
                {
                    throw new WindowError("移动鼠标失败，错误码：" + Marshal.GetLastWin32Error() + "。");
                }
                Win32Defs.POINT pt;
                if (Win32Defs.GetCursorPos(out pt))
                {
                    actualX = pt.x;
                    actualY = pt.y;
                    if (actualX == x && actualY == y)
                    {
                        return;
                    }
                }
                if (sw.Elapsed.TotalSeconds >= 0.72)
                {
                    break;
                }
                Thread.Sleep(20);
            }
            Win32Defs.RECT clip;
            if (TryGetCursorClipRect(out clip) && !PointInside(clip, x, y))
            {
                throw new WindowError(string.Format(
                    "鼠标未能移动到目标位置 ({0},{1})：目标在临时鼠标限制区域 " +
                    "({2},{3})-({4},{5}) 之外，光标停在 ({6},{7})。\n" +
                    "请稍等一秒再试；如仍失败，请先手动点一下精雕画布。",
                    x, y, clip.left, clip.top, clip.right, clip.bottom, actualX, actualY));
            }
            throw new WindowError(string.Format(
                "鼠标未能移动到目标位置 ({0},{1})，光标停在 ({2},{3})。",
                x, y, actualX, actualY));
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:551-557 (physical_click_at)
        public static void PhysicalClickAt(int x, int y)
        {
            MoveCursor(x, y);
            SendInputs(new Win32Defs.INPUT[]
            {
                MouseInput(Win32Defs.MOUSEEVENTF_LEFTDOWN),
                MouseInput(Win32Defs.MOUSEEVENTF_LEFTUP)
            });
            Thread.Sleep(60);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:560-561 (_point_inside)
        public static bool PointInside(Win32Defs.RECT rect, int x, int y)
        {
            return rect.left <= x && x < rect.right && rect.top <= y && y < rect.bottom;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:564-573 (_belongs_to)
        private static bool BelongsTo(IntPtr hwnd, IntPtr ancestor)
        {
            IntPtr current = hwnd;
            for (int i = 0; i < 30; i++)
            {
                if (current == ancestor)
                {
                    return true;
                }
                if (current == IntPtr.Zero)
                {
                    return false;
                }
                current = Win32Defs.GetParent(current);
            }
            return false;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:576-586 (window_style)
        public static uint WindowStyle(IntPtr hwnd, bool exStyle)
        {
            if (hwnd == IntPtr.Zero)
            {
                return 0;
            }
            int index = exStyle ? Win32Defs.GWL_EXSTYLE : Win32Defs.GWL_STYLE;
            try
            {
                return unchecked((uint)Win32Defs.GetWindowLongW(hwnd, index));
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.window_style", ex);
                return 0;
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:589-617 (is_click_through)
        public static bool IsClickThrough(IntPtr hwnd, int x, int y)
        {
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }
            string cls = ClassName(hwnd);
            if (cls == "Static")
            {
                return true;
            }
            if (cls == "Button" && (WindowStyle(hwnd, false) & 0x0000000FU) == 0x00000007U)
            {
                return true;
            }
            try
            {
                int packed = ((y & 0xFFFF) << 16) | (x & 0xFFFF);
                UIntPtr result;
                IntPtr ok = Win32Defs.SendMessageTimeoutW(
                    hwnd,
                    Win32Defs.WM_NCHITTEST,
                    UIntPtr.Zero,
                    new IntPtr(packed),
                    Win32Defs.SMTO_ABORTIFHUNG,
                    100,
                    out result);
                if (ok == IntPtr.Zero)
                {
                    return false;
                }
                return (result.ToUInt64() & 0xFFFFFFFFUL) == 0xFFFFFFFFUL;
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.is_click_through", ex);
                return false;
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:620-630 (point_hits_window)
        public static bool PointHitsWindow(int x, int y, IntPtr ancestor)
        {
            IntPtr hit = Win32Defs.WindowFromPoint(new Win32Defs.POINT(x, y));
            if (hit == IntPtr.Zero)
            {
                return false;
            }
            if (WindowPid(hit) != WindowPid(ancestor))
            {
                return false;
            }
            if (BelongsTo(hit, ancestor))
            {
                return true;
            }
            return IsClickThrough(hit, x, y);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:633-685 (physical_click_window)
        public static void PhysicalClickWindow(IntPtr hwnd, int? offsetX, int? offsetY)
        {
            if (hwnd == IntPtr.Zero || !Win32Defs.IsWindow(hwnd))
            {
                throw new WindowError("目标控件不存在。");
            }
            if (!IsVisible(hwnd))
            {
                throw new WindowError("目标控件当前不可见。");
            }
            if (!IsEnabled(hwnd))
            {
                throw new WindowError("目标控件当前不可用：" + WindowText(hwnd) + "。");
            }

            Stopwatch sw = Stopwatch.StartNew();
            IntPtr hit = IntPtr.Zero;
            int x = 0;
            int y = 0;
            while (true)
            {
                Win32Defs.RECT rect = WindowRect(hwnd);
                if (rect.right <= rect.left || rect.bottom <= rect.top)
                {
                    throw new WindowError("目标控件的位置无效。");
                }
                x = offsetX.HasValue ? (rect.left + offsetX.Value) : ((rect.left + rect.right) / 2);
                y = offsetY.HasValue ? (rect.top + offsetY.Value) : ((rect.top + rect.bottom) / 2);
                if (!PointInside(rect, x, y))
                {
                    throw new WindowError("目标点击位置超出控件范围。");
                }
                hit = Win32Defs.WindowFromPoint(new Win32Defs.POINT(x, y));
                if (hit != IntPtr.Zero && BelongsTo(hit, hwnd))
                {
                    break;
                }
                if (hit != IntPtr.Zero &&
                    WindowPid(hit) == WindowPid(hwnd) &&
                    IsClickThrough(hit, x, y))
                {
                    break;
                }
                if (sw.Elapsed.TotalSeconds >= 1.5)
                {
                    string targetLabel = WindowText(hwnd);
                    if (string.IsNullOrEmpty(targetLabel))
                    {
                        targetLabel = ClassName(hwnd);
                    }
                    string hitLabel = "空";
                    int hitId = 0;
                    if (hit != IntPtr.Zero)
                    {
                        hitLabel = WindowText(hit);
                        if (string.IsNullOrEmpty(hitLabel))
                        {
                            hitLabel = ClassName(hit);
                        }
                        hitId = GetControlId(hit);
                    }
                    throw new WindowError(string.Format(
                        "点击位置没有落在目标控件上，已停止，避免把参数输入到其他控件。" +
                        "目标：{0}（id={1}），该位置实际是：{2}（id={3}）。",
                        targetLabel, GetControlId(hwnd), hitLabel, hitId));
                }
                Thread.Sleep(30);
            }
            PhysicalClickAt(x, y);
        }

        private static void TryReleaseKeys(ushort[] virtualKeys)
        {
            if (virtualKeys == null || virtualKeys.Length == 0) return;
            Win32Defs.INPUT[] ups = new Win32Defs.INPUT[virtualKeys.Length];
            for (int i = 0; i < virtualKeys.Length; i++)
            {
                ups[i] = KeyInput(virtualKeys[i], 0, Win32Defs.KEYEVENTF_KEYUP);
            }
            try
            {
                uint sent = Win32Defs.SendInput((uint)ups.Length, ups, Marshal.SizeOf(typeof(Win32Defs.INPUT)));
                if ((int)sent != ups.Length)
                {
                    Win32DebugLog.DebugThrottled(
                        "jdpaint.win32_input.try_release_keys",
                        new WindowError(string.Format("补发按键释放不完整：{0}/{1}", sent, ups.Length)));
                }
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.try_release_keys", ex);
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:688-693 (send_virtual_key)
        public static void SendVirtualKey(ushort virtualKey, double pause)
        {
            bool succeeded = false;
            try
            {
                SendInputs(new Win32Defs.INPUT[]
                {
                    KeyInput(virtualKey, 0, 0),
                    KeyInput(virtualKey, 0, Win32Defs.KEYEVENTF_KEYUP)
                });
                succeeded = true;
            }
            finally
            {
                if (!succeeded)
                {
                    TryReleaseKeys(new ushort[] { virtualKey });
                }
            }
            SleepSeconds(pause);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:696-703 (send_hotkey)
        public static void SendHotkey(ushort modifier, ushort virtualKey, double pause)
        {
            bool succeeded = false;
            try
            {
                SendInputs(new Win32Defs.INPUT[]
                {
                    KeyInput(modifier, 0, 0),
                    KeyInput(virtualKey, 0, 0),
                    KeyInput(virtualKey, 0, Win32Defs.KEYEVENTF_KEYUP),
                    KeyInput(modifier, 0, Win32Defs.KEYEVENTF_KEYUP)
                });
                succeeded = true;
            }
            finally
            {
                if (!succeeded)
                {
                    TryReleaseKeys(new ushort[] { virtualKey, modifier });
                }
            }
            SleepSeconds(pause);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:706-729 (wait_modifiers_released)
        public static bool WaitModifiersReleased(double timeout)
        {
            Stopwatch sw = Stopwatch.StartNew();
            int[] keys = new int[] { Win32Defs.VK_CONTROL, Win32Defs.VK_MENU, Win32Defs.VK_SHIFT };
            while (true)
            {
                bool anyDown = false;
                for (int i = 0; i < keys.Length; i++)
                {
                    int state;
                    try
                    {
                        state = Win32Defs.GetAsyncKeyState(keys[i]);
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.win32_input.wait_modifiers_released", ex);
                        state = 0;
                    }
                    if ((state & 0x8000) != 0)
                    {
                        anyDown = true;
                        break;
                    }
                }
                if (!anyDown)
                {
                    return true;
                }
                if (sw.Elapsed.TotalSeconds >= timeout)
                {
                    return false;
                }
                Thread.Sleep(20);
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:732-755 (send_unicode_text)
        public static void SendUnicodeText(string text, double pause)
        {
            string safeText = text ?? string.Empty;
            for (int i = 0; i < safeText.Length; i++)
            {
                char ch = safeText[i];
                if (ch == '\r')
                {
                    continue;
                }
                if (ch == '\n')
                {
                    SendVirtualKey((ushort)Win32Defs.VK_RETURN, pause);
                    continue;
                }
                ushort codeUnit = (ushort)ch;
                SendInputs(new Win32Defs.INPUT[]
                {
                    KeyInput(0, codeUnit, Win32Defs.KEYEVENTF_UNICODE),
                    KeyInput(0, codeUnit, Win32Defs.KEYEVENTF_UNICODE | Win32Defs.KEYEVENTF_KEYUP)
                });
                SleepSeconds(pause);
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:758-799 (assert_input_target)
        public static void AssertInputTarget(IntPtr dialog, IntPtr target, string label)
        {
            string safeLabel = string.IsNullOrEmpty(label) ? "输入框" : label;
            if (dialog == IntPtr.Zero || !Win32Defs.IsWindow(dialog))
            {
                throw new WindowError(safeLabel + "写入前精雕参数窗口已关闭。");
            }
            if (target == IntPtr.Zero || !Win32Defs.IsWindow(target))
            {
                throw new WindowError(safeLabel + "写入前目标控件已消失。");
            }
            IntPtr foreground = Win32Defs.GetForegroundWindow();
            if (foreground == IntPtr.Zero || WindowPid(foreground) != WindowPid(dialog))
            {
                string title = "无";
                if (foreground != IntPtr.Zero)
                {
                    try
                    {
                        title = InternalWindowText(foreground);
                        if (string.IsNullOrEmpty(title))
                        {
                            title = ClassName(foreground);
                        }
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.win32_input.assert_input_target.fg", ex);
                        title = "hwnd=" + foreground.ToInt64();
                    }
                }
                throw new WindowError(string.Format(
                    "{0}写入前焦点不在精雕：前台窗口是“{1}”。已停止输入，避免把参数打到别的程序。",
                    safeLabel, title));
            }
            IntPtr focus = FocusedWindow(dialog);
            bool focusOk = focus != IntPtr.Zero &&
                (focus == target ||
                 BelongsTo(focus, target) ||
                 (ClassName(focus) == "ComboBox" && Win32Defs.GetParent(target) == focus));
            if (!focusOk)
            {
                int focusId = -1;
                if (focus != IntPtr.Zero)
                {
                    try
                    {
                        focusId = GetControlId(focus);
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.win32_input.assert_input_target.id", ex);
                        focusId = -1;
                    }
                }
                throw new WindowError(string.Format(
                    "{0}写入前键盘焦点已离开目标控件（当前焦点 id={1}）。已停止输入，避免参数串到相邻控件。",
                    safeLabel, focusId));
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:802-807 (send_unicode_text_guarded)
        public static void SendUnicodeTextGuarded(
            string text,
            IntPtr dialog,
            IntPtr target,
            string label,
            double pause)
        {
            string safeText = text ?? string.Empty;
            for (int i = 0; i < safeText.Length; i++)
            {
                AssertInputTarget(dialog, target, label);
                SendUnicodeText(safeText[i].ToString(), pause);
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:810-838 (clipboard_read_text)
        public static string ClipboardReadText()
        {
            bool opened = false;
            try
            {
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    if (Win32Defs.OpenClipboard(IntPtr.Zero))
                    {
                        opened = true;
                        break;
                    }
                    Thread.Sleep(50);
                }
                if (!opened)
                {
                    return null;
                }
                if (!Win32Defs.IsClipboardFormatAvailable(Win32Defs.CF_UNICODETEXT))
                {
                    return null;
                }
                IntPtr handle = Win32Defs.GetClipboardData(Win32Defs.CF_UNICODETEXT);
                if (handle == IntPtr.Zero)
                {
                    return null;
                }
                IntPtr pointer = Win32Defs.GlobalLock(handle);
                if (pointer == IntPtr.Zero)
                {
                    return null;
                }
                try
                {
                    return Marshal.PtrToStringUni(pointer);
                }
                finally
                {
                    Win32Defs.GlobalUnlock(handle);
                }
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.clipboard_read_text", ex);
                return null;
            }
            finally
            {
                if (opened)
                {
                    Win32Defs.CloseClipboard();
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:841-899 (clipboard_write_text)
        public static bool ClipboardWriteText(string text)
        {
            string safeText = text ?? string.Empty;
            byte[] data = Encoding.Unicode.GetBytes(safeText + "\0");
            IntPtr handle = Win32Defs.GlobalAlloc(Win32Defs.GMEM_MOVEABLE, new UIntPtr((uint)data.Length));
            if (handle == IntPtr.Zero)
            {
                return false;
            }
            IntPtr pointer = Win32Defs.GlobalLock(handle);
            if (pointer == IntPtr.Zero)
            {
                Win32Defs.GlobalFree(handle);
                return false;
            }
            try
            {
                Marshal.Copy(data, 0, pointer, data.Length);
            }
            finally
            {
                Win32Defs.GlobalUnlock(handle);
            }

            bool opened = false;
            try
            {
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    if (Win32Defs.OpenClipboard(IntPtr.Zero))
                    {
                        opened = true;
                        break;
                    }
                    Thread.Sleep(50);
                }
                if (!opened)
                {
                    Win32Defs.GlobalFree(handle);
                    return false;
                }

                List<uint> fmts = new List<uint>();
                uint fmt = 0;
                while (true)
                {
                    fmt = Win32Defs.EnumClipboardFormats(fmt);
                    if (fmt == 0)
                    {
                        break;
                    }
                    fmts.Add(fmt);
                }
                if (!CanOverwriteClipboardFormats(fmts))
                {
                    Win32Defs.GlobalFree(handle);
                    return false;
                }
                if (!Win32Defs.EmptyClipboard())
                {
                    Win32Defs.GlobalFree(handle);
                    return false;
                }
                if (Win32Defs.SetClipboardData(Win32Defs.CF_UNICODETEXT, handle) == IntPtr.Zero)
                {
                    Win32Defs.GlobalFree(handle);
                    return false;
                }
                handle = IntPtr.Zero;
                return true;
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.clipboard_write_text", ex);
                if (handle != IntPtr.Zero)
                {
                    Win32Defs.GlobalFree(handle);
                }
                return false;
            }
            finally
            {
                if (opened)
                {
                    Win32Defs.CloseClipboard();
                }
            }
        }

        // Pure helper matching win32_input.py:878-886 clipboard format safety check.
        public static bool CanOverwriteClipboardFormats(IList<uint> formats)
        {
            if (formats == null || formats.Count == 0)
            {
                return true;
            }
            bool hasText = false;
            bool hasNonText = false;
            for (int i = 0; i < formats.Count; i++)
            {
                uint f = formats[i];
                if (f == Win32Defs.CF_UNICODETEXT || f == Win32Defs.CF_TEXT)
                {
                    hasText = true;
                }
                if (f >= 0xC000U || Array.IndexOf(Win32Defs.NonTextClipboardFormats, f) >= 0)
                {
                    hasNonText = true;
                }
            }
            return hasText && !hasNonText;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:902-921 (find_top_dialog)
        public static IntPtr FindTopDialog(uint pid, string title, double timeout, bool ignoreCancel)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (!ignoreCancel && JdpaintCancelState.Requested())
                {
                    throw new JdpaintCancelledException("用户中断了精雕操作");
                }
                List<IntPtr> tops = TopWindows();
                for (int i = 0; i < tops.Count; i++)
                {
                    IntPtr hwnd = tops[i];
                    if (WindowPid(hwnd) != pid)
                    {
                        continue;
                    }
                    if (!IsVisible(hwnd))
                    {
                        continue;
                    }
                    if (ClassName(hwnd) != "#32770")
                    {
                        continue;
                    }
                    if (string.Equals(WindowText(hwnd), title, StringComparison.Ordinal))
                    {
                        return hwnd;
                    }
                }
                if (ignoreCancel)
                {
                    Thread.Sleep(30);
                }
                else if (JdpaintCancelState.Sleep(0.03))
                {
                    throw new JdpaintCancelledException("用户中断了精雕操作");
                }
            }
            throw new WindowError("等待精雕窗口“" + title + "”超时。");
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:924-937 (visible_controls)
        public static List<IntPtr> VisibleControls(
            IntPtr parent,
            int? controlId,
            string classFilter,
            bool? enabled)
        {
            List<IntPtr> result = new List<IntPtr>();
            List<IntPtr> children = ChildWindows(parent);
            for (int i = 0; i < children.Count; i++)
            {
                IntPtr hwnd = children[i];
                if (!IsVisible(hwnd))
                {
                    continue;
                }
                if (controlId.HasValue && GetControlId(hwnd) != controlId.Value)
                {
                    continue;
                }
                if (classFilter != null && ClassName(hwnd) != classFilter)
                {
                    continue;
                }
                if (enabled.HasValue && IsEnabled(hwnd) != enabled.Value)
                {
                    continue;
                }
                result.Add(hwnd);
            }
            return result;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:940-951 (find_control)
        public static IntPtr FindControl(
            IntPtr parent,
            int controlId,
            string classFilter,
            bool? enabled,
            bool required)
        {
            List<IntPtr> matches = VisibleControls(parent, controlId, classFilter, enabled);
            if (matches.Count > 1)
            {
                SortByRectDesc(matches);
            }
            if (matches.Count > 0)
            {
                return matches[0];
            }
            if (required)
            {
                throw new WindowError("当前页面没有找到可见控件 " + controlId + "。");
            }
            return IntPtr.Zero;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:954-959 (find_visible_child_edit)
        public static IntPtr FindVisibleChildEdit(IntPtr parent)
        {
            List<IntPtr> candidates = VisibleControls(parent, null, "Edit", true);
            if (candidates.Count == 0)
            {
                return IntPtr.Zero;
            }
            SortByRectDesc(candidates);
            return candidates[0];
        }

        private static void SortByRectDesc(List<IntPtr> handles)
        {
            handles.Sort(delegate(IntPtr a, IntPtr b)
            {
                Win32Defs.RECT ra = WindowRect(a);
                Win32Defs.RECT rb = WindowRect(b);
                int cmp = rb.left.CompareTo(ra.left);
                if (cmp != 0) return cmp;
                cmp = rb.top.CompareTo(ra.top);
                if (cmp != 0) return cmp;
                cmp = rb.right.CompareTo(ra.right);
                if (cmp != 0) return cmp;
                return rb.bottom.CompareTo(ra.bottom);
            });
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:962-975 (control_text)
        public static string ControlText(IntPtr hwnd, bool preferEdit)
        {
            string own = ReadControlTextOne(hwnd);
            if (preferEdit && ClassName(hwnd) == "ComboBox")
            {
                IntPtr edit = FindVisibleChildEdit(hwnd);
                if (edit != IntPtr.Zero)
                {
                    string child = ReadControlTextOne(edit);
                    if (!string.IsNullOrEmpty(child))
                    {
                        return child;
                    }
                }
            }
            return own;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:963-967 (_read_one)
        private static string ReadControlTextOne(IntPtr hwnd)
        {
            try
            {
                return MessageText(hwnd);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.control_text.fallback", ex);
                return WindowText(hwnd);
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:978-984 (control_checked)
        public static int ControlChecked(IntPtr hwnd)
        {
            if (ClassName(hwnd) != "Button")
            {
                throw new WindowError("目标不是复选框。");
            }
            UIntPtr value;
            bool ok = MessageTimeout(hwnd, Win32Defs.BM_GETCHECK, UIntPtr.Zero, IntPtr.Zero, 800, out value);
            if (!ok)
            {
                throw new WindowError("读取复选框状态超时。");
            }
            return (int)value.ToUInt64();
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:987-1012 (wait_until)
        public static bool WaitUntil(
            JdpaintCancelState.Predicate predicate,
            double timeout,
            double interval,
            string message,
            bool ignoreCancel)
        {
            Stopwatch sw = Stopwatch.StartNew();
            Exception lastError = null;
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (!ignoreCancel && JdpaintCancelState.Requested())
                {
                    throw new JdpaintCancelledException("用户中断了精雕操作");
                }
                try
                {
                    if (predicate != null && predicate())
                    {
                        return true;
                    }
                }
                catch (JdpaintCancelledException)
                {
                    if (!ignoreCancel)
                    {
                        throw;
                    }
                }
                catch (Exception error)
                {
                    lastError = error;
                }
                if (ignoreCancel)
                {
                    SleepSeconds(interval);
                }
                else if (JdpaintCancelState.Sleep(interval))
                {
                    throw new JdpaintCancelledException("用户中断了精雕操作");
                }
            }
            if (!string.IsNullOrEmpty(message))
            {
                throw new WindowError(message);
            }
            if (lastError != null)
            {
                throw new WindowError("等待操作完成超时：" + lastError.Message);
            }
            throw new WindowError("等待操作完成超时。");
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1015-1024 (ensure_checkbox)
        public static void EnsureCheckbox(IntPtr hwnd, bool isChecked)
        {
            int desired = isChecked ? 1 : 0;
            if (ControlChecked(hwnd) == desired)
            {
                return;
            }
            PhysicalClickWindow(hwnd, null, null);
            WaitUntil(
                delegate { return ControlChecked(hwnd) == desired; },
                1.5,
                0.05,
                "复选框点击后状态没有改变。",
                false);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1027-1029 (normalize_text)
        public static string NormalizeText(string value)
        {
            return _wsRegex.Replace(value ?? string.Empty, string.Empty)
                .Replace('％', '%')
                .Replace('，', ',')
                .Replace('．', '.');
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1032-1044 (parse_number)
        public static double ParseNumber(string value)
        {
            string text = NormalizeText(value).Replace(",", string.Empty);
            text = _unitSuffixRegex.Replace(text, string.Empty);
            if (!_numberRegex.IsMatch(text))
            {
                throw new WindowError("控件返回值不是数字：" + value + "。");
            }
            double number;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
            {
                throw new WindowError("控件返回值不是数字：" + value + "。");
            }
            if (double.IsNaN(number) || double.IsInfinity(number))
            {
                throw new WindowError("控件返回值不是有限数字：" + value + "。");
            }
            return number;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1047-1049 (numbers_equal)
        public static bool NumbersEqual(double left, double right, double tolerance)
        {
            double tol = Math.Max(tolerance, Math.Abs(right) * 1e-9);
            return Math.Abs(left - right) <= tol;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1052-1062 (_message_timeout)
        public static bool MessageTimeout(
            IntPtr hwnd,
            uint message,
            UIntPtr wParam,
            IntPtr lParam,
            int timeoutMs,
            out UIntPtr result)
        {
            if (hwnd == IntPtr.Zero || !Win32Defs.IsWindow(hwnd))
            {
                throw new WindowError("目标控件已关闭，无法发送窗口消息。");
            }
            IntPtr ok = Win32Defs.SendMessageTimeoutW(
                hwnd,
                message,
                wParam,
                lParam,
                Win32Defs.SMTO_BLOCK | Win32Defs.SMTO_ABORTIFHUNG,
                (uint)(timeoutMs > 0 ? timeoutMs : 800),
                out result);
            return ok != IntPtr.Zero;
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1065-1076 (message_text)
        public static string MessageText(IntPtr hwnd)
        {
            UIntPtr lengthVal;
            bool ok = MessageTimeout(hwnd, Win32Defs.WM_GETTEXTLENGTH, UIntPtr.Zero, IntPtr.Zero, 800, out lengthVal);
            if (!ok)
            {
                throw new WindowError("WM_GETTEXTLENGTH 没有响应。");
            }
            int charCount = (int)lengthVal.ToUInt64() + 2;
            IntPtr buffer = Marshal.AllocHGlobal(charCount * 2);
            try
            {
                Marshal.WriteInt16(buffer, 0);
                UIntPtr written;
                ok = MessageTimeout(
                    hwnd,
                    Win32Defs.WM_GETTEXT,
                    new UIntPtr((uint)charCount),
                    buffer,
                    800,
                    out written);
                if (!ok)
                {
                    throw new WindowError("WM_GETTEXT 没有响应。");
                }
                return Marshal.PtrToStringUni(buffer) ?? string.Empty;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1079-1085 (message_set_text)
        public static bool MessageSetText(IntPtr hwnd, string text)
        {
            IntPtr buffer = Marshal.StringToHGlobalUni(text ?? string.Empty);
            try
            {
                UIntPtr result;
                return MessageTimeout(hwnd, Win32Defs.WM_SETTEXT, UIntPtr.Zero, buffer, 800, out result);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1088-1099 (notify_text_changed)
        public static bool NotifyTextChanged(IntPtr control, IntPtr parent, bool isCombo)
        {
            if (parent == IntPtr.Zero)
            {
                return false;
            }
            uint controlId = (uint)(GetControlId(control) & 0xFFFF);
            uint code = isCombo ? Win32Defs.CBN_EDITCHANGE : Win32Defs.EN_CHANGE;
            uint wParam = ((code & 0xFFFFU) << 16) | controlId;
            UIntPtr result;
            return MessageTimeout(parent, Win32Defs.WM_COMMAND, new UIntPtr(wParam), control, 800, out result);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1102-1115 (message_target)
        public static void MessageTarget(
            IntPtr container,
            out IntPtr target,
            out IntPtr parent,
            out bool isCombo)
        {
            string cls = ClassName(container);
            if (cls == "ComboBox")
            {
                IntPtr edit = FindVisibleChildEdit(container);
                target = edit != IntPtr.Zero ? edit : container;
                parent = Win32Defs.GetParent(container);
                isCombo = true;
                return;
            }
            if (cls == "Edit")
            {
                target = container;
                parent = Win32Defs.GetParent(container);
                isCombo = false;
                return;
            }
            throw new WindowError("控件类型不支持消息写入：" + (string.IsNullOrEmpty(cls) ? "未知" : cls) + "。");
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1118-1125 (_combo_arrow_click)
        private static void ComboArrowClick(IntPtr hwnd)
        {
            Win32Defs.RECT rect = WindowRect(hwnd);
            int width = rect.right - rect.left;
            int height = rect.bottom - rect.top;
            int arrowInset = width / 8;
            if (arrowInset < 6) arrowInset = 6;
            if (arrowInset > 14) arrowInset = 14;
            int offsetX = width - arrowInset;
            if (offsetX < 4) offsetX = 4;
            PhysicalClickWindow(hwnd, offsetX, height / 2);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1128-1130 (click_combo_arrow)
        public static void ClickComboArrow(IntPtr hwnd)
        {
            ComboArrowClick(hwnd);
        }

        // V2 Source: src/jdpaint_samecolor/win32_input.py:1133-1154 (click_dialog_cancel)
        public static void ClickDialogCancel(IntPtr dialog, bool ignoreCancel)
        {
            if (dialog == IntPtr.Zero || !Win32Defs.IsWindow(dialog))
            {
                return;
            }
            try
            {
                IntPtr button = FindControl(dialog, 2, "Button", null, true);
                try
                {
                    PhysicalClickWindow(button, null, null);
                }
                catch (WindowError)
                {
                    if (!Win32Defs.IsWindow(dialog))
                    {
                        return;
                    }
                    throw;
                }
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.win32_input.click_dialog_cancel", ex);
                if (!Win32Defs.IsWindow(dialog))
                {
                    return;
                }
                ActivateWindow(dialog);
                SendVirtualKey((ushort)Win32Defs.VK_ESCAPE, 0.05);
            }
            WaitUntil(
                delegate { return !Win32Defs.IsWindow(dialog); },
                4.0,
                0.05,
                "点击取消后精雕窗口没有关闭。",
                ignoreCancel);
        }

        private static void SleepSeconds(double seconds)
        {
            if (seconds > 0.0)
            {
                int ms = (int)Math.Ceiling(seconds * 1000.0);
                if (ms > 0)
                {
                    Thread.Sleep(ms);
                }
            }
        }
    }
}
