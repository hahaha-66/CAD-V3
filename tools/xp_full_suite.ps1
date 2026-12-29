[CmdletBinding()]
param(
    [switch]$SkipBuild,
    [switch]$NoSnapshot,
    [string]$PackagePath,
    [string]$RealDwgDir,
    [string]$GuestUser,
    [string]$GuestPass,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir

# Resolve environment-driven VMware configuration (never hardcode credentials).
$vmrunPath = $env:XP_VM_VMRUN
if (-not $vmrunPath) {
    $vmrunPath = "C:\Program Files\VMware\VMware Workstation\vmrun.exe"
}
$vmxPath = $env:XP_VM_VMX
if (-not $vmxPath) {
    $vmxPath = "D:\VMs\XP\Windows XP Professional.vmx"
}
$shareDir = $env:XP_VM_SHARE
if (-not $shareDir) {
    $shareDir = "D:\VMs\XP_Share"
}
$snapshotName = $env:XP_VM_SNAPSHOT
if (-not $snapshotName) {
    $snapshotName = "xp_clean_baseline"
}

$effUser = $GuestUser
if (-not $effUser) { $effUser = $env:XP_VM_USER }
$effPass = $GuestPass
if (-not $effPass) { $effPass = $env:XP_VM_PASS }

$pluginLabel = [regex]::Unescape('CAD\u63D2\u4EF6')
$betaLabel = [regex]::Unescape('\u6D4B\u8BD5\u7248')
$lastBuildStatePath = Join-Path $root "build\state\last_test_build.json"

function Resolve-DefaultHostExePath {
    if (Test-Path -LiteralPath $lastBuildStatePath) {
        try {
            $lbRaw = [System.IO.File]::ReadAllText($lastBuildStatePath, [System.Text.Encoding]::UTF8)
            $lbObj = $lbRaw | ConvertFrom-Json
            if ($null -ne $lbObj -and $null -ne $lbObj.PSObject.Properties["host_exe_rel"]) {
                $recRel = ([string]$lbObj.host_exe_rel).Trim()
                if ($recRel.Length -gt 0) {
                    $recFull = Join-Path $root ($recRel.Replace("/", "\"))
                    if (Test-Path -LiteralPath $recFull) {
                        return $recFull
                    }
                }
            }
        }
        catch {
            Write-Host ("[XP WARN] Failed to parse last_test_build.json: " + $_.Exception.Message)
        }
    }
    $distDir = Join-Path $root "dist"
    if (Test-Path -LiteralPath $distDir) {
        $betaFilter = $pluginLabel + "_*_" + $betaLabel + "_*.exe"
        $latestBeta = @(Get-ChildItem -LiteralPath $distDir -Filter $betaFilter | Where-Object { -not $_.PSIsContainer } | Sort-Object LastWriteTimeUtc -Descending)
        if ($latestBeta.Count -gt 0) {
            return $latestBeta[0].FullName
        }
    }
    return (Join-Path $root ("dist\" + $pluginLabel + ".exe"))
}

$effExePath = $PackagePath
if (-not $effExePath) {
    $effExePath = Resolve-DefaultHostExePath
}
$exeName = [System.IO.Path]::GetFileName($effExePath)
$effRealDwgDir = $RealDwgDir
if (-not $effRealDwgDir) {
    $effRealDwgDir = $env:CAD_PLUGIN_REAL_DWG_DIR
}
if (-not $effRealDwgDir) {
    $effRealDwgDir = Join-Path $root "tests\live\fixtures\real_dwg"
}

$driverScript = Join-Path $toolsDir "xp_tests\run_xp_exe_e2e.py"
$receiptScript = Join-Path $toolsDir "xp_receipt.ps1"
$versionFile = Join-Path $root "src\Contracts\Version.cs"
$outHostDir = Join-Path $shareDir "out"
$inHostDir = Join-Path $shareDir "in"

$guestSrc = "C:\xp_src"
$guestApp = "C:\xp_app"
$guestOut = "C:\xp_test_out"
$guestFixtures = "C:\xp_fixtures"
$guestPy = "C:\xp_python\python.exe"
$shotNames = @("cad_home", "jd_home", "jd_toggled", "settings")

function Write-XpLog {
    param([string]$Message)
    $ts = [DateTime]::Now.ToString("HH:mm:ss")
    Write-Host ("[" + $ts + "] [XP] " + $Message)
}

function Get-VersionTriple {
    if (-not (Test-Path -LiteralPath $versionFile)) {
        throw ("Missing version source: " + $versionFile)
    }
    $text = [System.IO.File]::ReadAllText($versionFile, [System.Text.Encoding]::UTF8)
    $mV = [regex]::Match($text, 'const\s+string\s+VERSION\s*=\s*"([^"]+)"')
    $mP = [regex]::Match($text, 'const\s+string\s+PRODUCT_VERSION\s*=\s*"([^"]+)"')
    $mE = [regex]::Match($text, 'const\s+string\s+EXECUTABLE_VERSION\s*=\s*"([^"]+)"')
    if ((-not $mV.Success) -or (-not $mP.Success) -or (-not $mE.Success)) {
        throw "Unable to parse version triple from src\Contracts\Version.cs"
    }
    return @{
        VERSION = $mV.Groups[1].Value
        PRODUCT_VERSION = $mP.Groups[1].Value
        EXECUTABLE_VERSION = $mE.Groups[1].Value
    }
}

function Invoke-VmRun {
    param(
        [string[]]$VmArgs,
        [switch]$WithAuth,
        [switch]$IgnoreExit
    )
    $fullArgs = @("-T", "ws")
    if ($WithAuth) {
        $fullArgs += @("-gu", $effUser, "-gp", $effPass)
    }
    $fullArgs += $VmArgs
    $output = & $vmrunPath @fullArgs 2>&1
    $exitCode = $LASTEXITCODE
    $text = ""
    if ($output) {
        $lines = @()
        foreach ($item in $output) {
            $lines += [string]$item
        }
        $text = ($lines -join "`n")
    }
    if ((-not $IgnoreExit) -and ($exitCode -ne 0)) {
        throw ("vmrun failed (exit " + $exitCode + "): " + $text)
    }
    return @{
        ExitCode = $exitCode
        Output = $text
    }
}

function Test-GuestSnapshotExists {
    param([string]$Name)
    $res = Invoke-VmRun -VmArgs @("listSnapshots", $vmxPath) -IgnoreExit
    if ($res.ExitCode -ne 0) {
        return $false
    }
    foreach ($line in ($res.Output -split "`r?`n")) {
        if ($line.Trim() -eq $Name) {
            return $true
        }
    }
    return $false
}

function Wait-GuestReady {
    param([int]$TimeoutSec = 90)
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSec)
    while ([DateTime]::UtcNow -lt $deadline) {
        $res = Invoke-VmRun -VmArgs @("listProcessesInGuest", $vmxPath) -WithAuth -IgnoreExit
        if ($res.ExitCode -eq 0 -and $res.Output -match "pid=") {
            return $true
        }
        Start-Sleep -Seconds 2
    }
    return $false
}

function Ensure-GuestDir {
    param([string]$GuestDir)
    $res = Invoke-VmRun -VmArgs @("createDirectoryInGuest", $vmxPath, $GuestDir) -WithAuth -IgnoreExit
    if ($res.ExitCode -ne 0 -and ($res.Output.ToLowerInvariant() -notmatch "already exists")) {
        throw ("createDirectoryInGuest failed for " + $GuestDir + ": " + $res.Output)
    }
}

function Test-GuestFileExists {
    param([string]$GuestFile)
    $res = Invoke-VmRun -VmArgs @("fileExistsInGuest", $vmxPath, $GuestFile) -WithAuth -IgnoreExit
    if ($res.ExitCode -ne 0) {
        return $false
    }
    $low = $res.Output.ToLowerInvariant()
    return ($low.Contains("exists") -and (-not $low.Contains("does not exist")))
}

function Remove-GuestFileQuiet {
    param([string]$GuestFile)
    [void](Invoke-VmRun -VmArgs @("deleteFileInGuest", $vmxPath, $GuestFile) -WithAuth -IgnoreExit)
}

function Copy-HostToGuest {
    param([string]$HostFile, [string]$GuestFile)
    [void](Invoke-VmRun -VmArgs @("copyFileFromHostToGuest", $vmxPath, $HostFile, $GuestFile) -WithAuth)
}

function Copy-GuestToHost {
    param([string]$GuestFile, [string]$HostFile)
    [void](Invoke-VmRun -VmArgs @("copyFileFromGuestToHost", $vmxPath, $GuestFile, $HostFile) -WithAuth)
}

function Write-GuestAsciiFile {
    param([string]$GuestFile, [string]$Content)
    if (-not (Test-Path -LiteralPath $inHostDir)) {
        New-Item -ItemType Directory -Force -Path $inHostDir | Out-Null
    }
    $tmp = Join-Path $inHostDir ("xp_tmp_" + [Guid]::NewGuid().ToString("N") + ".txt")
    try {
        [System.IO.File]::WriteAllText($tmp, $Content, [System.Text.Encoding]::ASCII)
        Copy-HostToGuest -HostFile $tmp -GuestFile $GuestFile
    } finally {
        if (Test-Path -LiteralPath $tmp) {
            Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
        }
    }
}

function ConvertTo-AsciiJsonString {
    param([string]$Value)
    if ($null -eq $Value) {
        return "null"
    }
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append('"')
    foreach ($ch in $Value.ToCharArray()) {
        $code = [int][char]$ch
        if ($ch -eq '"') {
            [void]$sb.Append('\"')
        } elseif ($ch -eq '\') {
            [void]$sb.Append('\\')
        } elseif ($code -eq 8) {
            [void]$sb.Append('\b')
        } elseif ($code -eq 12) {
            [void]$sb.Append('\f')
        } elseif ($code -eq 10) {
            [void]$sb.Append('\n')
        } elseif ($code -eq 13) {
            [void]$sb.Append('\r')
        } elseif ($code -eq 9) {
            [void]$sb.Append('\t')
        } elseif ($code -lt 32 -or $code -gt 126) {
            [void]$sb.Append(('\u{0:x4}' -f $code))
        } else {
            [void]$sb.Append($ch)
        }
    }
    [void]$sb.Append('"')
    return $sb.ToString()
}

function ConvertTo-PureAsciiConfigJson {
    param([hashtable]$Data)
    $entries = @()
    foreach ($key in ($Data.Keys | Sort-Object)) {
        $val = $Data[$key]
        $kJson = ConvertTo-AsciiJsonString -Value ([string]$key)
        $vJson = ConvertTo-AsciiJsonString -Value ([string]$val)
        $entries += ("  " + $kJson + ": " + $vJson)
    }
    return ("{`r`n" + ($entries -join ",`r`n") + "`r`n}`r`n")
}

$ver = Get-VersionTriple

if ($DryRun) {
    $errs = New-Object System.Collections.Generic.List[string]
    Write-XpLog ("[DRY-RUN] Version: " + $ver.VERSION + " (product=" + $ver.PRODUCT_VERSION + ", exe=" + $ver.EXECUTABLE_VERSION + ")")
    Write-XpLog ("[DRY-RUN] VMRUN: " + $vmrunPath + " (exists=" + (Test-Path -LiteralPath $vmrunPath) + ")")
    Write-XpLog ("[DRY-RUN] VMX: " + $vmxPath + " (exists=" + (Test-Path -LiteralPath $vmxPath) + ")")
    Write-XpLog ("[DRY-RUN] SHARE: " + $shareDir + " (exists=" + (Test-Path -LiteralPath $shareDir) + ")")
    Write-XpLog ("[DRY-RUN] SNAPSHOT: " + $snapshotName + " (NoSnapshot=" + $NoSnapshot + ")")
    $authState = "missing"
    if ($effUser -and $effPass) { $authState = "configured" }
    Write-XpLog ("[DRY-RUN] GuestAuth: " + $authState)

    if (-not (Test-Path -LiteralPath $driverScript)) {
        [void]$errs.Add("Missing driver script: " + $driverScript)
    } else {
        Write-XpLog ("[DRY-RUN] Driver OK: " + $driverScript)
    }
    if (-not (Test-Path -LiteralPath $receiptScript)) {
        [void]$errs.Add("Missing receipt script: " + $receiptScript)
    } else {
        Write-XpLog ("[DRY-RUN] Receipt OK: " + $receiptScript)
    }
    if (-not (Test-Path -LiteralPath $effExePath)) {
        if ($SkipBuild) {
            [void]$errs.Add("Missing EXE with -SkipBuild: " + $effExePath)
        } else {
            Write-XpLog ("[DRY-RUN WARN] EXE not built yet: " + $effExePath)
        }
    } else {
        $exeInfo = Get-Item -LiteralPath $effExePath
        Write-XpLog ("[DRY-RUN] EXE OK: " + $effExePath + " (" + $exeInfo.Length + " bytes)")
    }
    if (Test-Path -LiteralPath $effRealDwgDir) {
        $dwgs = @(Get-ChildItem -LiteralPath $effRealDwgDir -Filter "*.dwg" -ErrorAction SilentlyContinue)
        Write-XpLog ("[DRY-RUN] RealDwgDir OK: " + $effRealDwgDir + " (dwg_count=" + $dwgs.Count + ")")
    } else {
        Write-XpLog ("[DRY-RUN WARN] RealDwgDir not found locally (pass -RealDwgDir or set CAD_PLUGIN_REAL_DWG_DIR): " + $effRealDwgDir)
    }

    if ($errs.Count -gt 0) {
        foreach ($e in $errs) {
            Write-XpLog ("[DRY-RUN FAIL] " + $e)
        }
        exit 1
    }
    Write-Host "XP_FULL_SUITE_DRY_RUN_OK"
    exit 0
}

# Non-dry-run prerequisite checks
if ((-not $effUser) -or (-not $effPass)) {
    throw "XP_SUITE_FAIL: Guest credentials required. Set XP_VM_USER/XP_VM_PASS or pass -GuestUser/-GuestPass."
}
if (-not (Test-Path -LiteralPath $vmrunPath)) {
    throw ("XP_SUITE_FAIL: vmrun.exe not found: " + $vmrunPath)
}
if (-not (Test-Path -LiteralPath $vmxPath)) {
    throw ("XP_SUITE_FAIL: VMX file not found: " + $vmxPath)
}
if (-not (Test-Path -LiteralPath $driverScript)) {
    throw ("XP_SUITE_FAIL: Driver script not found: " + $driverScript)
}
if (-not (Test-Path -LiteralPath $receiptScript)) {
    throw ("XP_SUITE_FAIL: Receipt script not found: " + $receiptScript)
}

if ((-not $SkipBuild) -and (-not $PackagePath)) {
    Write-XpLog "Running build.ps1 to produce latest dist executable..."
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "build.ps1")
    if ($LASTEXITCODE -ne 0) {
        throw ("XP_SUITE_FAIL: build.ps1 failed (exit " + $LASTEXITCODE + ")")
    }
    $effExePath = Resolve-DefaultHostExePath
    $exeName = [System.IO.Path]::GetFileName($effExePath)
}

if (-not (Test-Path -LiteralPath $effExePath)) {
    throw ("XP_SUITE_FAIL: Executable not found: " + $effExePath)
}
if (-not (Test-Path -LiteralPath $effRealDwgDir)) {
    throw ("XP_SUITE_FAIL: RealDwgDir not found: " + $effRealDwgDir)
}
$dwgFiles = @(Get-ChildItem -LiteralPath $effRealDwgDir -Filter "*.dwg" | Sort-Object Name)
if ($dwgFiles.Count -eq 0) {
    throw ("XP_SUITE_FAIL: No .dwg fixtures found in " + $effRealDwgDir)
}

if (-not (Test-Path -LiteralPath $outHostDir)) {
    New-Item -ItemType Directory -Force -Path $outHostDir | Out-Null
}
if (-not (Test-Path -LiteralPath $inHostDir)) {
    New-Item -ItemType Directory -Force -Path $inHostDir | Out-Null
}

$revertAfter = $false
if (-not $NoSnapshot) {
    if (-not (Test-GuestSnapshotExists -Name $snapshotName)) {
        throw ("XP_SUITE_FAIL: Snapshot '" + $snapshotName + "' not found. Create it or pass -NoSnapshot.")
    }
    Write-XpLog ("Reverting VM to baseline snapshot: " + $snapshotName)
    [void](Invoke-VmRun -VmArgs @("revertToSnapshot", $vmxPath, $snapshotName))
    $revertAfter = $true
}

$listRes = Invoke-VmRun -VmArgs @("list") -IgnoreExit
$vmRunning = $false
if ($listRes.ExitCode -eq 0 -and $listRes.Output) {
    $vmxNorm = $vmxPath.Replace("/", "\").Trim().ToLowerInvariant()
    foreach ($vmLine in ($listRes.Output -split "`r?`n")) {
        if ($vmLine.Replace("/", "\").Trim().ToLowerInvariant() -eq $vmxNorm) {
            $vmRunning = $true
            break
        }
    }
}
if (-not $vmRunning) {
    Write-XpLog ("VM is not running; starting VM GUI: " + $vmxPath)
    Start-Process -FilePath $vmrunPath -ArgumentList @("-T", "ws", "start", ('"' + $vmxPath + '"'), "gui") -WindowStyle Hidden
    Start-Sleep -Seconds 3
} else {
    Start-Process -FilePath $vmrunPath -ArgumentList @("-T", "ws", "unpause", ('"' + $vmxPath + '"')) -WindowStyle Hidden
    Start-Sleep -Seconds 1
}

if (-not (Wait-GuestReady -TimeoutSec 90)) {
    throw "XP_SUITE_FAIL: XP Guest did not become ready within 90 seconds."
}

$originalErr = $null
$passedCount = 0
$totalCount = 0
$capturedShots = @()

try {
    Ensure-GuestDir -GuestDir $guestSrc
    Ensure-GuestDir -GuestDir $guestApp
    Ensure-GuestDir -GuestDir $guestOut
    Ensure-GuestDir -GuestDir $guestFixtures

    $exeName = [System.IO.Path]::GetFileName($effExePath)
    $guestStageExe = $guestApp + "\CAD_plugin_stage.exe"
    $guestExe = $guestApp + "\" + $exeName
    $guestDriver = $guestSrc + "\run_xp_exe_e2e.py"
    $guestConfig = $guestSrc + "\e2e_args.json"
    $guestBat = $guestSrc + "\run_xp_exe_e2e.bat"

    # Upload to an ASCII-only staging path to avoid vmrun non-ASCII path issues;
    # Python inside Guest copies it via Unicode API to the real Chinese filename CAD插件.exe.
    Write-XpLog ("Uploading EXE to guest stage: " + $effExePath + " -> " + $guestStageExe)
    Copy-HostToGuest -HostFile $effExePath -GuestFile $guestStageExe

    Write-XpLog ("Uploading driver script: " + $driverScript + " -> " + $guestDriver)
    Copy-HostToGuest -HostFile $driverScript -GuestFile $guestDriver

    # Use ASCII-safe filenames inside XP Guest to avoid codepage issues.
    $idx = 0
    $firstGuestDwg = ""
    foreach ($dwg in $dwgFiles) {
        $idx += 1
        $guestDwgName = ("fixture_{0:D2}.dwg" -f $idx)
        $guestDwgPath = $guestFixtures + "\" + $guestDwgName
        if (-not $firstGuestDwg) { $firstGuestDwg = $guestDwgPath }
        Write-XpLog ("Uploading fixture: " + $dwg.Name + " -> " + $guestDwgName)
        Copy-HostToGuest -HostFile $dwg.FullName -GuestFile $guestDwgPath
    }

    foreach ($suf in @(".done", ".log", ".run.log", ".exit")) {
        Remove-GuestFileQuiet -GuestFile ($guestOut + "\xp_exe_e2e" + $suf)
    }
    foreach ($sn in $shotNames) {
        Remove-GuestFileQuiet -GuestFile ($guestOut + "\shot_" + $sn + ".ready")
        Remove-GuestFileQuiet -GuestFile ($guestOut + "\shot_" + $sn + ".ack")
    }

    # Write pure-ASCII (\uXXXX-escaped UTF-8 JSON) config so Chinese EXE path survives any codepage.
    $e2eConfig = @{
        stage_exe = $guestStageExe
        app_exe = $guestExe
        fixtures_dir = $guestFixtures
        out_dir = $guestOut
        shots_dir = $guestOut
        dwg_path = $firstGuestDwg
        expected_version = $ver.VERSION
        expected_product_version = $ver.PRODUCT_VERSION
    }
    $configJson = ConvertTo-PureAsciiConfigJson -Data $e2eConfig
    Write-GuestAsciiFile -GuestFile $guestConfig -Content $configJson

    $batLines = @(
        "@echo off",
        ("cd /d " + $guestSrc),
        ('"' + $guestPy + '" -B "' + $guestDriver + '" --config "' + $guestConfig + '" > "' + $guestOut + '\xp_exe_e2e.run.log" 2>&1'),
        ('echo %ERRORLEVEL% > "' + $guestOut + '\xp_exe_e2e.exit"')
    )
    Write-GuestAsciiFile -GuestFile $guestBat -Content (($batLines -join "`r`n") + "`r`n")

    Write-XpLog "Launching guest driver run_xp_exe_e2e.py (timeout=600s)..."
    [void](Invoke-VmRun -VmArgs @(
        "runProgramInGuest", $vmxPath, "-activeWindow", "-interactive", "-noWait",
        "C:\WINDOWS\system32\cmd.exe", ("/c " + $guestBat)
    ) -WithAuth)

    $guestDone = $guestOut + "\xp_exe_e2e.done"
    $guestExit = $guestOut + "\xp_exe_e2e.exit"
    $capturedMap = @{}
    $doneSeen = $false
    $earlyExit = $false
    $deadline = [DateTime]::UtcNow.AddSeconds(600)

    while ([DateTime]::UtcNow -lt $deadline) {
        foreach ($sn in $shotNames) {
            if ($capturedMap.ContainsKey($sn)) { continue }
            $readyFile = $guestOut + "\shot_" + $sn + ".ready"
            if (Test-GuestFileExists -GuestFile $readyFile) {
                $hostPng = Join-Path $outHostDir ("xp_exe_" + $sn + ".png")
                Write-XpLog ("Capturing screenshot: " + $sn + " -> " + $hostPng)
                [void](Invoke-VmRun -VmArgs @("captureScreen", $vmxPath, $hostPng) -WithAuth)
                if ((-not (Test-Path -LiteralPath $hostPng)) -or ((Get-Item -LiteralPath $hostPng).Length -le 1024)) {
                    throw ("Screenshot missing or too small: " + $hostPng)
                }
                Write-GuestAsciiFile -GuestFile ($guestOut + "\shot_" + $sn + ".ack") -Content "ACK`r`n"
                $capturedMap[$sn] = $hostPng
            }
        }
        if (Test-GuestFileExists -GuestFile $guestDone) {
            $doneSeen = $true
            break
        }
        if (Test-GuestFileExists -GuestFile $guestExit) {
            if (Test-GuestFileExists -GuestFile $guestDone) {
                $doneSeen = $true
            } else {
                $earlyExit = $true
            }
            break
        }
        Start-Sleep -Milliseconds 800
    }

    $hostRunLog = Join-Path $outHostDir "xp_exe_e2e.run.log"
    if (Test-GuestFileExists -GuestFile ($guestOut + "\xp_exe_e2e.run.log")) {
        Copy-GuestToHost -GuestFile ($guestOut + "\xp_exe_e2e.run.log") -HostFile $hostRunLog
    }

    if (-not $doneSeen) {
        if ($earlyExit) {
            throw "XP_SUITE_FAIL: run_xp_exe_e2e.py exited early without xp_exe_e2e.done"
        }
        throw "XP_SUITE_FAIL: Timed out waiting for xp_exe_e2e.done"
    }

    $hostDone = Join-Path $outHostDir "xp_exe_e2e.done"
    $hostLog = Join-Path $outHostDir "xp_exe_e2e.log"
    Copy-GuestToHost -GuestFile $guestDone -HostFile $hostDone
    Copy-GuestToHost -GuestFile ($guestOut + "\xp_exe_e2e.log") -HostFile $hostLog

    $doneText = [System.IO.File]::ReadAllText($hostDone, [System.Text.Encoding]::UTF8).Trim()
    $logText = [System.IO.File]::ReadAllText($hostLog, [System.Text.Encoding]::UTF8)
    Write-Host $logText

    $mDone = [regex]::Match($doneText, '^DONE\s+(\d+)/(\d+)$')
    if (-not $mDone.Success) {
        throw ("XP_SUITE_FAIL: Invalid xp_exe_e2e.done content: " + $doneText)
    }
    $passedCount = [int]$mDone.Groups[1].Value
    $totalCount = [int]$mDone.Groups[2].Value
    if (($totalCount -lt 18) -or ($passedCount -ne $totalCount)) {
        throw ("XP_SUITE_FAIL: Suite failed or fewer than 18 cases: " + $doneText)
    }
    if ($logText.Contains("[FAIL]") -or (-not $logText.Contains("SUMMARY"))) {
        throw "XP_SUITE_FAIL: xp_exe_e2e.log contains [FAIL] or is missing SUMMARY"
    }

    foreach ($sn in $shotNames) {
        $pngPath = Join-Path $outHostDir ("xp_exe_" + $sn + ".png")
        if ((-not (Test-Path -LiteralPath $pngPath)) -or ((Get-Item -LiteralPath $pngPath).Length -le 1024)) {
            throw ("XP_SUITE_FAIL: Missing or invalid screenshot: " + $pngPath)
        }
        $capturedShots += $pngPath
    }

    Write-XpLog ("ALL PASSED: " + $passedCount + "/" + $totalCount + " + 4 screenshots")
} catch {
    $originalErr = $_
    Write-XpLog ("ERROR: " + $_.Exception.Message)
} finally {
    if ($revertAfter) {
        try {
            Write-XpLog ("Reverting VM back to clean baseline snapshot: " + $snapshotName)
            [void](Invoke-VmRun -VmArgs @("revertToSnapshot", $vmxPath, $snapshotName))
        } catch {
            Write-XpLog ("Snapshot restore failed: " + $_.Exception.Message)
            if ($null -eq $originalErr) {
                $originalErr = $_
            }
        }
    }
}

if ($null -ne $originalErr) {
    throw $originalErr
}

$notes = "xp_full_suite.ps1 " + $passedCount + "/" + $totalCount + " (snapshot=" + $snapshotName + ")"
& $receiptScript -Write -ExeE2ECases $totalCount -ScreenshotPaths $capturedShots -Notes $notes
if ($LASTEXITCODE -ne 0) {
    throw ("XP_SUITE_FAIL: xp_receipt.ps1 -Write failed (exit " + $LASTEXITCODE + ")")
}

Write-Host ("XP_FULL_SUITE_OK: " + $passedCount + "/" + $totalCount)
exit 0
