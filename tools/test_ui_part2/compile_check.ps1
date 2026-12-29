$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$testDir = $PSScriptRoot
$tmpDir = Join-Path $env:TEMP ("purecs_ui_part2_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmpDir | Out-Null

try {
    $dllPath = Join-Path $tmpDir "PureCS.UiPart2.dll"
    $exePath = Join-Path $tmpDir "OffscreenPart2Test.exe"

    $sources = @()
    $sources += Get-ChildItem -Path (Join-Path $root "src\Contracts") -Filter "*.cs" | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -Path (Join-Path $root "src\Infra\Storage") -Filter "*.cs" | ForEach-Object { $_.FullName }
    $sources += (Join-Path $root "src\App\TaskRegistry.cs")
    $sources += (Join-Path $root "src\App\SettingsService.cs")
    $sources += (Join-Path $root "src\App\AppStateMachine.cs")
    $sources += Get-ChildItem -Path (Join-Path $root "src\Ui") -Filter "*.cs" | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -Path (Join-Path $root "src\Ui\Controls") -Filter "*.cs" | ForEach-Object { $_.FullName }

    Write-Host "=== 1. Compiling $($sources.Count) source files with .NET 2.0 csc.exe /warn:4 /warnaserror+ ==="
    $compileArgs = @(
        "/nologo",
        "/target:library",
        "/platform:x86",
        "/warn:4",
        "/warnaserror+",
        "/codepage:65001",
        "/r:System.dll",
        "/r:System.Drawing.dll",
        "/r:System.Windows.Forms.dll",
        "/out:$dllPath"
    ) + $sources

    & $csc $compileArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Library compilation failed with exit code $LASTEXITCODE"
    }
    Write-Host "Library compiled cleanly: 0 errors, 0 warnings."

    Write-Host "=== 2. Compiling & running offscreen part-2 self-test ==="
    & $csc /nologo /target:exe /platform:x86 /warn:4 /warnaserror+ /codepage:65001 /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/r:$dllPath" "/out:$exePath" (Join-Path $testDir "OffscreenPart2Test.cs")
    if ($LASTEXITCODE -ne 0) {
        throw "Offscreen self-test compilation failed with exit code $LASTEXITCODE"
    }

    & $exePath
    if ($LASTEXITCODE -ne 0) {
        throw "Offscreen self-test runtime failed with exit code $LASTEXITCODE"
    }

    Write-Host "=== 3. Static boundary & line-count checks ==="
    $uiFiles = @(Get-ChildItem -Path (Join-Path $root "src\Ui") -Filter "*.cs") + @(Get-ChildItem -Path (Join-Path $root "src\Ui\Controls") -Filter "*.cs")
    $forbidden = @(
        "Autodesk\.AutoCAD",
        "PureCS\.Infra\.Cad",
        "PureCS\.Jdpaint",
        "cad_scheme_store",
        "cad_config_io",
        "工艺方案",
        "JSON\s*导出|JSON\s*导入",
        "悬浮小窗",
        "快速删除对象",
        "清空闭合内图形",
        "subtitle_label|SubTitle|TaskSubtitle"
    )
    $violations = @()
    foreach ($f in $uiFiles) {
        $lines = Get-Content -Path $f.FullName -Encoding UTF8
        Write-Host ("  {0}: {1} lines" -f $f.Name, $lines.Count)
        if ($lines.Count -gt 1200) {
            $violations += "$($f.Name): exceeds 1200 lines ($($lines.Count))"
        }
        $content = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
        foreach ($pat in $forbidden) {
            if ($content -match $pat) {
                $violations += "$($f.Name): matched forbidden pattern '$pat'"
            }
        }
        if ($content -match "[\u2699\u25BE\u25B8\u21BB\u2316\u2713\u26A0]") {
            $violations += "$($f.Name): contains XP-unsafe Unicode icon symbol"
        }
        if ($content -match "catch\s*\([^)]*\)\s*\{\s*\}") {
            $violations += "$($f.Name): contains empty/silent catch block"
        }
        if ($content -match "catch\s*\{\s*\}") {
            $violations += "$($f.Name): contains bare empty catch block"
        }
    }
    if ($violations.Count -gt 0) {
        Write-Host "VIOLATIONS:"
        $violations | ForEach-Object { Write-Host "  $_" }
        throw "Static boundary checks failed"
    }
    Write-Host "Static boundary & line-count checks passed (0 violations)."
}
finally {
    if (Test-Path $tmpDir) {
        Remove-Item -Path $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "Cleaned up temp directory: $tmpDir"
    }
}
