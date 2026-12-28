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

$kind = if ($target.IsModalDialog) { "modal dialog #32770" } else { "main window" }
if ($DryRun) {
    Write-Host ("[DRYRUN] Would send ESC x" + $Count + " to " + $kind + " hwnd=" + $target.Hwnd + " pid=" + $target.Pid + " title=" + $target.Title)
    exit 0
}

[void][PureCsSendEscWin]::SetForegroundWindow($target.Hwnd)
Start-Sleep -Milliseconds 120

$vk = [IntPtr][int][PureCsSendEscWin]::VK_ESCAPE
for ($i = 1; $i -le $Count; $i++) {
    [void][PureCsSendEscWin]::PostMessage($target.Hwnd, [PureCsSendEscWin]::WM_KEYDOWN, $vk, [IntPtr]0x00010001)
    Start-Sleep -Milliseconds 40
    [void][PureCsSendEscWin]::PostMessage($target.Hwnd, [PureCsSendEscWin]::WM_KEYUP, $vk, [IntPtr]([int]0xC0010001))
    Start-Sleep -Milliseconds 120
}

Write-Host ("SEND_ESC_OK count=" + $Count + " kind=" + $kind + " hwnd=" + $target.Hwnd + " pid=" + $target.Pid)
exit 0
