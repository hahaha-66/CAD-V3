using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:39-54 (TemplateItem)
    public sealed class TemplateItem
    {
        public readonly uint Handle;
        public readonly string Name;
        public readonly int Depth;
        public readonly string Path;
        public int Children;
        public readonly uint ParentHandle;

        public TemplateItem(uint handle, string name, int depth, string path)
            : this(handle, name, depth, path, 0)
        {
        }

        public TemplateItem(uint handle, string name, int depth, string path, uint parentHandle)
        {
            Handle = handle;
            Name = name ?? string.Empty;
            Depth = depth;
            Path = path ?? string.Empty;
            Children = 0;
            ParentHandle = parentHandle;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:50-53 (display)
        public string Display()
        {
            if (Depth <= 0)
            {
                return Name;
            }
            return Path;
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:424-436 (_visible_buttons entry)
    public struct DialogButtonInfo
    {
        public readonly int ControlId;
        public readonly IntPtr Handle;
        public readonly string Text;

        public DialogButtonInfo(int controlId, IntPtr handle, string text)
        {
            ControlId = controlId;
            Handle = handle;
            Text = text ?? string.Empty;
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:139-145 (find_group_method result)
    public sealed class GroupMethodMatch
    {
        public readonly TemplateItem Group;
        public readonly TemplateItem Method;
        public readonly List<TemplateItem> Items;

        public GroupMethodMatch(TemplateItem group, TemplateItem method, List<TemplateItem> items)
        {
            Group = group;
            Method = method;
            Items = items ?? new List<TemplateItem>();
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:56-267 (TemplateDialog)
    public class TemplateDialog : IDisposable
    {
        private static readonly byte[] EmptyUtf16Null = new byte[] { 0x00, 0x00 };
        private const int TvItemWSize = 40;

        private readonly WindowInfo _window;
        private readonly IntPtr _hwnd;
        private readonly IntPtr _tree;
        private RemoteMemory _remote;
        private bool _ownsMemory;
        private byte[] _tvItemBuffer;

        public WindowInfo Window { get { return _window; } }
        public IntPtr Hwnd { get { return _hwnd; } }
        public IntPtr Tree { get { return _tree; } }
        internal bool OwnsMemory { get { return _ownsMemory; } }

        public TemplateDialog(WindowInfo window, IntPtr hwnd, IntPtr tree)
            : this(window, hwnd, tree, null)
        {
        }

        public TemplateDialog(WindowInfo window, IntPtr hwnd, IntPtr tree, RemoteMemory sharedMemory)
        {
            _window = window;
            _hwnd = hwnd;
            _tree = tree;
            _remote = sharedMemory;
            _ownsMemory = (sharedMemory == null);
            _tvItemBuffer = new byte[TvItemWSize];
        }

        public void AttachSharedMemory(RemoteMemory sharedMemory)
        {
            if (sharedMemory == null)
            {
                return;
            }
            if (ReferenceEquals(_remote, sharedMemory))
            {
                _ownsMemory = false;
                return;
            }
            if (_remote != null && _ownsMemory)
            {
                _remote.Close();
            }
            _remote = sharedMemory;
            _ownsMemory = false;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:63-65 (is_open)
        public virtual bool IsOpen
        {
            get { return _hwnd != IntPtr.Zero && Win32Defs.IsWindow(_hwnd); }
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:67-71 (_memory)
        protected virtual RemoteMemory Memory()
        {
            if (_remote == null)
            {
                _remote = new RemoteMemory(_window.Pid);
                _remote.Open();
                _ownsMemory = true;
            }
            return _remote;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:73-77 (close)
        public virtual void Close()
        {
            RemoteMemory remote = _remote;
            bool owns = _ownsMemory;
            _remote = null;
            _ownsMemory = true;
            if (remote != null && owns)
            {
                remote.Close();
            }
        }

        public void Dispose()
        {
            Close();
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:79-85 (_next_item)
        protected virtual uint NextItem(uint flag, uint handle)
        {
            UIntPtr value;
            bool ok = Win32Input.MessageTimeout(
                _tree,
                PathTemplateConsts.TVM_GETNEXTITEM,
                new UIntPtr(flag),
                new IntPtr(unchecked((int)handle)),
                800,
                out value);
            if (!ok)
            {
                throw new TemplateError("读取路径模板树节点超时。");
            }
            return (uint)(value.ToUInt64() & 0xFFFFFFFFUL);
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:87-106 (_item_text)
        protected virtual string ItemText(uint handle)
        {
            RemoteMemory remote = Memory();
            int textOffset = 128;
            TVITEMW item = new TVITEMW();
            item.mask = PathTemplateConsts.TVIF_TEXT | PathTemplateConsts.TVIF_CHILDREN;
            item.hItem = handle;
            item.state = 0;
            item.stateMask = 0;
            item.pszText = unchecked((uint)remote.Offset(textOffset).ToInt64());
            item.cchTextMax = PathTemplateConsts.MAX_TEXT_CHARS;
            item.iImage = 0;
            item.iSelectedImage = 0;
            item.cChildren = 0;
            item.lParam = 0;

            if (_tvItemBuffer == null || _tvItemBuffer.Length != TvItemWSize)
            {
                _tvItemBuffer = new byte[TvItemWSize];
            }
            PackTvItemWInto(item, _tvItemBuffer);
            remote.Write(0, _tvItemBuffer);
            remote.Write(textOffset, EmptyUtf16Null);

            UIntPtr result;
            bool ok = Win32Input.MessageTimeout(
                _tree,
                PathTemplateConsts.TVM_GETITEMW,
                UIntPtr.Zero,
                remote.Offset(0),
                800,
                out result);
            if (!ok || result == UIntPtr.Zero)
            {
                throw new TemplateError("读取路径模板名称失败。");
            }

            byte[] raw = remote.Read(textOffset, PathTemplateConsts.MAX_TEXT_CHARS * 2);
            return DecodeUtf16NullTerminated(raw);
        }

        private static void WriteUInt32LE(byte[] buf, int offset, uint value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
            buf[offset + 2] = (byte)((value >> 16) & 0xFF);
            buf[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        // Pure managed TVITEMW packing (10 x 32-bit fields = 40 bytes on both x86 and x64).
        internal static void PackTvItemWInto(TVITEMW item, byte[] bytes)
        {
            WriteUInt32LE(bytes, 0, item.mask);
            WriteUInt32LE(bytes, 4, item.hItem);
            WriteUInt32LE(bytes, 8, item.state);
            WriteUInt32LE(bytes, 12, item.stateMask);
            WriteUInt32LE(bytes, 16, item.pszText);
            WriteUInt32LE(bytes, 20, unchecked((uint)item.cchTextMax));
            WriteUInt32LE(bytes, 24, unchecked((uint)item.iImage));
            WriteUInt32LE(bytes, 28, unchecked((uint)item.iSelectedImage));
            WriteUInt32LE(bytes, 32, unchecked((uint)item.cChildren));
            WriteUInt32LE(bytes, 36, item.lParam);
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:90-97 (struct.pack TVITEMW)
        internal static byte[] PackTvItemW(TVITEMW item)
        {
            byte[] bytes = new byte[TvItemWSize];
            PackTvItemWInto(item, bytes);
            return bytes;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:105-106
        internal static string DecodeUtf16NullTerminated(byte[] raw)
        {
            if (raw == null || raw.Length == 0)
            {
                return string.Empty;
            }
            string text = Encoding.Unicode.GetString(raw);
            int nullIndex = text.IndexOf('\0');
            if (nullIndex >= 0)
            {
                return text.Substring(0, nullIndex);
            }
            return text;
        }

        private sealed class StackEntry
        {
            public readonly uint Handle;
            public readonly int Depth;
            public readonly string ParentPath;
            public readonly uint ParentHandle;

            public StackEntry(uint handle, int depth, string parentPath, uint parentHandle)
            {
                Handle = handle;
                Depth = depth;
                ParentPath = parentPath;
                ParentHandle = parentHandle;
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:108-137 (items)
        public virtual List<TemplateItem> Items()
        {
            uint root = NextItem(PathTemplateConsts.TVGN_ROOT, 0);
            List<TemplateItem> result = new List<TemplateItem>();
            if (root == 0)
            {
                return result;
            }

            List<uint> roots = new List<uint>();
            Dictionary<uint, bool> visited = new Dictionary<uint, bool>();
            uint curRoot = root;
            while (curRoot != 0 && !visited.ContainsKey(curRoot) && roots.Count < PathTemplateConsts.MAX_TREE_ITEMS)
            {
                visited[curRoot] = true;
                roots.Add(curRoot);
                curRoot = NextItem(PathTemplateConsts.TVGN_NEXT, curRoot);
            }
            visited.Clear();

            Stack<StackEntry> stack = new Stack<StackEntry>();
            for (int i = roots.Count - 1; i >= 0; i--)
            {
                stack.Push(new StackEntry(roots[i], 0, string.Empty, 0));
            }

            int guard = 0;
            while (stack.Count > 0 && guard < PathTemplateConsts.MAX_TREE_ITEMS)
            {
                StackEntry entry = stack.Pop();
                if (visited.ContainsKey(entry.Handle))
                {
                    continue;
                }
                visited[entry.Handle] = true;
                guard++;

                string name = ItemText(entry.Handle);
                string path = string.IsNullOrEmpty(entry.ParentPath)
                    ? name
                    : (entry.ParentPath + " / " + name);
                TemplateItem item = new TemplateItem(entry.Handle, name, entry.Depth, path, entry.ParentHandle);
                result.Add(item);

                if (entry.Depth >= PathTemplateConsts.MAX_TREE_DEPTH)
                {
                    continue;
                }

                List<uint> children = new List<uint>();
                Dictionary<uint, bool> childSeen = new Dictionary<uint, bool>();
                uint child = NextItem(PathTemplateConsts.TVGN_CHILD, entry.Handle);
                while (child != 0 && !childSeen.ContainsKey(child) && children.Count < PathTemplateConsts.MAX_TREE_ITEMS)
                {
                    childSeen[child] = true;
                    children.Add(child);
                    child = NextItem(PathTemplateConsts.TVGN_NEXT, child);
                }
                item.Children = children.Count;
                for (int i = children.Count - 1; i >= 0; i--)
                {
                    stack.Push(new StackEntry(children[i], entry.Depth + 1, path, entry.Handle));
                }
            }
            return result;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:139-221 (find_group_method)
        public virtual GroupMethodMatch FindGroupMethod(string groupName, string methodName)
        {
            string targetGroup = PathTemplateDialogs.Normalize(groupName);
            string targetMethod = methodName != null ? PathTemplateDialogs.Normalize(methodName) : string.Empty;
            List<TemplateItem> result = new List<TemplateItem>();
            if (string.IsNullOrEmpty(targetGroup))
            {
                return new GroupMethodMatch(null, null, Items());
            }

            uint root = NextItem(PathTemplateConsts.TVGN_ROOT, 0);
            if (root == 0)
            {
                return new GroupMethodMatch(null, null, result);
            }

            List<uint> roots = new List<uint>();
            Dictionary<uint, bool> visited = new Dictionary<uint, bool>();
            uint curRoot = root;
            while (curRoot != 0 && !visited.ContainsKey(curRoot) && roots.Count < PathTemplateConsts.MAX_TREE_ITEMS)
            {
                visited[curRoot] = true;
                roots.Add(curRoot);
                curRoot = NextItem(PathTemplateConsts.TVGN_NEXT, curRoot);
            }
            visited.Clear();

            Stack<StackEntry> stack = new Stack<StackEntry>();
            for (int i = roots.Count - 1; i >= 0; i--)
            {
                stack.Push(new StackEntry(roots[i], 0, string.Empty, 0));
            }

            Dictionary<uint, TemplateItem> groupsByHandle = new Dictionary<uint, TemplateItem>();
            TemplateItem pendingGroup = null;
            int pendingRemaining = 0;
            List<TemplateItem> pendingMethods = new List<TemplateItem>();
            int guard = 0;

            while (stack.Count > 0 && guard < PathTemplateConsts.MAX_TREE_ITEMS)
            {
                StackEntry entry = stack.Pop();
                if (visited.ContainsKey(entry.Handle))
                {
                    continue;
                }
                visited[entry.Handle] = true;
                guard++;

                string name = ItemText(entry.Handle);
                string path = string.IsNullOrEmpty(entry.ParentPath)
                    ? name
                    : (entry.ParentPath + " / " + name);
                TemplateItem item = new TemplateItem(entry.Handle, name, entry.Depth, path, entry.ParentHandle);
                result.Add(item);

                if (entry.Depth == 1)
                {
                    groupsByHandle[item.Handle] = item;
                    if (string.IsNullOrEmpty(targetMethod) &&
                        pendingGroup == null &&
                        PathTemplateDialogs.Normalize(name) == targetGroup)
                    {
                        pendingGroup = item;
                        pendingRemaining = 0;
                        pendingMethods = new List<TemplateItem>();
                    }
                }
                else if (entry.Depth == 2)
                {
                    TemplateItem parentGroup;
                    groupsByHandle.TryGetValue(entry.ParentHandle, out parentGroup);
                    if (!string.IsNullOrEmpty(targetMethod))
                    {
                        if (parentGroup != null &&
                            PathTemplateDialogs.Normalize(parentGroup.Name) == targetGroup &&
                            PathTemplateDialogs.Normalize(name) == targetMethod)
                        {
                            return new GroupMethodMatch(parentGroup, item, result);
                        }
                    }
                    else if (pendingGroup != null && entry.ParentHandle == pendingGroup.Handle)
                    {
                        if (name != "默认轮廓切割")
                        {
                            pendingMethods.Add(item);
                        }
                        pendingRemaining--;
                        if (pendingRemaining <= 0)
                        {
                            if (pendingMethods.Count == 1)
                            {
                                return new GroupMethodMatch(pendingGroup, pendingMethods[0], result);
                            }
                            pendingGroup = null;
                            pendingMethods = new List<TemplateItem>();
                        }
                    }
                }

                if (entry.Depth >= PathTemplateConsts.MAX_TREE_DEPTH)
                {
                    continue;
                }

                List<uint> children = new List<uint>();
                Dictionary<uint, bool> childSeen = new Dictionary<uint, bool>();
                uint child = NextItem(PathTemplateConsts.TVGN_CHILD, entry.Handle);
                while (child != 0 && !childSeen.ContainsKey(child) && children.Count < PathTemplateConsts.MAX_TREE_ITEMS)
                {
                    childSeen[child] = true;
                    children.Add(child);
                    child = NextItem(PathTemplateConsts.TVGN_NEXT, child);
                }
                item.Children = children.Count;
                if (string.IsNullOrEmpty(targetMethod) && ReferenceEquals(pendingGroup, item))
                {
                    if (children.Count > 0)
                    {
                        pendingRemaining = children.Count;
                    }
                    else
                    {
                        pendingGroup = null;
                    }
                }
                for (int i = children.Count - 1; i >= 0; i--)
                {
                    stack.Push(new StackEntry(children[i], entry.Depth + 1, path, entry.Handle));
                }
            }
            return new GroupMethodMatch(null, null, result);
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:223-233 (select)
        public virtual bool Select(uint handle)
        {
            UIntPtr ignored;
            bool ok = Win32Input.MessageTimeout(
                _tree,
                PathTemplateConsts.TVM_ENSUREVISIBLE,
                UIntPtr.Zero,
                new IntPtr(unchecked((int)handle)),
                800,
                out ignored);
            if (!ok)
            {
                return false;
            }
            ok = Win32Input.MessageTimeout(
                _tree,
                PathTemplateConsts.TVM_SELECTITEM,
                new UIntPtr(PathTemplateConsts.TVGN_CARET),
                new IntPtr(unchecked((int)handle)),
                800,
                out ignored);
            if (!ok)
            {
                return false;
            }
            uint current = NextItem(PathTemplateConsts.TVGN_CARET, 0);
            return current == handle;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:235-247 (accept)
        public virtual bool Accept(int timeoutMs)
        {
            IntPtr button = PathTemplateConsts.GetDlgItem(_hwnd, 1);
            if (button == IntPtr.Zero)
            {
                throw new TemplateError("路径模板对话框没有“确定”按钮。");
            }
            if (!Win32Input.IsEnabled(button))
            {
                throw new TemplateError("“确定”按钮不可用：模板可能未正确选中。");
            }
            if (!Win32Defs.PostMessageW(button, Win32Defs.BM_CLICK, UIntPtr.Zero, IntPtr.Zero))
            {
                int errorCode = Marshal.GetLastWin32Error();
                throw new TemplateError(
                    string.Format("“确定”按钮没有响应（错误码 {0}），请检查精雕是否被其他窗口占用。", errorCode));
            }
            return true;
        }

        public bool Accept()
        {
            return Accept(3000);
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:249-255 (cancel)
        public virtual bool Cancel()
        {
            IntPtr button = PathTemplateConsts.GetDlgItem(_hwnd, 2);
            if (button != IntPtr.Zero)
            {
                return Win32Defs.PostMessageW(button, Win32Defs.BM_CLICK, UIntPtr.Zero, IntPtr.Zero);
            }
            return false;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:257-268 (wait_closed)
        public virtual bool WaitClosed(double timeout, CancelCheckCallback cancelCheck)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (cancelCheck != null)
                {
                    try
                    {
                        if (cancelCheck())
                        {
                            throw new TemplateError("已中断等待路径模板对话框关闭。");
                        }
                    }
                    catch (TemplateError)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.path_template_dialogs.wait_closed_cancel", ex);
                    }
                }
                if (!IsOpen)
                {
                    return true;
                }
                if (JdpaintCancelState.Sleep(0.015))
                {
                    return !IsOpen;
                }
            }
            return !IsOpen;
        }

        public bool WaitClosed(double timeout)
        {
            return WaitClosed(timeout, null);
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:271-541
    public static class PathTemplateDialogs
    {
        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:271-275 (_normalize)
        public static string Normalize(string value)
        {
            string text = value ?? string.Empty;
            text = text.Replace('－', '-').Replace('–', '-');
            text = text.Replace('（', '(').Replace('）', ')');
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (!char.IsWhiteSpace(ch))
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString().ToLowerInvariant();
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:278-286 (_click_control)
        public static bool ClickControl(IntPtr dialog, int controlId, string label)
        {
            IntPtr button = PathTemplateConsts.GetDlgItem(dialog, controlId);
            if (button == IntPtr.Zero)
            {
                throw new TemplateError(string.Format("路径模板窗口缺少“{0}”按钮。", label));
            }
            if (!Win32Input.IsVisible(button) || !Win32Input.IsEnabled(button))
            {
                throw new TemplateError(string.Format("路径模板窗口的“{0}”按钮当前不可用。", label));
            }
            if (!Win32Defs.PostMessageW(button, Win32Defs.BM_CLICK, UIntPtr.Zero, IntPtr.Zero))
            {
                throw new TemplateError(string.Format("无法点击路径模板窗口的“{0}”按钮。", label));
            }
            return true;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:289-299 (_check_dialog_cancel)
        public static void CheckDialogCancel(CancelCheckCallback cancelCheck, string message)
        {
            if (cancelCheck != null)
            {
                try
                {
                    if (cancelCheck())
                    {
                        throw new JdpaintCancelledException(message);
                    }
                }
                catch (JdpaintCancelledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.path_template_dialogs.cancel_check", ex);
                }
            }
            if (JdpaintCancelState.Requested())
            {
                throw new JdpaintCancelledException(message);
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:302-319 (_wait_items)
        public static List<TemplateItem> WaitItems(
            TemplateDialog dialog,
            TemplateItemsPredicate predicate,
            double timeout,
            string label,
            CancelCheckCallback cancelCheck,
            bool ignoreCancel)
        {
            Stopwatch sw = Stopwatch.StartNew();
            string effectiveLabel = string.IsNullOrEmpty(label) ? "模板树" : label;
            string cancelMsg = "已中断等待精雕" + effectiveLabel + "更新。";
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (!ignoreCancel)
                {
                    CheckDialogCancel(cancelCheck, cancelMsg);
                }
                List<TemplateItem> latest = dialog.Items();
                if (predicate(latest))
                {
                    return latest;
                }
                if (JdpaintCancelState.Sleep(0.03) && !ignoreCancel)
                {
                    throw new JdpaintCancelledException(cancelMsg);
                }
            }
            IntPtr mainHwnd = dialog.Window != null ? dialog.Window.Main : dialog.Hwnd;
            throw new TemplateError(JdpaintWaitOps.BuildTimeoutMessage(
                "等待精雕" + effectiveLabel + "更新",
                sw.Elapsed.TotalSeconds,
                mainHwnd));
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:322-336 (_edit_dialog)
        public static IntPtr EditDialog(uint pid, IntPtr exclude)
        {
            List<IntPtr> windows = Win32Input.TopWindows();
            for (int i = 0; i < windows.Count; i++)
            {
                IntPtr hwnd = windows[i];
                if (hwnd == exclude)
                {
                    continue;
                }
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
                IntPtr edit = PathTemplateConsts.GetDlgItem(hwnd, PathTemplateConsts.GROUP_NAME_EDIT_ID);
                if (edit != IntPtr.Zero && Win32Input.IsVisible(edit))
                {
                    return hwnd;
                }
            }
            return IntPtr.Zero;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:339-354 (_wait_edit_dialog)
        public static IntPtr WaitEditDialog(
            uint pid,
            IntPtr exclude,
            double timeout,
            CancelCheckCallback cancelCheck,
            bool ignoreCancel)
        {
            Stopwatch sw = Stopwatch.StartNew();
            string cancelMsg = "已中断等待路径模板名称编辑窗口。";
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (!ignoreCancel)
                {
                    CheckDialogCancel(cancelCheck, cancelMsg);
                }
                IntPtr hwnd = EditDialog(pid, exclude);
                if (hwnd != IntPtr.Zero)
                {
                    return hwnd;
                }
                if (JdpaintCancelState.Sleep(0.03) && !ignoreCancel)
                {
                    throw new JdpaintCancelledException(cancelMsg);
                }
            }
            throw new TemplateError(JdpaintWaitOps.BuildTimeoutMessage(
                string.Format("等待路径模板名称编辑窗口（PID={0}，排除句柄=0x{1:X}）", pid, exclude.ToInt64()),
                sw.Elapsed.TotalSeconds,
                IntPtr.Zero));
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:357-387 (_rename_group)
        public static TemplateItem RenameGroup(
            TemplateDialog dialog,
            WindowInfo window,
            TemplateItem group,
            string name)
        {
            if (!dialog.Select(group.Handle))
            {
                throw new TemplateError(string.Format("选中精雕模板“{0}”失败。", group.Name));
            }
            ClickControl(dialog.Hwnd, PathTemplateConsts.BTN_EDIT, "编辑");
            IntPtr editDialog = WaitEditDialog(window.Pid, dialog.Hwnd, 6.0, null, false);
            IntPtr nameEdit = PathTemplateConsts.GetDlgItem(editDialog, PathTemplateConsts.GROUP_NAME_EDIT_ID);
            if (nameEdit == IntPtr.Zero)
            {
                throw new TemplateError("路径模板名称编辑框不存在。");
            }
            if (!Win32Input.MessageSetText(nameEdit, name))
            {
                throw new TemplateError(string.Format("无法写入精雕模板名称“{0}”。", name));
            }
            string actual = Win32Input.MessageText(nameEdit);
            if (actual != name)
            {
                throw new TemplateError(
                    string.Format("精雕模板名称读回不一致：期望“{0}”，实际“{1}”。", name, actual));
            }
            ClickControl(editDialog, 1, "确定");
            if (!Win32Input.WaitUntil(
                delegate { return !Win32Defs.IsWindow(editDialog); },
                8.0,
                0.05,
                "模板名称编辑窗口没有关闭。",
                false))
            {
                throw new TemplateError("模板名称编辑窗口没有关闭。");
            }
            List<TemplateItem> items = WaitItems(
                dialog,
                delegate(List<TemplateItem> values) { return PathTemplate.FindTemplate(values, name) != null; },
                10.0,
                "模板重命名",
                null,
                false);
            TemplateItem renamed = PathTemplate.FindTemplate(items, name);
            if (renamed == null)
            {
                throw new TemplateError(string.Format("精雕模板重命名为“{0}”失败。", name));
            }
            return renamed;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:390-401 (_unique_name)
        public static string UniqueName(IList<TemplateItem> items, string baseName, string suffix)
        {
            Dictionary<string, bool> existing = new Dictionary<string, bool>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].Depth == 1)
                    {
                        existing[Normalize(items[i].Name)] = true;
                    }
                }
            }
            int limit = 80;
            int counter = 1;
            string safeBase = string.IsNullOrEmpty(baseName) ? "方案" : baseName;
            string safeSuffix = suffix ?? string.Empty;
            while (true)
            {
                string tail = counter == 1 ? safeSuffix : (safeSuffix + counter.ToString());
                int room = Math.Max(1, limit - tail.Length);
                string prefix = safeBase.Length > room ? safeBase.Substring(0, room) : safeBase;
                string candidate = prefix + tail;
                if (!existing.ContainsKey(Normalize(candidate)))
                {
                    return candidate;
                }
                counter++;
            }
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:404-436 (create_group)
        public static TemplateItem CreateGroup(
            TemplateDialog dialog,
            WindowInfo window,
            string name,
            JdpaintLogCallback log)
        {
            string requested = (name ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(requested))
            {
                throw new TemplateError("精雕模板名称不能为空。");
            }
            if (requested.Length > 80)
            {
                throw new TemplateError("精雕模板名称不能超过80个字符。");
            }
            List<TemplateItem> items = dialog.Items();
            List<TemplateItem> roots = new List<TemplateItem>();
            Dictionary<uint, bool> beforeHandles = new Dictionary<uint, bool>();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Depth == 0)
                {
                    roots.Add(items[i]);
                }
                else if (items[i].Depth == 1)
                {
                    beforeHandles[items[i].Handle] = true;
                }
            }
            if (roots.Count != 1)
            {
                throw new TemplateError("路径模板树的根节点不唯一。");
            }
            if (!dialog.Select(roots[0].Handle))
            {
                throw new TemplateError("选中路径模板根节点失败。");
            }
            ClickControl(dialog.Hwnd, PathTemplateConsts.BTN_ADD_GROUP, "添加组");
            List<TemplateItem> after = WaitItems(
                dialog,
                delegate(List<TemplateItem> values)
                {
                    for (int i = 0; i < values.Count; i++)
                    {
                        if (values[i].Depth == 1 && !beforeHandles.ContainsKey(values[i].Handle))
                        {
                            return true;
                        }
                    }
                    return false;
                },
                10.0,
                "添加模板组",
                null,
                false);

            List<TemplateItem> added = new List<TemplateItem>();
            for (int i = 0; i < after.Count; i++)
            {
                if (after[i].Depth == 1 && !beforeHandles.ContainsKey(after[i].Handle))
                {
                    added.Add(after[i]);
                }
            }
            if (added.Count != 1)
            {
                throw new TemplateError(
                    string.Format("添加模板组后检测到 {0} 个新组，为避免误操作已停止。", added.Count));
            }
            TemplateItem group = RenameGroup(dialog, window, added[0], requested);
            if (log != null)
            {
                log("精雕路径模板组已创建：" + group.Name);
            }
            return group;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:439-452 (_visible_buttons)
        public static List<DialogButtonInfo> VisibleButtons(IntPtr dialog)
        {
            List<DialogButtonInfo> buttons = new List<DialogButtonInfo>();
            List<IntPtr> descendants = PathTemplate.Descendants(dialog);
            for (int i = 0; i < descendants.Count; i++)
            {
                IntPtr child = descendants[i];
                if (Win32Input.ClassName(child) != "Button")
                {
                    continue;
                }
                if (!Win32Input.IsVisible(child))
                {
                    continue;
                }
                int ctrlId = Win32Defs.GetDlgCtrlID(child);
                string text = (Win32Input.WindowText(child) ?? string.Empty).Trim();
                buttons.Add(new DialogButtonInfo(ctrlId, child, text));
            }
            return buttons;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:455-492 (_confirm_delete)
        public static bool ConfirmDelete(uint pid, double timeout, bool ignoreCancel)
        {
            IntPtr dialog;
            try
            {
                dialog = Win32Input.FindTopDialog(pid, "SmartMill", timeout, ignoreCancel);
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.path_template_dialogs.confirm_delete_find", ex);
                return false;
            }

            IntPtr confirm = IntPtr.Zero;
            IntPtr cancel = IntPtr.Zero;
            List<DialogButtonInfo> buttons = VisibleButtons(dialog);
            for (int i = 0; i < buttons.Count; i++)
            {
                string text = buttons[i].Text;
                string upper = text.ToUpperInvariant().Replace("&", string.Empty);
                if (text.IndexOf("确定", StringComparison.Ordinal) >= 0 || upper.StartsWith("OK", StringComparison.Ordinal))
                {
                    if (confirm == IntPtr.Zero)
                    {
                        confirm = buttons[i].Handle;
                    }
                }
                else if (text.IndexOf("取消", StringComparison.Ordinal) >= 0 || upper.StartsWith("CANCEL", StringComparison.Ordinal))
                {
                    cancel = buttons[i].Handle;
                }
            }
            if (confirm == IntPtr.Zero)
            {
                throw new TemplateError("精雕删除确认窗口没有“确定”按钮。");
            }
            if (cancel == IntPtr.Zero)
            {
                string message = PathTemplate.DialogStaticText(dialog);
                Win32Defs.PostMessageW(confirm, Win32Defs.BM_CLICK, UIntPtr.Zero, IntPtr.Zero);
                Win32Input.WaitUntil(
                    delegate { return !Win32Defs.IsWindow(dialog); },
                    8.0,
                    0.05,
                    "精雕删除提示窗口没有关闭。",
                    ignoreCancel);
                throw new TemplateError("精雕拒绝删除：" + (string.IsNullOrEmpty(message) ? "未知原因" : message));
            }

            Win32Defs.PostMessageW(confirm, Win32Defs.BM_CLICK, UIntPtr.Zero, IntPtr.Zero);
            if (!Win32Input.WaitUntil(
                delegate { return !Win32Defs.IsWindow(dialog); },
                8.0,
                0.05,
                "精雕删除确认窗口没有关闭。",
                ignoreCancel))
            {
                throw new TemplateError("精雕删除确认窗口没有关闭。");
            }
            return true;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:495-516 (delete_template_node)
        public static bool DeleteTemplateNode(
            TemplateDialog dialog,
            uint pid,
            TemplateItem item,
            string label,
            JdpaintLogCallback log,
            bool ignoreCancel)
        {
            string effectiveLabel = string.IsNullOrEmpty(label) ? "模板项" : label;
            uint handle = item.Handle;
            string path = item.Path;
            if (!dialog.Select(handle))
            {
                throw new TemplateError(string.Format("选中{0}失败。", effectiveLabel));
            }
            ClickControl(dialog.Hwnd, PathTemplateConsts.BTN_DELETE, "删除");
            bool confirmed = ConfirmDelete(pid, 5.0, ignoreCancel);
            try
            {
                WaitItems(
                    dialog,
                    delegate(List<TemplateItem> values)
                    {
                        for (int i = 0; i < values.Count; i++)
                        {
                            if (values[i].Handle == handle)
                            {
                                return false;
                            }
                        }
                        return true;
                    },
                    10.0,
                    "删除" + effectiveLabel,
                    null,
                    ignoreCancel);
            }
            catch (TemplateError)
            {
                throw new TemplateError(
                    string.Format("删除{0}“{1}”后，模板树中仍然存在该项。", effectiveLabel, path));
            }
            if (log != null)
            {
                log(string.Format("已删除精雕{0}：{1}", effectiveLabel, path));
            }
            return confirmed;
        }

        // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:519-524 (_find_item_by_handle)
        public static TemplateItem FindItemByHandle(IList<TemplateItem> items, uint handle)
        {
            if (items == null)
            {
                return null;
            }
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Handle == handle)
                {
                    return items[i];
                }
            }
            return null;
        }
    }
}
