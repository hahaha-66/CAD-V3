[CmdletBinding()]
param(
    [string]$Out = (Join-Path $env:TEMP "cad_shot.png")
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing
if (-not ("PureCsShotWin" -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

public static class PureCsShotWin {
    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
"@
}

$proc = Get-Process -Name "acad" -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero } | Select-Object -First 1
if (-not $proc) {
    Write-Host "acad not running or has no main window"
    exit 1
}

$hwnd = $proc.MainWindowHandle
[void][PureCsShotWin]::SetForegroundWindow($hwnd)
Start-Sleep -Milliseconds 400

$rect = New-Object PureCsShotWin+RECT
if (-not [PureCsShotWin]::GetWindowRect($hwnd, [ref]$rect)) {
    Write-Host ("GetWindowRect failed for hwnd=" + $hwnd)
    exit 1
}

$width = $rect.Right - $rect.Left
$height = $rect.Bottom - $rect.Top
Write-Host ("window rect {0},{1} {2}x{3}" -f $rect.Left, $rect.Top, $width, $height)
if ($width -le 0 -or $height -le 0) {
    Write-Host "bad rect (window may be minimized)"
    exit 1
}

$outDir = Split-Path -Parent $Out
if ($outDir -and (-not (Test-Path -LiteralPath $outDir))) {
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
}

$bmp = New-Object System.Drawing.Bitmap($width, $height)
$g = $null
try {
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $bmp.Size)
    $bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
} finally {
    if ($null -ne $g) { $g.Dispose() }
    $bmp.Dispose()
}

Write-Host ("saved " + $Out)
exit 0
