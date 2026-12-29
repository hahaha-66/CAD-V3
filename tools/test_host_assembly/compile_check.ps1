$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe not found at $csc"
}

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$tmpDir = Join-Path $env:TEMP ("PureCS_HostSmoke_" + $PID + "_" + [Guid]::NewGuid().ToString("N"))
$shotDir = Join-Path $tmpDir "shots"
$previewExe = Join-Path $tmpDir "PureCS_Preview.exe"
$engineDll = Join-Path $root "build\PureCS.Engine.dll"
$genHashCs = Join-Path $root "build\gen\EmbeddedPluginHash.cs"

if (-not (Test-Path -LiteralPath $engineDll)) {
    throw "Missing build\PureCS.Engine.dll: $engineDll"
}
if (-not (Test-Path -LiteralPath $genHashCs)) {
    throw "Missing build\gen\EmbeddedPluginHash.cs: $genHashCs"
}
if (-not (Test-Path -LiteralPath $shotDir)) {
    New-Item -ItemType Directory -Force -Path $shotDir | Out-Null
}

function Invoke-WinExeCapture {
    param(
        [string]$ExePath,
        [string]$Arguments
    )
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $ExePath
    $psi.Arguments = $Arguments
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $proc = [System.Diagnostics.Process]::Start($psi)
    $stdout = $proc.StandardOutput.ReadToEnd()
    $stderr = $proc.StandardError.ReadToEnd()
    $proc.WaitForExit()
    return [PSCustomObject]@{
        ExitCode = $proc.ExitCode
        StdOut   = $stdout.Trim()
        StdErr   = $stderr.Trim()
    }
}

