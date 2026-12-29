using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Threading;
using PureCS.Infra.Storage;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/path_template.py:60-143 (_RemoteMemory)
    public sealed class RemoteMemory : IDisposable
    {
        private readonly uint _pid;
        private readonly int _size;
        private IntPtr _handle;
        private IntPtr _address;
        private int _closeCalls;

        internal int CloseCallCount { get { return _closeCalls; } }

        public RemoteMemory(uint pid)
            : this(pid, 8192)
        {
        }

        public RemoteMemory(uint pid, int size)
        {
            _pid = pid;
            _size = size;
            _handle = IntPtr.Zero;
            _address = IntPtr.Zero;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:76-96 (open)
        public void Open()
        {
            uint access =
                PathTemplateConsts.PROCESS_QUERY_INFORMATION |
                PathTemplateConsts.PROCESS_VM_OPERATION |
                PathTemplateConsts.PROCESS_VM_READ |
                PathTemplateConsts.PROCESS_VM_WRITE;
            _handle = PathTemplateConsts.OpenProcess(access, false, _pid);
            if (_handle == IntPtr.Zero)
            {
                throw new TemplateError(
                    string.Format("无法读取精雕进程内存（错误码 {0}）。", Marshal.GetLastWin32Error()));
            }
            if (!ProcessIs32Bit(_handle))
            {
                Close();
                throw new TemplateError("当前 JDPaint 不是 32 位进程，模板通道已停止。");
            }
            _address = PathTemplateConsts.VirtualAllocEx(
                _handle,
                IntPtr.Zero,
                new UIntPtr((uint)_size),
                PathTemplateConsts.MEM_COMMIT | PathTemplateConsts.MEM_RESERVE,
                PathTemplateConsts.PAGE_READWRITE);
            if (_address == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                Close();
                throw new TemplateError(
                    string.Format("无法在精雕进程中分配读取缓冲区（错误码 {0}）。", error));
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:98-113 (close)
        public void Close()
        {
            Interlocked.Increment(ref _closeCalls);
            IntPtr handle = _handle;
            IntPtr address = _address;
            _handle = IntPtr.Zero;
            _address = IntPtr.Zero;
            if (handle != IntPtr.Zero && address != IntPtr.Zero)
            {
                try
                {
                    PathTemplateConsts.VirtualFreeEx(handle, address, UIntPtr.Zero, PathTemplateConsts.MEM_RELEASE);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.remote_memory.virtual_free", ex);
                }
            }
            if (handle != IntPtr.Zero)
            {
                try
                {
                    PathTemplateConsts.CloseHandle(handle);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.remote_memory.close_handle", ex);
                }
            }
        }

        public void Dispose()
        {
            Close();
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:115-116 (offset)
        public IntPtr Offset(int value)
        {
            return new IntPtr(_address.ToInt64() + value);
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:118-129 (write)
        public void Write(int offset, byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return;
            }
            UIntPtr written;
            bool ok = PathTemplateConsts.WriteProcessMemory(
                _handle,
                Offset(offset),
                data,
                new UIntPtr((uint)data.Length),
                out written);
            if (!ok || (int)written.ToUInt64() != data.Length)
            {
                throw new TemplateError(
                    string.Format("写入精雕进程缓冲区失败（错误码 {0}）。", Marshal.GetLastWin32Error()));
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:131-141 (read)
        public byte[] Read(int offset, int size)
        {
            byte[] buffer = new byte[size];
            UIntPtr read;
            bool ok = PathTemplateConsts.ReadProcessMemory(
                _handle,
                Offset(offset),
                buffer,
                new UIntPtr((uint)size),
                out read);
            if (!ok)
            {
                throw new TemplateError(
                    string.Format("读取精雕进程缓冲区失败（错误码 {0}）。", Marshal.GetLastWin32Error()));
            }
            int readCount = (int)read.ToUInt64();
            if (readCount == buffer.Length)
            {
                return buffer;
            }
            byte[] sliced = new byte[readCount];
            Array.Copy(buffer, 0, sliced, 0, readCount);
            return sliced;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:144-166 (_process_is_32bit)
        public static bool ProcessIs32Bit(IntPtr processHandle)
        {
            try
            {
                bool selfWow64 = false;
                PathTemplateConsts.IsWow64Process(PathTemplateConsts.GetCurrentProcess(), out selfWow64);
                bool wow64 = false;
                if (!PathTemplateConsts.IsWow64Process(processHandle, out wow64))
                {
                    return !selfWow64 && IntPtr.Size == 4;
                }
                if (selfWow64)
                {
                    return wow64;
                }
                if (wow64)
                {
                    return true;
                }
                return IntPtr.Size == 4;
            }
            catch (EntryPointNotFoundException ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.remote_memory.is_wow64_missing", ex);
                return IntPtr.Size == 4;
            }
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template.py:937-942 (apply_template result)
    public sealed class TemplateApplyResult
    {
        public readonly string Template;
        public readonly string Path;
        public readonly string Method;
        public readonly int? Selection;

        public TemplateApplyResult(string template, string path, string method, int? selection)
        {
            Template = template ?? string.Empty;
            Path = path ?? string.Empty;
            Method = method ?? string.Empty;
            Selection = selection;
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template.py:1012-1122 (TemplateConfig)
    public sealed class TemplateConfig
    {
        private string _mode;
        private string _workMode;
        private string _templateName;
        private List<string> _knownNames;
        private string _activeTemplate;
        private string _nativeTemplate;
        private bool _fastMode;
        private string _hotkey;
        private bool _clickStartpointEnabled;
        private string _clickStartpointKey;
        private bool _floatingBarEnabled;
        private int? _floatingBarX;
        private int? _floatingBarY;
        private string _updated;

        public string Mode { get { return _mode; } set { _mode = (value == "template") ? "template" : "wizard"; } }
        public string WorkMode { get { return _workMode; } set { _workMode = PathTemplateConsts.IsValidWorkMode(value) ? value : PathTemplateConsts.WORK_MODE_PARAMS; } }
        public string TemplateName { get { return _templateName; } set { _templateName = (value ?? string.Empty).Trim(); } }
        public List<string> KnownNames { get { return _knownNames; } set { _knownNames = DeduplicateNames(value); } }
        public string ActiveTemplate { get { return _activeTemplate; } set { _activeTemplate = (value ?? string.Empty).Trim(); } }
        public string NativeTemplate { get { return _nativeTemplate; } set { _nativeTemplate = (value ?? string.Empty).Trim(); } }
        public bool FastMode { get { return _fastMode; } set { _fastMode = true; } }
        public string Hotkey { get { return _hotkey; } set { string s = (value ?? "F9").Trim(); _hotkey = string.IsNullOrEmpty(s) ? "F9" : s; } }
        public bool ClickStartpointEnabled { get { return _clickStartpointEnabled; } set { _clickStartpointEnabled = value; } }
        public string ClickStartpointKey { get { return _clickStartpointKey; } set { string s = (value ?? StartpointClick.DEFAULT_TRIGGER_KEY).Trim(); _clickStartpointKey = string.IsNullOrEmpty(s) ? StartpointClick.DEFAULT_TRIGGER_KEY : s; } }
        public bool FloatingBarEnabled { get { return _floatingBarEnabled; } set { _floatingBarEnabled = value; } }
        public int? FloatingBarX { get { return _floatingBarX; } set { _floatingBarX = value; } }
        public int? FloatingBarY { get { return _floatingBarY; } set { _floatingBarY = value; } }
        public string Updated { get { return _updated; } set { _updated = value ?? string.Empty; } }

        // V2 Source: src/jdpaint_samecolor/path_template.py:1066-1068 (uses_template)
        public bool UsesTemplate
        {
            get { return _mode == "template"; }
        }

        public TemplateConfig()
            : this(
                "template",
                "顺",
                null,
                string.Empty,
                string.Empty,
                PathTemplateConsts.WORK_MODE_PARAMS,
                string.Empty,
                true,
                "F9",
                true,
                StartpointClick.DEFAULT_TRIGGER_KEY,
                true,
                null,
                null)
        {
        }

        public TemplateConfig(
            string mode,
            string templateName,
            IList<string> knownNames,
            string activeTemplate,
            string updated,
            string workMode,
            string nativeTemplate,
            bool fastMode,
            string hotkey,
            bool clickStartpointEnabled,
            string clickStartpointKey,
            bool floatingBarEnabled,
            int? floatingBarX,
            int? floatingBarY)
        {
            _mode = (mode == "template") ? "template" : "wizard";
            _workMode = PathTemplateConsts.IsValidWorkMode(workMode) ? workMode : PathTemplateConsts.WORK_MODE_PARAMS;
            _templateName = (templateName ?? string.Empty).Trim();
            _knownNames = DeduplicateNames(knownNames);
            _activeTemplate = (activeTemplate ?? string.Empty).Trim();
            _nativeTemplate = (nativeTemplate ?? string.Empty).Trim();
            _fastMode = true;
            string hk = (hotkey ?? "F9").Trim();
            _hotkey = string.IsNullOrEmpty(hk) ? "F9" : hk;
            _clickStartpointEnabled = clickStartpointEnabled;
            string csk = (clickStartpointKey ?? StartpointClick.DEFAULT_TRIGGER_KEY).Trim();
            _clickStartpointKey = string.IsNullOrEmpty(csk) ? StartpointClick.DEFAULT_TRIGGER_KEY : csk;
            _floatingBarEnabled = floatingBarEnabled;
            _floatingBarX = floatingBarX;
            _floatingBarY = floatingBarY;
            _updated = updated ?? string.Empty;
        }

        private static List<string> DeduplicateNames(IList<string> values)
        {
            List<string> names = new List<string>();
            if (values == null)
            {
                return names;
            }
            for (int i = 0; i < values.Count; i++)
            {
                string text = (values[i] ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(text) && !names.Contains(text))
                {
                    names.Add(text);
                }
            }
            return names;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:1070-1088 (to_dict)
        public Dictionary<string, object> ToDict()
        {
            List<object> knownList = new List<object>(_knownNames.Count);
            for (int i = 0; i < _knownNames.Count; i++)
            {
                knownList.Add(_knownNames[i]);
            }
            Dictionary<string, object> dict = new Dictionary<string, object>();
            dict["version"] = PathTemplateConsts.CONFIG_VERSION;
            dict["mode"] = _mode;
            dict["work_mode"] = _workMode;
            dict["template_name"] = _templateName;
            dict["known_names"] = knownList;
            dict["active_template"] = _activeTemplate;
            dict["native_template"] = _nativeTemplate;
            dict["fast_mode"] = true;
            dict["hotkey"] = _hotkey;
            dict["click_startpoint_enabled"] = _clickStartpointEnabled;
            dict["click_startpoint_key"] = _clickStartpointKey;
            dict["floating_bar_enabled"] = _floatingBarEnabled;
            dict["floating_bar_x"] = _floatingBarX.HasValue ? (object)_floatingBarX.Value : null;
            dict["floating_bar_y"] = _floatingBarY.HasValue ? (object)_floatingBarY.Value : null;
            dict["updated"] = _updated;
            return dict;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:1090-1122 (from_dict)
        public static TemplateConfig FromDict(Dictionary<string, object> data)
        {
            if (data == null)
            {
                return new TemplateConfig();
            }
            int? version = OptionalInt(GetRaw(data, "version"));
            if (!version.HasValue || version.Value < 1 || version.Value > PathTemplateConsts.CONFIG_VERSION)
            {
                return new TemplateConfig();
            }

            List<string> knownNames = new List<string>();
            List<object> rawList = MiniJson.AsList(GetRaw(data, "known_names"));
            if (rawList != null)
            {
                for (int i = 0; i < rawList.Count; i++)
                {
                    if (rawList[i] != null)
                    {
                        knownNames.Add(Convert.ToString(rawList[i], CultureInfo.InvariantCulture));
                    }
                }
            }

            string mode = GetStringOrEmpty(data, "mode", null);
            string workMode = GetStringOrEmpty(data, "work_mode", PathTemplateConsts.WORK_MODE_PARAMS);
            string templateName = GetStringOrEmpty(data, "template_name", null);
            string activeTemplate = GetStringOrEmpty(data, "active_template", null);
            string nativeTemplate = GetStringOrEmpty(data, "native_template", null);
            string hotkey = GetStringOrEmpty(data, "hotkey", "F9");
            bool clickStartpointEnabled = GetBool(data, "click_startpoint_enabled", true);
            string clickStartpointKey = GetStringOrEmpty(data, "click_startpoint_key", StartpointClick.DEFAULT_TRIGGER_KEY);
            bool floatingBarEnabled = GetBool(data, "floating_bar_enabled", true);
            int? floatingBarX = OptionalInt(GetRaw(data, "floating_bar_x"));
            int? floatingBarY = OptionalInt(GetRaw(data, "floating_bar_y"));
            string updated = GetStringOrEmpty(data, "updated", null);

            TemplateConfig config = new TemplateConfig(
                mode,
                templateName,
                knownNames,
                activeTemplate,
                updated,
                workMode,
                nativeTemplate,
                true,
                hotkey,
                clickStartpointEnabled,
                clickStartpointKey,
                floatingBarEnabled,
                floatingBarX,
                floatingBarY);
            config.FastMode = true;
            return config;
        }

        private static object GetRaw(Dictionary<string, object> data, string key)
        {
            object val;
            if (data.TryGetValue(key, out val))
            {
                return val;
            }
            return null;
        }

        private static string GetStringOrEmpty(Dictionary<string, object> data, string key, string fallback)
        {
            object val;
            if (!data.TryGetValue(key, out val) || val == null)
            {
                return fallback;
            }
            return Convert.ToString(val, CultureInfo.InvariantCulture);
        }

        private static bool GetBool(Dictionary<string, object> data, string key, bool fallback)
        {
            object val;
            if (!data.TryGetValue(key, out val) || val == null)
            {
                return fallback;
            }
            if (val is bool)
            {
                return (bool)val;
            }
            string text = Convert.ToString(val, CultureInfo.InvariantCulture).Trim();
            if (text.Length == 0 || text == "0" || string.Equals(text, "false", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return true;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:1002-1009 (_optional_int)
        internal static int? OptionalInt(object value)
        {
            if (value == null)
            {
                return null;
            }
            if (value is bool)
            {
                return (bool)value ? 1 : 0;
            }
            if (value is int)
            {
                return (int)value;
            }
            if (value is long)
            {
                long lval = (long)value;
                if (lval >= int.MinValue && lval <= int.MaxValue)
                {
                    return (int)lval;
                }
                return null;
            }
            if (value is double)
            {
                double dval = (double)value;
                if (double.IsNaN(dval) || double.IsInfinity(dval))
                {
                    return null;
                }
                return (int)Math.Truncate(dval);
            }
            int parsed;
            if (int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }
            return null;
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template.py:706-1187
    public static partial class PathTemplate
    {
        private static readonly string[] ProgressKeywords = new string[]
        {
            "正在计算", "计算中", "正在生成"
        };

        private static readonly string[] ProgressFailKeywords = new string[]
        {
            "失败", "无法", "错误", "没有"
        };

        // V2 Source: src/jdpaint_samecolor/path_template.py:711-723 (_is_progress_title_and_text)
        public static bool IsProgressTitleAndText(IntPtr hwnd, string text, string title)
        {
            string effectiveTitle = title;
            if (effectiveTitle == null)
            {
                try
                {
                    effectiveTitle = Win32Input.WindowText(hwnd) ?? string.Empty;
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.path_template.progress_title", ex);
                    effectiveTitle = string.Empty;
                }
            }
            string combined = effectiveTitle + "\n" + (text ?? string.Empty);
            for (int i = 0; i < ProgressFailKeywords.Length; i++)
            {
                if (combined.IndexOf(ProgressFailKeywords[i], StringComparison.Ordinal) >= 0)
                {
                    return false;
                }
            }
            for (int i = 0; i < ProgressKeywords.Length; i++)
            {
                if (combined.IndexOf(ProgressKeywords[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:726-734 (_is_progress_dialog)
        public static bool IsProgressDialog(IntPtr hwnd, string text)
        {
            try
            {
                List<IntPtr> children = Descendants(hwnd);
                for (int i = 0; i < children.Count; i++)
                {
                    if ((Win32Input.ClassName(children[i]) ?? string.Empty).ToLowerInvariant() == "msctls_progress32")
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.path_template.is_progress_dialog", ex);
            }
            return IsProgressTitleAndText(hwnd, text, null);
        }

        private static void RemoveKnownProgressByHwnd(Dictionary<string, long> knownProgress, long hwndVal)
        {
            List<string> stale = new List<string>();
            foreach (KeyValuePair<string, long> kv in knownProgress)
            {
                if (kv.Value == hwndVal)
                {
                    stale.Add(kv.Key);
                }
            }
            for (int i = 0; i < stale.Count; i++)
            {
                knownProgress.Remove(stale[i]);
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:737-785 (_wrong_dialog_after_apply)
        public static IntPtr WrongDialogAfterApply(
            uint pid,
            Dictionary<string, long> knownProgressHwnds,
            out string dialogText)
        {
            List<IntPtr> dialogs = VisibleTopDialogs(pid);
            if (knownProgressHwnds != null && knownProgressHwnds.Count > 0)
            {
                Dictionary<long, bool> visibleSet = new Dictionary<long, bool>();
                for (int i = 0; i < dialogs.Count; i++)
                {
                    visibleSet[dialogs[i].ToInt64()] = true;
                }
                List<string> stale = new List<string>();
                foreach (KeyValuePair<string, long> kv in knownProgressHwnds)
                {
                    if (!visibleSet.ContainsKey(kv.Value))
                    {
                        stale.Add(kv.Key);
                    }
                }
                for (int i = 0; i < stale.Count; i++)
                {
                    knownProgressHwnds.Remove(stale[i]);
                }
            }

            for (int i = 0; i < dialogs.Count; i++)
            {
                IntPtr hwnd = dialogs[i];
                long hwndVal = hwnd.ToInt64();
                string title;
                try
                {
                    title = Win32Input.WindowText(hwnd) ?? string.Empty;
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.path_template.wrong_dialog_title", ex);
                    title = string.Empty;
                }
                string cacheKey = hwndVal.ToString(CultureInfo.InvariantCulture) + "\n" + title;
                if (knownProgressHwnds != null &&
                    knownProgressHwnds.ContainsKey(cacheKey) &&
                    Win32Input.IsVisible(hwnd))
                {
                    continue;
                }
                if (PathTemplateConsts.GetDlgItem(hwnd, PathTemplateConsts.TEMPLATE_TREE_ID) != IntPtr.Zero)
                {
                    continue;
                }
                bool hasTree;
                bool hasProgressBar;
                string text;
                InspectDialog(hwnd, out hasTree, out hasProgressBar, out text);
                if (hasTree)
                {
                    continue;
                }
                if (hasProgressBar || IsProgressTitleAndText(hwnd, text, title))
                {
                    if (knownProgressHwnds != null)
                    {
                        RemoveKnownProgressByHwnd(knownProgressHwnds, hwndVal);
                        knownProgressHwnds[cacheKey] = hwndVal;
                    }
                    continue;
                }
                if (knownProgressHwnds != null)
                {
                    RemoveKnownProgressByHwnd(knownProgressHwnds, hwndVal);
                }
                if (!string.IsNullOrEmpty(text))
                {
                    dialogText = text;
                    return hwnd;
                }
            }
            dialogText = string.Empty;
            return IntPtr.Zero;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:788-797 (_has_active_popup)
        private static bool HasActivePopup(IntPtr mainHwnd)
        {
            try
            {
                IntPtr popup = Win32Defs.GetLastActivePopup(mainHwnd);
                return popup != IntPtr.Zero && popup != mainHwnd;
            }
            catch (Exception exc)
            {
                Win32DebugLog.DebugThrottled("jdpaint.path_template.last_active_popup", exc);
                return true;
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:800-855 (wait_computation)
        public static bool WaitComputation(
            WindowInfo window,
            double timeout,
            JdpaintLogCallback log,
            double settle,
            CancelCheckCallback cancelCheck)
        {
            Stopwatch sw = Stopwatch.StartNew();
            double stableSince = -1.0;
            double lastReport = 0.0;
            Dictionary<string, long> knownProgressHwnds = new Dictionary<string, long>();
            int tick = 0;
            int lastScanTick = -1;

            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (cancelCheck != null)
                {
                    try
                    {
                        if (cancelCheck())
                        {
                            throw new TemplateError("已中断精雕刀路计算等待。");
                        }
                    }
                    catch (TemplateError)
                    {
                        throw;
                    }
                    catch (Exception exc)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.path_template.wait_comp_cancel", exc);
                    }
                }
                bool processOk;
                try
                {
                    processOk = (Win32Input.WindowPid(window.Main) == window.Pid);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.path_template.wait_comp_pid", ex);
                    processOk = false;
                }
                if (!processOk)
                {
                    throw new TemplateError("精雕在计算刀路时退出了。");
                }

                bool ready = Win32Input.IsEnabled(window.Main) && Win32Defs.IsWindow(window.Main);
                bool enteringSettle = ready && stableSince < 0.0;
                bool activePopup = ready && HasActivePopup(window.Main);
                bool shouldScan = !ready || enteringSettle || activePopup || knownProgressHwnds.Count > 0 || (tick % 8 == 0);
                if (shouldScan)
                {
                    lastScanTick = tick;
                    string text;
                    IntPtr dialog = WrongDialogAfterApply(window.Pid, knownProgressHwnds, out text);
                    if (dialog != IntPtr.Zero)
                    {
                        DismissDialog(dialog);
                        throw new TemplateError("精雕提示：\n" + text);
                    }
                }

                if (ready)
                {
                    if (stableSince < 0.0)
                    {
                        stableSince = sw.Elapsed.TotalSeconds;
                    }
                    else if (sw.Elapsed.TotalSeconds - stableSince >= settle)
                    {
                        if (lastScanTick != tick)
                        {
                            string text;
                            IntPtr dialog = WrongDialogAfterApply(window.Pid, knownProgressHwnds, out text);
                            if (dialog != IntPtr.Zero)
                            {
                                DismissDialog(dialog);
                                throw new TemplateError("精雕提示：\n" + text);
                            }
                        }
                        return true;
                    }
                }
                else
                {
                    stableSince = -1.0;
                }

                tick++;
                if (log != null && sw.Elapsed.TotalSeconds - lastReport > 10.0)
                {
                    lastReport = sw.Elapsed.TotalSeconds;
                    log(string.Format(
                        CultureInfo.InvariantCulture,
                        "仍在计算刀路（已等待 {0:0.0} 秒）：主窗口可用={1}",
                        lastReport,
                        ready ? "是" : "否"));
                }
                JdpaintCancelState.Sleep(sw.Elapsed.TotalSeconds < 0.5 ? 0.015 : 0.05);
            }
            throw new TemplateError(
                string.Format(
                    "等待精雕计算超时（{0} 秒）。请回到精雕检查是否仍在计算，不要在计算完成前重复点击。",
                    (int)timeout));
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:858-942 (apply_template)
        public static TemplateApplyResult ApplyTemplate(
            WindowInfo window,
            string templateName,
            double timeout,
            JdpaintLogCallback log,
            CancelCheckCallback cancelCheck)
        {
            if (!Win32Defs.IsWindow(window.Main))
            {
                throw new TemplateError("精雕主窗口已经关闭。");
            }
            if (!Win32Input.IsEnabled(window.Main))
            {
                throw new TemplateError("精雕主窗口当前不可用，请先关闭其他对话框。");
            }
            if (cancelCheck != null && cancelCheck())
            {
                throw new TemplateError("已中断精雕刀路生成。");
            }
            RemoteMemory sharedRemote = OpenSharedRemote(window);
            try
            {
                int? count = PollSelectionCount(null, 0.25, 0.025, cancelCheck, sharedRemote, window);
                if (count == 0)
                {
                    throw new TemplateError(
                        "精雕中没有选中图形。\n" +
                        "请先用选择工具框选或点选要加工的图形，状态栏显示“选中 N 个对象”后再执行。");
                }
                if (log != null)
                {
                    log(string.Format(
                        "模板模式：精雕当前选中 {0} 个对象，目标模板“{1}”。",
                        count.HasValue ? count.Value.ToString(CultureInfo.InvariantCulture) : "?",
                        templateName));
                }

                Stopwatch sw = Stopwatch.StartNew();
                TemplateDialog dialog = OpenTemplateDialog(window, 8.0, log, cancelCheck);
                if (sharedRemote != null)
                {
                    dialog.AttachSharedMemory(sharedRemote);
                }
                double tOpened = sw.Elapsed.TotalSeconds;
                TemplateItem item = null;
                TemplateItem method = null;
                double tAccepted;
                try
                {
                    if (cancelCheck != null && cancelCheck())
                    {
                        throw new TemplateError("已中断精雕刀路生成。");
                    }
                    List<TemplateItem> items = null;
                    string[] rawParts = (templateName ?? string.Empty).Split(new string[] { " / " }, StringSplitOptions.None);
                    List<string> parts = new List<string>();
                    for (int i = 0; i < rawParts.Length; i++)
                    {
                        string trimmed = rawParts[i].Trim();
                        if (!string.IsNullOrEmpty(trimmed))
                        {
                            parts.Add(trimmed);
                        }
                    }
                    if (parts.Count >= 2)
                    {
                        GroupMethodMatch m = dialog.FindGroupMethod(parts[parts.Count - 2], parts[parts.Count - 1]);
                        item = m.Group;
                        method = m.Method;
                        items = m.Items;
                    }
                    else if (parts.Count == 1)
                    {
                        GroupMethodMatch m = dialog.FindGroupMethod(parts[0], null);
                        item = m.Group;
                        method = m.Method;
                        items = m.Items;
                    }
                    if (item == null || method == null)
                    {
                        if (items == null)
                        {
                            items = dialog.Items();
                        }
                        if (items.Count == 0)
                        {
                            throw new TemplateError("路径模板列表为空。");
                        }
                        GroupMethodMatch req = RequireGroupMethod(items, templateName);
                        item = req.Group;
                        method = req.Method;
                    }
                    TemplateItem targetItem = method != null ? method : item;
                    if (!dialog.Select(targetItem.Handle))
                    {
                        if (!dialog.Select(item.Handle))
                        {
                            throw new TemplateError(
                                string.Format("选中模板“{0}”失败，精雕没有接受该选择。", targetItem.Name));
                        }
                    }
                    if (log != null)
                    {
                        log(string.Format("已选中路径模板：{0} / {1}", item.Path, method != null ? method.Name : item.Name));
                    }
                    dialog.Accept();
                    tAccepted = sw.Elapsed.TotalSeconds;
                }
                catch (Exception)
                {
                    try
                    {
                        dialog.Cancel();
                    }
                    finally
                    {
                        dialog.Close();
                    }
                    throw;
                }

                try
                {
                    if (!dialog.WaitClosed(30.0, cancelCheck))
                    {
                        throw new TemplateError("已点击“确定”，但路径模板对话框没有关闭。\n请回到精雕手动检查。");
                    }
                }
                finally
                {
                    dialog.Close();
                    if (sharedRemote != null)
                    {
                        sharedRemote.Close();
                        sharedRemote = null;
                    }
                }
                double tClosed = sw.Elapsed.TotalSeconds;
                if (log != null)
                {
                    log("路径模板对话框已确认，等待精雕计算刀路…");
                }
                WaitComputation(window, timeout, log, 0.12, cancelCheck);
                double tDone = sw.Elapsed.TotalSeconds;
                if (log != null)
                {
                    log(string.Format(
                        CultureInfo.InvariantCulture,
                        "精雕刀路计算完成。耗时(秒)：打开对话框 {0:F2} / 读取并选中 {1:F2} / 关闭对话框 {2:F2} / 等待计算 {3:F2} / 合计 {4:F2}",
                        tOpened,
                        tAccepted - tOpened,
                        tClosed - tAccepted,
                        tDone - tClosed,
                        tDone));
                }
                return new TemplateApplyResult(item.Name, item.Path, method.Name, count);
            }
            finally
            {
                if (sharedRemote != null)
                {
                    sharedRemote.Close();
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:945-961 (verify_template)
        public static TemplateSaveResult VerifyTemplate(
            WindowInfo window,
            string templateName,
            double timeout,
            JdpaintLogCallback log)
        {
            TemplateDialog dialog = OpenTemplateDialog(window, timeout, log, null);
            try
            {
                GroupMethodMatch matched = RequireGroupMethod(dialog.Items(), templateName);
                return new TemplateSaveResult(matched.Group.Name, matched.Group.Path, matched.Method.Name);
            }
            finally
            {
                try
                {
                    dialog.Cancel();
                    dialog.WaitClosed(5.0);
                }
                finally
                {
                    dialog.Close();
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:964-996 (read_template_wizard_details)
        public static Dictionary<string, object> ReadTemplateWizardDetails(
            WindowInfo window,
            string templateName,
            ToolLibrary library,
            double timeout,
            JdpaintLogCallback log)
        {
            IToolpathWizardBridge bridge = PathTemplateWizardOps.RequireWizardBridge();
            TemplateDialog dialog = OpenTemplateDialog(window, Math.Min(timeout, 8.0), log, null);
            IToolpathWizardSession session = null;
            try
            {
                List<TemplateItem> items = dialog.Items();
                GroupMethodMatch matched = RequireGroupMethod(items, templateName);
                if (!dialog.Select(matched.Method.Handle))
                {
                    throw new TemplateError(string.Format("选中精雕模板“{0}”失败。", templateName));
                }
                if (log != null)
                {
                    log(string.Format("正在从精雕编辑向导只读核对模板“{0}”参数...", templateName));
                }
                PathTemplateDialogs.ClickControl(dialog.Hwnd, PathTemplateConsts.BTN_EDIT, "编辑");
                IntPtr wizard = Win32Input.FindTopDialog(window.Pid, bridge.PageContour, Math.Min(timeout, 10.0), false);
                session = bridge.CreateWizardSession(window, wizard);
                return bridge.ReadAllWizardPages(session, library, Math.Min(timeout, 15.0));
            }
            finally
            {
                if (session != null)
                {
                    try
                    {
                        session.Cancel();
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.path_template.read_details_session_cancel", ex);
                    }
                }
                try
                {
                    dialog.Cancel();
                    dialog.WaitClosed(5.0);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.path_template.read_details_dialog_cancel", ex);
                }
                finally
                {
                    dialog.Close();
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:998-999 (default_config_path)
        public static string DefaultConfigPath()
        {
            return Path.Combine(ToolLibraryReader.SettingsFolder(), PathTemplateConsts.CONFIG_FILE_NAME);
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:1125-1130 (_read_config_dict)
        private static Dictionary<string, object> ReadConfigDict(string filePath)
        {
            byte[] raw = File.ReadAllBytes(filePath);
            object parsed = MiniJson.Parse(raw);
            Dictionary<string, object> dict = MiniJson.AsDictionary(parsed);
            if (dict == null)
            {
                string typeName = parsed == null ? "null" : parsed.GetType().Name;
                throw new FormatException("模板配置根结构不是 dict：" + typeName);
            }
            return dict;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:1133-1147 (load_config)
        public static TemplateConfig LoadConfig(string path)
        {
            string target = string.IsNullOrEmpty(path) ? DefaultConfigPath() : path;
            string backup = target + ".bak";
            if (File.Exists(target))
            {
                try
                {
                    return TemplateConfig.FromDict(ReadConfigDict(target));
                }
                catch (Exception exc)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.path_template.load_config", exc);
                }
            }
            if (File.Exists(backup))
            {
                try
                {
                    return TemplateConfig.FromDict(ReadConfigDict(backup));
                }
                catch (Exception exc)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.path_template.load_config_bak", exc);
                }
            }
            return new TemplateConfig();
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:1150-1187 (save_config)
        public static TemplateConfig SaveConfig(TemplateConfig config, string path)
        {
            string target = string.IsNullOrEmpty(path) ? DefaultConfigPath() : path;
            string folder = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }
            string updated = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            config.Updated = updated;
            Dictionary<string, object> payload = config.ToDict();
            payload["updated"] = updated;
            string text = MiniJson.Serialize(payload, false, true, 2) + "\n";

            if (File.Exists(target))
            {
                try
                {
                    ReadConfigDict(target);
                    byte[] oldRaw = File.ReadAllBytes(target);
                    AtomicJson.AtomicWriteBytes(target + ".bak", oldRaw, 5, 0.05);
                }
                catch (Exception exc)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.path_template.save_config_bak", exc);
                }
            }

            byte[] rawBytes = new UTF8Encoding(false).GetBytes(text);
            AtomicJson.AtomicWriteBytes(target, rawBytes, 5, 0.05);
            return config;
        }
    }
}
