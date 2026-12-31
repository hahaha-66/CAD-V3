using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using PureCS.Contracts;
using PureCS.Infra.Storage;

namespace PureCS.Host
{
    public delegate void HostLogDelegate(string message);

    /// <summary>
    /// Pure .NET 2.0 late-bound AutoCAD 2007 COM launcher and Win32 activator.
    /// Owns a single persistent STA worker thread for all COM calls so RCWs never cross apartments.
    /// Zero Interop DLL dependencies, zero machine-wide registry writes, XP SP3 and Win10/11 compatible.
    /// </summary>
    internal sealed class AcadComLauncher : IDisposable
    {
        private const int RPC_E_CALL_REJECTED = unchecked((int)0x80010001);
        private const int RPC_E_SERVERCALL_RETRYLATER = unchecked((int)0x8001010A);
        private const int RPC_E_DISCONNECTED = unchecked((int)0x80010108);
        private const int RPC_S_SERVER_UNAVAILABLE = unchecked((int)0x800706BA);
        private const int CO_E_OBJNOTCONNECTED = unchecked((int)0x800401FD);
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int VK_ESCAPE = 0x1B;
        private const int SW_RESTORE = 9;
        private const int SW_SHOW = 5;
        private const int MAX_COM_RETRIES = 12;
        private const int COM_RETRY_DELAY_MS = 120;
        private const int NETLOAD_WAIT_TIMEOUT_MS = 8000;
        private const int NETLOAD_INIT_SETTLE_MS = 450;

        private static readonly string[] AutoCadProgIds = new string[]
        {
            "AutoCAD.Application.17",
            "AutoCAD.Application.17.1",
            "AutoCAD.Application.17.2",
            "AutoCAD.Application.18",
            "AutoCAD.Application.18.1",
            "AutoCAD.Application"
        };

        private static readonly Dictionary<string, string> TaskCommandMap = BuildTaskCommandMap();

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        private delegate void ComWorkAction();

        private const int FOCUS_BATCH_SIZE = 50;
        private sealed class ComWorkItem
        {
            internal readonly ComWorkAction Action;
            internal Exception Error;
            internal bool Completed;
            internal ComWorkItem(ComWorkAction action) { Action = action; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        private readonly object _queueLock = new object();
        private readonly Queue<ComWorkItem> _workQueue = new Queue<ComWorkItem>();
        private readonly HostLogDelegate _logger;
        private Thread _staThread;
        private bool _staStopping = false;
        private bool _disposed = false;
        private bool _staWaitDone = false;
        private volatile bool _hasUnfinishedStaThread;
        public bool HasUnfinishedStaThread { get { return _hasUnfinishedStaThread; } }

        // Accessed exclusively on _staThread (or before start / after exit).
        private object _acadApp;
        private string _connectedProgId = "";
        private long _loadedAppHwnd = 0;
        private string _loadedDocKey = "";
        private string _loadedEnginePath = "";
        private string _loadedEngineSha = "";

        internal AcadComLauncher(HostLogDelegate logger) { _logger = logger; }

        private static Dictionary<string, string> BuildTaskCommandMap()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            map["1"] = "BH"; map["bh"] = "BH";
            map["2"] = "NS"; map["inset"] = "NS";
            map["3"] = "QG"; map["cut"] = "QG";
            map["4"] = "DQ"; map["align"] = "DQ";
            map["5"] = "PB"; map["layout"] = "PB";
            map["6"] = "BZ"; map["dimension"] = "BZ";
            map["7"] = "QC"; map["overlap"] = "QC";
            map["8"] = "JT"; map["clean_impurity"] = "JT";
            map["restore_impurity"] = "JTH"; map["jth"] = "JTH";
            return map;
        }

        internal static string MapTaskIdToCommand(string taskId)
        {
            if (taskId == null) return "";
            string key = taskId.Trim();
            if (key.Length == 0) return "";
            string mapped;
            return TaskCommandMap.TryGetValue(key, out mapped) ? mapped : "";
        }

        internal static string GetPluginDataDir()
        {
            string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (baseDir == null || baseDir.Length == 0) baseDir = Path.GetTempPath();
            return Path.Combine(baseDir, "AutoCutCADPlugin");
        }

        internal static string GetSettingsPath() { return Path.Combine(GetPluginDataDir(), "settings.json"); }
        internal static string GetLogPath() { return Path.Combine(Path.Combine(GetPluginDataDir(), "logs"), "purecs.log"); }
        internal static string GetHostLogPath() { return Path.Combine(Path.Combine(GetPluginDataDir(), "logs"), "host.log"); }

        internal static string[] FindInstalledAutoCadPaths()
        {
            List<string> found = new List<string>();
            string[] candidates = new string[]
            {
                @"C:\Program Files (x86)\AutoCAD 2007\acad.exe",
                @"C:\Program Files\AutoCAD 2007\acad.exe",
                @"D:\Program Files (x86)\AutoCAD 2007\acad.exe",
                @"D:\Program Files\AutoCAD 2007\acad.exe",
                @"D:\AutoCAD 2007\acad.exe",
                @"E:\AutoCAD 2007\acad.exe",
                @"C:\Program Files (x86)\AutoCAD 2008\acad.exe",
                @"C:\Program Files\AutoCAD 2008\acad.exe",
                @"C:\Program Files\Autodesk\AutoCAD 2010\acad.exe"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                try { if (File.Exists(candidates[i])) found.Add(candidates[i]); }
                catch (Exception ex) { Trace.TraceWarning("FindInstalledAutoCadPaths failed for " + candidates[i] + ": " + ex.Message); }
            }
            return found.ToArray();
        }

