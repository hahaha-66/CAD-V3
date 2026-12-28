$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe not found at $csc"
}

$root = "C:\Users\HaHa\Desktop\ge\CAD插件_PureCS"
$testDir = Join-Path $root "tools\test_host_assembly"
$shotDir = Join-Path $testDir "shots"
$previewExe = Join-Path $testDir "PureCS_Preview.exe"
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
        Write-Host ("SHOT_OK path={0} bytes={1}" -f $fi.FullName, $fi.Length)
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
    if (Test-Path -LiteralPath $previewExe) {
        Remove-Item -LiteralPath $previewExe -Force -ErrorAction SilentlyContinue
        Write-Host "CLEANUP_OK removed $previewExe"
    }
}
