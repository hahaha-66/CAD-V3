using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/accessibility.py:24-30 (GUID)
    // Exact Win32 x86 size: 16 bytes
    [StructLayout(LayoutKind.Sequential)]
    public struct WIN32_GUID
    {
        public uint Data1;
        public ushort Data2;
        public ushort Data3;
        public byte Data4_0;
        public byte Data4_1;
        public byte Data4_2;
        public byte Data4_3;
        public byte Data4_4;
        public byte Data4_5;
        public byte Data4_6;
        public byte Data4_7;

        public WIN32_GUID(
            uint d1, ushort d2, ushort d3,
            byte b0, byte b1, byte b2, byte b3, byte b4, byte b5, byte b6, byte b7)
        {
            Data1 = d1;
            Data2 = d2;
            Data3 = d3;
            Data4_0 = b0;
            Data4_1 = b1;
            Data4_2 = b2;
            Data4_3 = b3;
            Data4_4 = b4;
            Data4_5 = b5;
            Data4_6 = b6;
            Data4_7 = b7;
        }
    }

    // Nested __tagBRECORD arm of OLE tagVARIANT (2 pointer fields: 8B on x86, 16B on x64).
    [StructLayout(LayoutKind.Sequential)]
    public struct VariantRecord
    {
        public IntPtr pvRecord;
        public IntPtr pRecInfo;
    }

    // V2 Source: src/jdpaint_samecolor/accessibility.py:33-53 (VARIANT)
    // Exact OLE tagVARIANT size: 16 bytes on x86, 24 bytes on x64
    [StructLayout(LayoutKind.Explicit)]
    public struct VARIANT
    {
        [FieldOffset(0)]
        public ushort vt;

        [FieldOffset(2)]
        public ushort wReserved1;

        [FieldOffset(4)]
        public ushort wReserved2;

        [FieldOffset(6)]
        public ushort wReserved3;

        [FieldOffset(8)]
        public short iVal;

        [FieldOffset(8)]
        public int lVal;

        [FieldOffset(8)]
        public uint ulVal;

        [FieldOffset(8)]
        public IntPtr pdispVal;

        [FieldOffset(8)]
        public IntPtr bstrVal;

        // Ensures the union spans 8 bytes on 32-bit x86 (matching OLE tagVARIANT).
        [FieldOffset(8)]
        public double dblVal;

        // Ensures tagVARIANT spans 16 bytes on x86 (8 + 4 + 4) and 24 bytes on x64 (8 + 8 + 8).
        [FieldOffset(8)]
        public VariantRecord recordVal;
    }

    // V2 Source: src/jdpaint_samecolor/accessibility.py:114-115 (AccessibilityError)
    public class AccessibilityError : Exception
    {
        public AccessibilityError(string message)
            : base(message)
        {
        }
    }

    // V2 Source: src/jdpaint_samecolor/accessibility.py:121-165 (ComInitialization)
    public sealed class ComInitialization : IDisposable
    {
        [ThreadStatic]
        private static int _depth;

        private bool _initialized;

        // V2 Source: src/jdpaint_samecolor/accessibility.py:128-148 (__init__)
        public ComInitialization()
        {
            if (_depth > 0)
            {
                _depth++;
                _initialized = true;
                return;
            }
            int result = Accessibility.CoInitializeEx(IntPtr.Zero, Accessibility.COINIT_APARTMENTTHREADED);
            uint resultU32 = unchecked((uint)result);
            if (resultU32 == Accessibility.RPC_E_CHANGED_MODE)
            {
                // Another component already initialized this thread with a different apartment model.
                return;
            }
            if (result != Accessibility.S_OK && result != Accessibility.S_FALSE)
            {
                throw new AccessibilityError(string.Format(
                    "COM 初始化失败，HRESULT=0x{0:X8}。", resultU32));
            }
            _depth = 1;
            _initialized = true;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:150-159 (close)
        public void Close()
        {
            if (!_initialized)
            {
                return;
            }
            _initialized = false;
            if (_depth <= 1)
            {
                _depth = 0;
                Accessibility.CoUninitialize();
            }
            else
            {
                _depth--;
            }
        }

        public void Dispose()
        {
            Close();
        }
    }

    // V2 Source: src/jdpaint_samecolor/accessibility.py:237-323 (Accessible)
    public sealed class Accessible : IDisposable
    {
        private IntPtr _pointer;
        private readonly bool _ownsReference;
        private bool _closed;
        private readonly List<Accessible> _tracker;

        public IntPtr Pointer { get { return _pointer; } }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:240-246 (__init__)
        public Accessible(IntPtr pointer, bool ownsReference, List<Accessible> tracker)
        {
            _pointer = pointer;
            _ownsReference = ownsReference;
            _tracker = tracker;
            if (_tracker != null && _ownsReference)
            {
                _tracker.Add(this);
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:252-255 (add_ref)
        public void AddRef()
        {
            Accessibility.CheckHResult((int)Accessibility.CallAddRef(_pointer), "AddRef");
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:257-267 (release)
        public void Release()
        {
            if (_closed || _pointer == IntPtr.Zero)
            {
                return;
            }
            _closed = true;
            if (_ownsReference)
            {
                try
                {
                    Accessibility.CallRelease(_pointer);
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.accessibility.release", ex);
                }
            }
            _pointer = IntPtr.Zero;
        }

        public void Close()
        {
            Release();
        }

        public void Dispose()
        {
            Release();
            GC.SuppressFinalize(this);
        }

        ~Accessible()
        {
            try
            {
                Release();
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.accessibility.finalizer", ex);
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:278-279 (self_node)
        public AccessibleNode SelfNode()
        {
            return new AccessibleNode(this, Accessibility.CHILDID_SELF);
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:281-287 (child_count)
        public int ChildCount()
        {
            int value;
            int hr = Accessibility.CallGetAccChildCount(_pointer, out value);
            Accessibility.CheckHResult(hr, "get_accChildCount");
            return value;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:289-323 (children)
        public List<AccessibleNode> Children()
        {
            int count = ChildCount();
            List<AccessibleNode> nodes = new List<AccessibleNode>();
            if (count <= 0)
            {
                return nodes;
            }
            if (count > 10000)
            {
                count = 10000;
            }
            const int chunkSize = 512;
            int start = 0;
            while (start < count)
            {
                int batch = count - start;
                if (batch > chunkSize)
                {
                    batch = chunkSize;
                }
                VARIANT[] array = new VARIANT[batch];
                int obtained;
                int hr = Accessibility.AccessibleChildren(_pointer, start, batch, array, out obtained);
                Accessibility.CheckHResult(hr, "AccessibleChildren");
                try
                {
                    for (int i = 0; i < obtained; i++)
                    {
                        VARIANT item = array[i];
                        if (item.vt == Accessibility.VT_I4)
                        {
                            nodes.Add(new AccessibleNode(this, item.lVal));
                        }
                        else if ((item.vt == Accessibility.VT_DISPATCH || item.vt == Accessibility.VT_UNKNOWN) &&
                                 item.pdispVal != IntPtr.Zero)
                        {
                            IntPtr iaccPtr = Accessibility.QueryInterfaceIAccessible(item.pdispVal);
                            if (iaccPtr != IntPtr.Zero)
                            {
                                Accessible child = new Accessible(iaccPtr, true, _tracker);
                                nodes.Add(child.SelfNode());
                            }
                        }
                    }
                }
                finally
                {
                    for (int i = 0; i < obtained; i++)
                    {
                        Accessibility.VariantClear(ref array[i]);
                    }
                }
                if (obtained <= 0)
                {
                    break;
                }
                start += obtained;
            }
            return nodes;
        }
    }

    // V2 Source: src/jdpaint_samecolor/accessibility.py:326-450 (AccessibleNode)
    public sealed class AccessibleNode
    {
        private readonly Accessible _owner;
        private readonly int _childId;
        private string _nameCache;

        public Accessible Owner { get { return _owner; } }
        public int ChildId { get { return _childId; } }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:331-334 (__init__)
        public AccessibleNode(Accessible owner, int childId)
        {
            _owner = owner;
            _childId = childId;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:336-354 (_call_text_method)
        private string CallTextMethod(int vtableIndex)
        {
            VARIANT variant = _childId == 0
                ? Accessibility.SelfVariant()
                : Accessibility.ChildVariant(_childId);
            IntPtr bstr;
            int hr = Accessibility.CallTextMethod(_owner.Pointer, vtableIndex, variant, out bstr);
            if (hr < 0 || bstr == IntPtr.Zero)
            {
                return string.Empty;
            }
            try
            {
                uint length = Accessibility.SysStringLen(bstr);
                if (length == 0)
                {
                    return string.Empty;
                }
                return Marshal.PtrToStringUni(bstr, (int)length) ?? string.Empty;
            }
            finally
            {
                Accessibility.SysFreeString(bstr);
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:356-359 (name)
        public string Name()
        {
            if (_nameCache == null)
            {
                _nameCache = CallTextMethod(10);
            }
            return _nameCache;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:361-362 (value)
        public string Value()
        {
            return CallTextMethod(11);
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:364-365 (description)
        public string Description()
        {
            return CallTextMethod(12);
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:367-388 (_call_variant_method)
        private int CallVariantMethod(int vtableIndex)
        {
            VARIANT variant = _childId == 0
                ? Accessibility.SelfVariant()
                : Accessibility.ChildVariant(_childId);
            VARIANT resultValue = new VARIANT();
            int hr = Accessibility.CallVariantMethod(_owner.Pointer, vtableIndex, variant, out resultValue);
            try
            {
                if (hr < 0)
                {
                    return 0;
                }
                return Accessibility.VariantToInt(resultValue);
            }
            finally
            {
                Accessibility.VariantClear(ref resultValue);
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:390-391 (role)
        public int Role()
        {
            return CallVariantMethod(13);
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:393-398 (state)
        public int State()
        {
            return CallVariantMethod(14);
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:400-428 (location)
        public Win32Defs.RECT Location()
        {
            VARIANT variant = _childId == 0
                ? Accessibility.SelfVariant()
                : Accessibility.ChildVariant(_childId);
            int left, top, width, height;
            int hr = Accessibility.CallAccLocation(_owner.Pointer, out left, out top, out width, out height, variant);
            Accessibility.CheckHResult(hr, "accLocation");
            return new Win32Defs.RECT(left, top, left + width, top + height);
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:430-433 (child_count)
        public int ChildCount()
        {
            if (_childId != 0)
            {
                return 0;
            }
            return _owner.ChildCount();
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:435-438 (children)
        public List<AccessibleNode> Children()
        {
            if (_childId != 0)
            {
                return new List<AccessibleNode>();
            }
            return _owner.Children();
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:440-441 (is_selected)
        public bool IsSelected()
        {
            return (State() & Accessibility.STATE_SYSTEM_SELECTED) != 0;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:443-444 (is_checked)
        public bool IsChecked()
        {
            return (State() & Accessibility.STATE_SYSTEM_CHECKED) != 0;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:446-447 (is_expanded)
        public bool IsExpanded()
        {
            return (State() & Accessibility.STATE_SYSTEM_EXPANDED) != 0;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:449-450 (is_collapsed)
        public bool IsCollapsed()
        {
            return (State() & Accessibility.STATE_SYSTEM_COLLAPSED) != 0;
        }
    }

    // V2 Source: src/jdpaint_samecolor/accessibility.py:453-507 (AccessibleSnapshot)
    public sealed class AccessibleSnapshot
    {
        private readonly string _name;
        private readonly string _value;
        private readonly int _role;
        private readonly int _state;
        private readonly Win32Defs.RECT? _location;
        private readonly string[] _path;
        private readonly int _depth;

        public string Name { get { return _name; } }
        public string Value { get { return _value; } }
        public int Role { get { return _role; } }
        public int State { get { return _state; } }
        public Win32Defs.RECT? Location { get { return _location; } }
        public string[] Path { get { return _path; } }
        public int Depth { get { return _depth; } }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:471-478 (__init__)
        public AccessibleSnapshot(
            string name,
            string value,
            int role,
            int state,
            Win32Defs.RECT? location,
            string[] path,
            int depth)
        {
            _name = name ?? string.Empty;
            _value = value ?? string.Empty;
            _role = role;
            _state = state;
            _location = location;
            _path = path ?? new string[0];
            _depth = depth;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:481-482 (is_selected)
        public bool IsSelected
        {
            get { return (_state & Accessibility.STATE_SYSTEM_SELECTED) != 0; }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:485-486 (is_checked)
        public bool IsChecked
        {
            get { return (_state & Accessibility.STATE_SYSTEM_CHECKED) != 0; }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:489-490 (is_expanded)
        public bool IsExpanded
        {
            get { return (_state & Accessibility.STATE_SYSTEM_EXPANDED) != 0; }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:493-494 (is_collapsed)
        public bool IsCollapsed
        {
            get { return (_state & Accessibility.STATE_SYSTEM_COLLAPSED) != 0; }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:496-500 (has_visible_rect)
        public bool HasVisibleRect()
        {
            if (!_location.HasValue)
            {
                return false;
            }
            Win32Defs.RECT rect = _location.Value;
            return rect.right > rect.left && rect.bottom > rect.top;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:502-507 (__repr__)
        public override string ToString()
        {
            string loc = _location.HasValue
                ? string.Format("({0},{1},{2},{3})",
                    _location.Value.left, _location.Value.top,
                    _location.Value.right, _location.Value.bottom)
                : "null";
            return string.Format(
                "AccessibleSnapshot(name={0}, role={1}, state={2}, path=[{3}], location={4})",
                _name, _role, _state, string.Join("/", _path), loc);
        }
    }

    // V2 Source: src/jdpaint_samecolor/accessibility.py:510-562 (AccessibleTree)
    public sealed class AccessibleTree : IDisposable
    {
        private readonly IntPtr _hwnd;
        private Accessible _root;
        private AccessibleNode _self;
        private readonly List<Accessible> _owned;
        private ComInitialization _com;

        public IntPtr Hwnd { get { return _hwnd; } }
        public Accessible Root { get { return _root; } }
        public AccessibleNode Self { get { return _self; } }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:513-539 (__init__)
        public AccessibleTree(IntPtr hwnd)
        {
            _hwnd = hwnd;
            _owned = new List<Accessible>();
            _com = new ComInitialization();
            try
            {
                IntPtr pointer;
                WIN32_GUID iid = Accessibility.IID_IAccessible;
                int hr = Accessibility.AccessibleObjectFromWindow(
                    _hwnd,
                    Accessibility.OBJID_CLIENT,
                    ref iid,
                    out pointer);
                Accessibility.CheckHResult(hr, "AccessibleObjectFromWindow");
                if (pointer == IntPtr.Zero)
                {
                    throw new AccessibilityError("MSAA 没有返回可访问对象。");
                }
                _root = new Accessible(pointer, true, _owned);
                _self = _root.SelfNode();
            }
            catch
            {
                Close();
                throw;
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:541-556 (close)
        public void Close()
        {
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                try
                {
                    _owned[i].Close();
                }
                catch (Exception ex)
                {
                    Win32DebugLog.DebugThrottled("jdpaint.accessibility.tree_close", ex);
                }
            }
            _owned.Clear();
            if (_root != null)
            {
                _root.Close();
                _root = null;
                _self = null;
            }
            if (_com != null)
            {
                _com.Close();
                _com = null;
            }
        }

        public void Dispose()
        {
            Close();
        }
    }

    public sealed class AccessibleTreeEntry
    {
        private readonly string[] _path;
        private readonly AccessibleSnapshot _snapshot;
        private readonly int _depth;

        public string[] Path { get { return _path; } }
        public AccessibleSnapshot Snapshot { get { return _snapshot; } }
        public int Depth { get { return _depth; } }

        public AccessibleTreeEntry(string[] path, AccessibleSnapshot snapshot, int depth)
        {
            _path = path;
            _snapshot = snapshot;
            _depth = depth;
        }
    }

    /// <summary>
    /// Read-only Microsoft Active Accessibility (MSAA) client via oleacc.dll.
    /// 100% compatible with native Windows XP SP3 oleacc.dll (no UIA dependency).
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/accessibility.py.
    /// </summary>
    public static class Accessibility
    {
        // V2 Source: src/jdpaint_samecolor/accessibility.py:56-85 (constants)
        public static readonly WIN32_GUID IID_IAccessible = new WIN32_GUID(
            0x618736E0U,
            0x3C3D,
            0x11CF,
            0x81, 0x0C, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71);

        public const uint OBJID_CLIENT = 0xFFFFFFFCU;
        public const int CHILDID_SELF = 0;

        public const ushort VT_EMPTY = 0;
        public const ushort VT_I2 = 2;
        public const ushort VT_I4 = 3;
        public const ushort VT_BSTR = 8;
        public const ushort VT_DISPATCH = 9;
        public const ushort VT_UNKNOWN = 13;

        public const int S_OK = 0;
        public const int S_FALSE = 1;
        public const uint COINIT_APARTMENTTHREADED = 0x2U;
        public const uint RPC_E_CHANGED_MODE = 0x80010106U;

        public const int ROLE_SYSTEM_LISTITEM = 34;
        public const int ROLE_SYSTEM_OUTLINEITEM = 35;
        public const int ROLE_SYSTEM_TREEITEM = 36;
        public const int ROLE_SYSTEM_COMBOBOX = 46;

        public const int STATE_SYSTEM_SELECTED = 0x00000002;
        public const int STATE_SYSTEM_FOCUSED = 0x00000004;
        public const int STATE_SYSTEM_CHECKED = 0x00000010;
        public const int STATE_SYSTEM_EXPANDED = 0x00000400;
        public const int STATE_SYSTEM_COLLAPSED = 0x00000800;

        // WinXP native oleacc.dll / oleaut32.dll / ole32.dll P/Invokes
        // V2 Source: src/jdpaint_samecolor/accessibility.py:88-111
        [DllImport("oleacc.dll", SetLastError = true)]
        public static extern int AccessibleObjectFromWindow(
            IntPtr hwnd,
            uint dwObjectID,
            ref WIN32_GUID riid,
            out IntPtr ppvObject);

        [DllImport("oleacc.dll", SetLastError = true)]
        public static extern int AccessibleChildren(
            IntPtr paccContainer,
            int iChildStart,
            int cChildren,
            [Out] VARIANT[] rgvarChildren,
            out int pcObtained);

        [DllImport("oleacc.dll", SetLastError = true)]
        public static extern int WindowFromAccessibleObject(
            IntPtr pacc,
            out IntPtr phwnd);

        [DllImport("oleaut32.dll")]
        public static extern uint SysStringLen(IntPtr bstr);

        [DllImport("oleaut32.dll")]
        public static extern void SysFreeString(IntPtr bstr);

        [DllImport("oleaut32.dll")]
        public static extern int VariantClear(ref VARIANT pvarg);

        [DllImport("ole32.dll")]
        public static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

        [DllImport("ole32.dll")]
        public static extern void CoUninitialize();

        // COM vtable function-pointer delegates (StdCall, Win32 x86 compatible)
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int QueryInterfaceFn(IntPtr self, ref WIN32_GUID riid, out IntPtr ppvObject);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate uint AddRefReleaseFn(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetAccChildCountFn(IntPtr self, out int pcountChildren);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetTextMethodFn(IntPtr self, VARIANT varChild, out IntPtr pbstrText);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetVariantMethodFn(IntPtr self, VARIANT varChild, out VARIANT pvarResult);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AccLocationFn(
            IntPtr self,
            out int pxLeft,
            out int pyTop,
            out int pcxWidth,
            out int pcyHeight,
            VARIANT varChild);

        private static Delegate GetVtableDelegate(IntPtr comPointer, int index, Type delegateType)
        {
            IntPtr vtable = Marshal.ReadIntPtr(comPointer);
            IntPtr slot = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(slot, delegateType);
        }

        internal static uint CallAddRef(IntPtr pointer)
        {
            AddRefReleaseFn fn = (AddRefReleaseFn)GetVtableDelegate(pointer, 1, typeof(AddRefReleaseFn));
            return fn(pointer);
        }

        internal static uint CallRelease(IntPtr pointer)
        {
            AddRefReleaseFn fn = (AddRefReleaseFn)GetVtableDelegate(pointer, 2, typeof(AddRefReleaseFn));
            return fn(pointer);
        }

        internal static int CallGetAccChildCount(IntPtr pointer, out int count)
        {
            GetAccChildCountFn fn = (GetAccChildCountFn)GetVtableDelegate(pointer, 8, typeof(GetAccChildCountFn));
            return fn(pointer, out count);
        }

        internal static int CallTextMethod(IntPtr pointer, int vtableIndex, VARIANT varChild, out IntPtr bstr)
        {
            GetTextMethodFn fn = (GetTextMethodFn)GetVtableDelegate(pointer, vtableIndex, typeof(GetTextMethodFn));
            return fn(pointer, varChild, out bstr);
        }

        internal static int CallVariantMethod(IntPtr pointer, int vtableIndex, VARIANT varChild, out VARIANT result)
        {
            GetVariantMethodFn fn = (GetVariantMethodFn)GetVtableDelegate(pointer, vtableIndex, typeof(GetVariantMethodFn));
            return fn(pointer, varChild, out result);
        }

        internal static int CallAccLocation(
            IntPtr pointer,
            out int left,
            out int top,
            out int width,
            out int height,
            VARIANT varChild)
        {
            AccLocationFn fn = (AccLocationFn)GetVtableDelegate(pointer, 22, typeof(AccLocationFn));
            return fn(pointer, out left, out top, out width, out height, varChild);
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:168-172 (_check_hresult)
        public static void CheckHResult(int result, string operation)
        {
            if (result < 0)
            {
                throw new AccessibilityError(string.Format(
                    "MSAA “{0}”失败，HRESULT=0x{1:X8}。",
                    operation, unchecked((uint)result)));
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:175-179 (_self_variant)
        public static VARIANT SelfVariant()
        {
            VARIANT value = new VARIANT();
            value.vt = VT_I4;
            value.lVal = CHILDID_SELF;
            return value;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:182-186 (_child_variant)
        public static VARIANT ChildVariant(int childId)
        {
            VARIANT value = new VARIANT();
            value.vt = VT_I4;
            value.lVal = childId;
            return value;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:189-197 (_variant_text)
        public static string VariantText(VARIANT value)
        {
            if (value.vt == VT_BSTR && value.bstrVal != IntPtr.Zero)
            {
                uint length = SysStringLen(value.bstrVal);
                if (length == 0)
                {
                    return string.Empty;
                }
                return Marshal.PtrToStringUni(value.bstrVal, (int)length) ?? string.Empty;
            }
            if (value.vt == VT_I2 || value.vt == VT_I4)
            {
                return value.lVal.ToString();
            }
            return string.Empty;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:200-207 (_variant_int)
        public static int VariantToInt(VARIANT value)
        {
            if (value.vt == VT_I2)
            {
                return value.iVal;
            }
            if (value.vt == VT_I4)
            {
                return value.lVal;
            }
            string text = VariantText(value);
            int parsed;
            if (int.TryParse(text, out parsed))
            {
                return parsed;
            }
            return 0;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:219-234 (_query_interface_iaccessible)
        public static IntPtr QueryInterfaceIAccessible(IntPtr rawPtr)
        {
            if (rawPtr == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }
            IntPtr outPtr = IntPtr.Zero;
            WIN32_GUID iid = IID_IAccessible;
            try
            {
                QueryInterfaceFn fn = (QueryInterfaceFn)GetVtableDelegate(rawPtr, 0, typeof(QueryInterfaceFn));
                int hr = fn(rawPtr, ref iid, out outPtr);
                if (hr < 0 || outPtr == IntPtr.Zero)
                {
                    return IntPtr.Zero;
                }
                return outPtr;
            }
            catch (Exception ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.accessibility.qi", ex);
                return IntPtr.Zero;
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:565-566 (open_accessible)
        public static AccessibleTree OpenAccessible(IntPtr hwnd)
        {
            return new AccessibleTree(hwnd);
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:569-571 (control_value)
        public static string ControlValue(IntPtr hwnd)
        {
            using (AccessibleTree tree = OpenAccessible(hwnd))
            {
                return tree.Self.Value();
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:574-576 (control_name)
        public static string ControlName(IntPtr hwnd)
        {
            using (AccessibleTree tree = OpenAccessible(hwnd))
            {
                return tree.Self.Name();
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:579-605 (_snapshot_node)
        private static AccessibleSnapshot SnapshotNode(AccessibleNode node, string[] path, int depth)
        {
            string name = node.Name();
            string[] currentPath = new string[path.Length + 1];
            Array.Copy(path, 0, currentPath, 0, path.Length);
            currentPath[path.Length] = name;

            string value = string.Empty;
            try
            {
                value = node.Value();
            }
            catch (AccessibilityError ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.accessibility.snapshot.value", ex);
            }

            int role = 0;
            try
            {
                role = node.Role();
            }
            catch (AccessibilityError ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.accessibility.snapshot.role", ex);
            }

            int state = 0;
            try
            {
                state = node.State();
            }
            catch (AccessibilityError ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.accessibility.snapshot.state", ex);
            }

            Win32Defs.RECT? location = null;
            try
            {
                location = node.Location();
            }
            catch (AccessibilityError ex)
            {
                Win32DebugLog.DebugThrottled("jdpaint.accessibility.snapshot.location", ex);
            }

            return new AccessibleSnapshot(name, value, role, state, location, currentPath, depth);
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:608-613 (direct_children)
        public static List<AccessibleSnapshot> DirectChildren(IntPtr hwnd)
        {
            using (AccessibleTree tree = OpenAccessible(hwnd))
            {
                List<AccessibleSnapshot> result = new List<AccessibleSnapshot>();
                List<AccessibleNode> children = tree.Self.Children();
                string[] emptyPath = new string[0];
                for (int i = 0; i < children.Count; i++)
                {
                    result.Add(SnapshotNode(children[i], emptyPath, 0));
                }
                return result;
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:616-618 (child_names)
        public static List<string> ChildNames(IntPtr hwnd)
        {
            using (AccessibleTree tree = OpenAccessible(hwnd))
            {
                List<AccessibleNode> children = tree.Self.Children();
                List<string> names = new List<string>(children.Count);
                for (int i = 0; i < children.Count; i++)
                {
                    names.Add(children[i].Name());
                }
                return names;
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:621-630 (direct_selected_indexes)
        public static List<int> DirectSelectedIndexes(IntPtr hwnd)
        {
            using (AccessibleTree tree = OpenAccessible(hwnd))
            {
                List<int> selected = new List<int>();
                List<AccessibleNode> children = tree.Self.Children();
                for (int i = 0; i < children.Count; i++)
                {
                    try
                    {
                        if ((children[i].State() & STATE_SYSTEM_SELECTED) != 0)
                        {
                            selected.Add(i);
                        }
                    }
                    catch (AccessibilityError ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.accessibility.selected", ex);
                    }
                }
                return selected;
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:633-647 (wait_direct_child_selected)
        public static int WaitDirectChildSelected(IntPtr hwnd, int index, double timeout)
        {
            Stopwatch sw = Stopwatch.StartNew();
            List<int> actual = new List<int>();
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (JdpaintCancelState.Requested())
                {
                    throw new JdpaintCancelledException("用户中断了精雕操作");
                }
                actual = DirectSelectedIndexes(hwnd);
                if (actual.Count == 1 && actual[0] == index)
                {
                    return index;
                }
                if (JdpaintCancelState.Sleep(0.03))
                {
                    throw new JdpaintCancelledException("用户中断了精雕操作");
                }
            }
            string[] actualParts = new string[actual.Count];
            for (int i = 0; i < actual.Count; i++)
            {
                actualParts[i] = actual[i].ToString();
            }
            throw new AccessibilityError(string.Format(
                "MSAA 选中项读回不一致：期望索引 {0}，实际 [{1}]。",
                index,
                string.Join(", ", actualParts)));
        }

        private sealed class PendingNode
        {
            public AccessibleNode Node;
            public string[] Path;
            public int Depth;

            public PendingNode(AccessibleNode node, string[] path, int depth)
            {
                Node = node;
                Path = path;
                Depth = depth;
            }
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:650-667 (flatten_tree)
        public static List<AccessibleTreeEntry> FlattenTree(IntPtr hwnd, int maxDepth, int maxItems)
        {
            List<AccessibleTreeEntry> result = new List<AccessibleTreeEntry>();
            using (AccessibleTree tree = OpenAccessible(hwnd))
            {
                Stack<PendingNode> pending = new Stack<PendingNode>();
                pending.Push(new PendingNode(tree.Self, new string[0], 0));
                while (pending.Count > 0 && result.Count < maxItems)
                {
                    PendingNode item = pending.Pop();
                    AccessibleSnapshot snapshot = SnapshotNode(item.Node, item.Path, item.Depth);
                    result.Add(new AccessibleTreeEntry(snapshot.Path, snapshot, item.Depth));
                    if (item.Depth >= maxDepth)
                    {
                        continue;
                    }
                    List<AccessibleNode> children;
                    try
                    {
                        children = item.Node.Children();
                    }
                    catch (AccessibilityError ex)
                    {
                        Win32DebugLog.DebugThrottled("jdpaint.accessibility.flatten.children", ex);
                        children = new List<AccessibleNode>();
                    }
                    for (int i = children.Count - 1; i >= 0; i--)
                    {
                        pending.Push(new PendingNode(children[i], snapshot.Path, item.Depth + 1));
                    }
                }
            }
            return result;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:670-676 (find_items)
        public static List<AccessibleTreeEntry> FindItems(IntPtr hwnd, string exactName, int maxDepth)
        {
            string wanted = exactName ?? string.Empty;
            List<AccessibleTreeEntry> all = FlattenTree(hwnd, maxDepth, 5000);
            List<AccessibleTreeEntry> matched = new List<AccessibleTreeEntry>();
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].Snapshot.Name, wanted, StringComparison.Ordinal))
                {
                    matched.Add(all[i]);
                }
            }
            return matched;
        }

        // V2 Source: src/jdpaint_samecolor/accessibility.py:679-693 (wait_value)
        public static string WaitValue(IntPtr hwnd, string expected, double timeout)
        {
            Stopwatch sw = Stopwatch.StartNew();
            string actual = string.Empty;
            while (sw.Elapsed.TotalSeconds < timeout)
            {
                if (JdpaintCancelState.Requested())
                {
                    throw new JdpaintCancelledException("用户中断了精雕操作");
                }
                actual = ControlValue(hwnd);
                if (string.Equals(actual, expected, StringComparison.Ordinal))
                {
                    return actual;
                }
                if (JdpaintCancelState.Sleep(0.03))
                {
                    throw new JdpaintCancelledException("用户中断了精雕操作");
                }
            }
            throw new AccessibilityError(string.Format(
                "MSAA 读回值不一致：期望“{0}”，实际“{1}”。",
                expected,
                actual));
        }
    }
}