        internal static string FindInstalledAutoCadExe()
        {
            string[] found = FindInstalledAutoCadPaths();
            return found.Length > 0 ? found[0] : "";
        }

        internal static bool WriteSettingsForEngine(Dictionary<string, object> settings, out string error)
        {
            error = "";
            if (settings == null) return true;
            try
            {
                string path = GetSettingsPath();
                string backup = AtomicJson.ResolveBackupPath(path, null);
                Exception saveEx;
                bool ok = AtomicJson.SaveJsonWithBackup(path, settings, backup, out saveEx);
                if (!ok) error = saveEx != null ? ChineseErrorFormatter.Format("写入设置文件失败：", saveEx) : "写入 settings.json 失败";
                return ok;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("WriteSettingsForEngine failed: " + ex.Message);
                error = ChineseErrorFormatter.Format("写入设置文件失败：", ex);
                return false;
            }
        }

        private bool RunOnStaThread(ComWorkAction action, int timeoutMs, out string error)
        {
            error = "";
            if (action == null) return true;

            Thread staRef;
            ComWorkItem item;
            lock (_queueLock)
            {
                if (_disposed || _staStopping)
                {
                    error = "AcadComLauncher 已释放。";
                    return false;
                }
                if (_staThread != null && Thread.CurrentThread == _staThread)
                {
                    staRef = _staThread;
                    item = null;
                }
                else
                {
                    if (_staThread == null)
                    {
                        _staThread = new Thread(StaThreadLoop);
                        _staThread.IsBackground = true;
                        _staThread.Name = "PureCS_AcadComSta";
                        try { _staThread.SetApartmentState(ApartmentState.STA); }
                        catch (Exception ex) { Trace.TraceWarning("Failed to set STA apartment: " + ex.Message); }
                        _staThread.Start();
                    }
                    staRef = _staThread;
                    item = new ComWorkItem(action);
                    _workQueue.Enqueue(item);
                    Monitor.PulseAll(_queueLock);
                }
            }

            if (item == null && staRef == Thread.CurrentThread)
            {
                action();
                return true;
            }

            Stopwatch sw = Stopwatch.StartNew();
            lock (item)
            {
                while (!item.Completed)
                {
                    int remaining = timeoutMs - (int)sw.ElapsedMilliseconds;
                    if (remaining <= 0)
                    {
                        error = "AutoCAD COM 调度线程等待超时，请确认 AutoCAD 未卡死或弹出模态对话框。";
                        Trace.TraceWarning("RunOnStaThread timeout after " + timeoutMs.ToString(CultureInfo.InvariantCulture) + "ms");
                        return false;
                    }
                    Monitor.Wait(item, remaining);
                }
            }
            if (item.Error != null)
            {
                Trace.TraceWarning("RunOnStaThread unhandled error: " + item.Error.Message);
                error = ChineseErrorFormatter.Format("AutoCAD COM 线程执行异常：", item.Error);
                return false;
            }
            return true;
        }

        private void DrainPendingQueueUnlocked()
        {
            while (_workQueue.Count > 0)
            {
                ComWorkItem pending = _workQueue.Dequeue();
                pending.Error = new ObjectDisposedException("AcadComLauncher", "宿主正在退出，已取消排队中的 AutoCAD 操作。");
                lock (pending) { pending.Completed = true; Monitor.PulseAll(pending); }
            }
        }

        private void StaThreadLoop()
        {
            try
            {
                while (true)
                {
                    ComWorkItem item;
                    lock (_queueLock)
                    {
                        while (_workQueue.Count == 0 && !_staStopping)
                            Monitor.Wait(_queueLock);
                        if (_staStopping) { DrainPendingQueueUnlocked(); break; }
                        item = _workQueue.Dequeue();
                    }
                    try { item.Action(); }
                    catch (Exception ex) { item.Error = ex; }
                    finally { lock (item) { item.Completed = true; Monitor.PulseAll(item); } }
                }
            }
            finally
            {
                ResetConnectionUnlocked();
            }
        }

        internal bool ProbeStatus(out string drawingName, out string error)
        {
            string localDrawing = "";
            string localError = "";
            bool localOk = false;
            string staErr;
            if (!RunOnStaThread(delegate { localOk = ProbeStatusOnSta(out localDrawing, out localError); }, 15000, out staErr))
            {
                drawingName = "";
                error = staErr;
                return false;
            }
            drawingName = localDrawing;
            error = localError;
            return localOk;
        }

