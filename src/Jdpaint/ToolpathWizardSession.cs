using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:29-30 (ToolpathWizardError)
    public class ToolpathWizardError : WindowError
    {
        public Exception InnerCause { get { return InnerException; } }

        public ToolpathWizardError(string message)
            : base(message)
        {
        }

        public ToolpathWizardError(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:38-42 (trace callback)
    public delegate void WizardTraceCallback(string message);

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:67-82 (ledger entry dict)
    public sealed class WizardLedgerEntry
    {
        public readonly string Time;
        public readonly string Label;
        public readonly string Control;
        public readonly string Expected;
        public readonly string Actual;
        public readonly string Channel;
        public readonly string Result;
        public readonly string Detail;

        public WizardLedgerEntry(
            string time,
            string label,
            string control,
            string expected,
            string actual,
            string channel,
            string result,
            string detail)
        {
            Time = time ?? string.Empty;
            Label = label ?? string.Empty;
            Control = control ?? string.Empty;
            Expected = expected ?? string.Empty;
            Actual = actual ?? string.Empty;
            Channel = channel ?? string.Empty;
            Result = result ?? string.Empty;
            Detail = detail ?? string.Empty;
        }
    }

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:164-194 (WizardSession)
    public sealed class WizardSession : IToolpathWizardSession
    {
        private readonly WindowInfo _window;
        private readonly IntPtr _dialog;
        private bool _cancelled;
        private bool _finished;
        private bool _finishClicked;

        public WindowInfo Window { get { return _window; } }
        public IntPtr Dialog { get { return _dialog; } }
        public bool Cancelled { get { return _cancelled; } }

        public bool Finished
        {
            get { return _finished; }
            set { _finished = value; }
        }

        public bool FinishClicked
        {
            get { return _finishClicked; }
            set { _finishClicked = value; }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:168-173 (WizardSession.__init__)
        public WizardSession(WindowInfo window, IntPtr dialog)
        {
            _window = window;
            _dialog = dialog;
            _cancelled = false;
            _finished = false;
            _finishClicked = false;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:175-194 (WizardSession.cancel)
        public void Cancel()
        {
            if (_finished || _cancelled)
            {
                return;
            }
            if (!Win32Defs.IsWindow(_dialog))
            {
                _cancelled = true;
                return;
            }
            try
            {
                Win32Input.ClickDialogCancel(_dialog, true);
                bool restored = Win32Input.WaitUntil(
                    delegate
                    {
                        return _window != null &&
                            Win32Defs.IsWindow(_window.Main) &&
                            Win32Input.IsEnabled(_window.Main);
                    },
                    6.0,
                    0.05,
                    "取消路径向导后精雕主窗口没有恢复。",
                    true);
                if (!restored)
                {
                    throw new WindowError("取消路径向导后精雕主窗口没有恢复。");
                }
            }
            catch (Exception error)
            {
                throw new ToolpathWizardError(
                    "自动取消路径向导失败，请立即在精雕中手动点击“取消”。\n" + error.Message,
                    error);
            }
            _cancelled = true;
        }
    }

    // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:1-289
    public static class ToolpathWizardSession
    {
        public const int LEDGER_MAX_FILES = 30;
        public const int LEDGER_MAX_AGE_DAYS = 30;

        private static WizardTraceCallback _traceCallback;
        private static readonly List<WizardLedgerEntry> _ledgerEntries = new List<WizardLedgerEntry>();
        private static string _ledgerStarted = string.Empty;
        private static readonly object _ledgerLock = new object();

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:38-42 (set_trace)
        public static void SetTrace(WizardTraceCallback callback)
        {
            _traceCallback = callback;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:45-51 (_trace)
        public static void Trace(string message)
        {
            WizardTraceCallback cb = _traceCallback;
            if (cb == null)
            {
                return;
            }
            try
            {
                cb(message);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_session.trace", ex);
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:55-63 (_ledger_reset)
        public static void LedgerReset()
        {
            lock (_ledgerLock)
            {
                _ledgerEntries.Clear();
                _ledgerStarted = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:66-82 (_ledger_add)
        public static void LedgerAdd(
            string label,
            IntPtr control,
            string expected,
            string actual,
            string channel,
            bool ok,
            string detail)
        {
            string controlDiag = ToolpathWizard.ControlDiagnostic(control);
            LedgerAddWithControlText(label, controlDiag, expected, actual, channel, ok, detail);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:66-82 (_ledger_add core)
        public static void LedgerAddWithControlText(
            string label,
            string controlDiagnostic,
            string expected,
            string actual,
            string channel,
            bool ok,
            string detail)
        {
            lock (_ledgerLock)
            {
                if (_ledgerEntries.Count >= 500)
                {
                    _ledgerEntries.RemoveRange(0, _ledgerEntries.Count - 499);
                }
                _ledgerEntries.Add(new WizardLedgerEntry(
                    DateTime.Now.ToString("HH:mm:ss"),
                    label ?? string.Empty,
                    controlDiagnostic ?? string.Empty,
                    expected ?? string.Empty,
                    actual ?? string.Empty,
                    channel ?? string.Empty,
                    ok ? "通过" : "失败",
                    detail ?? string.Empty));
            }
        }

        public static List<WizardLedgerEntry> SnapshotLedgerEntries()
        {
            lock (_ledgerLock)
            {
                return new List<WizardLedgerEntry>(_ledgerEntries);
            }
        }

        public static string LedgerStarted()
        {
            lock (_ledgerLock)
            {
                return _ledgerStarted;
            }
        }

        private sealed class LedgerFileRecord : IComparable<LedgerFileRecord>
        {
            public readonly DateTime LastWriteUtc;
            public readonly string FullPath;

            public LedgerFileRecord(DateTime lastWriteUtc, string fullPath)
            {
                LastWriteUtc = lastWriteUtc;
                FullPath = fullPath;
            }

            public int CompareTo(LedgerFileRecord other)
            {
                if (other == null)
                {
                    return 1;
                }
                int cmp = LastWriteUtc.CompareTo(other.LastWriteUtc);
                if (cmp != 0)
                {
                    return cmp;
                }
                return string.CompareOrdinal(FullPath, other.FullPath);
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:89-118 (_prune_ledger_files)
        public static void PruneLedgerFiles(string folder)
        {
            string[] fullPaths;
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                {
                    return;
                }
                fullPaths = Directory.GetFiles(folder);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_session.prune_list", ex);
                return;
            }
            List<LedgerFileRecord> records = new List<LedgerFileRecord>();
            for (int i = 0; i < fullPaths.Length; i++)
            {
                string full = fullPaths[i];
                string name = Path.GetFileName(full);
                if (name == null || !name.StartsWith("精雕参数对账_", StringComparison.Ordinal) ||
                    !name.EndsWith(".txt", StringComparison.Ordinal))
                {
                    continue;
                }
                try
                {
                    DateTime mtime = File.GetLastWriteTimeUtc(full);
                    records.Add(new LedgerFileRecord(mtime, full));
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_session.prune_mtime", ex);
                }
            }
            if (records.Count == 0)
            {
                return;
            }
            DateTime now = DateTime.UtcNow;
            TimeSpan maxAge = TimeSpan.FromDays(LEDGER_MAX_AGE_DAYS);
            records.Sort();
            for (int i = 0; i < records.Count; i++)
            {
                bool expired = (now - records[i].LastWriteUtc) > maxAge;
                bool excess = (records.Count - i) > LEDGER_MAX_FILES;
                if (expired || excess)
                {
                    try
                    {
                        File.Delete(records[i].FullPath);
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_session.prune_delete", ex);
                    }
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:121-161 (flush_ledger)
        public static string FlushLedger(string status)
        {
            return FlushLedgerToFolder(status, ToolLibraryReader.SettingsFolder());
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:121-161 (flush_ledger with explicit folder)
        public static string FlushLedgerToFolder(string status, string targetFolder)
        {
            List<WizardLedgerEntry> entries;
            string started;
            lock (_ledgerLock)
            {
                if (_ledgerEntries.Count == 0)
                {
                    return string.Empty;
                }
                entries = new List<WizardLedgerEntry>(_ledgerEntries);
                started = _ledgerStarted;
            }
            string folder = targetFolder;
            try
            {
                if (string.IsNullOrEmpty(folder))
                {
                    folder = Path.GetTempPath();
                }
                if (!Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                }
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.toolpath_wizard_session.flush_mkdir", ex);
                string temp = Environment.GetEnvironmentVariable("TEMP");
                folder = !string.IsNullOrEmpty(temp) ? temp : ".";
            }
            string name = "精雕参数对账_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
            string path = Path.Combine(folder, name);
            List<string> lines = new List<string>();
            lines.Add("精雕 5.21 参数写入对账表");
            lines.Add("开始时间：" + started);
            lines.Add("结束状态：" + (string.IsNullOrEmpty(status) ? "未知" : status));
            lines.Add(string.Empty);
            lines.Add("时间\t参数\t控件\t期望值\t最终读数\t写入通道\t结果\t备注");
            for (int i = 0; i < entries.Count; i++)
            {
                WizardLedgerEntry entry = entries[i];
                lines.Add(string.Join("\t", new string[]
                {
                    entry.Time,
                    entry.Label,
                    entry.Control,
                    entry.Expected,
                    entry.Actual,
                    entry.Channel,
                    entry.Result,
                    entry.Detail.Replace("\t", " ")
                }));
            }
            try
            {
                string content = string.Join("\r\n", lines.ToArray()) + "\r\n";
                File.WriteAllText(path, content, new UTF8Encoding(false));
                Trace("精雕参数写入对账表已保存：" + path);
                PruneLedgerFiles(folder);
                return path;
            }
            catch (Exception error)
            {
                Trace("精雕参数写入对账表保存失败：" + error.Message);
                return string.Empty;
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:197-213 (_visible_dialogs)
        public static List<IntPtr> VisibleDialogs(WindowInfo window, IList<string> titles)
        {
            Dictionary<string, bool> wanted = null;
            if (titles != null)
            {
                wanted = new Dictionary<string, bool>(StringComparer.Ordinal);
                for (int i = 0; i < titles.Count; i++)
                {
                    wanted[titles[i]] = true;
                }
            }
            List<IntPtr> result = new List<IntPtr>();
            if (window == null)
            {
                return result;
            }
            List<IntPtr> tops = Win32Input.TopWindows();
            for (int i = 0; i < tops.Count; i++)
            {
                IntPtr hwnd = tops[i];
                if (Win32Input.WindowPid(hwnd) != window.Pid)
                {
                    continue;
                }
                if (!Win32Input.IsVisible(hwnd))
                {
                    continue;
                }
                if (Win32Input.ClassName(hwnd) != "#32770")
                {
                    continue;
                }
                string title = Win32Input.WindowText(hwnd);
                if (wanted != null && !wanted.ContainsKey(title))
                {
                    continue;
                }
                result.Add(hwnd);
            }
            return result;
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:216-225 (find_open_wizard)
        public static IntPtr FindOpenWizard(WindowInfo window)
        {
            List<IntPtr> dialogs = VisibleDialogs(
                window,
                new string[]
                {
                    ToolpathWizardConsts.PAGE_CONTOUR,
                    ToolpathWizardConsts.PAGE_TOOL,
                    ToolpathWizardConsts.PAGE_CUTTING,
                    ToolpathWizardConsts.PAGE_PATH
                });
            if (dialogs.Count == 0)
            {
                return IntPtr.Zero;
            }
            if (dialogs.Count > 1)
            {
                throw new ToolpathWizardError("检测到多个精雕路径向导窗口，为避免误操作已停止。");
            }
            return dialogs[0];
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:228-230 (_finish_button)
        public static IntPtr FinishButton(IntPtr dialog)
        {
            return Win32Input.FindControl(
                dialog, ToolpathWizardConsts.WIZARD_FINISH_ID, "Button", null, false);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:233-235 (_next_button)
        public static IntPtr NextButton(IntPtr dialog)
        {
            return Win32Input.FindControl(
                dialog, ToolpathWizardConsts.WIZARD_NEXT_ID, "Button", null, false);
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:238-248 (_wait_title)
        public static void WaitTitle(IntPtr dialog, string title, double timeout)
        {
            try
            {
                bool ok = Win32Input.WaitUntil(
                    delegate
                    {
                        return Win32Defs.IsWindow(dialog) && Win32Input.WindowText(dialog) == title;
                    },
                    timeout,
                    0.05,
                    string.Format("等待精雕路径向导页面“{0}”超时。", title),
                    false);
                if (!ok)
                {
                    throw new ToolpathWizardError(string.Format("等待精雕路径向导页面“{0}”超时。", title));
                }
            }
            catch (JdpaintCancelledException)
            {
                throw;
            }
            catch (ToolpathWizardError)
            {
                throw;
            }
            catch (Exception error)
            {
                throw new ToolpathWizardError(error.Message, error);
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:251-267 (wait_for_parameter_page)
        public static void WaitForParameterPage(IntPtr dialog, string title, double timeout)
        {
            try
            {
                bool ok = Win32Input.WaitUntil(
                    delegate
                    {
                        if (!Win32Defs.IsWindow(dialog))
                        {
                            return false;
                        }
                        if (Win32Input.WindowText(dialog) != title)
                        {
                            return false;
                        }
                        return NextButton(dialog) != IntPtr.Zero && FinishButton(dialog) == IntPtr.Zero;
                    },
                    timeout,
                    0.05,
                    string.Format("等待精雕参数页面“{0}”超时。", title),
                    false);
                if (!ok)
                {
                    throw new ToolpathWizardError(string.Format("等待精雕参数页面“{0}”超时。", title));
                }
            }
            catch (JdpaintCancelledException)
            {
                throw;
            }
            catch (ToolpathWizardError)
            {
                throw;
            }
            catch (Exception error)
            {
                throw new ToolpathWizardError(error.Message, error);
            }
        }

        // V2 Source: src/jdpaint_samecolor/toolpath_wizard_session.py:270-285 (wait_for_finish_page)
        public static void WaitForFinishPage(IntPtr dialog, double timeout)
        {
            try
            {
                bool ok = Win32Input.WaitUntil(
                    delegate
                    {
                        if (!Win32Defs.IsWindow(dialog))
                        {
                            return false;
                        }
                        return Win32Input.WindowText(dialog) == ToolpathWizardConsts.PAGE_PATH &&
                            FinishButton(dialog) != IntPtr.Zero &&
                            NextButton(dialog) == IntPtr.Zero;
                    },
                    timeout,
                    0.05,
                    "等待精雕最后的“加工路径参数”确认页超时。",
                    false);
                if (!ok)
                {
                    throw new ToolpathWizardError("等待精雕最后的“加工路径参数”确认页超时。");
                }
            }
            catch (JdpaintCancelledException)
            {
                throw;
            }
            catch (ToolpathWizardError)
            {
                throw;
            }
            catch (Exception error)
            {
                throw new ToolpathWizardError(error.Message, error);
            }
        }
    }
}
