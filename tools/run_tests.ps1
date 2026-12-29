[CmdletBinding()]
param(
    [switch]$Fast,
    [switch]$SkipSelfCheck,
    [switch]$Strict,
    [switch]$IncludeV2Compare,
    [switch]$Quiet,
    [string]$Filter,
    [ValidateRange(1, 8)]
    [int]$MaxParallel = 4
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$parent = Split-Path -Parent $root

$passed = 0
$failed = 0
$skipped = 0
$unexpectedSkipped = 0
$results = New-Object System.Collections.Generic.List[string]

$filterPattern = ""
if (-not [string]::IsNullOrEmpty($Filter)) {
    $trimmedFilter = $Filter.Trim()
    if ($trimmedFilter.Length -gt 0) {
        if ($trimmedFilter.Contains("*")) {
            $filterPattern = $trimmedFilter
        } else {
            $filterPattern = "*" + $trimmedFilter + "*"
        }
    }
}

function Test-LabelMatch {
    param([string]$Label)
    if (-not $filterPattern) { return $true }
    return ($Label -like $filterPattern)
}

function Record-Result {
    param(
        [string]$Status,
        [string]$Label,
        [string]$Detail,
        [bool]$Unexpected = $true
    )
    if ($Status -eq "SKIP" -and $Unexpected -and $Strict) {
        $Status = "FAIL"
        $script:unexpectedSkipped++
        if ($Detail) {
            $Detail = "STRICT_SKIP_FAIL: " + $Detail
        } else {
            $Detail = "STRICT_SKIP_FAIL"
        }
    }
    if ($Status -eq "PASS") {
        $script:passed++
        if (-not $Quiet) {
            Write-Host ("[PASS] " + $Label + $(if ($Detail) { " - " + $Detail } else { "" }))
        }
    } elseif ($Status -eq "SKIP") {
        $script:skipped++
        if ($Unexpected) {
            $script:unexpectedSkipped++
        }
        if (-not $Quiet) {
            Write-Host ("[SKIP] " + $Label + $(if ($Detail) { " - " + $Detail } else { "" }))
        }
    } else {
        $script:failed++
        Write-Host ("[FAIL] " + $Label + $(if ($Detail) { " - " + $Detail } else { "" }))
    }
    [void]$results.Add("[" + $Status + "] " + $Label + $(if ($Detail) { " - " + $Detail } else { "" }))
}

function Quote-WinArg {
    param([string]$Value)
    if ($null -eq $Value) { return '""' }
    if ($Value.Length -gt 0 -and $Value -notmatch '[\s"]') {
        return $Value
    }
    return ('"' + $Value.Replace('"', '\"') + '"')
}

function Read-TextSafe {
    param([string]$Path)
    if (-not $Path -or (-not (Test-Path -LiteralPath $Path))) { return "" }
    for ($attempt = 0; $attempt -lt 6; $attempt++) {
        try {
            $fs = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, ([System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete))
            try {
                $sr = New-Object System.IO.StreamReader($fs, [System.Text.Encoding]::UTF8, $true)
                try {
                    return $sr.ReadToEnd()
                } finally {
                    $sr.Close()
                }
            } finally {
                $fs.Close()
            }
        } catch [System.IO.IOException] {
            if ($attempt -eq 5) { return "" }
            Start-Sleep -Milliseconds 100
        }
    }
    return ""
}

function Read-LogTail {
    param(
        [string]$OutPath,
        [string]$ErrPath,
        [int]$MaxLines = 6
    )
    $all = New-Object System.Collections.Generic.List[string]
    foreach ($p in @($OutPath, $ErrPath)) {
        $text = Read-TextSafe -Path $p
        if ($text) {
            foreach ($line in ($text -split "`r?`n")) {
                if ($line.Trim().Length -gt 0) {
                    [void]$all.Add($line.Trim())
                }
            }
        }
    }
    if ($all.Count -eq 0) { return "" }
    $start = [Math]::Max(0, $all.Count - $MaxLines)
    $slice = @()
    for ($i = $start; $i -lt $all.Count; $i++) {
        $slice += $all[$i]
    }
    return ($slice -join " | ")
}

function Complete-Job {
    param($Job)
    $Job.Stopwatch.Stop()
    try {
        [void]$Job.Process.WaitForExit(1000)
    } catch {
        # Already exited
    }
    $sec = [math]::Round($Job.Stopwatch.Elapsed.TotalSeconds, 2)
    $exitCode = -1
    try {
        $exitCode = $Job.Process.ExitCode
    } catch {
        $exitCode = -1
    }

    $outText = Read-TextSafe -Path $Job.OutPath
    $errText = Read-TextSafe -Path $Job.ErrPath

    if ($exitCode -eq 0) {
        Record-Result -Status "PASS" -Label $Job.Label -Detail ($sec.ToString() + "s")
    } elseif ($Job.IsHostAssembly) {
        $joined = $outText + "`n" + $errText
        $compiledOk = $joined.Contains("COMPILE_OK")
        $selfCheckSection = $joined.Contains("Running --selfcheck") -and (-not $joined.Contains("SELFCHECK_EXIT=0"))
        $looksLocked = ($joined -match 'being used by another process|Access to the path|denied|locked|IOException|UnauthorizedAccessException|占用|拒绝访问')
        if ($compiledOk -and $selfCheckSection -and $looksLocked) {
            Record-Result -Status "SKIP" -Label $Job.Label -Detail ("compile OK, --selfcheck blocked by locked DLL (" + $sec + "s)") -Unexpected $true
        } else {
            $tail = Read-LogTail -OutPath $Job.OutPath -ErrPath $Job.ErrPath
            Record-Result -Status "FAIL" -Label $Job.Label -Detail ("exit=" + $exitCode + " (" + $sec + "s) " + $tail)
        }
    } else {
        $tail = Read-LogTail -OutPath $Job.OutPath -ErrPath $Job.ErrPath
        Record-Result -Status "FAIL" -Label $Job.Label -Detail ("exit=" + $exitCode + " (" + $sec + "s) " + $tail)
    }

    foreach ($p in @($Job.OutPath, $Job.ErrPath)) {
        if ($p -and (Test-Path -LiteralPath $p)) {
            Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue
        }
    }
}

if (-not $Quiet) {
    Write-Host ("=== PureCS Unified Offline Test Runner (parallel=" + $MaxParallel + ", strict=" + ([bool]$Strict) + $(if ($filterPattern) { ", filter=" + $Filter } else { "" }) + ") ===")
}
$totalSw = [System.Diagnostics.Stopwatch]::StartNew()

$tmpLogDir = Join-Path $env:TEMP ("PureCS_RunTests_" + $PID + "_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpLogDir | Out-Null

$queue = New-Object System.Collections.Generic.List[PSObject]
$seq = 0

function Enqueue-Task {
    param(
        [string]$Label,
        [string]$FilePath,
        [string[]]$ArgumentList,
        [string]$WorkingDirectory,
        [bool]$IsHostAssembly = $false
    )
    if (-not (Test-LabelMatch -Label $Label)) {
        return
    }
    $script:seq++
    [void]$queue.Add([PSCustomObject]@{
        Id               = $script:seq
        Label            = $Label
        FilePath         = $FilePath
        ArgumentList     = $ArgumentList
        WorkingDirectory = $WorkingDirectory
        IsHostAssembly   = $IsHostAssembly
    })
}

# 1. Discover tools\test_*\compile_check.ps1, test_compile_and_unit.ps1, run_golden.ps1
$testDirs = Get-ChildItem -LiteralPath $toolsDir -Directory | Where-Object { $_.Name -like "test_*" } | Sort-Object Name

foreach ($td in $testDirs) {
    $compileCheck = Join-Path $td.FullName "compile_check.ps1"
    $unitScript = Join-Path $td.FullName "test_compile_and_unit.ps1"
    $goldenScript = Join-Path $td.FullName "run_golden.ps1"

    $hasCompileCheck = Test-Path -LiteralPath $compileCheck
    $hasUnitScript = Test-Path -LiteralPath $unitScript
    $hasGoldenScript = Test-Path -LiteralPath $goldenScript

    if (-not ($hasCompileCheck -or $hasUnitScript -or $hasGoldenScript)) {
        Record-Result -Status "FAIL" `
            -Label ("tools/" + $td.Name) `
            -Detail ("[UNREGISTERED_TEST_DIR] " + $td.Name + ": missing standard offline entry (compile_check.ps1 / test_compile_and_unit.ps1 / run_golden.ps1)")
        continue
    }

    if ($hasCompileCheck) {
        if ($td.Name -eq "test_host_assembly") {
            $hostLabel = "tools/test_host_assembly/compile_check.ps1"
            if ($SkipSelfCheck) {
                if (Test-LabelMatch -Label $hostLabel) {
                    Record-Result -Status "SKIP" -Label $hostLabel -Detail "skipped via -SkipSelfCheck (avoids overwriting %LOCALAPPDATA% engine DLL)" -Unexpected $false
                }
            } else {
                Enqueue-Task -Label $hostLabel `
                    -FilePath "powershell.exe" `
                    -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $compileCheck) `
                    -WorkingDirectory $root `
                    -IsHostAssembly $true
            }
        } else {
            Enqueue-Task -Label ("tools/" + $td.Name + "/compile_check.ps1") `
                -FilePath "powershell.exe" `
                -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $compileCheck) `
                -WorkingDirectory $root
        }
    }

    if ($hasUnitScript) {
        Enqueue-Task -Label ("tools/" + $td.Name + "/test_compile_and_unit.ps1") `
            -FilePath "powershell.exe" `
            -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $unitScript) `
            -WorkingDirectory $root
    }

    if ($hasGoldenScript) {
        $goldenLabel = "tools/" + $td.Name + "/run_golden.ps1"
        if ($Fast) {
            if (Test-LabelMatch -Label $goldenLabel) {
                Record-Result -Status "SKIP" -Label $goldenLabel -Detail "skipped via -Fast" -Unexpected $false
            }
        } else {
            Enqueue-Task -Label $goldenLabel `
                -FilePath "powershell.exe" `
                -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $goldenScript) `
                -WorkingDirectory $root
        }
    }
}

# 2. tools\test_infra_bh.ps1
$infraBh = Join-Path $toolsDir "test_infra_bh.ps1"
if (Test-Path -LiteralPath $infraBh) {
    Enqueue-Task -Label "tools/test_infra_bh.ps1" `
        -FilePath "powershell.exe" `
        -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $infraBh) `
        -WorkingDirectory $root
}

# 3. Optional V2 Python golden compare_v2.py suites (disabled by default in offline mode)
$v2RepoName = [regex]::Unescape('CAD\u63D2\u4EF6_V1.7.16_T3\u4EA4\u63A5\u72EC\u7ACB\u7248')
$explicitV2Root = $env:V2_REPO_ROOT
$hasExplicitV2Root = (-not [string]::IsNullOrEmpty($explicitV2Root)) -and (Test-Path -LiteralPath $explicitV2Root)
$v2Enabled = [bool]$IncludeV2Compare -or $hasExplicitV2Root
$v2RepoRoot = if ($explicitV2Root) { $explicitV2Root } else { Join-Path $parent $v2RepoName }
$v2Python = Join-Path $v2RepoRoot "ACut\python\python.exe"
$compareScripts = @(Get-ChildItem -LiteralPath $toolsDir -Recurse -Filter "compare_v2.py" | Sort-Object FullName)

$compareLabel = "compare_v2.py (" + $compareScripts.Count + " suites)"
if (-not $v2Enabled) {
    if (-not $Quiet) {
        if (-not [string]::IsNullOrEmpty($explicitV2Root)) {
            Write-Host ("V2_COMPARE: disabled (V2_REPO_ROOT not found: " + $explicitV2Root + "; pass -IncludeV2Compare or set a valid V2_REPO_ROOT to enable)")
        } else {
            Write-Host "V2_COMPARE: disabled (offline mode; pass -IncludeV2Compare or set V2_REPO_ROOT to enable)"
        }
    }
} elseif ($Fast) {
    if (Test-LabelMatch -Label $compareLabel) {
        Record-Result -Status "SKIP" -Label $compareLabel -Detail "skipped via -Fast" -Unexpected $false
    }
} elseif (-not (Test-Path -LiteralPath $v2Python)) {
    if (Test-LabelMatch -Label $compareLabel) {
        Record-Result -Status "SKIP" -Label $compareLabel -Detail ("V2 Python not found: " + $v2Python) -Unexpected $true
    }
} else {
    foreach ($cs in $compareScripts) {
        $rel = $cs.FullName.Substring($root.Length + 1).Replace("\", "/")
        Enqueue-Task -Label $rel `
            -FilePath $v2Python `
            -ArgumentList @($cs.FullName) `
            -WorkingDirectory $root
    }
}

if ($filterPattern -and $queue.Count -eq 0 -and $skipped -eq 0 -and $failed -eq 0) {
    if (Test-Path -LiteralPath $tmpLogDir) {
        Remove-Item -LiteralPath $tmpLogDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    $totalSw.Stop()
    Write-Host ("[FAIL] No test tasks matched filter '" + $Filter + "' (pattern='" + $filterPattern + "').")
    Write-Host "=== Test Summary ==="
    Write-Host ("TOTAL=0 PASSED=0 FAILED=0 SKIPPED=0 UNEXPECTED_SKIPPED=0 FILTER=" + $Filter + " ELAPSED=" + [math]::Round($totalSw.Elapsed.TotalSeconds, 2) + "s")
    Write-Host "RUN_TESTS_FAIL"
    exit 1
}

# Execute queued stateless suites with bounded concurrency (default 4)
$prevPyIo = $env:PYTHONIOENCODING
$env:PYTHONIOENCODING = "utf-8"
try {
    $running = New-Object System.Collections.Generic.List[PSObject]
    $nextIndex = 0
    while ($nextIndex -lt $queue.Count -or $running.Count -gt 0) {
        while ($running.Count -lt $MaxParallel -and $nextIndex -lt $queue.Count) {
            $task = $queue[$nextIndex]
            $nextIndex++
            $outPath = Join-Path $tmpLogDir ("job_" + $task.Id + ".out")
            $errPath = Join-Path $tmpLogDir ("job_" + $task.Id + ".err")
            $quotedArgs = ($task.ArgumentList | ForEach-Object { Quote-WinArg $_ }) -join " "
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            try {
                $proc = Start-Process -FilePath $task.FilePath `
                    -ArgumentList $quotedArgs `
                    -WorkingDirectory $task.WorkingDirectory `
                    -NoNewWindow -PassThru `
                    -RedirectStandardOutput $outPath `
                    -RedirectStandardError $errPath
                # Touch Handle immediately so PS 5.1 retains ExitCode after termination
                $null = $proc.Handle
                [void]$running.Add([PSCustomObject]@{
                    Label          = $task.Label
                    Process        = $proc
                    OutPath        = $outPath
                    ErrPath        = $errPath
                    Stopwatch      = $sw
                    IsHostAssembly = $task.IsHostAssembly
                })
            } catch {
                $sw.Stop()
                Record-Result -Status "FAIL" -Label $task.Label -Detail ("start failed: " + $_.Exception.Message)
            }
        }

        if ($running.Count -gt 0) {
            $completed = @()
            foreach ($job in $running) {
                if ($job.Process.HasExited) {
                    $completed += $job
                }
            }
            if ($completed.Count -gt 0) {
                foreach ($job in $completed) {
                    [void]$running.Remove($job)
                    Complete-Job -Job $job
                }
            } else {
                Start-Sleep -Milliseconds 100
            }
        }
    }
}
finally {
    if ($running) {
        foreach ($job in $running) {
            try {
                if (-not $job.Process.HasExited) {
                    $job.Process.Kill()
                }
            } catch {
                # Best-effort cleanup
            }
        }
    }
    $env:PYTHONIOENCODING = $prevPyIo
    if (Test-Path -LiteralPath $tmpLogDir) {
        Remove-Item -LiteralPath $tmpLogDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$totalSw.Stop()
$filterSuffix = if ($filterPattern) { " FILTER=" + $Filter } else { "" }
Write-Host "=== Test Summary ==="
Write-Host ("TOTAL=" + ($passed + $failed + $skipped) + " PASSED=" + $passed + " FAILED=" + $failed + " SKIPPED=" + $skipped + " UNEXPECTED_SKIPPED=" + $unexpectedSkipped + $filterSuffix + " ELAPSED=" + [math]::Round($totalSw.Elapsed.TotalSeconds, 2) + "s")
if ($failed -gt 0 -or ($Strict -and $unexpectedSkipped -gt 0)) {
    Write-Host "RUN_TESTS_FAIL"
    exit 1
}
Write-Host "RUN_TESTS_OK"
exit 0