        private bool ProbeStatusOnSta(out string drawingName, out string error)
        {
            drawingName = "";
            error = "";
            object app;
            if (!TryAcquireActiveApp(false, out app, out error)) return false;
            object doc = null;
            try
            {
                doc = GetActiveDocument(app, false);
                if (doc != null)
                {
                    object nameObj = InvokeGet(doc, "Name");
                    if (nameObj != null) drawingName = Convert.ToString(nameObj, CultureInfo.InvariantCulture) ?? "";
                }
                return true;
            }
            catch (COMException comEx)
            {
                if (IsDisconnectedError(comEx.ErrorCode))
                {
                    ResetConnectionUnlocked();
                    error = "AutoCAD COM 连接已断开。";
                    return false;
                }
                if (IsBusyError(comEx.ErrorCode))
                {
                    drawingName = "命令执行中";
                    return true;
                }
                Trace.TraceWarning("ProbeStatus COM error 0x" + comEx.ErrorCode.ToString("X8") + ": " + comEx.Message);
                error = ChineseErrorFormatter.FormatWithHResult("", comEx.ErrorCode, comEx.Message);
                return false;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ProbeStatus error: " + ex.Message);
                error = ChineseErrorFormatter.Format("", ex);
                return false;
            }
            finally { SafeReleaseCom(doc); }
        }

        internal bool LaunchTaskCommand(string commandName, Dictionary<string, object> settings, out string error)
        {
            error = "";
            string cmd = (commandName ?? "").Trim().ToUpperInvariant();
            if (cmd.Length == 0 || !IsSafeCommandToken(cmd))
            {
                error = "无效的 CAD 命令名：" + (commandName ?? "");
                return false;
            }
            if (settings != null)
            {
                string writeErr;
                if (!WriteSettingsForEngine(settings, out writeErr))
                    Log("写入参数文件 settings.json 警告：" + writeErr);
            }

            string localError = "";
            bool localOk = false;
            string staErr;
            if (!RunOnStaThread(delegate { localOk = LaunchTaskCommandOnSta(cmd, out localError); }, 30000, out staErr))
            {
                error = staErr;
                return false;
            }
            error = localError;
            return localOk;
        }

        private bool LaunchTaskCommandOnSta(string cmd, out string error)
        {
            error = "";
            string drawingName;
            if (!EnsureConnectedUnlocked(true, true, out drawingName, out error)) return false;
            string dllPath;
            if (!EnsureEngineLoadedUnlocked(out dllPath, out error)) return false;

            object doc = null;
            try
            {
                doc = GetActiveDocument(_acadApp, true);
                if (doc == null)
                {
                    error = "AutoCAD 中没有打开的活动图纸，请先新建或打开图纸。";
                    return false;
                }
                if (!WaitCommandIdleUnlocked(doc, 2500))
                {
                    SendEscapeToMainWindowUnlocked();
                    if (!WaitCommandIdleUnlocked(doc, 2000))
                    {
                        error = "AutoCAD 当前仍处于命令等待状态，请先按 Esc 取消后再重试。";
                        return false;
                    }
                }
                ActivateAutoCadWindowUnlocked();
                // CRITICAL: send plain command text (e.g. "BH\n"), NEVER wrap in LISP (command "_.BH").
                InvokeMethod(doc, "SendCommand", new object[] { cmd + "\n" });
                Log("已向 AutoCAD 发送命令：" + cmd + (drawingName.Length > 0 ? ("（图纸：" + drawingName + "）") : ""));
                return true;
            }
            catch (COMException comEx)
            {
                if (IsDisconnectedError(comEx.ErrorCode)) ResetConnectionUnlocked();
                Trace.TraceWarning("LaunchTaskCommand COM error 0x" + comEx.ErrorCode.ToString("X8") + ": " + comEx.Message);
                error = ChineseErrorFormatter.FormatWithHResult("发送命令 " + cmd + " 失败：", comEx.ErrorCode, comEx.Message);
                Log(error);
                return false;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("LaunchTaskCommand error: " + ex.Message);
                error = ChineseErrorFormatter.Format("发送命令 " + cmd + " 异常：", ex);
                Log(error);
                return false;
            }
            finally { SafeReleaseCom(doc); }
        }

        internal bool EnsureEngineLoaded(out string dllPath, out string error)
        {
            string localPath = "";
            string localError = "";
            bool localOk = false;
            string staErr;
            if (!RunOnStaThread(delegate { localOk = EnsureEngineLoadedUnlocked(out localPath, out localError); }, 20000, out staErr))
            {
                dllPath = "";
                error = staErr;
                return false;
            }
            dllPath = localPath;
            error = localError;
            return localOk;
        }

        internal bool CancelCurrentCommand(out string error)
        {
            string localError = "";
            bool localOk = false;
            string staErr;
            if (!RunOnStaThread(delegate { localOk = CancelCurrentCommandOnSta(out localError); }, 8000, out staErr))
            {
                error = staErr;
                return false;
            }
            error = localError;
            return localOk;
        }

        private bool CancelCurrentCommandOnSta(out string error)
        {
            error = "";
            object app;
            if (!TryAcquireActiveApp(false, out app, out error)) return false;
            bool sent = SendEscapeToMainWindowUnlocked();
            if (!sent)
            {
                object doc = null;
                try
                {
                    doc = GetActiveDocument(app, false);
                    if (doc != null)
                    {
                        InvokeMethod(doc, "SendCommand", new object[] { "\x1B\x1B" });
                        sent = true;
                    }
                }
                catch (Exception ex)
                {
                    error = "向 AutoCAD 发送 ESC 失败：" + ex.Message;
                    Trace.TraceWarning("CancelCurrentCommand fallback failed: " + ex.Message);
                    return false;
                }
                finally { SafeReleaseCom(doc); }
            }
            if (sent) Log("已向 AutoCAD 发送 ESC 中止当前命令。");
            else error = "未找到可发送 ESC 的 AutoCAD 窗口。";
            return sent;
        }

