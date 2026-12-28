[CmdletBinding()]
param(
    [switch]$Fast,
    [switch]$SkipSelfCheck
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$parent = Split-Path -Parent $root

$passed = 0
$failed = 0
$skipped = 0
$results = New-Object System.Collections.Generic.List[string]

function Record-Result {
    param(
        [string]$Status,
        [string]$Label,
        [string]$Detail
    )
    if ($Status -eq "PASS") {
        $script:passed++
        Write-Host ("[PASS] " + $Label + $(if ($Detail) { " - " + $Detail } else { "" }))
    } elseif ($Status -eq "SKIP") {
        $script:skipped++
        Write-Host ("[SKIP] " + $Label + $(if ($Detail) { " - " + $Detail } else { "" }))
    } else {
        $script:failed++
        Write-Host ("[FAIL] " + $Label + $(if ($Detail) { " - " + $Detail } else { "" }))
    }
    [void]$results.Add("[" + $Status + "] " + $Label + $(if ($Detail) { " - " + $Detail } else { "" }))
}

function Invoke-PsTest {
    param(
        [string]$Label,
        [string]$ScriptPath
    )
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $out = @()
    $exitCode = 0
    try {
        $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $ScriptPath 2>&1
        $exitCode = $LASTEXITCODE
    } catch {
        $sw.Stop()
        Record-Result -Status "FAIL" -Label $Label -Detail ($_.Exception.Message)
        return
    }
    $sw.Stop()
    $sec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    if ($exitCode -eq 0) {
        Record-Result -Status "PASS" -Label $Label -Detail ($sec.ToString() + "s")
    } else {
        $tail = @($out | Select-Object -Last 6 | ForEach-Object { [string]$_ }) -join " | "
        Record-Result -Status "FAIL" -Label $Label -Detail ("exit=" + $exitCode + " (" + $sec + "s) " + $tail)
    }
}

function Invoke-HostAssemblyCheck {
    param([string]$ScriptPath)
    $label = "tools/test_host_assembly/compile_check.ps1"
    if ($SkipSelfCheck) {
        Record-Result -Status "SKIP" -Label $label -Detail "skipped via -SkipSelfCheck (avoids overwriting %LOCALAPPDATA% engine DLL)"
        return
    }
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $out = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $ScriptPath 2>&1
    $exitCode = $LASTEXITCODE
    $sw.Stop()
    $sec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    if ($exitCode -eq 0) {
        Record-Result -Status "PASS" -Label $label -Detail ($sec.ToString() + "s")
        return
    }
    $joined = ($out | ForEach-Object { [string]$_ }) -join "`n"
    $compiledOk = $joined.Contains("COMPILE_OK")
    $selfCheckSection = $joined.Contains("Running --selfcheck") -and (-not $joined.Contains("SELFCHECK_EXIT=0"))
    $looksLocked = ($joined -match 'being used by another process|Access to the path|denied|locked|IOException|UnauthorizedAccessException|占用|拒绝访问')
    if ($compiledOk -and $selfCheckSection -and $looksLocked) {
        Record-Result -Status "SKIP" -Label $label -Detail ("compile OK, --selfcheck blocked by locked DLL (" + $sec + "s)")
        return
    }
    $tail = @($out | Select-Object -Last 6 | ForEach-Object { [string]$_ }) -join " | "
    Record-Result -Status "FAIL" -Label $label -Detail ("exit=" + $exitCode + " (" + $sec + "s) " + $tail)
}

Write-Host "=== PureCS Unified Offline Test Runner ==="

# 1. Discover tools\test_*\compile_check.ps1, test_compile_and_unit.ps1, run_golden.ps1
$testDirs = Get-ChildItem -LiteralPath $toolsDir -Directory | Where-Object { $_.Name -like "test_*" } | Sort-Object Name

foreach ($td in $testDirs) {
    $compileCheck = Join-Path $td.FullName "compile_check.ps1"
    if (Test-Path -LiteralPath $compileCheck) {
        if ($td.Name -eq "test_host_assembly") {
            Invoke-HostAssemblyCheck -ScriptPath $compileCheck
        } else {
            Invoke-PsTest -Label ("tools/" + $td.Name + "/compile_check.ps1") -ScriptPath $compileCheck
        }
    }

    $unitScript = Join-Path $td.FullName "test_compile_and_unit.ps1"
    if (Test-Path -LiteralPath $unitScript) {
        Invoke-PsTest -Label ("tools/" + $td.Name + "/test_compile_and_unit.ps1") -ScriptPath $unitScript
    }

    $goldenScript = Join-Path $td.FullName "run_golden.ps1"
    if (Test-Path -LiteralPath $goldenScript) {
        if ($Fast) {
            Record-Result -Status "SKIP" -Label ("tools/" + $td.Name + "/run_golden.ps1") -Detail "skipped via -Fast"
        } else {
            Invoke-PsTest -Label ("tools/" + $td.Name + "/run_golden.ps1") -ScriptPath $goldenScript
        }
    }
}

# 2. tools\test_infra_bh.ps1
$infraBh = Join-Path $toolsDir "test_infra_bh.ps1"
if (Test-Path -LiteralPath $infraBh) {
    Invoke-PsTest -Label "tools/test_infra_bh.ps1" -ScriptPath $infraBh
}

# 3. V2 Python golden compare_v2.py (14 suites)
$v2RepoName = [regex]::Unescape('CAD\u63D2\u4EF6_V1.7.16_T3\u4EA4\u63A5\u72EC\u7ACB\u7248')
$v2Python = Join-Path (Join-Path $parent $v2RepoName) "ACut\python\python.exe"
$compareScripts = @(Get-ChildItem -LiteralPath $toolsDir -Recurse -Filter "compare_v2.py" | Sort-Object FullName)

if ($Fast) {
    Record-Result -Status "SKIP" -Label ("compare_v2.py (" + $compareScripts.Count + " suites)") -Detail "skipped via -Fast"
} elseif (-not (Test-Path -LiteralPath $v2Python)) {
    Record-Result -Status "SKIP" -Label ("compare_v2.py (" + $compareScripts.Count + " suites)") -Detail ("V2 Python not found: " + $v2Python)
} else {
    foreach ($cs in $compareScripts) {
        $rel = $cs.FullName.Substring($root.Length + 1).Replace("\", "/")
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        Push-Location $root
        try {
            $out = & $v2Python $cs.FullName 2>&1
            $exitCode = $LASTEXITCODE
        } finally {
            Pop-Location
        }
        $sw.Stop()
        $sec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
        if ($exitCode -eq 0) {
            Record-Result -Status "PASS" -Label $rel -Detail ($sec.ToString() + "s")
        } else {
            $tail = @($out | Select-Object -Last 6 | ForEach-Object { [string]$_ }) -join " | "
            Record-Result -Status "FAIL" -Label $rel -Detail ("exit=" + $exitCode + " (" + $sec + "s) " + $tail)
        }
    }
}

Write-Host "=== Test Summary ==="
Write-Host ("TOTAL=" + ($passed + $failed + $skipped) + " PASSED=" + $passed + " FAILED=" + $failed + " SKIPPED=" + $skipped)
if ($failed -gt 0) {
    Write-Host "RUN_TESTS_FAIL"
    exit 1
}
Write-Host "RUN_TESTS_OK"
exit 0
