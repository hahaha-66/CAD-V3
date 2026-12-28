using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/path_template_consts.py:66-67 (TemplateError)
    public class TemplateError : Exception
    {
        public TemplateError(string message)
            : base(message)
        {
        }

        public TemplateError(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    // V2 Source: src/jdpaint_samecolor/path_template_consts.py:9-63
    public delegate bool CancelCheckCallback();

    // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:296-306
    public delegate bool TemplateItemsPredicate(List<TemplateItem> items);

    // V2 Source: src/jdpaint_samecolor/path_template.py:278-281
    public delegate int? SelectionCountReader(RemoteMemory remote);

    // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:30-55
    // Clean pluggable interface decoupling path_template from toolpath_wizard (ported in a later slice).
    public interface IToolpathWizardSession
    {
        IntPtr Dialog { get; }
        bool FinishClicked { get; set; }
        bool Finished { get; set; }
        void Cancel();
    }

    // V2 Source: src/jdpaint_samecolor/path_template_wizard_ops.py:20-120
    public interface IToolpathWizardBridge
    {
        string PageContour { get; }
        int WizardFinishId { get; }
        IntPtr FindOpenWizard(WindowInfo window);
        IToolpathWizardSession CreateWizardSession(WindowInfo window, IntPtr wizardDialog);
        void ApplySchemeUntilConfirmation(IToolpathWizardSession session, Scheme scheme, ToolLibrary library);
        Dictionary<string, object> ReadAllWizardPages(IToolpathWizardSession session, ToolLibrary library, double timeout);
    }

    // V2 Source: src/jdpaint_samecolor/path_template_dialogs.py:76-85
    // Exact 32-bit x86 Win32 TVITEMW layout matching struct.pack("<IIIIIIiiiI", ...) = 40 bytes.
    [StructLayout(LayoutKind.Sequential)]
    public struct TVITEMW
    {
        public uint mask;
        public uint hItem;
        public uint state;
        public uint stateMask;
        public uint pszText;
        public int cchTextMax;
        public int iImage;
        public int iSelectedImage;
        public int cChildren;
        public uint lParam;
    }

    // V2 Source: src/jdpaint_samecolor/path_template_consts.py:1-99
    public static class PathTemplateConsts
    {
        public const int TEMPLATE_COMMAND_ID = 41581;

        public const uint WM_COMMAND = 0x0111;
        public const uint BM_CLICK = 0x00F5;

        public const uint TVM_GETNEXTITEM = 0x110A;
        public const uint TVM_SELECTITEM = 0x110B;
        public const uint TVM_ENSUREVISIBLE = 0x1114;
        public const uint TVM_GETITEMW = 0x113E;

        public const uint TVGN_ROOT = 0x0000;
        public const uint TVGN_NEXT = 0x0001;
        public const uint TVGN_CHILD = 0x0004;
        public const uint TVGN_CARET = 0x0009;

        public const uint TVIF_TEXT = 0x0001;
        public const uint TVIF_CHILDREN = 0x0040;

        public const uint SB_GETPARTS = 0x0406;
        public const uint SB_GETTEXTLENGTHW = 0x040C;
        public const uint SB_GETTEXTW = 0x040D;

        public const uint PROCESS_QUERY_INFORMATION = 0x0400;
        public const uint PROCESS_VM_OPERATION = 0x0008;
        public const uint PROCESS_VM_READ = 0x0010;
        public const uint PROCESS_VM_WRITE = 0x0020;
        public const uint MEM_COMMIT = 0x1000;
        public const uint MEM_RESERVE = 0x2000;
        public const uint MEM_RELEASE = 0x8000;
        public const uint PAGE_READWRITE = 0x0004;

        public const uint SMTO_ABORTIFHUNG = 0x0002;

        public const string TEMPLATE_DIALOG_CLASS = "#32770";
        public const int TEMPLATE_TREE_ID = 5048;
        public const int BTN_EDIT = 1462;
        public const int BTN_DELETE = 5039;
        public const int BTN_ADD_METHOD = 5084;
        public const int BTN_ADD_GROUP = 5058;
        public const int GROUP_NAME_EDIT_ID = 7476;
        public const int GROUP_DESCRIPTION_EDIT_ID = 8007;

        public const string CONFIG_FILE_NAME = "路径模板设置.json";
        public const int CONFIG_VERSION = 5;

        public const string WORK_MODE_PARAMS = "params";
        public const string WORK_MODE_NATIVE = "native";

        public static readonly string[] WORK_MODES = new string[]
        {
            WORK_MODE_PARAMS,
            WORK_MODE_NATIVE
        };

        public static readonly string[] PROTECTED_TEMPLATE_NAMES = new string[]
        {
            "顺",
            "逆",
            "15-40-0.15(45度)",
            "15－40－0.1",
            "15-40-0.15(90度)"
        };

        public const int MAX_TEXT_CHARS = 512;
        public const int MAX_TREE_ITEMS = 400;
        public const int MAX_TREE_DEPTH = 6;

        // V2 Source: src/jdpaint_samecolor/path_template_consts.py:69-99 (kernel32/user32 bindings)
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(
            uint dwDesiredAccess,
            [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle,
            uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualAllocEx(
            IntPtr hProcess,
            IntPtr lpAddress,
            UIntPtr dwSize,
            uint flAllocationType,
            uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool VirtualFreeEx(
            IntPtr hProcess,
            IntPtr lpAddress,
            UIntPtr dwSize,
            uint dwFreeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ReadProcessMemory(
            IntPtr hProcess,
            IntPtr lpBaseAddress,
            [Out] byte[] lpBuffer,
            UIntPtr nSize,
            out UIntPtr lpNumberOfBytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool WriteProcessMemory(
            IntPtr hProcess,
            IntPtr lpBaseAddress,
            byte[] lpBuffer,
            UIntPtr nSize,
            out UIntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWow64Process(
            IntPtr hProcess,
            [MarshalAs(UnmanagedType.Bool)] out bool wow64Process);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetDlgItem(IntPtr hDlg, int nIDDlgItem);

        // V2 Source: src/jdpaint_samecolor/path_template_consts.py:55-61 (WORK_MODES check)
        public static bool IsValidWorkMode(string mode)
        {
            if (mode == null)
            {
                return false;
            }
            for (int i = 0; i < WORK_MODES.Length; i++)
            {
                if (string.Equals(WORK_MODES[i], mode, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