        internal bool FocusHandles(string[] handles, out string error)
        {
            error = "";
            List<string> valid = new List<string>();
            if (handles != null)
            {
                for (int i = 0; i < handles.Length; i++)
                {
                    string h = (handles[i] ?? "").Trim().ToUpperInvariant();
                    if (h.Length > 0 && IsHexHandle(h)) valid.Add(h);
                }
            }
            if (valid.Count == 0) { error = "没有可供定位的有效图元句柄。"; return false; }

            string localError = "";
            bool localOk = false;
            string staErr;
            if (!RunOnStaThread(delegate { localOk = FocusHandlesOnSta(valid, out localError); }, 15000, out staErr))
            {
                error = staErr;
                return false;
            }
            error = localError;
            return localOk;
        }

        private bool FocusHandlesOnSta(List<string> valid, out string error)
        {
            error = "";
            string drawingName;
            if (!EnsureConnectedUnlocked(true, false, out drawingName, out error)) return false;
            object doc = null;
            try
            {
                doc = GetActiveDocument(_acadApp, true);
                if (doc == null) { error = "AutoCAD 中没有活动图纸。"; return false; }
                if (!WaitCommandIdleUnlocked(doc, 1500)) { SendEscapeToMainWindowUnlocked(); WaitCommandIdleUnlocked(doc, 1000); }
                ActivateAutoCadWindowUnlocked();
                InvokeMethod(doc, "SendCommand", new object[] { "(setq _pcs_ss (ssadd))(princ)\n" });
                for (int offset = 0; offset < valid.Count; offset += FOCUS_BATCH_SIZE)
                {
                    int end = Math.Min(offset + FOCUS_BATCH_SIZE, valid.Count);
                    StringBuilder lisp = new StringBuilder();
                    lisp.Append("(progn");
                    for (int i = offset; i < end; i++)
                    {
                        lisp.Append(" (setq _pcs_e (handent \"").Append(valid[i]).Append("\"))");
                        lisp.Append(" (if _pcs_e (ssadd _pcs_e _pcs_ss))");
                    }
                    lisp.Append(" (princ))\n");
                    InvokeMethod(doc, "SendCommand", new object[] { lisp.ToString() });
                }
                string finishLisp = "(if (> (sslength _pcs_ss) 0)" +
                    " (progn (sssetfirst nil _pcs_ss) (command \"_.ZOOM\" \"_O\" _pcs_ss \"\"))" +
                    " (princ \"\\n未找到指定句柄图元。\"))" +
                    "(setq _pcs_ss nil _pcs_e nil)(princ)\n";
                InvokeMethod(doc, "SendCommand", new object[] { finishLisp });
                Log("已在 AutoCAD 中定位 " + valid.Count.ToString(CultureInfo.InvariantCulture) + " 个句柄。");
                return true;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("FocusHandlesOnSta error: " + ex.Message);
                error = ChineseErrorFormatter.Format("定位图元失败：", ex);
                Log(error);
                return false;
            }
            finally { SafeReleaseCom(doc); }
        }

        private bool EnsureConnectedUnlocked(bool activateWindow, bool cancelIfBusy, out string drawingName, out string error)
        {
            drawingName = "";
            error = "";
            object app;
            if (!TryAcquireActiveApp(true, out app, out error)) return false;
            object doc = null;
            try
            {
                doc = GetActiveDocument(app, false);
                if (doc == null) { error = "AutoCAD 已运行，但当前没有打开任何图纸。请先新建或打开图纸。"; return false; }
                object nameObj = InvokeGet(doc, "Name");
                if (nameObj != null) drawingName = Convert.ToString(nameObj, CultureInfo.InvariantCulture) ?? "";
                try
                {
                    object ws = InvokeMethod(doc, "GetVariable", new object[] { "WRITESTAT" });
                    if (ws != null && Convert.ToInt32(ws, CultureInfo.InvariantCulture) == 0)
                        Trace.TraceWarning("Active drawing is read-only (WRITESTAT=0): " + drawingName);
                }
                catch (Exception ex) { Trace.TraceWarning("GetVariable(WRITESTAT) failed: " + ex.Message); }
                if (cancelIfBusy && GetCmdActive(doc) > 0)
                {
                    Log("检测到 AutoCAD 正处于活动命令中，正在发送 ESC 清理…");
                    SendEscapeToMainWindowUnlocked();
                    WaitCommandIdleUnlocked(doc, 2500);
                }
                if (activateWindow) ActivateAutoCadWindowUnlocked();
                return true;
            }
            catch (COMException comEx)
            {
                if (IsDisconnectedError(comEx.ErrorCode)) ResetConnectionUnlocked();
                Trace.TraceWarning("EnsureConnectedUnlocked COM error 0x" + comEx.ErrorCode.ToString("X8") + ": " + comEx.Message);
                error = ChineseErrorFormatter.FormatWithHResult("连接 AutoCAD 文档失败：", comEx.ErrorCode, comEx.Message);
                return false;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("EnsureConnectedUnlocked error: " + ex.Message);
                error = ChineseErrorFormatter.Format("连接 AutoCAD 失败：", ex);
                return false;
            }
            finally { SafeReleaseCom(doc); }
        }

