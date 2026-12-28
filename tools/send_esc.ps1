[CmdletBinding()]
param(
    [ValidateRange(1, 20)]
    [int]$Count = 3,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

if (-not ("PureCsSendEscWin" -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public class PureCsEscTarget {
    public IntPtr Hwnd;
    public int Pid;
    public string ClassName;
    public string Title;
    public bool IsModalDialog;
}

public static class PureCsSendEscWin {
    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_KEYUP = 0x0101;
    public const uint VK_ESCAPE = 0x1B;

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    public static IntPtr FindCommandLineEdit(IntPtr mainHwnd) {
        if (mainHwnd == IntPtr.Zero) return IntPtr.Zero;
        IntPtr best = IntPtr.Zero;
        int bestScore = -1;
        RECT mainRect;
        int mainMidY = 0;
        if (GetWindowRect(mainHwnd, out mainRect)) {
            mainMidY = mainRect.Top + (mainRect.Bottom - mainRect.Top) / 2;
        }
        EnumChildWindows(mainHwnd, delegate(IntPtr hChild, IntPtr lParam) {
            if (!IsWindowVisible(hChild)) return true;
            StringBuilder clsSb = new StringBuilder(128);
            GetClassNameW(hChild, clsSb, clsSb.Capacity);
            string cls = clsSb.ToString();
            bool isEdit = cls.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                          cls.StartsWith("RichEdit20", StringComparison.OrdinalIgnoreCase);
            if (!isEdit) return true;
            RECT r;
            if (!GetWindowRect(hChild, out r)) return true;
            int w = r.Right - r.Left;
            int h = r.Bottom - r.Top;
            if (w < 80 || h < 12) return true;
            if (mainMidY > 0 && r.Bottom < mainMidY) return true;
            int score = r.Bottom * 10 + w;
            if (score > bestScore) {
                bestScore = score;
                best = hChild;
            }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    public static List<PureCsEscTarget> FindTargets(int[] pids) {
        HashSet<int> pidSet = new HashSet<int>(pids);
        List<PureCsEscTarget> dialogs = new List<PureCsEscTarget>();
        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam) {
            if (!IsWindowVisible(hWnd)) return true;
            uint pidVal = 0;
            GetWindowThreadProcessId(hWnd, out pidVal);
            if (!pidSet.Contains((int)pidVal)) return true;
            StringBuilder clsSb = new StringBuilder(128);
            GetClassNameW(hWnd, clsSb, clsSb.Capacity);
            string cls = clsSb.ToString();
            if (cls == "#32770") {
                StringBuilder titleSb = new StringBuilder(256);
                GetWindowTextW(hWnd, titleSb, titleSb.Capacity);
                PureCsEscTarget t = new PureCsEscTarget();
                t.Hwnd = hWnd;
                t.Pid = (int)pidVal;
                t.ClassName = cls;
                t.Title = titleSb.ToString();
                t.IsModalDialog = true;
                dialogs.Add(t);
            }
            return true;
        }, IntPtr.Zero);
        return dialogs;
    }
}
"@
}

$acadProcs = @(Get-Process -Name "acad" -ErrorAction SilentlyContinue)
if ($acadProcs.Count -eq 0) {
    Write-Host "AutoCAD (acad.exe) is not running."
    exit 0
}

$pids = [int[]]@($acadProcs | ForEach-Object { $_.Id })
$dialogs = @([PureCsSendEscWin]::FindTargets($pids))

$target = $null
if ($dialogs.Count -gt 0) {
    $target = $dialogs[0]
} else {
    $mainProc = $acadProcs | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero } | Select-Object -First 1
    if ($null -ne $mainProc) {
        $target = [PSCustomObject]@{
            Hwnd          = $mainProc.MainWindowHandle
            Pid           = $mainProc.Id
            ClassName     = "(MainWindow)"
            Title         = $mainProc.MainWindowTitle
            IsModalDialog = $false
        }
    }
}

if ($null -eq $target) {
    Write-Host "No visible AutoCAD modal dialog (#32770) or main window found."
    exit 1
}

$cmdEditHwnd = [IntPtr]::Zero
if (-not $target.IsModalDialog) {
    $cmdEditHwnd = [PureCsSendEscWin]::FindCommandLineEdit($target.Hwnd)
}

$kind = if ($target.IsModalDialog) { "modal dialog #32770" } else { "main window" }
if ($DryRun) {
    Write-Host ("[DRYRUN] Would send ESC x" + $Count + " to " + $kind + " hwnd=" + $target.Hwnd + " cmdEdit=" + $cmdEditHwnd + " pid=" + $target.Pid + " title=" + $target.Title)
    exit 0
}

[void][PureCsSendEscWin]::SetForegroundWindow($target.Hwnd)
Start-Sleep -Milliseconds 120

$vk = [IntPtr][int][PureCsSendEscWin]::VK_ESCAPE
for ($i = 1; $i -le $Count; $i++) {
    if ($cmdEditHwnd -ne [IntPtr]::Zero) {
        [void][PureCsSendEscWin]::PostMessage($cmdEditHwnd, [PureCsSendEscWin]::WM_KEYDOWN, $vk, [IntPtr]0x00010001)
        Start-Sleep -Milliseconds 20
        [void][PureCsSendEscWin]::PostMessage($cmdEditHwnd, [PureCsSendEscWin]::WM_KEYUP, $vk, [IntPtr]([int]0xC0010001))
    }
    [void][PureCsSendEscWin]::PostMessage($target.Hwnd, [PureCsSendEscWin]::WM_KEYDOWN, $vk, [IntPtr]0x00010001)
    Start-Sleep -Milliseconds 40
    [void][PureCsSendEscWin]::PostMessage($target.Hwnd, [PureCsSendEscWin]::WM_KEYUP, $vk, [IntPtr]([int]0xC0010001))
    Start-Sleep -Milliseconds 120
}

Write-Host ("SEND_ESC_OK count=" + $Count + " kind=" + $kind + " hwnd=" + $target.Hwnd + " cmdEdit=" + $cmdEditHwnd + " pid=" + $target.Pid)
exit 0
