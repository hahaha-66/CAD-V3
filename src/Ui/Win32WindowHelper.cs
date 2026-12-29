using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PureCS.Contracts;

namespace PureCS.Ui
{
    /// <summary>
    /// Win32 window placement, desktop work area clamping, DPI scaling,
    /// double-buffering, redraw freeze, and smooth titlebar theming helpers.
    /// Safe on Windows XP SP3 (no dwmapi.dll) and Windows 10/11.
    /// Zero AutoCAD / Infra.Cad dependencies. Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public static class Win32WindowHelper
    {
        public delegate bool HostWindowRectProvider(out Rectangle rect);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private const int WM_SETREDRAW = 0x000B;
        private const int EM_SETCUEBANNER = 0x1501;
        private const int SW_SHOW = 5;
        private const int SW_RESTORE = 9;
        private const uint RDW_INVALIDATE = 0x0001;
        private const uint RDW_ERASE = 0x0004;
        private const uint RDW_ALLCHILDREN = 0x0080;
        private const uint RDW_UPDATENOW = 0x0100;
        private const uint RDW_FRAME = 0x0400;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        private const int WINDOW_FRAME_MARGIN = 8;

        private static bool _dwmUnavailable = false;
        private static PropertyInfo _doubleBufferedProp = null;
        private static bool _doubleBufferedPropResolved = false;
        private static readonly object _freezeLock = new object();
        private static readonly Dictionary<IntPtr, int> _freezeDepth = new Dictionary<IntPtr, int>();
        private static readonly object _titleBarCacheLock = new object();
        private static readonly Dictionary<IntPtr, bool> _titleBarThemeCache = new Dictionary<IntPtr, bool>();
        private static readonly Dictionary<IntPtr, bool> _titleBarHooked = new Dictionary<IntPtr, bool>();
        private static readonly object _dpiCacheLock = new object();
        private static float _cachedSystemDpiScale = 0.0f;
        private static bool _dpiEventHooked = false;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        /// <summary>
        /// Sets the Win32 cue banner (placeholder) text on a created TextBox handle.
        /// Safe no-op when control is null or handle is not yet created.
        /// </summary>
        public static void SetCueBanner(Control control, string text)
        {
            if (control == null || !control.IsHandleCreated) return;
            SendMessage(control.Handle, EM_SETCUEBANNER, IntPtr.Zero, text ?? string.Empty);
        }

        /// <summary>
        /// Moves a created Form to (x, y) at HWND_TOPMOST without activating or resizing it.
        /// </summary>
        public static bool MoveTopMostNoActivate(Form form, int x, int y)
        {
            if (form == null || !form.IsHandleCreated) return false;
            return SetWindowPos(
                form.Handle, HWND_TOPMOST, x, y, form.Width, form.Height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOSIZE);
        }

        /// <summary>
        /// Enables WinForms DoubleBuffered on any Control (including Panel / TableLayoutPanel) via reflection.
        /// Eliminates flicker on XP and Win10/11 without subclassing every stock control.
        /// </summary>
        public static void EnableDoubleBuffer(Control control)
        {
            if (control == null) return;
            try
            {
                if (!_doubleBufferedPropResolved)
                {
                    _doubleBufferedProp = typeof(Control).GetProperty(
                        "DoubleBuffered",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    _doubleBufferedPropResolved = true;
                }
                if (_doubleBufferedProp != null)
                {
                    _doubleBufferedProp.SetValue(control, true, null);
                }
            }
            catch (System.Security.SecurityException ex)
            {
                Trace.TraceWarning("EnableDoubleBuffer security error: " + ex.Message);
            }
            catch (TargetInvocationException ex)
            {
                Trace.TraceWarning("EnableDoubleBuffer invocation error: " + ex.Message);
            }
        }

        /// <summary>
        /// Clears the cached system DPI scale (for example after display settings change).
        /// </summary>
        public static void InvalidateSystemDpiCache()
        {
            lock (_dpiCacheLock)
            {
                _cachedSystemDpiScale = 0.0f;
            }
        }

        private static void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            InvalidateSystemDpiCache();
        }

        /// <summary>
        /// Returns the system DPI scale factor relative to 96 DPI (clamped 1.0 - 2.5).
        /// Safe to call before any Form handle is created. Cached until display settings change.
        /// </summary>
        public static float GetSystemDpiScale()
        {
            bool needHook = false;
            lock (_dpiCacheLock)
            {
                if (_cachedSystemDpiScale > 0.0f)
                {
                    return _cachedSystemDpiScale;
                }
                if (!_dpiEventHooked)
                {
                    _dpiEventHooked = true;
                    needHook = true;
                }
            }
            if (needHook)
            {
                try
                {
                    Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
                }
                catch (System.Security.SecurityException ex)
                {
                    Trace.TraceWarning("DisplaySettingsChanged hook skipped: " + ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    Trace.TraceWarning("DisplaySettingsChanged hook skipped: " + ex.Message);
                }
            }

            Graphics g = null;
            try
            {
                g = Graphics.FromHwnd(IntPtr.Zero);
                float s = g.DpiX / 96.0f;
                if (s < 1.0f) s = 1.0f;
                if (s > 2.5f) s = 2.5f;
                lock (_dpiCacheLock)
                {
                    _cachedSystemDpiScale = s;
                }
                return s;
            }
            catch (ArgumentException ex)
            {
                Trace.TraceWarning("GetSystemDpiScale failed: " + ex.Message);
            }
            catch (ExternalException ex)
            {
                Trace.TraceWarning("GetSystemDpiScale GDI error: " + ex.Message);
            }
            finally
            {
                if (g != null)
                {
                    g.Dispose();
                }
            }
            return 1.0f;
        }

        /// <summary>
        /// Returns the DPI scale factor relative to 96 DPI (clamped 1.0 - 2.5).
        /// Falls back to system DPI when control is null or handle is not yet created.
        /// </summary>
        public static float GetDpiScale(Control control)
        {
            try
            {
                if (control != null && !control.IsDisposed && control.IsHandleCreated)
                {
                    using (Graphics g = control.CreateGraphics())
                    {
                        float s = g.DpiX / 96.0f;
                        if (s < 1.0f) return 1.0f;
                        if (s > 2.5f) return 2.5f;
                        return s;
                    }
                }
            }
            catch (ArgumentException ex)
            {
                Trace.TraceWarning("GetDpiScale failed: " + ex.Message);
            }
            catch (ExternalException ex)
            {
                Trace.TraceWarning("GetDpiScale GDI error: " + ex.Message);
            }
            return GetSystemDpiScale();
        }

        public static int ScalePx(int px, float dpiScale)
        {
            float s = dpiScale < 1.0f ? 1.0f : dpiScale;
            return (int)Math.Round(px * s);
        }

        /// <summary>
        /// Returns the desktop working area (excluding taskbar) for the screen containing referenceControl.
        /// </summary>
        public static Rectangle GetWorkArea(Control referenceControl)
        {
            try
            {
                Screen scr = (referenceControl != null && !referenceControl.IsDisposed)
                    ? Screen.FromControl(referenceControl)
                    : Screen.PrimaryScreen;
                if (scr != null)
                {
                    return scr.WorkingArea;
                }
            }
            catch (ArgumentException ex)
            {
                Trace.TraceWarning("GetWorkArea failed: " + ex.Message);
            }
            return new Rectangle(0, 0, 1024, 728);
        }

        /// <summary>
        /// Sizes and clamps a Form to the desktop work area (800x600 safe).
        /// </summary>
        public static void FitToWorkArea(Form form, Control owner, int desiredWidth, int desiredHeight, int minWidth, int minHeight)
        {
            if (form == null || form.IsDisposed) return;
            float s = GetDpiScale(owner != null ? owner : (Control)form);
            int margin = ScalePx(WINDOW_FRAME_MARGIN, s);
            Rectangle wa = GetWorkArea(owner != null ? owner : (Control)form);
            int maxW = Math.Max(480, wa.Width - margin * 2);
            int maxH = Math.Max(360, wa.Height - margin * 2);
            int w = Math.Min(ScalePx(desiredWidth, s), maxW);
            int h = Math.Min(ScalePx(desiredHeight, s), maxH);
            int fitMinW = Math.Min(ScalePx(minWidth, s), w);
            int fitMinH = Math.Min(ScalePx(minHeight, s), h);
            form.MinimumSize = new Size(fitMinW, fitMinH);
            form.Size = new Size(w, h);
        }

        /// <summary>
        /// Centers a Form over its owner (or desktop work area) and clamps fully inside the work area.
        /// </summary>
        public static void CenterAndClamp(Form form, Form owner)
        {
            if (form == null || form.IsDisposed) return;
            Rectangle wa = GetWorkArea(owner != null ? (Control)owner : (Control)form);
            int w = form.Width;
            int h = form.Height;
            int x;
            int y;
            if (owner != null && !owner.IsDisposed && owner.Visible)
            {
                x = owner.Left + (owner.Width - w) / 2;
                y = owner.Top + (owner.Height - h) / 2;
            }
            else
            {
                x = wa.Left + (wa.Width - w) / 2;
                y = wa.Top + (wa.Height - h) / 2;
            }
            if (x + w > wa.Right) x = wa.Right - w;
            if (y + h > wa.Bottom) y = wa.Bottom - h;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(x, y);
        }

        /// <summary>
        /// Reads the live screen rectangle of a non-minimized window handle if larger than 200x200.
        /// </summary>
        public static bool TryGetWindowRect(IntPtr hwnd, out Rectangle rect)
        {
            rect = Rectangle.Empty;
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsIconic(hwnd))
            {
                return false;
            }
            RECT rc;
            if (!GetWindowRect(hwnd, out rc))
            {
                return false;
            }
            int width = rc.Right - rc.Left;
            int height = rc.Bottom - rc.Top;
            if (width <= 200 || height <= 200)
            {
                return false;
            }
            rect = new Rectangle(rc.Left, rc.Top, width, height);
            return true;
        }

        /// <summary>
        /// Positions a Form docked to left/center/right of the anchor window (or screen work area),
        /// strictly clamped inside the screen working area.
        /// </summary>
        public static void ApplyDockPosition(Form form, string dockMode, Rectangle anchorRect, bool hasAnchor)
        {
            if (form == null || form.IsDisposed) return;
            string mode = SettingsSchema.NormalizeWindowDock(dockMode);
            bool useAnchor = hasAnchor && anchorRect.Width > 200 && anchorRect.Height > 200;
            Rectangle work;
            Rectangle anchor;
            if (useAnchor)
            {
                anchor = anchorRect;
                try
                {
                    Screen scr = Screen.FromRectangle(anchorRect);
                    work = (scr != null) ? scr.WorkingArea : GetWorkArea(form);
                }
                catch (ArgumentException ex)
                {
                    Trace.TraceWarning("ApplyDockPosition Screen.FromRectangle failed: " + ex.Message);
                    work = GetWorkArea(form);
                }
            }
            else
            {
                work = GetWorkArea(form);
                anchor = work;
            }

            int w = form.Width;
            int h = form.Height;
            int x;
            if (mode == "left")
            {
                x = anchor.Left + 8;
            }
            else if (mode == "center")
            {
                x = anchor.Left + (anchor.Width - w) / 2;
            }
            else
            {
                x = anchor.Right - w - 8;
            }

            int y;
            if (useAnchor)
            {
                y = Math.Max(anchor.Top + 48, anchor.Top + (anchor.Height - h) / 2);
            }
            else
            {
                y = work.Top + (work.Height - h) / 2;
            }

            int maxX = work.Right - w;
            int maxY = work.Bottom - h;
            if (maxX < work.Left) maxX = work.Left;
            if (maxY < work.Top) maxY = work.Top;
            if (x > maxX) x = maxX;
            if (x < work.Left) x = work.Left;
            if (y > maxY) y = maxY;
            if (y < work.Top) y = work.Top;

            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(x, y);
        }

        /// <summary>
        /// Safely restores and brings a Form to the foreground and top of non-topmost Z-order
        /// without leaving TopMost enabled.
        /// Safe on Windows XP SP3 and Windows 10/11.
        /// </summary>
        public static void BringWindowToFrontSafe(Form form)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
            IntPtr hwnd = form.Handle;
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            try
            {
                if (form.WindowState == FormWindowState.Minimized || IsIconic(hwnd))
                {
                    ShowWindow(hwnd, SW_RESTORE);
                }
                else if (!IsWindowVisible(hwnd))
                {
                    ShowWindow(hwnd, SW_SHOW);
                }

                IntPtr fg = GetForegroundWindow();
                uint dummy;
                uint fgTid = (fg != IntPtr.Zero) ? GetWindowThreadProcessId(fg, out dummy) : 0;
                uint curTid = GetCurrentThreadId();
                bool attached = false;
                try
                {
                    if (fgTid != 0 && fgTid != curTid)
                    {
                        attached = AttachThreadInput(curTid, fgTid, true);
                    }
                    if (!form.TopMost)
                    {
                        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                        SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    }
                    BringWindowToTop(hwnd);
                    SetForegroundWindow(hwnd);
                }
                finally
                {
                    if (attached)
                    {
                        AttachThreadInput(curTid, fgTid, false);
                    }
                }
                form.BringToFront();
                form.Activate();
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("BringWindowToFrontSafe failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Converts a Color to Win32 COLORREF (0x00BBGGRR).
        /// </summary>
        public static int ToColorRef(Color c)
        {
            return (c.B << 16) | (c.G << 8) | c.R;
        }

        /// <summary>
        /// Best-effort Win10 1809+/Win11 dark titlebar sync. Safe no-op on Windows XP SP3.
        /// </summary>
        public static bool ApplyTitleBarTheme(Form form, bool isDark)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return false;
            if (_dwmUnavailable) return false;
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
            // Windows Vista is major 6; XP is 5.1 (no dwmapi.dll).
            if (Environment.OSVersion.Version.Major < 10) return false;

            IntPtr hwnd = form.Handle;
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;

            lock (_titleBarCacheLock)
            {
                bool cachedDark;
                if (_titleBarThemeCache.TryGetValue(hwnd, out cachedDark) && cachedDark == isDark)
                {
                    return true;
                }
            }

            try
            {
                int enabled = isDark ? 1 : 0;
                int hr = DwmSetWindowAttribute(hwnd, 20, ref enabled, 4);
                if (hr != 0)
                {
                    DwmSetWindowAttribute(hwnd, 19, ref enabled, 4);
                }
                ThemePalette pal = isDark ? ThemePalette.Dark : ThemePalette.Light;
                int captionColor = ToColorRef(isDark ? pal.HeadBg : pal.RailBg);
                int textColor = ToColorRef(pal.HeadFg);
                int hrCaption = DwmSetWindowAttribute(hwnd, 35, ref captionColor, 4);
                DwmSetWindowAttribute(hwnd, 36, ref textColor, 4);

                bool needHook = false;
                lock (_titleBarCacheLock)
                {
                    _titleBarThemeCache[hwnd] = isDark;
                    if (!_titleBarHooked.ContainsKey(hwnd))
                    {
                        _titleBarHooked[hwnd] = true;
                        needHook = true;
                    }
                }
                if (needHook)
                {
                    IntPtr trackedHwnd = hwnd;
                    form.HandleDestroyed += delegate
                    {
                        lock (_titleBarCacheLock)
                        {
                            _titleBarThemeCache.Remove(trackedHwnd);
                            _titleBarHooked.Remove(trackedHwnd);
                        }
                    };
                }

                if (hrCaption != 0 && IsWindowVisible(hwnd))
                {
                    SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                        SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                }
                return true;
            }
            catch (DllNotFoundException ex)
            {
                _dwmUnavailable = true;
                Trace.TraceInformation("dwmapi.dll unavailable (expected on XP): " + ex.Message);
                return false;
            }
            catch (EntryPointNotFoundException ex)
            {
                _dwmUnavailable = true;
                Trace.TraceInformation("DwmSetWindowAttribute unavailable: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Suspends native WM_SETREDRAW painting during batch layout or theme updates.
        /// Dispose restores painting and forces one atomic repaint.
        /// </summary>
        public static IDisposable FreezeRedraw(Control control)
        {
            return new RedrawFreezeScope(control);
        }

        /// <summary>
        /// Removes and disposes all child controls in reverse order to prevent WinForms HWND/GDI leaks.
        /// </summary>
        public static void ClearAndDisposeChildren(Control container)
        {
            if (container == null || container.IsDisposed) return;
            for (int i = container.Controls.Count - 1; i >= 0; i--)
            {
                Control child = container.Controls[i];
                container.Controls.RemoveAt(i);
                if (child != null && !child.IsDisposed)
                {
                    child.Dispose();
                }
            }
        }

        /// <summary>
        /// Safely executes or asynchronously marshals an action onto the control's UI thread.
        /// Guards against disposed controls, uncreated handles, and race conditions during form close.
        /// </summary>
        public static void PostUiSafe(Control ctrl, MethodInvoker action)
        {
            if (action == null || ctrl == null || ctrl.IsDisposed || ctrl.Disposing || !ctrl.IsHandleCreated)
            {
                return;
            }
            if (!ctrl.InvokeRequired)
            {
                action();
                return;
            }
            try
            {
                ctrl.BeginInvoke(new MethodInvoker(delegate
                {
                    if (!ctrl.IsDisposed && !ctrl.Disposing)
                    {
                        action();
                    }
                }));
            }
            catch (ObjectDisposedException ex)
            {
                Trace.TraceWarning("PostUiSafe skipped disposed control: " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                Trace.TraceWarning("PostUiSafe skipped invalid handle: " + ex.Message);
            }
        }

        private sealed class RedrawFreezeScope : IDisposable
        {
            private readonly Control _control;
            private readonly IntPtr _hwnd;
            private bool _disposed;

            public RedrawFreezeScope(Control control)
            {
                _control = control;
                _hwnd = IntPtr.Zero;
                if (control != null && !control.IsDisposed && control.IsHandleCreated)
                {
                    IntPtr h = control.Handle;
                    if (h != IntPtr.Zero && IsWindow(h) && IsWindowVisible(h))
                    {
                        bool ancestorFrozen = false;
                        bool shouldFreeze = false;
                        lock (_freezeLock)
                        {
                            if (_freezeDepth.Count > 0)
                            {
                                Control p = control.Parent;
                                while (p != null)
                                {
                                    if (!p.IsDisposed && p.IsHandleCreated && _freezeDepth.ContainsKey(p.Handle))
                                    {
                                        ancestorFrozen = true;
                                        break;
                                    }
                                    p = p.Parent;
                                }
                            }
                            if (!ancestorFrozen)
                            {
                                _hwnd = h;
                                int depth;
                                if (_freezeDepth.TryGetValue(_hwnd, out depth))
                                {
                                    _freezeDepth[_hwnd] = depth + 1;
                                    shouldFreeze = false;
                                }
                                else
                                {
                                    _freezeDepth[_hwnd] = 1;
                                    shouldFreeze = true;
                                }
                            }
                        }
                        if (shouldFreeze)
                        {
                            SendMessage(_hwnd, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                        }
                    }
                }
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_hwnd == IntPtr.Zero) return;

                bool shouldUnfreeze;
                lock (_freezeLock)
                {
                    int depth;
                    if (!_freezeDepth.TryGetValue(_hwnd, out depth) || depth <= 1)
                    {
                        _freezeDepth.Remove(_hwnd);
                        shouldUnfreeze = true;
                    }
                    else
                    {
                        _freezeDepth[_hwnd] = depth - 1;
                        shouldUnfreeze = false;
                    }
                }
                if (shouldUnfreeze && _control != null && !_control.IsDisposed && IsWindow(_hwnd))
                {
                    SendMessage(_hwnd, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
                    RedrawWindow(_hwnd, IntPtr.Zero, IntPtr.Zero,
                        RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN | RDW_FRAME | RDW_UPDATENOW);
                }
            }
        }

        /// <summary>
        /// Smoothly shows a non-modal Form centered over owner with titlebar theme sync.
        /// </summary>
        public static void PresentSmooth(Form form, Form owner, bool center, bool isDark)
        {
            if (form == null || form.IsDisposed) return;
            bool wasVisible = form.Visible;
            if (center && !wasVisible)
            {
                CenterAndClamp(form, owner);
            }
            if (!wasVisible)
            {
                form.Show(owner);
            }
            else if (form.WindowState == FormWindowState.Minimized)
            {
                form.WindowState = FormWindowState.Normal;
            }
            ApplyTitleBarTheme(form, isDark);
            form.BringToFront();
            form.Activate();
        }
    }
}