        private bool EnsureEngineLoadedUnlocked(out string dllPath, out string error)
        {
            dllPath = "";
            error = "";
            try { dllPath = EmbeddedPluginCache.EnsureExtracted(); }
            catch (Exception ex)
            {
                Trace.TraceWarning("EnsureExtracted error: " + ex.Message);
                error = ChineseErrorFormatter.Format("释放只读引擎失败：", ex);
                Log(error);
                return false;
            }

            string sha256;
            try { sha256 = EmbeddedPluginCache.ComputeFileSha256(dllPath); }
            catch (Exception ex)
            {
                Trace.TraceWarning("ComputeFileSha256 error: " + ex.Message);
                error = ChineseErrorFormatter.Format("校验引擎文件失败：", ex);
                Log(error);
                return false;
            }

            object doc = null;
            try
            {
                doc = GetActiveDocument(_acadApp, true);
                if (doc == null) { error = "AutoCAD 中没有活动图纸，无法加载引擎。"; return false; }

                long hwnd = GetMainWindowHwndUnlocked();
                string docKey = BuildDocumentKey(doc, hwnd);
                if (_loadedAppHwnd == hwnd && hwnd != 0 &&
                    string.Equals(_loadedEnginePath, dllPath, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(_loadedEngineSha, sha256, StringComparison.OrdinalIgnoreCase))
                {
                    _loadedDocKey = docKey;
                    return true;
                }

                if (!WaitCommandIdleUnlocked(doc, 2500))
                {
                    SendEscapeToMainWindowUnlocked();
                    if (!WaitCommandIdleUnlocked(doc, 2000))
                    {
                        error = "AutoCAD 正在执行其他命令，无法静默加载引擎 DLL。";
                        return false;
                    }
                }

                return SendAndVerifyNetloadUnlocked(doc, hwnd, docKey, dllPath, sha256, out error);
            }
            catch (COMException comEx)
            {
                if (IsDisconnectedError(comEx.ErrorCode)) ResetConnectionUnlocked();
                Trace.TraceWarning("NETLOAD COM error 0x" + comEx.ErrorCode.ToString("X8") + ": " + comEx.Message);
                error = ChineseErrorFormatter.FormatWithHResult("加载 CAD 引擎失败：", comEx.ErrorCode, comEx.Message);
                Log(error);
                return false;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("NETLOAD error: " + ex.Message);
                error = ChineseErrorFormatter.Format("加载 CAD 引擎异常：", ex);
                Log(error);
                return false;
            }
            finally { SafeReleaseCom(doc); }
        }

        private bool SendAndVerifyNetloadUnlocked(object doc, long hwnd, string docKey, string dllPath, string sha256, out string error)
        {
            error = "";
            string posixPath = dllPath.Replace('\\', '/').Replace("\"", "\\\"");
            string loadExpr = "(command \"_.NETLOAD\" \"" + posixPath + "\")(princ)\n";
            string logPath = GetLogPath();
            long logOffsetBefore = GetFileLengthSafe(logPath);

            object oldEcho = null;
            object oldFiledia = null;
            bool hasOldEcho = false;
            bool hasOldFiledia = false;
            try
            {
                try { oldEcho = InvokeMethod(doc, "GetVariable", new object[] { "CMDECHO" }); hasOldEcho = (oldEcho != null); }
                catch (Exception ex) { Log("读取 CMDECHO 跳过：" + ex.Message); }
                try { oldFiledia = InvokeMethod(doc, "GetVariable", new object[] { "FILEDIA" }); hasOldFiledia = (oldFiledia != null); }
                catch (Exception ex) { Log("读取 FILEDIA 跳过：" + ex.Message); }
                if (hasOldEcho)
                {
                    try { InvokeMethod(doc, "SetVariable", new object[] { "CMDECHO", 0 }); }
                    catch (Exception ex) { Log("临时静音 CMDECHO 跳过：" + ex.Message); }
                }
                if (hasOldFiledia)
                {
                    try { InvokeMethod(doc, "SetVariable", new object[] { "FILEDIA", 0 }); }
                    catch (Exception ex) { Log("临时关闭 FILEDIA 跳过：" + ex.Message); }
                }

                InvokeMethod(doc, "SendCommand", new object[] { loadExpr });
                Thread.Sleep(150);

                bool sawInit = false;
                bool sawErr = false;
                bool isIdle = false;
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < NETLOAD_WAIT_TIMEOUT_MS)
                {
                    CheckNetloadLogDelta(logPath, logOffsetBefore, ref sawInit, ref sawErr);
                    if (GetCmdActive(doc) == 0 && (sawInit || sawErr || sw.ElapsedMilliseconds >= NETLOAD_INIT_SETTLE_MS))
                    {
                        isIdle = true;
                        break;
                    }
                    Thread.Sleep(80);
                }
                if (!isIdle) isIdle = WaitCommandIdleUnlocked(doc, 0);
                CheckNetloadLogDelta(logPath, logOffsetBefore, ref sawInit, ref sawErr);

                if (!isIdle)
                {
                    error = "等待 AutoCAD 完成 NETLOAD 加载超时，未确认引擎加载成功（请检查 AutoCAD 是否弹出对话框或处于卡死状态）。";
                    Log(error);
                    return false;
                }
                if (sawErr && !sawInit)
                {
                    error = "引擎 NETLOAD 加载失败：purecs.log 新增异常或加载错误，未确认加载成功。";
                    Log(error);
                    return false;
                }

                _loadedAppHwnd = hwnd;
                _loadedDocKey = docKey;
                _loadedEnginePath = dllPath;
                _loadedEngineSha = sha256;
                Log("已静默加载只读引擎" + (sawInit ? "（已确认初始化日志）" : "（命令已空闲且日志无错误）") + "：" + dllPath);
                return true;
            }
            finally
            {
                if (hasOldEcho)
                {
                    try { InvokeMethod(doc, "SetVariable", new object[] { "CMDECHO", oldEcho }); }
                    catch (Exception ex) { Log("恢复 CMDECHO 跳过：" + ex.Message); }
                }
                if (hasOldFiledia)
                {
                    try { InvokeMethod(doc, "SetVariable", new object[] { "FILEDIA", oldFiledia }); }
                    catch (Exception ex) { Log("恢复 FILEDIA 跳过：" + ex.Message); }
                }
            }
        }

