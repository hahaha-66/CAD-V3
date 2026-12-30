param(
    [switch]$PrintRaw
)

$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$testDir = $PSScriptRoot
$baselinePath = Join-Path $testDir "ui_layout_baseline.tsv"
$tmpDir = Join-Path $env:TEMP ("purecs_ui_matrix_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmpDir | Out-Null

try {
    $dllPath = Join-Path $tmpDir "PureCS.UiMatrix.dll"
    $exePath = Join-Path $tmpDir "UiMatrixAuditTest.exe"

    $sources = @()
    $sources += Get-ChildItem -Path (Join-Path $root "src\Contracts") -Filter "*.cs" | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -Path (Join-Path $root "src\Infra\Storage") -Filter "*.cs" | ForEach-Object { $_.FullName }
    $sources += (Join-Path $root "src\App\TaskRegistry.cs")
    $sources += (Join-Path $root "src\App\SettingsService.cs")
    $sources += (Join-Path $root "src\App\AppStateMachine.cs")

    $jdpaintPatterns = @(
        "JdpaintParameters.cs",
        "JdpaintPathDiscovery*.cs",
        "JdpaintWaitOps.cs",
        "ToolLibrary.cs",
        "SchemeStore.cs",
        "MethodLibrary*.cs",
        "Win32Defs.cs",
        "Win32Input*.cs",
        "Accessibility.cs",
        "HotkeyManager.cs",
        "StartpointClick*.cs",
        "PathTemplate*.cs",
        "ToolpathWizard*.cs"
    )
    foreach ($pat in $jdpaintPatterns) {
        $sources += Get-ChildItem -Path (Join-Path $root "src\Jdpaint") -Filter $pat | ForEach-Object { $_.FullName }
    }
    $sources = $sources | Select-Object -Unique

    $sources += Get-ChildItem -Path (Join-Path $root "src\Ui") -Filter "*.cs" | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -Path (Join-Path $root "src\Ui\Controls") -Filter "*.cs" | ForEach-Object { $_.FullName }
    $sources += Get-ChildItem -Path (Join-Path $root "src\Ui\Jdpaint") -Filter "*.cs" | ForEach-Object { $_.FullName }

    Write-Host "=== 1. Compiling $($sources.Count) source files with .NET 2.0 csc.exe /platform:x86 /warn:4 /warnaserror+ ==="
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

    Write-Host "=== 2. Compiling & running UI matrix audit ==="
    & $csc /nologo /target:exe /platform:x86 /warn:4 /warnaserror+ /codepage:65001 /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll "/r:$dllPath" "/out:$exePath" (Join-Path $testDir "UiMatrixAuditTest.cs")
    if ($LASTEXITCODE -ne 0) {
        throw "UiMatrixAuditTest compilation failed with exit code $LASTEXITCODE"
    }

    $runArgs = @()
    if (Test-Path -LiteralPath $baselinePath) {
        $runArgs += "--baseline"
        $runArgs += $baselinePath
    }
    if ($PrintRaw) {
        $runArgs += "--print-raw"
    }

    & $exePath $runArgs
    if ($LASTEXITCODE -ne 0) {
        throw "UiMatrixAuditTest runtime failed with exit code $LASTEXITCODE"
    }
}
finally {
    if (Test-Path $tmpDir) {
        Remove-Item -Path $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "Cleaned up temp directory: $tmpDir"
    }
}