try {
    $sources = @()
    $sources += Get-ChildItem -LiteralPath (Join-Path $root "src\Contracts") -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -LiteralPath (Join-Path $root "src\Infra\Storage") -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName }
    $sources += (Join-Path $root "src\App\AppStateMachine.cs")
    $sources += (Join-Path $root "src\App\SettingsService.cs")
    $sources += (Join-Path $root "src\App\TaskRegistry.cs")
    $sources += Get-ChildItem -LiteralPath (Join-Path $root "src\Jdpaint") -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -LiteralPath (Join-Path $root "src\Ui") -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -LiteralPath (Join-Path $root "src\Ui\Controls") -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -LiteralPath (Join-Path $root "src\Ui\Jdpaint") -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -LiteralPath (Join-Path $root "src\App\Host") -Filter "*.cs" | Sort-Object FullName | ForEach-Object { $_.FullName }
    $sources += $genHashCs
    $sources = @($sources | Select-Object -Unique)

    Write-Host "=== 1. Compiling $($sources.Count) C# files into PureCS_Preview.exe (/target:winexe /platform:x86 /warn:4 /warnaserror+) ==="
    $compileArgs = @(
        "/nologo",
        "/target:winexe",
        "/platform:x86",
        "/warn:4",
        "/warnaserror+",
        "/optimize+",
        "/codepage:65001",
        "/r:System.dll",
        "/r:System.Drawing.dll",
        "/r:System.Windows.Forms.dll",
        "/r:System.Xml.dll",
        ("/resource:" + $engineDll + ",PureCS.Engine.dll"),
        ("/out:" + $previewExe)
    ) + $sources

    $compileOutput = & $csc @compileArgs 2>&1
    $compileExit = $LASTEXITCODE
    foreach ($line in $compileOutput) {
        Write-Host ([string]$line)
    }
    if ($compileExit -ne 0) {
        throw "csc.exe failed with exit code $compileExit"
    }
    if (@($compileOutput | Where-Object { [string]$_ -match "warning CS\d+" }).Count -gt 0) {
        throw "csc.exe produced warnings"
    }
    $exeInfo = Get-Item -LiteralPath $previewExe
    Write-Host ("COMPILE_OK errors=0 warnings=0 files=$($sources.Count) size=$($exeInfo.Length)")

    Write-Host "=== 2. Running --selfcheck ==="
    $sc = Invoke-WinExeCapture -ExePath $previewExe -Arguments "--selfcheck"
    Write-Host $sc.StdOut
    if ($sc.StdErr.Length -gt 0) { Write-Host ("STDERR: " + $sc.StdErr) }
    Write-Host ("SELFCHECK_EXIT=" + $sc.ExitCode)
    if ($sc.ExitCode -ne 0) {
        throw "--selfcheck failed with exit code $($sc.ExitCode)"
    }

    Write-Host "=== 3. Running --ui-smoke --shot-dir `"$shotDir`" ==="
    $ui = Invoke-WinExeCapture -ExePath $previewExe -Arguments ("--ui-smoke --shot-dir `"" + $shotDir + "`"")
    Write-Host $ui.StdOut
    if ($ui.StdErr.Length -gt 0) { Write-Host ("STDERR: " + $ui.StdErr) }
    Write-Host ("UI_SMOKE_EXIT=" + $ui.ExitCode)
    if ($ui.ExitCode -ne 0) {
        throw "--ui-smoke failed with exit code $($ui.ExitCode)"
    }

    Write-Host "=== 4. Verifying screenshots ==="
    Add-Type -AssemblyName System.Drawing
    $expectedShots = @(
        "home_cad.png",
        "home_jdpaint.png",
        "settings_p5_layout.png",
        "floating_bar.png"
    )
    foreach ($name in $expectedShots) {
        $p = Join-Path $shotDir $name
        if (-not (Test-Path -LiteralPath $p)) {
            throw "Missing expected screenshot: $p"
        }
        $fi = Get-Item -LiteralPath $p
        if ($fi.Length -le 0) {
            throw "Empty screenshot file: $p"
        }
        $bmp = New-Object System.Drawing.Bitmap($p)
        try {
            if ($bmp.Width -le 0 -or $bmp.Height -le 0) {
                throw "Invalid screenshot dimensions ($($bmp.Width)x$($bmp.Height)): $p"
            }
            $firstArgb = $bmp.GetPixel(0, 0).ToArgb()
            $nonBlank = $false
            $stepX = [Math]::Max(1, [int]($bmp.Width / 24))
            $stepY = [Math]::Max(1, [int]($bmp.Height / 24))
            for ($y = 0; $y -lt $bmp.Height -and (-not $nonBlank); $y += $stepY) {
                for ($x = 0; $x -lt $bmp.Width; $x += $stepX) {
                    if ($bmp.GetPixel($x, $y).ToArgb() -ne $firstArgb) {
                        $nonBlank = $true
                        break
                    }
                }
            }
            if (-not $nonBlank) {
                throw "Screenshot appears to be blank solid color: $p"
            }
            Write-Host ("SHOT_OK path={0} size={1}x{2} bytes={3}" -f $fi.Name, $bmp.Width, $bmp.Height, $fi.Length)
        } finally {
            $bmp.Dispose()
        }
    }

    Write-Host "=== 5. Static checks on src\App\Host\*.cs ==="
    $hostFiles = Get-ChildItem -LiteralPath (Join-Path $root "src\App\Host") -Filter "*.cs" | Sort-Object Name
    foreach ($f in $hostFiles) {
        $lines = @(Get-Content -LiteralPath $f.FullName -Encoding UTF8)
        Write-Host ("  {0}: {1} lines" -f $f.Name, $lines.Count)
        if ($lines.Count -gt 1200) {
            throw "$($f.Name) exceeds 1200 lines ($($lines.Count))"
        }
        $raw = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
        $codeOnly = [System.Text.RegularExpressions.Regex]::Replace($raw, "//[^\r\n]*", "")
        if ($codeOnly -match "catch\s*\([^)]*\)\s*\{\s*\}" -or $codeOnly -match "catch\s*\{\s*\}") {
            throw "$($f.Name) contains empty/silent catch block"
        }
        if ($codeOnly -match "HKLM|LocalMachine") {
            throw "$($f.Name) references HKLM/LocalMachine registry"
        }
    }
    Write-Host "STATIC_CHECK_OK"
}
finally {
    if (Test-Path -LiteralPath $tmpDir) {
        Remove-Item -LiteralPath $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "CLEANUP_OK removed $tmpDir"
    }
}
