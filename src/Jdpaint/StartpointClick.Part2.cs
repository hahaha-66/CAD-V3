using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PureCS.Jdpaint
{
    public delegate void StartpointDirectExitCallback(string reason);

    public delegate void NodeEditButtonsStateProbe(
        out IntPtr btnStart,
        out IntPtr btnInsert,
        out bool startEnabled,
        out bool insertEnabled);

    /// <summary>
    /// Low-level JDPaint 5.21 startpoint clicker and mouse-hook trigger monitor.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/startpoint_click.py (Part 2).
    /// </summary>
    public static partial class StartpointClick
    {
        private static readonly object _nodeBtnCacheLock = new object();
        private static IntPtr _cachedNodeBtnMain = IntPtr.Zero;
        private static IntPtr _cachedBtnStart = IntPtr.Zero;
        private static IntPtr _cachedBtnInsert = IntPtr.Zero;

        private static bool IsCachedNodeBtnValid(IntPtr mainHwnd, IntPtr hwnd, int expectedId)
        {
            return hwnd != IntPtr.Zero &&
                Win32Defs.IsWindow(hwnd) &&
                Win32Defs.GetDlgCtrlID(hwnd) == expectedId &&
                Win32Defs.GetAncestor(hwnd, Win32Defs.GA_ROOT) == mainHwnd;
        }

        private static void ProbeNodeEditButtons(
            IntPtr mainHwnd,
            int[] wantedIds,
            out IntPtr btnStart,
            out IntPtr btnInsert,
            out bool startEnabled,
            out bool insertEnabled)
        {
            IntPtr cs, ci;
            lock (_nodeBtnCacheLock)
            {
                cs = _cachedNodeBtnMain == mainHwnd ? _cachedBtnStart : IntPtr.Zero;
                ci = _cachedNodeBtnMain == mainHwnd ? _cachedBtnInsert : IntPtr.Zero;
            }
            if (!IsCachedNodeBtnValid(mainHwnd, cs, BTN_SET_STARTPOINT) ||
                !IsCachedNodeBtnValid(mainHwnd, ci, BTN_INSERT_NODE))
            {
                Dictionary<int, IntPtr> pair = FindChildrenByIds(mainHwnd, wantedIds);
                cs = pair[BTN_SET_STARTPOINT];
                ci = pair[BTN_INSERT_NODE];
                if (cs != IntPtr.Zero && ci != IntPtr.Zero)
                {
                    lock (_nodeBtnCacheLock)
                    {
                        _cachedNodeBtnMain = mainHwnd;
                        _cachedBtnStart = cs;
                        _cachedBtnInsert = ci;
                    }
                }
            }
            btnStart = (cs != IntPtr.Zero && Win32Input.IsVisible(cs)) ? cs : IntPtr.Zero;
            btnInsert = (ci != IntPtr.Zero && Win32Input.IsVisible(ci)) ? ci : IntPtr.Zero;
            startEnabled = btnStart != IntPtr.Zero && IsWindowEnabled(btnStart);
            insertEnabled = btnInsert != IntPtr.Zero && IsWindowEnabled(btnInsert);
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:639-645 (_log)
        private static void Log(JdpaintLogCallback logFn, string text)
        {
            if (logFn == null)
            {
                return;
            }
            try
            {
                logFn(text);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.log", ex);
            }
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:648-650 (_post_message)
        private static bool PostMessage(IntPtr hwnd, uint msg, int wParam, int lParam)
        {
            return Win32Defs.PostMessageW(hwnd, msg, new UIntPtr(unchecked((uint)wParam)), new IntPtr(lParam));
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:653-663 (_send_message)
        private static int SendMessageTimeout(IntPtr hwnd, uint msg, int wParam, int lParam)
        {
            UIntPtr result;
            IntPtr ok = Win32Defs.SendMessageTimeoutW(
                hwnd,
                msg,
                new UIntPtr(unchecked((uint)wParam)),
                new IntPtr(lParam),
                Win32Defs.SMTO_ABORTIFHUNG,
                1500U,
                out result);
            return ok != IntPtr.Zero ? (int)result.ToUInt64() : 0;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:666-667 (_is_window_enabled)
        private static bool IsWindowEnabled(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && Win32Defs.IsWindowEnabled(hwnd);
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:670-671 (_sleep)
        private static void Sleep(double seconds)
        {
            if (seconds > 0.0)
            {
                JdpaintCancelState.Sleep(seconds);
            }
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:674-684 (_wait_until)
        private static bool WaitUntil(JdpaintCancelState.Predicate predicate, double timeout, double interval)
        {
            double safeTimeout = timeout > 0.0 ? timeout : 0.0;
            double step = interval > 0.005 ? interval : 0.005;
            Stopwatch sw = Stopwatch.StartNew();
            while (true)
            {
                if (predicate != null && predicate())
                {
                    return true;
                }
                double remaining = safeTimeout - sw.Elapsed.TotalSeconds;
                if (remaining <= 0.0)
                {
                    return false;
                }
                Sleep(remaining > step ? step : remaining);
            }
        }

        public static bool WaitNodeEditButtonsHidden(
            NodeEditButtonsStateProbe probe,
            double timeout,
            double interval)
        {
            if (probe == null)
            {
                return true;
            }
            double safeTimeout = timeout > 0.0 ? timeout : 0.0;
            double step = interval > 0.005 ? interval : 0.005;
            Stopwatch sw = Stopwatch.StartNew();
            while (true)
            {
                IntPtr curStart;
                IntPtr curInsert;
                bool startEnabled;
                bool insertEnabled;
                probe(out curStart, out curInsert, out startEnabled, out insertEnabled);
                if (curStart == IntPtr.Zero && curInsert == IntPtr.Zero)
                {
                    return true;
                }
                double remaining = safeTimeout - sw.Elapsed.TotalSeconds;
                if (remaining <= 0.0)
                {
                    return false;
                }
                Sleep(remaining > step ? step : remaining);
            }
        }

        public static bool WaitNodeEditButtonsReady(
            NodeEditButtonsStateProbe probe,
            double visibleTimeout,
            double resetTimeout,
            double interval,
            out IntPtr btnStart,
            out IntPtr btnInsert,
            out bool resetCompleted)
        {
            btnStart = IntPtr.Zero;
            btnInsert = IntPtr.Zero;
            resetCompleted = false;
            if (probe == null)
            {
                return false;
            }

            double safeVisibleTimeout = visibleTimeout > 0.0 ? visibleTimeout : 0.0;
            double safeResetTimeout = resetTimeout > 0.0 ? resetTimeout : 0.0;
            double step = interval > 0.005 ? interval : 0.005;
            bool hasFirstVisible = false;
            double firstVisibleSec = 0.0;
            bool lastCurVisible = false;
            Stopwatch sw = Stopwatch.StartNew();

            while (true)
            {
                IntPtr curStart;
                IntPtr curInsert;
                bool startEnabled;
                bool insertEnabled;
                probe(out curStart, out curInsert, out startEnabled, out insertEnabled);
                if (curStart != IntPtr.Zero && curInsert != IntPtr.Zero)
                {
                    lastCurVisible = true;
                    btnStart = curStart;
                    btnInsert = curInsert;
                    double elapsed = sw.Elapsed.TotalSeconds;
                    if (!hasFirstVisible)
                    {
                        hasFirstVisible = true;
                        firstVisibleSec = elapsed;
                    }
                    if (!startEnabled && !insertEnabled)
                    {
                        resetCompleted = true;
                        return true;
                    }
                    if (elapsed - firstVisibleSec >= safeResetTimeout)
                    {
                        resetCompleted = false;
                        return true;
                    }
                }
                else
                {
                    lastCurVisible = false;
                }

                double remaining = safeVisibleTimeout - sw.Elapsed.TotalSeconds;
                if (remaining <= 0.0)
                {
                    break;
                }
                Sleep(remaining > step ? step : remaining);
            }

            if (lastCurVisible && btnStart != IntPtr.Zero && btnInsert != IntPtr.Zero)
            {
                resetCompleted = false;
                return true;
            }
            btnStart = IntPtr.Zero;
            btnInsert = IntPtr.Zero;
            resetCompleted = false;
            return false;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:687-688 (_lparam_from_xy)
        public static int LParamFromXY(int x, int y)
        {
            return ((y & 0xFFFF) << 16) | (x & 0xFFFF);
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:691-695 (_click_at)
        private static void ClickAt(IntPtr hwnd, int clientX, int clientY)
        {
            int lParam = LParamFromXY(clientX, clientY);
            PostMessage(hwnd, Win32Defs.WM_LBUTTONDOWN, (int)Win32Defs.MK_LBUTTON, lParam);
            Sleep(0.02);
            PostMessage(hwnd, Win32Defs.WM_LBUTTONUP, 0, lParam);
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:709-720 (_find_children_by_ids)
        private static Dictionary<int, IntPtr> FindChildrenByIds(IntPtr parent, int[] controlIds)
        {
            Dictionary<int, IntPtr> found = new Dictionary<int, IntPtr>(controlIds.Length);
            for (int i = 0; i < controlIds.Length; i++)
            {
                found[controlIds[i]] = IntPtr.Zero;
            }
            if (controlIds.Length == 0)
            {
                return found;
            }
            int remaining = found.Count;
            List<IntPtr> children = Win32Input.ChildWindows(parent);
            for (int i = 0; i < children.Count; i++)
            {
                IntPtr child = children[i];
                int cid = Win32Defs.GetDlgCtrlID(child);
                IntPtr existing;
                if (found.TryGetValue(cid, out existing) && existing == IntPtr.Zero && Win32Input.IsVisible(child))
                {
                    found[cid] = child;
                    remaining--;
                    if (remaining <= 0)
                    {
                        break;
                    }
                }
            }
            return found;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:723-739 (_wait_modifiers_released)
        private static void WaitModifiersReleased(double maxWait)
        {
            int[] modKeys = new int[]
            {
                Win32Defs.VK_MENU, Win32Defs.VK_LMENU, Win32Defs.VK_RMENU,
                Win32Defs.VK_CONTROL, Win32Defs.VK_LCONTROL, Win32Defs.VK_RCONTROL,
                Win32Defs.VK_SHIFT, Win32Defs.VK_LSHIFT, Win32Defs.VK_RSHIFT
            };
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < maxWait)
            {
                bool held = false;
                for (int i = 0; i < modKeys.Length; i++)
                {
                    try
                    {
                        if ((Win32Defs.GetAsyncKeyState(modKeys[i]) & 0x8000) != 0)
                        {
                            held = true;
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.wait_modifiers", ex);
                    }
                }
                if (!held)
                {
                    return;
                }
                Sleep(0.015);
            }
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:746-832 (set_startpoint_at_screen_pos)
        public static StartpointResult SetStartpointAtScreenPos(
            int screenX,
            int screenY,
            IntPtr mainHwnd,
            JdpaintLogCallback logFn,
            double timeout)
        {
            if (mainHwnd == IntPtr.Zero)
            {
                mainHwnd = FindJdpaintMainWindow();
            }
            if (mainHwnd == IntPtr.Zero || !Win32Defs.IsWindow(mainHwnd))
            {
                return new StartpointResult(false, "未找到精雕主窗口");
            }

            StartpointCanvasHit hit = FindJdpaintCanvasAtPoint(mainHwnd, screenX, screenY);
            if (hit.CanvasHwnd == IntPtr.Zero)
            {
                return new StartpointResult(false, "点击位置不在精雕绘图区内");
            }

            Log(logFn, "发送 WM_CANCELMODE，避免 Alt 键弹起时激活菜单");
            WaitModifiersReleased(0.4);
            PostMessage(mainHwnd, Win32Defs.WM_CANCELMODE, 0, 0);

            try
            {
                int[] wantedIds = new int[] { BTN_SET_STARTPOINT, BTN_INSERT_NODE };
                NodeEditButtonsStateProbe probe = delegate(out IntPtr s, out IntPtr ins, out bool sEna, out bool iEna)
                {
                    ProbeNodeEditButtons(mainHwnd, wantedIds, out s, out ins, out sEna, out iEna);
                };

                Log(logFn, "切换到图形选择工具并拾取目标图形");
                PostMessage(mainHwnd, Win32Defs.WM_COMMAND, CMD_SELECT_TOOL, 0);
                WaitNodeEditButtonsHidden(probe, 0.20, 0.015);
                Sleep(0.03);

                ClickAt(hit.CanvasHwnd, hit.ClientX, hit.ClientY);
                Sleep(0.05);

                Log(logFn, "进入节点编修模式");
                PostMessage(mainHwnd, Win32Defs.WM_CANCELMODE, 0, 0);
                PostMessage(mainHwnd, Win32Defs.WM_COMMAND, CMD_NODE_EDIT_TOOL, 0);

                double modeWait = timeout < 1.0 ? timeout : 1.0;
                IntPtr btnStart;
                IntPtr btnInsert;
                bool resetCompleted;
                if (!WaitNodeEditButtonsReady(probe, modeWait, 0.50, 0.015, out btnStart, out btnInsert, out resetCompleted))
                {
                    return new StartpointResult(false, "未能进入精雕节点编修模式（请确认点击位置在图形边线上）");
                }
                if (!resetCompleted)
                {
                    Log(logFn, "节点编修按钮初始化置灰等待超时，按兜底流程继续拾取");
                }

                Sleep(0.03);
                Log(logFn, "在点击处拾取目标点");
                ClickAt(hit.CanvasHwnd, hit.ClientX, hit.ClientY);
                WaitUntil(
                    delegate { return IsWindowEnabled(btnStart) || IsWindowEnabled(btnInsert); },
                    0.15,
                    0.015);

                if (IsWindowEnabled(btnStart))
                {
                    SendMessageTimeout(btnStart, Win32Defs.BM_CLICK, 0, 0);
                    Sleep(0.02);
                    return new StartpointResult(true, "已将点击节点设为轮廓起点");
                }

                if (IsWindowEnabled(btnInsert))
                {
                    SendMessageTimeout(btnInsert, Win32Defs.BM_CLICK, 0, 0);
                    WaitUntil(delegate { return IsWindowEnabled(btnStart); }, 0.09, 0.015);
                    if (!IsWindowEnabled(btnStart))
                    {
                        ClickAt(hit.CanvasHwnd, hit.ClientX, hit.ClientY);
                        WaitUntil(delegate { return IsWindowEnabled(btnStart); }, 0.06, 0.015);
                    }
                    if (IsWindowEnabled(btnStart))
                    {
                        SendMessageTimeout(btnStart, Win32Defs.BM_CLICK, 0, 0);
                        Sleep(0.02);
                        return new StartpointResult(true, "已在点击处插入节点并设为轮廓起点");
                    }
                    return new StartpointResult(false, "点击处未命中可设起点的曲线或节点");
                }

                return new StartpointResult(false, "点击处未命中可设起点的曲线或节点");
            }
            finally
            {
                if (Win32Input.IsWindow(mainHwnd))
                {
                    PostMessage(mainHwnd, Win32Defs.WM_COMMAND, CMD_SELECT_TOOL, 0);
                }
                JdpaintWaitOps.SafeCancelIfAlive(mainHwnd);
            }
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:839-857 (_install_mouse_ll_hook)
        internal static IntPtr InstallMouseLowLevelHook(Win32Defs.LowLevelMouseHookProc hookProc, out int lastError)
        {
            List<IntPtr> candidates = new List<IntPtr>(3);
            IntPtr hmod = IntPtr.Zero;
            try
            {
                hmod = Win32Defs.GetModuleHandleW(null);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.get_module_handle", ex);
                hmod = IntPtr.Zero;
            }
            AddUnique(candidates, hmod);
            IntPtr user32Mod = Win32Defs.GetModuleHandleW("user32.dll");
            AddUnique(candidates, user32Mod);
            AddUnique(candidates, IntPtr.Zero);

            lastError = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                IntPtr hhook = Win32Defs.SetWindowsHookExW(Win32Defs.WH_MOUSE_LL, hookProc, candidates[i], 0U);
                if (hhook != IntPtr.Zero)
                {
                    lastError = 0;
                    return hhook;
                }
                lastError = Marshal.GetLastWin32Error();
            }
            return IntPtr.Zero;
        }

        internal static IntPtr InstallKeyboardLowLevelHook(Win32Defs.LowLevelKeyboardHookProc hookProc, out int lastError)
        {
            List<IntPtr> candidates = new List<IntPtr>(3);
            IntPtr hmod = IntPtr.Zero;
            try
            {
                hmod = Win32Defs.GetModuleHandleW(null);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.get_module_handle_kb", ex);
                hmod = IntPtr.Zero;
            }
            AddUnique(candidates, hmod);
            IntPtr user32Mod = Win32Defs.GetModuleHandleW("user32.dll");
            AddUnique(candidates, user32Mod);
            AddUnique(candidates, IntPtr.Zero);

            lastError = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                IntPtr hhook = Win32Defs.SetWindowsHookExW(Win32Defs.WH_KEYBOARD_LL, hookProc, candidates[i], 0U);
                if (hhook != IntPtr.Zero)
                {
                    lastError = 0;
                    return hhook;
                }
                lastError = Marshal.GetLastWin32Error();
            }
            return IntPtr.Zero;
        }

        private static void AddUnique(List<IntPtr> list, IntPtr value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == value)
                {
                    return;
                }
            }
            list.Add(value);
        }
    }

    /// <summary>
    /// Watch for ``trigger_key + left click`` and dispatch it asynchronously.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/startpoint_click.py:860-1100.
    /// </summary>
    // V2 Source: src/jdpaint_samecolor/startpoint_click.py:860-1100 (StartPointClickMonitor)
    public sealed class StartPointClickMonitor : IDisposable
    {
        public delegate bool PointTriggerPredicate(int x, int y);

        private sealed class HookStartState
        {
            public readonly ManualResetEvent Ready = new ManualResetEvent(false);
            public bool Ok;
            public string ErrMsg = string.Empty;
            public volatile bool StopRequested;
            private int _refs = 2;

            public void Release()
            {
                if (Interlocked.Decrement(ref _refs) == 0)
                {
                    Ready.Close();
                }
            }
        }

        private readonly StartpointClickCallback _onClick;
        private readonly StartpointBoolCallback _foregroundFn;
        private readonly StartpointBoolCallback _canTriggerFn;
        private readonly StartpointStatusCallback _statusCallback;
        private readonly PointTriggerPredicate _canvasHitPredicate;
        private readonly object _lock = new object();

        private volatile bool _running;
        private string _currentKey = string.Empty;
        private Thread _thread;
        private Thread _stoppingThread;
        private HookStartState _activeStartState;
        private uint _threadId;
        private Win32Defs.LowLevelMouseHookProc _hookProc;
        private IntPtr _hhook = IntPtr.Zero;
        private Win32Defs.LowLevelKeyboardHookProc _kbHookProc;
        private IntPtr _kbHhook = IntPtr.Zero;
        private StartpointDirectExitCallback _onDirectExit;
        private volatile bool _directClickMode;
        private volatile int _vk;
        private volatile bool _swallowNextUp;
        private volatile bool _stopRequested;

        public bool Running { get { return _running; } }
        public string CurrentKey { get { return _currentKey; } }
        public bool SwallowNextUp { get { return _swallowNextUp; } }
        public int CurrentVk { get { return _vk; } }
        public bool DirectClickMode { get { return _directClickMode; } set { _directClickMode = value; } }

        public void SetDirectExitCallback(StartpointDirectExitCallback callback)
        {
            _onDirectExit = callback;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:863-882 (__init__)
        public StartPointClickMonitor(
            StartpointClickCallback onClick,
            StartpointBoolCallback foregroundFn,
            StartpointBoolCallback canTriggerFn,
            StartpointStatusCallback statusCallback)
            : this(onClick, foregroundFn, canTriggerFn, statusCallback, null)
        {
        }

        // Extended constructor allowing pure offline canvas-hit injection for unit tests.
        public StartPointClickMonitor(
            StartpointClickCallback onClick,
            StartpointBoolCallback foregroundFn,
            StartpointBoolCallback canTriggerFn,
            StartpointStatusCallback statusCallback,
            PointTriggerPredicate canvasHitPredicate)
        {
            _onClick = onClick;
            _foregroundFn = foregroundFn != null ? foregroundFn : HotkeyManager.IsJdpaintForeground;
            _canTriggerFn = canTriggerFn;
            _statusCallback = statusCallback;
            _canvasHitPredicate = canvasHitPredicate;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:884-929 (start)
        public StartpointMonitorStartResult Start(string triggerKey)
        {
            string canonical = StartpointClick.NormalizeTriggerKey(triggerKey);
            int vk = StartpointClick.TriggerKeyToVk(canonical);
            if (vk == 0)
            {
                lock (_lock)
                {
                    _running = false;
                    _currentKey = canonical;
                    _vk = 0;
                }
                return new StartpointMonitorStartResult(false, canonical, "不支持的触发键：" + canonical);
            }

            Stop();
            HookStartState startState;
            Thread worker;
            while (true)
            {
                Thread staleThread = null;
                uint staleTid = 0U;
                lock (_lock)
                {
                    if (_thread != null)
                    {
                        _stopRequested = true; _running = false; _directClickMode = false; _swallowNextUp = false;
                        if (_activeStartState != null) { _activeStartState.StopRequested = true; _activeStartState = null; }
                        staleThread = _thread; _thread = null; staleTid = _threadId; _threadId = 0U;
                    }
                    else
                    {
                        _stopRequested = false; _currentKey = canonical; _vk = vk; _swallowNextUp = false;
                        startState = new HookStartState(); _activeStartState = startState;
                        Thread created = null;
                        created = new Thread(delegate() { RunHookLoop(startState, created); });
                        created.IsBackground = true;
                        worker = created; _thread = worker; worker.Start();
                        break;
                    }
                }
                PostQuitSafe(staleTid);
                if (staleThread.IsAlive && staleThread != Thread.CurrentThread) staleThread.Join(1000);
            }

            bool signaled;
            bool ok = false;
            string errMsg = string.Empty;
            try
            {
                signaled = startState.Ready.WaitOne(2000, false);
                if (signaled)
                {
                    ok = startState.Ok;
                    errMsg = startState.ErrMsg;
                }
                else
                {
                    errMsg = "安装鼠标低级钩子超时";
                }
            }
            finally
            {
                startState.Release();
            }

            if (signaled && ok)
            {
                bool isRunning;
                lock (_lock)
                {
                    isRunning = (_thread == worker && !startState.StopRequested && !_stopRequested);
                    if (isRunning)
                    {
                        _running = true;
                    }
                }
                if (isRunning)
                {
                    string message = "起点点击监视已启动（触发键：" + canonical + "）";
                    NotifyStatus(message);
                    return new StartpointMonitorStartResult(true, canonical, message);
                }
            }

            bool stopFailed = false;
            lock (_lock) { if (_thread == worker) { _stopRequested = true; _running = false; stopFailed = true; } }
            if (stopFailed) { BeginStop(); WaitStopped(500); }
            string failMessage = string.IsNullOrEmpty(errMsg) ? "安装鼠标低级钩子失败" : errMsg;
            NotifyStatus(failMessage);
            return new StartpointMonitorStartResult(false, canonical, failMessage);
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:931-935 (stop)
        public void Stop()
        {
            BeginStop();
            WaitStopped(1000);
            NotifyStatus("起点点击监视已停止");
        }

        public void Dispose()
        {
            Stop();
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:937-944 (update_trigger_key)
        public string UpdateTriggerKey(string triggerKey)
        {
            string canonical = StartpointClick.NormalizeTriggerKey(triggerKey);
            int vk = StartpointClick.TriggerKeyToVk(canonical);
            lock (_lock)
            {
                _currentKey = canonical;
                _vk = vk;
            }
            return canonical;
        }

        /// <summary>
        /// Pure offline state-machine evaluator matching _on_hook exactly.
        /// Returns true when the mouse event should be swallowed (hook returns 1).
        /// </summary>
        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:1010-1027 (_on_hook)
        public bool EvaluateHookEvent(
            int nCode,
            uint wParam,
            Win32Defs.MSLLHOOKSTRUCT data,
            bool triggerKeyPressed,
            out bool shouldFireAsync)
        {
            shouldFireAsync = false;
            if (nCode == 0)
            {
                if (wParam == Win32Defs.WM_LBUTTONDOWN)
                {
                    if ((data.flags & Win32Defs.LLMHF_INJECTED) == 0)
                    {
                        if (_directClickMode || (_vk != 0 && triggerKeyPressed))
                        {
                            if (ShouldTrigger(data.pt.x, data.pt.y))
                            {
                                _swallowNextUp = true;
                                shouldFireAsync = true;
                                return true;
                            }
                        }
                    }
                }
                else if (wParam == Win32Defs.WM_LBUTTONUP)
                {
                    if (_swallowNextUp)
                    {
                        _swallowNextUp = false;
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Pure offline state-machine evaluator for low-level keyboard hook events.
        /// Always returns false so Esc is never swallowed.
        /// </summary>
        public bool EvaluateKeyboardHookEvent(
            int nCode,
            uint wParam,
            Win32Defs.KBDLLHOOKSTRUCT data,
            out bool shouldExitDirect)
        {
            shouldExitDirect = false;
            if (nCode == 0 && _directClickMode)
            {
                if (wParam == Win32Defs.WM_KEYDOWN || wParam == Win32Defs.WM_SYSKEYDOWN)
                {
                    if ((data.flags & Win32Defs.LLKHF_INJECTED) == 0 &&
                        data.vkCode == (uint)Win32Defs.VK_ESCAPE)
                    {
                        _directClickMode = false;
                        shouldExitDirect = true;
                    }
                }
            }
            return false;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:946-1008 (_run_hook_loop)
        private void RunHookLoop(HookStartState startState, Thread selfThread)
        {
            startState.Ok = false;
            startState.ErrMsg = string.Empty;

            Win32Defs.MSG msg;
            Win32Defs.PeekMessageW(out msg, IntPtr.Zero, 0, 0, Win32Defs.PM_REMOVE);
            uint myTid = Win32Defs.GetCurrentThreadId();
            lock (_lock)
            {
                if (_thread == selfThread && !startState.StopRequested) _threadId = myTid;
            }

            IntPtr hhook = IntPtr.Zero;
            IntPtr kbHhook = IntPtr.Zero;
            try
            {
                _hookProc = delegate(int nCode, UIntPtr wParam, IntPtr lParam)
                {
                    try
                    {
                        return OnHook(nCode, wParam, lParam);
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.hook_proc", ex);
                        return CallNextHook(nCode, wParam, lParam);
                    }
                };

                int lastErr;
                hhook = StartpointClick.InstallMouseLowLevelHook(_hookProc, out lastErr);
                if (hhook == IntPtr.Zero)
                {
                    startState.Ok = false;
                    startState.ErrMsg = string.Format("安装鼠标低级钩子失败（错误码 {0}）", lastErr);
                    startState.Ready.Set();
                    return;
                }

                _hhook = hhook;

                _kbHookProc = delegate(int nCode, IntPtr wParam, IntPtr lParam)
                {
                    try
                    {
                        return OnKeyboardHook(nCode, wParam, lParam);
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.kb_hook_proc", ex);
                        return CallNextKeyboardHook(nCode, wParam, lParam);
                    }
                };
                int kbLastErr;
                kbHhook = StartpointClick.InstallKeyboardLowLevelHook(_kbHookProc, out kbLastErr);
                if (kbHhook != IntPtr.Zero)
                {
                    _kbHhook = kbHhook;
                }
                else
                {
                    Win32DebugLog.DebugThrottled(
                        "jdpaint.startpoint_click.kb_hook_install",
                        string.Format("安装键盘低级钩子失败（错误码 {0}），Esc 自动退出不可用", kbLastErr));
                }

                bool stopEarly;
                lock (_lock)
                {
                    stopEarly = startState.StopRequested || _stopRequested || (_thread != selfThread);
                    if (!stopEarly)
                    {
                        _running = true;
                    }
                }
                if (stopEarly)
                {
                    startState.Ok = false;
                    startState.ErrMsg = "起点点击监视已停止";
                    startState.Ready.Set();
                    return;
                }
                startState.Ok = true;
                startState.ErrMsg = string.Empty;
                startState.Ready.Set();

                while (!startState.StopRequested && !_stopRequested)
                {
                    while (Win32Defs.PeekMessageW(out msg, IntPtr.Zero, 0, 0, Win32Defs.PM_REMOVE))
                    {
                        if (msg.message == Win32Defs.WM_QUIT) { startState.StopRequested = true; break; }
                        Win32Defs.TranslateMessage(ref msg);
                        Win32Defs.DispatchMessageW(ref msg);
                    }
                    if (startState.StopRequested || _stopRequested) break;
                    if (Win32Defs.MsgWaitForMultipleObjects(0U, IntPtr.Zero, false, 80U, Win32Defs.QS_ALLINPUT) == 0xFFFFFFFFU) break;
                }
            }
            finally
            {
                if (_kbHhook == kbHhook)
                {
                    _kbHhook = IntPtr.Zero;
                }
                if (kbHhook != IntPtr.Zero)
                {
                    try
                    {
                        Win32Defs.UnhookWindowsHookEx(kbHhook);
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.unhook_kb", ex);
                    }
                }
                if (_hhook == hhook)
                {
                    _hhook = IntPtr.Zero;
                }
                if (hhook != IntPtr.Zero)
                {
                    try
                    {
                        Win32Defs.UnhookWindowsHookEx(hhook);
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.unhook", ex);
                    }
                }
                lock (_lock)
                {
                    if (_thread == selfThread)
                    {
                        _hookProc = null;
                        _kbHookProc = null;
                        _running = false;
                        if (_activeStartState == startState) _activeStartState = null;
                    }
                    if (_threadId == myTid)
                    {
                        _threadId = 0U;
                    }
                }
                try
                {
                    startState.Ready.Set();
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.ready_set", ex);
                }
                finally
                {
                    startState.Release();
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:1010-1027 (_on_hook)
        private IntPtr OnHook(int nCode, UIntPtr wParam, IntPtr lParam)
        {
            if (nCode == 0 && lParam != IntPtr.Zero)
            {
                uint msg = (uint)wParam.ToUInt64();
                if (msg == Win32Defs.WM_LBUTTONUP)
                {
                    if (_swallowNextUp)
                    {
                        _swallowNextUp = false;
                        return new IntPtr(1);
                    }
                    return CallNextHook(nCode, wParam, lParam);
                }
                if (msg == Win32Defs.WM_LBUTTONDOWN && (_directClickMode || _vk != 0))
                {
                    Win32Defs.MSLLHOOKSTRUCT data = (Win32Defs.MSLLHOOKSTRUCT)
                        Marshal.PtrToStructure(lParam, typeof(Win32Defs.MSLLHOOKSTRUCT));
                    bool pressed = false;
                    if (!_directClickMode && _vk != 0 && (data.flags & Win32Defs.LLMHF_INJECTED) == 0)
                    {
                        pressed = StartpointClick.IsTriggerKeyPressed(_vk);
                    }
                    bool fire;
                    if (EvaluateHookEvent(nCode, msg, data, pressed, out fire))
                    {
                        if (fire)
                        {
                            FireAsync(data.pt.x, data.pt.y);
                        }
                        return new IntPtr(1);
                    }
                }
            }
            return CallNextHook(nCode, wParam, lParam);
        }

        private IntPtr OnKeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode == 0 && _directClickMode && lParam != IntPtr.Zero)
            {
                uint msg = unchecked((uint)wParam.ToInt32());
                if (msg == Win32Defs.WM_KEYDOWN || msg == Win32Defs.WM_SYSKEYDOWN)
                {
                    Win32Defs.KBDLLHOOKSTRUCT data = (Win32Defs.KBDLLHOOKSTRUCT)
                        Marshal.PtrToStructure(lParam, typeof(Win32Defs.KBDLLHOOKSTRUCT));
                    bool shouldExit;
                    EvaluateKeyboardHookEvent(nCode, msg, data, out shouldExit);
                    if (shouldExit)
                    {
                        FireDirectExitAsync("esc");
                    }
                }
            }
            return CallNextKeyboardHook(nCode, wParam, lParam);
        }

        private void FireDirectExitAsync(string reason)
        {
            StartpointDirectExitCallback callback = _onDirectExit;
            if (callback == null)
            {
                return;
            }
            WaitCallback work = delegate(object ignored)
            {
                try { callback(reason); }
                catch (Exception ex) { Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.on_direct_exit", ex); }
            };
            ThreadPool.QueueUserWorkItem(work);
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:1029-1049 (_should_trigger)
        private bool ShouldTrigger(int x, int y)
        {
            if (_foregroundFn != null)
            {
                try
                {
                    if (!_foregroundFn())
                    {
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.foreground_fn", ex);
                    return false;
                }
            }
            if (_canTriggerFn != null)
            {
                try
                {
                    if (!_canTriggerFn())
                    {
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.can_trigger_fn", ex);
                    return false;
                }
            }
            if (_canvasHitPredicate != null)
            {
                try
                {
                    return _canvasHitPredicate(x, y);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.canvas_hit_fn", ex);
                    return false;
                }
            }
            IntPtr fgHwnd = Win32Defs.GetForegroundWindow();
            if (fgHwnd == IntPtr.Zero)
            {
                return false;
            }
            try
            {
                return StartpointClick.FindJdpaintCanvasAtPoint(fgHwnd, x, y).CanvasHwnd != IntPtr.Zero;
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.find_canvas", ex);
                return false;
            }
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:1051-1065 (_fire_async / _invoke_click)
        private void FireAsync(int x, int y)
        {
            StartpointClickCallback callback = _onClick;
            if (callback == null)
            {
                return;
            }
            WaitCallback work = delegate(object ignored)
            {
                try { callback(x, y); }
                catch (Exception ex) { Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.on_click", ex); }
            };
            ThreadPool.QueueUserWorkItem(work);
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:1067-1073 (_call_next_hook)
        private IntPtr CallNextHook(int nCode, UIntPtr wParam, IntPtr lParam)
        {
            try
            {
                return Win32Defs.CallNextHookEx(_hhook, nCode, wParam, lParam);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.call_next_hook", ex);
                return IntPtr.Zero;
            }
        }

        private IntPtr CallNextKeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                return Win32Defs.CallNextHookEx(_kbHhook, nCode, new UIntPtr(unchecked((uint)wParam.ToInt32())), lParam);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.call_next_kb_hook", ex);
                return IntPtr.Zero;
            }
        }

        private static void PostQuitSafe(uint tid)
        {
            if (tid == 0U) return;
            try { Win32Defs.PostThreadMessageW(tid, Win32Defs.WM_QUIT, UIntPtr.Zero, IntPtr.Zero); }
            catch (Exception ex) { Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.post_quit", ex); }
        }

        public void BeginStop()
        {
            uint tid;
            lock (_lock)
            {
                _stopRequested = true; _running = false; _directClickMode = false; _swallowNextUp = false;
                if (_activeStartState != null) { _activeStartState.StopRequested = true; _activeStartState = null; }
                tid = _threadId; _threadId = 0U;
                if (_thread != null)
                {
                    if (_stoppingThread == null || !_stoppingThread.IsAlive) _stoppingThread = _thread;
                    _thread = null;
                }
            }
            PostQuitSafe(tid);
        }

        public bool WaitStopped(int timeoutMs)
        {
            Thread t;
            lock (_lock) { t = _stoppingThread; _stoppingThread = null; }
            if (t != null && t.IsAlive && t != Thread.CurrentThread) t.Join(timeoutMs > 0 ? timeoutMs : 0);
            return t == null || !t.IsAlive;
        }

        // V2 Source: src/jdpaint_samecolor/startpoint_click.py:1092-1100 (_notify_status)
        private void NotifyStatus(string text)
        {
            StartpointStatusCallback callback = _statusCallback;
            if (callback == null)
            {
                return;
            }
            try
            {
                callback(text);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.startpoint_click.notify_status", ex);
            }
        }
    }
}