        private static void CheckNetloadLogDelta(string logPath, long logOffsetBefore, ref bool sawInit, ref bool sawErr)
        {
            string delta = ReadLogDeltaSince(logPath, logOffsetBefore);
            if (delta.Length == 0) return;
            if (delta.IndexOf("PureCS engine initialized", StringComparison.OrdinalIgnoreCase) >= 0) sawInit = true;
            if (delta.IndexOf("NETLOAD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                delta.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) >= 0 ||
                delta.IndexOf("[ERROR]", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                sawErr = true;
            }
        }

        private static long GetFileLengthSafe(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) return new FileInfo(path).Length; }
            catch (Exception ex) { Trace.TraceWarning("GetFileLengthSafe failed: " + ex.Message); }
            return 0;
        }

        private static string ReadLogDeltaSince(string path, long offsetBefore)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
                long len = new FileInfo(path).Length;
                long start = len < offsetBefore ? 0 : offsetBefore;
                if (len <= start) return "";
                int toRead = (int)Math.Min(len - start, 65536L);
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    fs.Seek(start, SeekOrigin.Begin);
                    byte[] buf = new byte[toRead];
                    int read = fs.Read(buf, 0, toRead);
                    return read > 0 ? Encoding.UTF8.GetString(buf, 0, read) : "";
                }
            }
            catch (Exception ex) { Trace.TraceWarning("ReadLogDeltaSince failed: " + ex.Message); return ""; }
        }

        private bool TryAcquireActiveApp(bool verbose, out object app, out string error)
        {
            error = "";
            if (_acadApp != null)
            {
                try
                {
                    if (InvokeGet(_acadApp, "HWND") != null)
                    {
                        app = _acadApp;
                        return true;
                    }
                }
                catch (COMException comEx)
                {
                    if (IsBusyError(comEx.ErrorCode))
                    {
                        app = _acadApp;
                        return true;
                    }
                    ResetConnectionUnlocked();
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("Cached AutoCAD COM handle invalidated: " + ex.Message);
                    ResetConnectionUnlocked();
                }
            }

            for (int i = 0; i < AutoCadProgIds.Length; i++)
            {
                string progId = AutoCadProgIds[i];
                try
                {
                    object active = Marshal.GetActiveObject(progId);
                    if (active != null)
                    {
                        _acadApp = active;
                        _connectedProgId = progId;
                        app = active;
                        if (verbose) Log("已连接运行中的 AutoCAD（" + progId + "）。");
                        return true;
                    }
                }
                catch (COMException ex)
                {
                    Trace.TraceInformation("GetActiveObject(" + progId + ") missed: 0x" + ex.ErrorCode.ToString("X8", CultureInfo.InvariantCulture));
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("GetActiveObject(" + progId + ") unexpected error: " + ex.Message);
                }
            }

            app = null;
            bool hasAcadProc = false;
            try { hasAcadProc = Process.GetProcessesByName("acad").Length > 0; }
            catch (Exception ex) { Trace.TraceWarning("GetProcessesByName(acad) failed: " + ex.Message); }
            if (hasAcadProc)
            {
                error = "检测到 AutoCAD 进程已在运行，但无法通过 COM 连接。可能原因：权限不一致（管理员/普通权限）或 AutoCAD 尚未就绪（正在启动或弹出对话框）。";
                return false;
            }
            string installed = FindInstalledAutoCadExe();
            error = installed.Length > 0
                ? "未检测到运行中的 AutoCAD。请先打开 AutoCAD（本机检测到：" + installed + "），并打开需要处理的图纸。"
                : "未检测到运行中的 AutoCAD。请先启动 AutoCAD 2007 并打开图纸后重试。";
            return false;
        }

        private static void SafeReleaseCom(object obj)
        {
            if (obj == null) return;
            try { if (Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj); }
            catch (Exception ex) { Trace.TraceWarning("SafeReleaseCom failed: " + ex.Message); }
        }

        private void ResetConnectionUnlocked()
        {
            SafeReleaseCom(_acadApp);
            _acadApp = null;
            _connectedProgId = "";
            _loadedAppHwnd = 0;
            _loadedDocKey = "";
            _loadedEnginePath = "";
            _loadedEngineSha = "";
        }

        private object GetActiveDocument(object app, bool throwOnError)
        {
            if (app == null) return null;
            try { return InvokeGet(app, "ActiveDocument"); }
            catch (COMException comEx)
            {
                if (throwOnError) throw;
                Trace.TraceInformation("GetActiveDocument returned COM error 0x" + comEx.ErrorCode.ToString("X8", CultureInfo.InvariantCulture));
                return null;
            }
            catch (Exception ex)
            {
                if (throwOnError) throw;
                Trace.TraceWarning("GetActiveDocument failed: " + ex.Message);
                return null;
            }
        }

        private int GetCmdActive(object doc)
        {
            if (doc == null) return 0;
            try
            {
                object val = InvokeMethod(doc, "GetVariable", new object[] { "CMDACTIVE" });
                return val == null ? 0 : Convert.ToInt32(val, CultureInfo.InvariantCulture);
            }
            catch (COMException comEx)
            {
                if (IsBusyError(comEx.ErrorCode)) return 1;
                Trace.TraceWarning("GetVariable(CMDACTIVE) COM error: " + comEx.Message);
                return 0;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("GetVariable(CMDACTIVE) failed: " + ex.Message);
                return 0;
            }
        }

        private bool WaitCommandIdleUnlocked(object doc, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (GetCmdActive(doc) == 0) return true;
                Thread.Sleep(80);
            }
            return GetCmdActive(doc) == 0;
        }

        public bool TryGetMainWindowRect(out System.Drawing.Rectangle rect)
        {
            rect = System.Drawing.Rectangle.Empty;
            lock (_queueLock)
            {
                if (_disposed || _staStopping || _staThread == null) return false;
            }
            System.Drawing.Rectangle localRect = System.Drawing.Rectangle.Empty;
            bool localOk = false;
            string staErr;
            if (!RunOnStaThread(delegate { localOk = TryGetMainWindowRectUnlocked(out localRect); }, 1500, out staErr))
            {
                Trace.TraceInformation("TryGetMainWindowRect skipped: " + staErr);
                return false;
            }
            rect = localRect;
            return localOk;
        }

        private bool TryGetMainWindowRectUnlocked(out System.Drawing.Rectangle rect)
        {
            rect = System.Drawing.Rectangle.Empty;
            if (_acadApp == null) return false;
            long hwndVal = GetMainWindowHwndUnlocked();
            if (hwndVal == 0) return false;
            IntPtr hwnd = new IntPtr(hwndVal);
            if (!IsWindow(hwnd) || IsIconic(hwnd)) return false;
            RECT rc;
            if (!GetWindowRect(hwnd, out rc)) return false;
            int w = rc.Right - rc.Left;
            int h = rc.Bottom - rc.Top;
            if (w <= 200 || h <= 200) return false;
            rect = new System.Drawing.Rectangle(rc.Left, rc.Top, w, h);
            return true;
        }

        private long GetMainWindowHwndUnlocked()
        {
            if (_acadApp == null) return 0;
            try { object h = InvokeGet(_acadApp, "HWND"); if (h != null) return Convert.ToInt64(h, CultureInfo.InvariantCulture); }
            catch (Exception ex) { Trace.TraceWarning("GetMainWindowHwndUnlocked failed: " + ex.Message); }
            return 0;
        }

        private void ActivateAutoCadWindowUnlocked()
        {
            long hwndVal = GetMainWindowHwndUnlocked();
            if (hwndVal == 0) return;
            IntPtr hwnd = new IntPtr(hwndVal);
            if (!IsWindow(hwnd)) return;
            try
            {
                if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
                else if (!IsWindowVisible(hwnd)) ShowWindow(hwnd, SW_SHOW);
                if (!SetForegroundWindow(hwnd))
                {
                    IntPtr fg = GetForegroundWindow();
                    uint dummy;
                    uint fgTid = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out dummy) : 0;
                    uint curTid = GetCurrentThreadId();
                    bool attached = false;
                    try
                    {
                        if (fgTid != 0 && fgTid != curTid) attached = AttachThreadInput(curTid, fgTid, true);
                        BringWindowToTop(hwnd);
                        SetForegroundWindow(hwnd);
                    }
                    finally { if (attached) AttachThreadInput(curTid, fgTid, false); }
                }
            }
            catch (Exception ex) { Trace.TraceWarning("ActivateAutoCadWindowUnlocked failed: " + ex.Message); }
        }

        private bool SendEscapeToMainWindowUnlocked()
        {
            long hwndVal = GetMainWindowHwndUnlocked();
            if (hwndVal == 0) return false;
            IntPtr mainHwnd = new IntPtr(hwndVal);
            if (!IsWindow(mainHwnd)) return false;

            IntPtr target = FindCommandLineChild(mainHwnd);
            if (target == IntPtr.Zero) target = mainHwnd;
            try
            {
                PostMessage(target, WM_KEYDOWN, new IntPtr(VK_ESCAPE), IntPtr.Zero);
                PostMessage(target, WM_KEYUP, new IntPtr(VK_ESCAPE), IntPtr.Zero);
                Thread.Sleep(40);
                PostMessage(target, WM_KEYDOWN, new IntPtr(VK_ESCAPE), IntPtr.Zero);
                PostMessage(target, WM_KEYUP, new IntPtr(VK_ESCAPE), IntPtr.Zero);
                return true;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("SendEscapeToMainWindowUnlocked failed: " + ex.Message);
                return false;
            }
        }

        private static IntPtr FindCommandLineChild(IntPtr mainHwnd)
        {
            IntPtr best = IntPtr.Zero;
            StringBuilder cls = new StringBuilder(128);
            try
            {
                EnumChildWindows(mainHwnd, delegate(IntPtr child, IntPtr lParam)
                {
                    cls.Length = 0;
                    GetClassName(child, cls, cls.Capacity);
                    string name = cls.ToString();
                    if (string.Equals(name, "RichEdit20W", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "RichEdit20A", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "Edit", StringComparison.OrdinalIgnoreCase))
                    {
                        if (IsWindowVisible(child)) best = child;
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("FindCommandLineChild failed: " + ex.Message);
            }
            return best;
        }

        private string BuildDocumentKey(object doc, long hwnd)
        {
            string docName = "";
            try
            {
                object full = InvokeGet(doc, "FullName");
                if (full != null) docName = Convert.ToString(full, CultureInfo.InvariantCulture) ?? "";
                if (docName.Length == 0)
                {
                    object name = InvokeGet(doc, "Name");
                    if (name != null) docName = Convert.ToString(name, CultureInfo.InvariantCulture) ?? "";
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("BuildDocumentKey failed: " + ex.Message);
            }
            return hwnd.ToString(CultureInfo.InvariantCulture) + "|" + _connectedProgId + "|" + docName;
        }

        private static object InvokeGet(object target, string name)
        {
            return InvokeWithRetry(target, name, BindingFlags.GetProperty, null);
        }

        private static object InvokeMethod(object target, string name, object[] args)
        {
            return InvokeWithRetry(target, name, BindingFlags.InvokeMethod, args);
        }

        private static object InvokeWithRetry(object target, string name, BindingFlags flags, object[] args)
        {
            for (int attempt = 0; attempt < MAX_COM_RETRIES; attempt++)
            {
                try
                {
                    return target.GetType().InvokeMember(name, flags, null, target, args, CultureInfo.InvariantCulture);
                }
                catch (TargetInvocationException tie)
                {
                    COMException comEx = tie.InnerException as COMException;
                    if (comEx != null && IsBusyError(comEx.ErrorCode) && attempt + 1 < MAX_COM_RETRIES)
                    {
                        Thread.Sleep(COM_RETRY_DELAY_MS);
                        continue;
                    }
                    if (tie.InnerException != null) throw tie.InnerException;
                    throw;
                }
                catch (COMException comEx)
                {
                    if (IsBusyError(comEx.ErrorCode) && attempt + 1 < MAX_COM_RETRIES)
                    {
                        Thread.Sleep(COM_RETRY_DELAY_MS);
                        continue;
                    }
                    throw;
                }
            }
            throw new COMException("AutoCAD COM 调用繁忙超时：" + name, RPC_E_CALL_REJECTED);
        }

        private static bool IsBusyError(int hresult)
        {
            return hresult == RPC_E_CALL_REJECTED || hresult == RPC_E_SERVERCALL_RETRYLATER;
        }

        private static bool IsDisconnectedError(int hresult)
        {
            return hresult == RPC_E_DISCONNECTED ||
                   hresult == RPC_S_SERVER_UNAVAILABLE ||
                   hresult == CO_E_OBJNOTCONNECTED;
        }

        private static bool IsSafeCommandToken(string cmd)
        {
            for (int i = 0; i < cmd.Length; i++)
            {
                char c = cmd[i];
                if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_')) return false;
            }
            return true;
        }

        private static bool IsHexHandle(string handle)
        {
            for (int i = 0; i < handle.Length; i++)
            {
                char c = handle[i];
                if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F'))) return false;
            }
            return true;
        }

        private void Log(string message)
        {
            HostLogDelegate log = _logger;
            if (log != null) log(message);
        }

        public void BeginStop()
        {
            lock (_queueLock) { _disposed = true; _staStopping = true; DrainPendingQueueUnlocked(); Monitor.PulseAll(_queueLock); }
        }

        public bool WaitStopped(int timeoutMs)
        {
            Thread threadToJoin;
            lock (_queueLock) { if (_staWaitDone) return !_hasUnfinishedStaThread; _staWaitDone = true; threadToJoin = _staThread; }
            if (threadToJoin != null && threadToJoin != Thread.CurrentThread)
            {
                try { threadToJoin.Join(timeoutMs > 0 ? timeoutMs : 0); }
                catch (Exception ex) { Trace.TraceWarning("STA thread join failed: " + ex.Message); }
                if (threadToJoin.IsAlive) { _hasUnfinishedStaThread = true; return false; }
                return true;
            }
            if (threadToJoin == null) ResetConnectionUnlocked();
            return true;
        }

        public void Dispose() { BeginStop(); WaitStopped(600); }
    }
}
