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
    // V2 Source: src/jdpaint_samecolor/path_template.py:570-620 (template_choices entry)
    public sealed class TemplateChoice
    {
        public readonly string Label;
        public readonly TemplateItem Group;
        public readonly TemplateItem Method;

        public TemplateChoice(string label, TemplateItem group, TemplateItem method)
        {
            Label = label ?? string.Empty;
            Group = group;
            Method = method;
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template.py:168-705
    public static partial class PathTemplate
    {
        private static readonly object _statusBarCacheLock = new object();
        private static readonly Dictionary<long, IntPtr> _statusBarCache = new Dictionary<long, IntPtr>();
        private static readonly Regex _rxSelectedA = new Regex(@"选中\s*(\d+)\s*个对象", RegexOptions.Compiled);
        private static readonly Regex _rxSelectedB = new Regex(@"(\d+)\s*个对象被选", RegexOptions.Compiled);

        private static readonly string[] GenericGroupNames = new string[]
        {
            "路径", "默认", "路径模板", "新建组", "默认组"
        };

        // V2 Source: src/jdpaint_samecolor/path_template.py:168-178 (_descendants)
        public static List<IntPtr> Descendants(IntPtr hwnd)
        {
            return Win32Input.ChildWindows(hwnd);
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:184-185 (_clear_status_bar_cache)
        public static void ClearStatusBarCache()
        {
            lock (_statusBarCacheLock)
            {
                _statusBarCache.Clear();
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:188-209 (_status_bar)
        public static IntPtr StatusBar(IntPtr hwnd)
        {
            long key = hwnd.ToInt64();
            if (key == 0)
            {
                return IntPtr.Zero;
            }
            IntPtr cached;
            bool hasCached;
            lock (_statusBarCacheLock)
            {
                hasCached = _statusBarCache.TryGetValue(key, out cached);
            }
            if (hasCached && cached != IntPtr.Zero)
            {
                try
                {
                    if (Win32Defs.IsWindow(cached) &&
                        (Win32Input.ClassName(cached) ?? string.Empty).ToLowerInvariant().StartsWith("msctls_status", StringComparison.Ordinal))
                    {
                        return cached;
                    }
                }
                catch (Exception exc)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.path_template.status_bar_cache", exc);
                }
                lock (_statusBarCacheLock)
                {
                    _statusBarCache.Remove(key);
                }
            }
            List<IntPtr> descendants = Descendants(hwnd);
            for (int i = 0; i < descendants.Count; i++)
            {
                IntPtr child = descendants[i];
                if ((Win32Input.ClassName(child) ?? string.Empty).ToLowerInvariant().StartsWith("msctls_status", StringComparison.Ordinal))
                {
                    lock (_statusBarCacheLock)
                    {
                        if (_statusBarCache.Count >= 8)
                        {
                            _statusBarCache.Clear();
                        }
                        _statusBarCache[key] = child;
                    }
                    return child;
                }
            }
            return IntPtr.Zero;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:212-225 (_open_shared_remote)
        private static RemoteMemory OpenSharedRemote(WindowInfo window)
        {
            if (window == null || window.Pid == 0)
            {
                return null;
            }
            RemoteMemory remote = new RemoteMemory(window.Pid);
            try
            {
                remote.Open();
                return remote;
            }
            catch (Exception exc)
            {
                remote.Close();
                Win32DebugLog.DebugThrottled("jdpaint.path_template.shared_remote_open", exc);
                return null;
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:228-264 (read_status_parts)
        public static List<string> ReadStatusParts(WindowInfo window, RemoteMemory remote)
        {
            IntPtr bar = StatusBar(window.Main);
            if (bar == IntPtr.Zero)
            {
                return new List<string>();
            }
            RemoteMemory ownRemote = null;
            try
            {
                if (remote == null)
                {
                    ownRemote = new RemoteMemory(window.Pid);
                    ownRemote.Open();
                    remote = ownRemote;
                }
                List<string> parts = new List<string>();
                UIntPtr countVal;
                if (!Win32Input.MessageTimeout(bar, PathTemplateConsts.SB_GETPARTS, UIntPtr.Zero, IntPtr.Zero, 800, out countVal))
                {
                    return new List<string>();
                }
                int count = unchecked((int)countVal.ToUInt64());
                if (count < 0 || count > 8)
                {
                    count = 4;
                }
                for (int index = 0; index < count; index++)
                {
                    UIntPtr rawLenVal;
                    if (!Win32Input.MessageTimeout(
                        bar,
                        PathTemplateConsts.SB_GETTEXTLENGTHW,
                        new UIntPtr((uint)index),
                        IntPtr.Zero,
                        800,
                        out rawLenVal))
                    {
                        return parts;
                    }
                    ulong rawLen = rawLenVal.ToUInt64();
                    if (((rawLen >> 16) & 0x1000UL) != 0)
                    {
                        parts.Add(string.Empty);
                        continue;
                    }
                    int length = (int)(rawLen & 0xFFFFUL);
                    if (length <= 0)
                    {
                        parts.Add(string.Empty);
                        continue;
                    }
                    if (length > 2000)
                    {
                        length = 2000;
                    }
                    remote.Write(0, new byte[] { 0x00, 0x00 });
                    UIntPtr ignored;
                    if (!Win32Input.MessageTimeout(
                        bar,
                        PathTemplateConsts.SB_GETTEXTW,
                        new UIntPtr((uint)index),
                        remote.Offset(0),
                        800,
                        out ignored))
                    {
                        return parts;
                    }
                    byte[] raw = remote.Read(0, length * 2);
                    parts.Add(TemplateDialog.DecodeUtf16NullTerminated(raw));
                }
                return parts;
            }
            finally
            {
                if (ownRemote != null)
                {
                    ownRemote.Close();
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:267-278 (selection_count)
        public static int? SelectionCount(WindowInfo window, RemoteMemory remote)
        {
            List<string> parts;
            try
            {
                parts = ReadStatusParts(window, remote);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.path_template.selection_count", ex);
                return null;
            }
            for (int i = 0; i < parts.Count; i++)
            {
                int? count = SearchSelectedObjects(parts[i].Replace('：', ':'));
                if (count.HasValue)
                {
                    return count;
                }
            }
            return null;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:281-323 (poll_selection_count)
        public static int? PollSelectionCount(
            SelectionCountReader readCount,
            double timeout,
            double interval,
            CancelCheckCallback cancelCheck,
            RemoteMemory remote,
            WindowInfo window)
        {
            RemoteMemory ownRemote = null;
            RemoteMemory activeRemote = remote;
            try
            {
                if (activeRemote == null && window != null && readCount == null)
                {
                    if (StatusBar(window.Main) != IntPtr.Zero)
                    {
                        ownRemote = OpenSharedRemote(window);
                        activeRemote = ownRemote;
                    }
                }

                SelectionCountReader invoke = delegate(RemoteMemory rm)
                {
                    if (readCount == null && window != null)
                    {
                        return SelectionCount(window, rm);
                    }
                    return readCount != null ? readCount(rm) : null;
                };

                int? count = invoke(activeRemote);
                if (count != 0)
                {
                    return count;
                }

                double maxWait = Math.Max(0.0, timeout);
                double step = Math.Max(0.005, interval);
                Stopwatch sw = Stopwatch.StartNew();
                while (true)
                {
                    if (cancelCheck != null)
                    {
                        try
                        {
                            if (cancelCheck())
                            {
                                throw new JdpaintCancelledException("已中断精雕选区读取。");
                            }
                        }
                        catch (JdpaintCancelledException)
                        {
                            throw;
                        }
                        catch (Exception exc)
                        {
                            Win32DebugLog.DebugThrottled("jdpaint.path_template.poll_selection_cancel_check", exc);
                        }
                    }
                    if (JdpaintCancelState.Requested())
                    {
                        throw new JdpaintCancelledException("已中断精雕选区读取。");
                    }
                    double remaining = maxWait - sw.Elapsed.TotalSeconds;
                    if (remaining <= 0.0)
                    {
                        break;
                    }
                    if (JdpaintCancelState.Sleep(Math.Min(step, remaining)))
                    {
                        throw new JdpaintCancelledException("已中断精雕选区读取。");
                    }
                    count = invoke(activeRemote);
                    if (count != 0)
                    {
                        return count;
                    }
                }
                return count;
            }
            finally
            {
                if (ownRemote != null)
                {
                    ownRemote.Close();
                }
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:326-335 (_search_selected_objects)
        public static int? SearchSelectedObjects(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }
            Match match = _rxSelectedA.Match(text);
            if (match.Success)
            {
                return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            match = _rxSelectedB.Match(text);
            if (match.Success)
            {
                return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            if (text.IndexOf("没有选中对象", StringComparison.Ordinal) >= 0)
            {
                return 0;
            }
            return null;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:338-348 (_visible_top_dialogs)
        public static List<IntPtr> VisibleTopDialogs(uint pid)
        {
            List<IntPtr> dialogs = new List<IntPtr>();
            List<IntPtr> windows = Win32Input.TopWindows();
            for (int i = 0; i < windows.Count; i++)
            {
                IntPtr hwnd = windows[i];
                if (Win32Input.WindowPid(hwnd) != pid)
                {
                    continue;
                }
                if (!Win32Input.IsVisible(hwnd))
                {
                    continue;
                }
                if (Win32Input.ClassName(hwnd) != PathTemplateConsts.TEMPLATE_DIALOG_CLASS)
                {
                    continue;
                }
                dialogs.Add(hwnd);
            }
            return dialogs;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:351-372 (_inspect_dialog)
        public static void InspectDialog(
            IntPtr dialog,
            out bool hasTree,
            out bool hasProgressBar,
            out string staticText)
        {
            hasTree = false;
            hasProgressBar = false;
            List<string> lines = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            List<IntPtr> children = Descendants(dialog);
            for (int i = 0; i < children.Count; i++)
            {
                IntPtr child = children[i];
                string cname = Win32Input.ClassName(child) ?? string.Empty;
                if (cname == "SysTreeView32")
                {
                    hasTree = true;
                }
                else if (cname.ToLowerInvariant() == "msctls_progress32")
                {
                    hasProgressBar = true;
                }
                if (!Win32Input.IsVisible(child))
                {
                    continue;
                }
                string text = Win32Input.WindowText(child);
                if (!string.IsNullOrEmpty(text) && !seen.ContainsKey(text))
                {
                    seen[text] = true;
                    lines.Add(text);
                }
            }
            staticText = string.Join("\n", lines.ToArray());
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:375-384 (_dialog_static_text)
        public static string DialogStaticText(IntPtr dialog)
        {
            List<string> lines = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            List<IntPtr> children = Descendants(dialog);
            for (int i = 0; i < children.Count; i++)
            {
                IntPtr child = children[i];
                if (!Win32Input.IsVisible(child))
                {
                    continue;
                }
                string text = Win32Input.WindowText(child);
                if (!string.IsNullOrEmpty(text) && !seen.ContainsKey(text))
                {
                    seen[text] = true;
                    lines.Add(text);
                }
            }
            return string.Join("\n", lines.ToArray());
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:387-412 (_dismiss_dialog)
        public static bool DismissDialog(IntPtr dialog)
        {
            IntPtr cancelBtn = IntPtr.Zero;
            IntPtr okBtn = IntPtr.Zero;
            List<IntPtr> children = Descendants(dialog);
            for (int i = 0; i < children.Count; i++)
            {
                IntPtr button = children[i];
                if (Win32Input.ClassName(button) != "Button")
                {
                    continue;
                }
                if (!Win32Input.IsVisible(button))
                {
                    continue;
                }
                string text = (Win32Input.WindowText(button) ?? string.Empty).Trim();
                string upper = text.ToUpperInvariant().Replace("&", string.Empty);
                int cid = Win32Input.GetControlId(button);
                if (text.IndexOf("取消", StringComparison.Ordinal) >= 0 ||
                    upper.StartsWith("CANCEL", StringComparison.Ordinal) ||
                    cid == 2)
                {
                    if (cancelBtn == IntPtr.Zero)
                    {
                        cancelBtn = button;
                    }
                }
                else if (text.IndexOf("确定", StringComparison.Ordinal) >= 0 ||
                    upper.StartsWith("OK", StringComparison.Ordinal) ||
                    cid == 1)
                {
                    if (okBtn == IntPtr.Zero)
                    {
                        okBtn = button;
                    }
                }
            }
            IntPtr target = cancelBtn != IntPtr.Zero ? cancelBtn : okBtn;
            if (target != IntPtr.Zero)
            {
                return Win32Defs.PostMessageW(target, Win32Defs.BM_CLICK, UIntPtr.Zero, IntPtr.Zero);
            }
            int[] fallbackIds = new int[] { 2, 1, 0 };
            for (int i = 0; i < fallbackIds.Length; i++)
            {
                IntPtr button = PathTemplateConsts.GetDlgItem(dialog, fallbackIds[i]);
                if (button != IntPtr.Zero && Win32Input.IsVisible(button))
                {
                    return Win32Defs.PostMessageW(button, Win32Defs.BM_CLICK, UIntPtr.Zero, IntPtr.Zero);
                }
            }
            return false;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:415-422 (_find_template_tree)
        public static IntPtr FindTemplateTree(IntPtr dialog)
        {
            IntPtr tree = PathTemplateConsts.GetDlgItem(dialog, PathTemplateConsts.TEMPLATE_TREE_ID);
            if (tree != IntPtr.Zero)
            {
                return tree;
            }
            List<IntPtr> children = Descendants(dialog);
            for (int i = 0; i < children.Count; i++)
            {
                if (Win32Input.ClassName(children[i]) == "SysTreeView32")
                {
                    return children[i];
                }
            }
            return IntPtr.Zero;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:425-433 (_looks_like_template_dialog)
        public static bool LooksLikeTemplateDialog(IntPtr hwnd)
        {
            List<IntPtr> children = Descendants(hwnd);
            for (int i = 0; i < children.Count; i++)
            {
                IntPtr child = children[i];
                if (Win32Input.ClassName(child) == "SysTreeView32")
                {
                    return true;
                }
                string text = Win32Input.WindowText(child) ?? string.Empty;
                if (text.IndexOf("添加组", StringComparison.Ordinal) >= 0 ||
                    text.IndexOf("类型过滤", StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static void InspectDialogForOpen(
            IntPtr dialog,
            out IntPtr tree,
            out bool looksLikeTemplate,
            out string staticText)
        {
            tree = PathTemplateConsts.GetDlgItem(dialog, PathTemplateConsts.TEMPLATE_TREE_ID);
            if (tree != IntPtr.Zero)
            {
                looksLikeTemplate = true;
                staticText = string.Empty;
                return;
            }
            looksLikeTemplate = false;
            List<string> lines = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            List<IntPtr> children = Descendants(dialog);
            for (int i = 0; i < children.Count; i++)
            {
                IntPtr child = children[i];
                if (Win32Input.ClassName(child) == "SysTreeView32")
                {
                    if (tree == IntPtr.Zero)
                    {
                        tree = child;
                    }
                    looksLikeTemplate = true;
                }
                string text = Win32Input.WindowText(child);
                if (!looksLikeTemplate && !string.IsNullOrEmpty(text))
                {
                    if (text.IndexOf("添加组", StringComparison.Ordinal) >= 0 ||
                        text.IndexOf("类型过滤", StringComparison.Ordinal) >= 0)
                    {
                        looksLikeTemplate = true;
                    }
                }
                if (Win32Input.IsVisible(child) && !string.IsNullOrEmpty(text) && !seen.ContainsKey(text))
                {
                    seen[text] = true;
                    lines.Add(text);
                }
            }
            staticText = string.Join("\n", lines.ToArray());
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:436-484 (open_template_dialog)
        public static TemplateDialog OpenTemplateDialog(
            WindowInfo window,
            double timeout,
            JdpaintLogCallback log,
            CancelCheckCallback cancelCheck)
        {
            uint pid = window.Pid;
            List<IntPtr> existing = VisibleTopDialogs(pid);
            string firstExistingText = string.Empty;
            for (int i = 0; i < existing.Count; i++)
            {
                IntPtr tree;
                bool looksLike;
                string text;
                InspectDialogForOpen(existing[i], out tree, out looksLike, out text);
                if (tree != IntPtr.Zero)
                {
                    return new TemplateDialog(window, existing[i], tree);
                }
                if (i == 0)
                {
                    firstExistingText = text;
                }
            }
            if (existing.Count > 0)
            {
                throw new TemplateError("精雕当前有其他对话框，请先关闭：\n" + firstExistingText);
            }
            if (!Win32Defs.PostMessageW(
                window.Main,
                Win32Defs.WM_COMMAND,
                new UIntPtr((uint)PathTemplateConsts.TEMPLATE_COMMAND_ID),
                IntPtr.Zero))
            {
                throw new TemplateError("无法向精雕发送“路径模板”命令。");
            }

            Stopwatch sw = Stopwatch.StartNew();
            Dictionary<long, double> errorSince = new Dictionary<long, double>();
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (cancelCheck != null)
                {
                    try
                    {
                        if (cancelCheck())
                        {
                            throw new TemplateError("已中断打开路径模板。");
                        }
                    }
                    catch (TemplateError)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.path_template.open_dialog_cancel", ex);
                    }
                }
                List<IntPtr> dialogs = VisibleTopDialogs(pid);
                bool[] looksFlags = new bool[dialogs.Count];
                string[] dialogTexts = new string[dialogs.Count];
                for (int i = 0; i < dialogs.Count; i++)
                {
                    IntPtr hwnd = dialogs[i];
                    IntPtr tree;
                    bool looksLike;
                    string text;
                    InspectDialogForOpen(hwnd, out tree, out looksLike, out text);
                    if (tree != IntPtr.Zero)
                    {
                        if (log != null)
                        {
                            log(string.Format("路径模板对话框已打开：hwnd={0} tree={1}", hwnd.ToInt64(), tree.ToInt64()));
                        }
                        return new TemplateDialog(window, hwnd, tree);
                    }
                    looksFlags[i] = looksLike;
                    dialogTexts[i] = text;
                }
                for (int i = 0; i < dialogs.Count; i++)
                {
                    if (looksFlags[i])
                    {
                        continue;
                    }
                    string text = dialogTexts[i];
                    if (!string.IsNullOrEmpty(text))
                    {
                        IntPtr hwnd = dialogs[i];
                        long key = hwnd.ToInt64();
                        double since;
                        if (!errorSince.TryGetValue(key, out since))
                        {
                            since = sw.Elapsed.TotalSeconds;
                            errorSince[key] = since;
                        }
                        if (sw.Elapsed.TotalSeconds - since >= 1.5)
                        {
                            DismissDialog(hwnd);
                            throw new TemplateError("精雕没有打开路径模板：\n" + text);
                        }
                    }
                }
                Thread.Sleep(Win32Input.IsEnabled(window.Main) ? 20 : 50);
            }
            throw new TemplateError(
                "精雕没有打开“路径模板”对话框。\n" +
                "请确认已经用选择工具选中图形（状态栏显示“选中 N 个对象”），" +
                "并且没有其他对话框挡住精雕。");
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:487-506 (probe_templates)
        public static List<string> ProbeTemplates(
            WindowInfo window,
            double timeout,
            JdpaintLogCallback log,
            out List<TemplateItem> items)
        {
            TemplateDialog dialog = OpenTemplateDialog(window, timeout, log, null);
            try
            {
                items = dialog.Items();
                List<TemplateChoice> choices = TemplateChoices(items);
                List<string> names = new List<string>();
                for (int i = 0; i < choices.Count; i++)
                {
                    string label = choices[i].Label;
                    if (!string.IsNullOrEmpty(label) && label != "默认轮廓切割")
                    {
                        names.Add(label);
                    }
                }
                if (names.Count == 0)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (items[i].Depth == 1 &&
                            !string.IsNullOrEmpty(items[i].Name) &&
                            items[i].Name != "默认轮廓切割")
                        {
                            names.Add(items[i].Name);
                        }
                    }
                }
                return names;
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

        // V2 Source: src/jdpaint_samecolor/path_template.py:508-521 (_find_template)
        public static TemplateItem FindTemplate(IList<TemplateItem> items, string name)
        {
            string target = PathTemplateDialogs.Normalize(name);
            if (string.IsNullOrEmpty(target) || items == null)
            {
                return null;
            }
            List<TemplateItem> groups = new List<TemplateItem>();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Depth == 1)
                {
                    groups.Add(items[i]);
                    if (PathTemplateDialogs.Normalize(items[i].Name) == target)
                    {
                        return items[i];
                    }
                }
            }
            for (int i = 0; i < groups.Count; i++)
            {
                if (PathTemplateDialogs.Normalize(groups[i].Path) == target)
                {
                    return groups[i];
                }
            }
            return null;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:524-526 (find_group)
        public static TemplateItem FindGroup(IList<TemplateItem> items, string name)
        {
            return FindTemplate(items, name);
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:529-533 (_short_path)
        public static string ShortPath(string path)
        {
            string raw = path ?? string.Empty;
            string[] parts = raw.Split(new string[] { " / " }, StringSplitOptions.None);
            if (parts.Length > 1)
            {
                string[] tail = new string[parts.Length - 1];
                Array.Copy(parts, 1, tail, 0, tail.Length);
                return string.Join(" / ", tail);
            }
            return raw;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:536-548 (_group_for_method)
        public static TemplateItem GroupForMethod(IList<TemplateItem> items, TemplateItem method)
        {
            if (method == null || items == null)
            {
                return null;
            }
            if (method.ParentHandle != 0)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Depth == 1 && items[i].Handle == method.ParentHandle)
                    {
                        return items[i];
                    }
                }
            }
            int sep = method.Path.LastIndexOf(" / ", StringComparison.Ordinal);
            string parentPath = sep >= 0 ? method.Path.Substring(0, sep) : method.Path;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Depth == 1 && items[i].Path == parentPath)
                {
                    return items[i];
                }
            }
            return null;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:551-567 (find_methods)
        public static List<TemplateItem> FindMethods(IList<TemplateItem> items, TemplateItem group)
        {
            List<TemplateItem> result = new List<TemplateItem>();
            if (group == null || items == null)
            {
                return result;
            }
            if (group.Handle != 0)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Depth == 2 && items[i].ParentHandle == group.Handle)
                    {
                        result.Add(items[i]);
                    }
                }
                if (result.Count > 0)
                {
                    return result;
                }
            }
            string prefix = group.Path + " / ";
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Depth == 2 &&
                    items[i].ParentHandle == 0 &&
                    items[i].Path.StartsWith(prefix, StringComparison.Ordinal))
                {
                    result.Add(items[i]);
                }
            }
            return result;
        }

        private static bool IsGenericGroupName(string name)
        {
            for (int i = 0; i < GenericGroupNames.Length; i++)
            {
                if (GenericGroupNames[i] == name)
                {
                    return true;
                }
            }
            return false;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:570-620 (template_choices)
        public static List<TemplateChoice> TemplateChoices(IList<TemplateItem> items)
        {
            List<TemplateChoice> choices = new List<TemplateChoice>();
            if (items == null)
            {
                return choices;
            }
            List<TemplateItem> groups = new List<TemplateItem>();
            Dictionary<uint, List<TemplateItem>> methodsByParent = new Dictionary<uint, List<TemplateItem>>();
            Dictionary<string, List<TemplateItem>> methodsByPrefix = new Dictionary<string, List<TemplateItem>>();

            for (int i = 0; i < items.Count; i++)
            {
                TemplateItem item = items[i];
                if (item.Depth == 1)
                {
                    groups.Add(item);
                }
                else if (item.Depth == 2)
                {
                    if (item.ParentHandle != 0)
                    {
                        List<TemplateItem> list;
                        if (!methodsByParent.TryGetValue(item.ParentHandle, out list))
                        {
                            list = new List<TemplateItem>();
                            methodsByParent[item.ParentHandle] = list;
                        }
                        list.Add(item);
                    }
                    else
                    {
                        int sep = item.Path.LastIndexOf(" / ", StringComparison.Ordinal);
                        if (sep >= 0)
                        {
                            string prefix = item.Path.Substring(0, sep);
                            List<TemplateItem> list;
                            if (!methodsByPrefix.TryGetValue(prefix, out list))
                            {
                                list = new List<TemplateItem>();
                                methodsByPrefix[prefix] = list;
                            }
                            list.Add(item);
                        }
                    }
                }
            }

            groups.Sort(delegate(TemplateItem a, TemplateItem b)
            {
                return string.Compare(a.Path.ToLowerInvariant(), b.Path.ToLowerInvariant(), StringComparison.Ordinal);
            });

            for (int i = 0; i < groups.Count; i++)
            {
                TemplateItem group = groups[i];
                List<TemplateItem> rawMethods = null;
                if (group.Handle != 0)
                {
                    methodsByParent.TryGetValue(group.Handle, out rawMethods);
                }
                if (rawMethods == null || rawMethods.Count == 0)
                {
                    if (!methodsByPrefix.TryGetValue(group.Path, out rawMethods))
                    {
                        continue;
                    }
                }

                List<TemplateItem> methods = new List<TemplateItem>();
                for (int m = 0; m < rawMethods.Count; m++)
                {
                    if (rawMethods[m].Name != "默认轮廓切割")
                    {
                        methods.Add(rawMethods[m]);
                    }
                }
                methods.Sort(delegate(TemplateItem a, TemplateItem b)
                {
                    return string.Compare(a.Name.ToLowerInvariant(), b.Name.ToLowerInvariant(), StringComparison.Ordinal);
                });

                if (methods.Count == 0)
                {
                    continue;
                }
                if (methods.Count == 1)
                {
                    TemplateItem methodItem = methods[0];
                    string label;
                    if (IsGenericGroupName(group.Name) && !string.IsNullOrEmpty(methodItem.Name))
                    {
                        label = methodItem.Name;
                    }
                    else if (group.Name == "默认轮廓切割")
                    {
                        label = methodItem.Name;
                    }
                    else
                    {
                        label = group.Name;
                    }
                    if (!string.IsNullOrEmpty(label) && label != "默认轮廓切割")
                    {
                        choices.Add(new TemplateChoice(label, group, methodItem));
                    }
                    continue;
                }
                for (int m = 0; m < methods.Count; m++)
                {
                    TemplateItem method = methods[m];
                    if (IsGenericGroupName(group.Name))
                    {
                        choices.Add(new TemplateChoice(method.Name, group, method));
                    }
                    else
                    {
                        choices.Add(new TemplateChoice(group.Name + " / " + method.Name, group, method));
                    }
                }
            }
            return choices;
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:623-678 (require_group_method)
        public static GroupMethodMatch RequireGroupMethod(List<TemplateItem> items, string name)
        {
            string target = PathTemplateDialogs.Normalize(name);
            if (string.IsNullOrEmpty(target))
            {
                throw new TemplateError("精雕模板名为空。");
            }

            List<TemplateChoice> choices = TemplateChoices(items);
            List<TemplateChoice> matchedChoices = new List<TemplateChoice>();
            for (int i = 0; i < choices.Count; i++)
            {
                if (PathTemplateDialogs.Normalize(choices[i].Label) == target)
                {
                    matchedChoices.Add(choices[i]);
                }
            }
            if (matchedChoices.Count == 1)
            {
                return new GroupMethodMatch(matchedChoices[0].Group, matchedChoices[0].Method, items);
            }
            if (matchedChoices.Count > 1)
            {
                throw new TemplateError(
                    string.Format("精雕模板“{0}”匹配到多个加工方法，请重新读取模板列表。", name));
            }

            List<TemplateItem> exactMethods = new List<TemplateItem>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    TemplateItem item = items[i];
                    if (item.Depth != 2)
                    {
                        continue;
                    }
                    if (PathTemplateDialogs.Normalize(item.Path) == target ||
                        PathTemplateDialogs.Normalize(ShortPath(item.Path)) == target ||
                        PathTemplateDialogs.Normalize(item.Name) == target)
                    {
                        exactMethods.Add(item);
                    }
                }
            }
            if (exactMethods.Count == 1)
            {
                TemplateItem method = exactMethods[0];
                TemplateItem methodGroup = GroupForMethod(items, method);
                if (methodGroup != null)
                {
                    return new GroupMethodMatch(methodGroup, method, items);
                }
            }
            if (exactMethods.Count > 1)
            {
                throw new TemplateError(
                    string.Format("精雕模板“{0}”匹配到多个加工方法，请重新读取模板列表。", name));
            }

            TemplateItem group = FindGroup(items, name);
            if (group == null)
            {
                List<string> labels = new List<string>();
                for (int i = 0; i < choices.Count; i++)
                {
                    labels.Add(choices[i].Label);
                }
                string avail = labels.Count > 0 ? string.Join("、", labels.ToArray()) : "（空）";
                throw new TemplateError(
                    string.Format(
                        "没有找到精确命名的精雕路径模板“{0}”。\n当前可用模板：{1}\n请在首页点击“读取精雕模板”，重新选择模板。",
                        name,
                        avail));
            }

            List<TemplateItem> rawGroupMethods = FindMethods(items, group);
            List<TemplateItem> methods = new List<TemplateItem>();
            for (int i = 0; i < rawGroupMethods.Count; i++)
            {
                if (rawGroupMethods[i].Name != "默认轮廓切割")
                {
                    methods.Add(rawGroupMethods[i]);
                }
            }
            if (methods.Count == 0)
            {
                throw new TemplateError(
                    string.Format("精雕模板“{0}”下没有可用的加工方法。\n请在“参数设置”中重新保存该方案。", group.Name));
            }
            if (methods.Count != 1)
            {
                throw new TemplateError(
                    string.Format(
                        "精雕模板“{0}”下有 {1} 个加工方法，无法确定使用哪一个。\n请点击“读取精雕模板”，选择“组名 / 方法名”形式的具体方法。",
                        group.Name,
                        methods.Count));
            }
            return new GroupMethodMatch(group, methods[0], items);
        }

        // V2 Source: src/jdpaint_samecolor/path_template.py:680-704 (delete_template_group)
        public static bool DeleteTemplateGroup(
            TemplateDialog dialog,
            uint pid,
            TemplateItem group,
            string label,
            JdpaintLogCallback log,
            bool ignoreCancel)
        {
            string effectiveLabel = string.IsNullOrEmpty(label) ? "模板组" : label;
            List<TemplateItem> items = dialog.Items();
            TemplateItem current = PathTemplateDialogs.FindItemByHandle(items, group.Handle);
            if (current == null)
            {
                current = FindGroup(items, !string.IsNullOrEmpty(group.Path) ? group.Path : group.Name);
            }
            if (current == null)
            {
                return false;
            }

            List<TemplateItem> methods = FindMethods(items, current);
            methods.Sort(delegate(TemplateItem a, TemplateItem b)
            {
                return b.Depth.CompareTo(a.Depth);
            });
            for (int i = 0; i < methods.Count; i++)
            {
                PathTemplateDialogs.DeleteTemplateNode(
                    dialog,
                    pid,
                    methods[i],
                    effectiveLabel + "下的方法",
                    log,
                    ignoreCancel);
            }

            items = dialog.Items();
            current = PathTemplateDialogs.FindItemByHandle(items, group.Handle);
            if (current == null)
            {
                current = FindGroup(items, !string.IsNullOrEmpty(group.Path) ? group.Path : group.Name);
            }
            if (current == null)
            {
                return false;
            }
            return PathTemplateDialogs.DeleteTemplateNode(
                dialog,
                pid,
                current,
                effectiveLabel,
                log,
                ignoreCancel);
        }
    }
}
