$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$runner = Join-Path $PSScriptRoot 'GoldenRunner.exe'
$goldenRoot = Join-Path $root 'tests\golden\v2_baseline'
$diffTool = Join-Path $root 'tools\golden_diff.py'

& (Join-Path $PSScriptRoot 'compile.ps1')
if ($LASTEXITCODE -ne 0) {
    throw "compile.ps1 failed with exit code $LASTEXITCODE"
}

$pythonCommand = Get-Command python.exe -ErrorAction SilentlyContinue
if ($null -eq $pythonCommand) {
    $pythonCommand = Get-Command python -ErrorAction SilentlyContinue
}
if ($null -eq $pythonCommand) {
    throw "Python interpreter not found in PATH"
}
$python = $pythonCommand.Source

$cases = @()
$cases += Get-ChildItem -LiteralPath $goldenRoot -Directory |
    Where-Object { $_.Name -eq '666' }
$cases += Get-ChildItem -LiteralPath $goldenRoot -Directory |
    Where-Object { $_.Name -like '*-08-31*' }
$cases += Get-ChildItem -LiteralPath $goldenRoot -Directory |
    Where-Object { $_.Name -like '*-10-05*' }

if ($cases.Count -ne 3) {
    throw "expected 3 golden cases, found $($cases.Count)"
}

$failed = $false
foreach ($case in $cases) {
    $inputPath = Join-Path $case.FullName 'dq_input.json'
    $expectedPath = Join-Path $case.FullName 'dq_output.json'
    $outDir = Join-Path $PSScriptRoot ('out\' + $case.Name)
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
    $actualPath = Join-Path $outDir 'dq_output_cs.json'

    & $runner $inputPath $actualPath
    if ($LASTEXITCODE -ne 0) {
        throw "GoldenRunner failed for $($case.Name) with exit code $LASTEXITCODE"
    }

    Write-Output "=== $($case.Name) ==="
    & $python $diffTool $expectedPath $actualPath --coord-tol 0.0001
    if ($LASTEXITCODE -ne 0) {
        $failed = $true
    }
}

if ($failed) {
    exit 1
}
