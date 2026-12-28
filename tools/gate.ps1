[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$Command,

    [switch]$Fast,
    [switch]$SkipSelfCheck,
    [switch]$SkipCopyFreshness,

    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ExtraArgs
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir

function Show-Usage {
    Write-Host "Usage: tools\gate.ps1 <fast|verify|release> [options]"
    Write-Host "  fast     Pre-commit gate: staged static_check + arch_rules + parity_gate"
    Write-Host "           Options: -SkipCopyFreshness"
    Write-Host "  verify   Full offline gate: static_check + arch_rules + parity_gate + run_tests"
    Write-Host "           Options: -Fast -SkipSelfCheck -SkipCopyFreshness"
    Write-Host "  release  Preflight gate (static_check + arch_rules + parity_gate) then tools\release.ps1 -GatesAlreadyPassed"
    Write-Host "           Options: -SkipCopyFreshness [extra args forwarded to tools\release.ps1]"
}

$stageTimings = New-Object System.Collections.Generic.List[string]

function Invoke-Stage {
    param(
        [string]$Label,
        [string]$ScriptPath,
        [string[]]$Arguments
    )
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    Write-Host (">>> [" + $Label + "] " + $ScriptPath + $(if ($Arguments -and $Arguments.Count -gt 0) { " " + ($Arguments -join " ") } else { "" }))
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $ScriptPath @Arguments
    $rc = $LASTEXITCODE
    $sw.Stop()
    $elapsedSec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    [void]$stageTimings.Add($Label + "=" + $elapsedSec.ToString("F2") + "s")
    if ($rc -ne 0) {
        $totalSw.Stop()
        $totalSec = [math]::Round($totalSw.Elapsed.TotalSeconds, 2)
        Write-Host ("[GATE " + $cmdLower + "] FAIL at " + $Label + " (exit=" + $rc + ", stage=" + $elapsedSec.ToString("F2") + "s, total=" + $totalSec.ToString("F2") + "s | " + ($stageTimings -join ", ") + ")")
        exit $rc
    }
    Write-Host ("[GATE] " + $Label + " OK (" + $elapsedSec.ToString("F2") + "s)")
}

function Write-GateSummary {
    param([string]$Mode)
    $totalSw.Stop()
    $totalSec = [math]::Round($totalSw.Elapsed.TotalSeconds, 2)
    Write-Host ("[GATE " + $Mode + "] ALL OK (total=" + $totalSec.ToString("F2") + "s | " + ($stageTimings -join ", ") + ")")
}

if (-not $Command) {
    Show-Usage
    exit 2
}

$cmdLower = $Command.Trim().ToLowerInvariant()
$staticScript = Join-Path $toolsDir "static_check.ps1"
$archScript = Join-Path $toolsDir "arch_rules.ps1"
$parityScript = Join-Path $toolsDir "parity_gate.ps1"
$testsScript = Join-Path $toolsDir "run_tests.ps1"
$releaseScript = Join-Path $toolsDir "release.ps1"

$totalSw = [System.Diagnostics.Stopwatch]::StartNew()

switch ($cmdLower) {
    "fast" {
        if ($ExtraArgs -and $ExtraArgs.Count -gt 0) {
            Write-Host ("[GATE WARN] Ignoring extra args for fast mode: " + ($ExtraArgs -join " "))
        }
        $gitDir = Join-Path $root ".git"
        if (Test-Path -LiteralPath $gitDir) {
            $stagedList = @(& git -C $root -c core.quotepath=false diff --cached --name-only --diff-filter=ACMR 2>&1)
            if ($LASTEXITCODE -eq 0) {
                $stagedCount = @($stagedList | Where-Object { ([string]$_).Trim().Length -gt 0 }).Count
                if ($stagedCount -gt 25) {
                    Write-Host ("[GATE WARN] Staged file count is " + $stagedCount + " (>25). Consider splitting commits.")
                }
            } else {
                Write-Host ("[GATE WARN] Unable to query staged file count: " + ($stagedList -join " "))
            }
        }
        $sArgs = @("-Staged", "-DiffGuard")
        if ($SkipCopyFreshness) { $sArgs += "-SkipCopyFreshness" }
        Invoke-Stage -Label "static_check" -ScriptPath $staticScript -Arguments $sArgs
        Invoke-Stage -Label "arch_rules" -ScriptPath $archScript -Arguments @("-Staged")
        Invoke-Stage -Label "parity_gate" -ScriptPath $parityScript -Arguments @()
        Write-GateSummary -Mode "fast"
        exit 0
    }
    "verify" {
        if ($ExtraArgs -and $ExtraArgs.Count -gt 0) {
            Write-Host ("[GATE WARN] Ignoring extra args for verify mode: " + ($ExtraArgs -join " "))
        }
        $sArgs = @("-DiffGuard")
        if ($SkipCopyFreshness) { $sArgs += "-SkipCopyFreshness" }
        Invoke-Stage -Label "static_check" -ScriptPath $staticScript -Arguments $sArgs
        Invoke-Stage -Label "arch_rules" -ScriptPath $archScript -Arguments @()
        Invoke-Stage -Label "parity_gate" -ScriptPath $parityScript -Arguments @()
        $tArgs = @("-Strict")
        if ($Fast) { $tArgs += "-Fast" }
        if ($SkipSelfCheck) { $tArgs += "-SkipSelfCheck" }
        Invoke-Stage -Label "run_tests" -ScriptPath $testsScript -Arguments $tArgs
        Write-GateSummary -Mode "verify"
        exit 0
    }
    "release" {
        $sArgs = @("-DiffGuard")
        if ($SkipCopyFreshness) { $sArgs += "-SkipCopyFreshness" }
        Invoke-Stage -Label "static_check" -ScriptPath $staticScript -Arguments $sArgs
        Invoke-Stage -Label "arch_rules" -ScriptPath $archScript -Arguments @()
        Invoke-Stage -Label "parity_gate" -ScriptPath $parityScript -Arguments @()
        $rArgs = @()
        $hasGatesFlag = $false
        if ($ExtraArgs) {
            foreach ($ea in $ExtraArgs) {
                $rArgs += $ea
                if ([string]$ea -ieq "-GatesAlreadyPassed") {
                    $hasGatesFlag = $true
                }
            }
        }
        if (-not $hasGatesFlag) {
            $rArgs += "-GatesAlreadyPassed"
        }
        Invoke-Stage -Label "release" -ScriptPath $releaseScript -Arguments $rArgs
        Write-GateSummary -Mode "release"
        exit 0
    }
    default {
        Write-Host ("Unknown subcommand: " + $Command)
        Show-Usage
        exit 2
    }
}
