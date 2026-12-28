$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$tmpDir = Join-Path $env:TEMP ("PureCS_LayoutGolden_" + $PID + "_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null
$runner = Join-Path $tmpDir 'LayoutGoldenRunner.exe'
$goldenRoot = Join-Path $root 'tests\golden\v2_baseline'
$diffTool = Join-Path $root 'tools\golden_diff.py'

$failed = $false
try {
    & (Join-Path $PSScriptRoot 'compile.ps1') -OutPath $runner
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

    $caseOrder = @(
        '666',
        '2026-12-4-华俊鹏',
        '众屹26-08-31订单非标亚克力',
        '众屹26-10-05订单非标亚克力',
        '光一美26-11-15订单-定制线型灯',
        '河源黄总-01(1)'
    )

    foreach ($name in $caseOrder) {
        $caseDir = Join-Path $goldenRoot $name
        $inputPath = Join-Path $caseDir 'pb_input.json'
        $expectedPath = Join-Path $caseDir 'pb_output.json'
        $outDir = Join-Path $tmpDir ('out\' + $name)
        New-Item -ItemType Directory -Force -Path $outDir | Out-Null
        $actualPath = Join-Path $outDir 'pb_output_cs.json'

        Write-Output "=== $name ==="
        & $runner $inputPath $actualPath
        if ($LASTEXITCODE -ne 0) {
            throw "LayoutGoldenRunner failed for $name with exit code $LASTEXITCODE"
        }

        Write-Output "--- tol 0.01 ---"
        & $python $diffTool $expectedPath $actualPath --coord-tol 0.01 --max-diffs 20
        if ($LASTEXITCODE -ne 0) {
            $failed = $true
        }
    }
}
finally {
    if (Test-Path -LiteralPath $tmpDir) {
        Remove-Item -LiteralPath $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if ($failed) {
    exit 1
}
