param(
    [switch]$Regenerate,
    [string]$OutHtml = "",
    [string]$OutJson = ""
)

$ErrorActionPreference = 'Stop'

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $scriptDir)
$datasetPath = Join-Path $scriptDir 'stress_shapes_v1.json'
$tempDir = Join-Path $env:TEMP 'PureCS_LayoutStressBench'
if (-not (Test-Path $tempDir)) {
    New-Item -ItemType Directory -Path $tempDir -Force | Out-Null
}

if ([string]::IsNullOrEmpty($OutJson)) {
    $OutJson = Join-Path $tempDir 'layout_stress_result.json'
}
if ([string]::IsNullOrEmpty($OutHtml)) {
    $OutHtml = Join-Path $tempDir 'layout_stress_report.html'
}

if ($Regenerate -or -not (Test-Path $datasetPath)) {
    Write-Host "[1/4] Generating stress_shapes_v1.json ..."
    & python (Join-Path $scriptDir 'generate_dataset.py')
    if ($LASTEXITCODE -ne 0) {
        throw "generate_dataset.py failed with exit code $LASTEXITCODE"
    }
} else {
    Write-Host "[1/4] Using existing dataset: $datasetPath"
}

$csc = 'C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe'
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$sources = @()
$sources += (Get-ChildItem (Join-Path $root 'src\Contracts') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += (Join-Path $root 'src\Infra\Storage\MiniJson.cs')
$sources += (Get-ChildItem (Join-Path $root 'src\Core\Common') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += (Get-ChildItem (Join-Path $root 'src\Core\Align') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += (Get-ChildItem (Join-Path $root 'src\Core\Layout') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += (Join-Path $scriptDir 'LayoutStressRunner.cs')

$outExe = Join-Path $tempDir 'LayoutStressRunner.exe'
if (Test-Path $outExe) {
    Remove-Item $outExe -Force
}

Write-Host ("[2/4] Compiling {0} C# 2.0 files to {1} ..." -f $sources.Count, $outExe)
$compileArgs = @(
    '/nologo',
    '/target:exe',
    '/platform:x86',
    '/warn:4',
    '/warnaserror+',
    '/codepage:65001',
    "/out:$outExe",
    '/r:System.dll',
    '/r:System.Drawing.dll'
) + $sources

$compileOut = & $csc @compileArgs 2>&1
$compileExit = $LASTEXITCODE
if ($compileOut) {
    $compileOut | ForEach-Object { Write-Host $_ }
}
if ($compileExit -ne 0) {
    throw "csc.exe failed with exit code $compileExit"
}

Write-Host "[3/4] Running 3-strategy layout stress benchmark ..."
$runOut = & $outExe $datasetPath $OutJson 2>&1
$runExit = $LASTEXITCODE
if ($runOut) {
    $runOut | ForEach-Object { Write-Host $_ }
}

Write-Host "[4/4] Rendering HTML report ..."
$repOut = & python (Join-Path $scriptDir 'render_stress_report.py') --dataset $datasetPath --result $OutJson --out $OutHtml 2>&1
$repExit = $LASTEXITCODE
if ($repOut) {
    $repOut | ForEach-Object { Write-Host $_ }
}
if ($repExit -ne 0) {
    throw "render_stress_report.py failed with exit code $repExit"
}

if ($runExit -ne 0) {
    Write-Host ("BENCH_FAIL: runExit={0}" -f $runExit)
    exit $runExit
}

Write-Host ("BENCH_OK: result={0} html={1}" -f $OutJson, $OutHtml)
exit 0
