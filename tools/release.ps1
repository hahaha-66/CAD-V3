[CmdletBinding()]
param(
    [switch]$Promote,
    [switch]$Release,
    [switch]$Archive,
    [switch]$GitTag,
    [switch]$DryRun,
    [string]$WaiveXp,
    [switch]$NoGithub,
    [switch]$NoGitee,
    [switch]$NoPush,
    [switch]$GatesAlreadyPassed
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$releaseOutDir = Join-Path $root "releases"
if (-not (Test-Path -LiteralPath $releaseOutDir)) {
    New-Item -ItemType Directory -Force -Path $releaseOutDir | Out-Null
}

$releaseMetaWhitelist = @(
    "release_history.json",
    "package_info.json",
    "README.md",
    "START_HERE_FOR_AI.md",
    "AI_HANDOFF.md",
    "VERSION_SUMMARY.md",
    "CHANGELOG.md",
    "AGENTS.md"
)

function Get-FileSha256Upper {
    param([string]$Path)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $fs = [System.IO.File]::OpenRead($Path)
    try {
        $bytes = $sha.ComputeHash($fs)
    } finally {
        $fs.Close()
        $sha.Clear()
    }
    return ([System.BitConverter]::ToString($bytes).Replace("-", "").ToUpperInvariant())
}

function Get-FileMd5Lower {
    param([string]$Path)
    $md5 = [System.Security.Cryptography.MD5]::Create()
    $fs = [System.IO.File]::OpenRead($Path)
    try {
        $bytes = $md5.ComputeHash($fs)
    } finally {
        $fs.Close()
        $md5.Clear()
    }
    return ([System.BitConverter]::ToString($bytes).Replace("-", "").ToLowerInvariant())
}

function Get-SourceSha256Lower {
    $srcDir = Join-Path $root "src"
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $ms = New-Object System.IO.MemoryStream
    try {
        $files = Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs" | Sort-Object FullName
        foreach ($f in $files) {
            $rel = $f.FullName.Substring($root.Length + 1).Replace("\", "/")
            $hdr = [System.Text.Encoding]::UTF8.GetBytes($rel + "`n")
            $ms.Write($hdr, 0, $hdr.Length)
            $bytes = [System.IO.File]::ReadAllBytes($f.FullName)
            $ms.Write($bytes, 0, $bytes.Length)
            $ms.WriteByte(10)
        }
        $ms.Position = 0
        return ([System.BitConverter]::ToString($sha.ComputeHash($ms)).Replace("-", "").ToLowerInvariant())
    } finally {
        $ms.Dispose()
        $sha.Clear()
    }
}

function Write-Utf8Atomic {
    param([string]$Path, [string]$Content)
    $parentDir = Split-Path -Parent $Path
    if ($parentDir -and (-not (Test-Path -LiteralPath $parentDir))) {
        New-Item -ItemType Directory -Force -Path $parentDir | Out-Null
    }
    $tmp = $Path + ".tmp." + [Guid]::NewGuid().ToString("N")
    try {
        [System.IO.File]::WriteAllText($tmp, $Content, (New-Object System.Text.UTF8Encoding($false)))
        if (Test-Path -LiteralPath $Path) {
            [System.IO.File]::Replace($tmp, $Path, [System.Management.Automation.Language.NullString]::Value)
        } else {
            Move-Item -LiteralPath $tmp -Destination $Path -Force
        }
    } catch {
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
        throw
    }
}

function Set-JsonProp {
    param(
        [PSObject]$Obj,
        [string]$Name,
        $Value
    )
    if ($null -ne $Obj.PSObject.Properties[$Name]) {
        $Obj.$Name = $Value
    } else {
        Add-Member -InputObject $Obj -MemberType NoteProperty -Name $Name -Value $Value
    }
}

function Get-GitDirtyPaths {
    $lines = @(& git -C $root -c core.quotepath=false status --porcelain 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw ("RELEASE_FAIL: git status failed: " + ($lines -join " "))
    }
    $paths = New-Object System.Collections.Generic.List[string]
    foreach ($raw in $lines) {
        $line = [string]$raw
        if ($line.Length -lt 4) { continue }
        $pathPart = $line.Substring(3).Trim()
        if ($pathPart.Contains(" -> ")) {
            $arrowIdx = $pathPart.LastIndexOf(" -> ")
            $pathPart = $pathPart.Substring($arrowIdx + 4).Trim()
        }
        if ($pathPart.Length -ge 2 -and $pathPart.StartsWith('"') -and $pathPart.EndsWith('"')) {
            $pathPart = $pathPart.Substring(1, $pathPart.Length - 2)
        }
        $norm = $pathPart.Replace("\", "/")
        if ($norm.Length -gt 0) {
            [void]$paths.Add($norm)
        }
    }
    return $paths
}

function Update-DocSealedStatus {
    param(
        [string]$Content,
        [string]$DocName,
        [string]$VersionLabel,
        [string]$DevPattern,
        [string]$SealedLabel
    )
    $escVer = [regex]::Escape($VersionLabel)
    $eval = [System.Text.RegularExpressions.MatchEvaluator]{
        param($m)
        return ($m.Groups[1].Value + $SealedLabel)
    }
    if ($DocName -eq "VERSION_SUMMARY.md") {
        $rx = '(?m)^(##\s+' + $escVer + '\s*\uFF08[^\r\n]*?)' + $DevPattern
        return [regex]::Replace($Content, $rx, $eval)
    }
    if ($DocName -eq "CHANGELOG.md") {
        $rxChangelog = '(?m)^(##\s+\[' + $escVer + '\][^\r\n]*?\uFF08[^\r\n]*?)' + $DevPattern
        return [regex]::Replace($Content, $rxChangelog, $eval)
    }
    $rxHeader = '(?m)^(>[^\r\n]*\u5F53\u524D\u7248\u672C[^\r\n]*?)' + $DevPattern
    return [regex]::Replace($Content, $rxHeader, $eval)
}

function Zip-DirectoryWithVerify {
    param([string]$FolderPath, [string]$ZipPath)
    if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $FolderPath,
        $ZipPath,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $true
    )
    $zf = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    $buf = New-Object byte[] 65536
    try {
        foreach ($entry in $zf.Entries) {
            $s = $entry.Open()
            try {
                while (($s.Read($buf, 0, $buf.Length)) -gt 0) {}
            } finally {
                $s.Close()
            }
        }
    } finally {
        $zf.Dispose()
    }
}

if ((-not $Promote) -and (-not $Release)) {
    $Promote = $true
}
if ($Promote -and $Release) {
    throw "RELEASE_FAIL: Specify either -Promote or -Release, not both."
}

# Read current version triple
$verText = [System.IO.File]::ReadAllText((Join-Path $root "src\Contracts\Version.cs"), [System.Text.Encoding]::UTF8)
$mV = [regex]::Match($verText, 'const\s+string\s+VERSION\s*=\s*"([^"]+)"')
$mP = [regex]::Match($verText, 'const\s+string\s+PRODUCT_VERSION\s*=\s*"([^"]+)"')
$mE = [regex]::Match($verText, 'const\s+string\s+EXECUTABLE_VERSION\s*=\s*"([^"]+)"')
if ((-not $mV.Success) -or (-not $mP.Success) -or (-not $mE.Success)) {
    throw "RELEASE_FAIL: Cannot parse version triple from src\Contracts\Version.cs"
}
$verLabel = $mV.Groups[1].Value
$prodVer = $mP.Groups[1].Value
$exeVer = $mE.Groups[1].Value
$dateStr = [DateTime]::Now.ToString("yyyyMMdd")
$dateIso = [DateTime]::Now.ToString("yyyy-MM-dd")
$srcSha = Get-SourceSha256Lower

# Read default clean hotkey from single source of truth
$defaultsPath = Join-Path $root "src\Contracts\Defaults.cs"
if (-not (Test-Path -LiteralPath $defaultsPath)) {
    throw ("RELEASE_FAIL: Missing defaults file: " + $defaultsPath)
}
$defaultsText = [System.IO.File]::ReadAllText($defaultsPath, [System.Text.Encoding]::UTF8)
$mHotkey = [regex]::Match($defaultsText, 'const\s+string\s+CLEAN_IMPURITY_DEFAULT_HOTKEY\s*=\s*"([^"]+)"')
if (-not $mHotkey.Success) {
    throw "RELEASE_FAIL: Cannot parse CLEAN_IMPURITY_DEFAULT_HOTKEY from src\Contracts\Defaults.cs"
}
$cleanHotkey = $mHotkey.Groups[1].Value

# Block overwriting already-sealed version
$histPath = Join-Path $root "release_history.json"
$histObj = $null
if (Test-Path -LiteralPath $histPath) {
    $histRaw = [System.IO.File]::ReadAllText($histPath, [System.Text.Encoding]::UTF8)
    if ($histRaw.Trim().Length -gt 0) {
        $histObj = $histRaw | ConvertFrom-Json
    } else {
        $histObj = New-Object PSObject
    }
    if ($null -ne $histObj -and $null -ne $histObj.PSObject.Properties[$verLabel]) {
        throw ("RELEASE_FAIL: Version " + $verLabel + " is already sealed in release_history.json. Run tools\bump_version.ps1 first.")
    }
} else {
    $histObj = New-Object PSObject
}

# Pre-flight dirty working tree guard for -GitTag
if ($GitTag) {
    $dirtyPaths = Get-GitDirtyPaths
    $blockedPaths = New-Object System.Collections.Generic.List[string]
    foreach ($dp in $dirtyPaths) {
        if ($releaseMetaWhitelist -notcontains $dp) {
            [void]$blockedPaths.Add($dp)
        }
    }
    if ($blockedPaths.Count -gt 0) {
        if ($DryRun) {
            Write-Host ("[DRY-RUN WARN] -GitTag would fail: uncommitted changes outside release metadata whitelist: " + ($blockedPaths -join ", "))
        } else {
            throw ("RELEASE_FAIL: Working tree has uncommitted changes outside release metadata whitelist: " + ($blockedPaths -join ", "))
        }
    }
}

# XP Receipt check
$xpArgs = @("-Verify")
if ($WaiveXp) { $xpArgs += @("-WaiveReason", $WaiveXp) }
$xpScript = Join-Path $toolsDir "xp_receipt.ps1"
if ($DryRun) {
    Write-Host ("[DRY-RUN] Checking XP receipt: xp_receipt.ps1 " + ($xpArgs -join " "))
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $xpScript @xpArgs
    if ($LASTEXITCODE -ne 0) {
        Write-Host "[DRY-RUN WARN] XP receipt check did not pass (ignored in dry-run)."
    }
} else {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $xpScript @xpArgs
    if ($LASTEXITCODE -ne 0) {
        throw ("RELEASE_FAIL: XP receipt verification failed (exit " + $LASTEXITCODE + ")")
    }
}

$pluginLabel = [regex]::Unescape('CAD\u63D2\u4EF6')
$betaLabel = [regex]::Unescape('\u6D4B\u8BD5\u7248')
$formalLabel = [regex]::Unescape('\u6B63\u5F0F\u7248')
$archiveLabel = [regex]::Unescape('AI\u4EA4\u63A5\u4E0E\u7A0B\u5E8F\u5B58\u6863')
$sealedStatusLabel = [regex]::Unescape('\u5DF2\u5C01\u7248\u6B63\u5F0F\u7248')
$devStatusPattern = '\u5F00\u53D1\u8054\u8C03\u4E2D\s*/\s*\u672A\u5C01\u7248'
$engineDll = Join-Path $root "build\PureCS.Engine.dll"
$genHashFile = Join-Path $root "build\gen\EmbeddedPluginHash.cs"
$lastBuildJson = Join-Path $root "build\state\last_test_build.json"

function Resolve-SourceBetaExe {
    if (Test-Path -LiteralPath $lastBuildJson) {
        try {
            $lbRaw = [System.IO.File]::ReadAllText($lastBuildJson, [System.Text.Encoding]::UTF8)
            $lbProbe = $lbRaw | ConvertFrom-Json
            if ($null -ne $lbProbe -and $null -ne $lbProbe.PSObject.Properties["host_exe_rel"]) {
                $recRel = ([string]$lbProbe.host_exe_rel).Trim().Replace("/", "\")
                if ($recRel.Length -gt 0) {
                    $recFull = Join-Path $root $recRel
                    if (Test-Path -LiteralPath $recFull) {
                        return [PSCustomObject]@{ FullPath = $recFull; RelPath = $recRel }
                    }
                }
            }
        }
        catch {
            Write-Host ("[RELEASE WARN] Failed to parse last_test_build.json: " + $_.Exception.Message)
        }
    }
    $distDirPath = Join-Path $root "dist"
    if (Test-Path -LiteralPath $distDirPath) {
        $betaFilter = $pluginLabel + "_*_" + $betaLabel + "_*.exe"
        $latestBeta = @(Get-ChildItem -LiteralPath $distDirPath -Filter $betaFilter | Where-Object { -not $_.PSIsContainer } | Sort-Object LastWriteTimeUtc -Descending)
        if ($latestBeta.Count -gt 0) {
            return [PSCustomObject]@{ FullPath = $latestBeta[0].FullName; RelPath = ("dist\" + $latestBeta[0].Name) }
        }
    }
    $fallbackRel = "dist\" + $pluginLabel + ".exe"
    return [PSCustomObject]@{ FullPath = (Join-Path $root $fallbackRel); RelPath = $fallbackRel }
}

$resolvedSrcExe = Resolve-SourceBetaExe
$distExe = $resolvedSrcExe.FullPath
$distExeRel = $resolvedSrcExe.RelPath
$releaseDirName = $pluginLabel + "_" + $verLabel + "_" + $formalLabel + "_" + $dateStr
$releaseExeName = $releaseDirName + ".exe"
$releaseDir = Join-Path $root ("dist\" + $releaseDirName)
$programZip = Join-Path $releaseOutDir ($releaseDirName + ".zip")
$aiZip = Join-Path $releaseOutDir ($pluginLabel + "_" + $verLabel + "_" + $archiveLabel + "_" + $dateStr + ".zip")

if ($Release) {
    $buildArgs = @()
    if ($GatesAlreadyPassed) {
        $buildArgs += "-SkipGates"
    }
    if ($DryRun) {
        $buildCmdPreview = "build.ps1" + $(if ($buildArgs.Count -gt 0) { " " + ($buildArgs -join " ") } else { "" })
        Write-Host ("[DRY-RUN] Would run " + $buildCmdPreview + " and tools\run_tests.ps1 -Strict")
    } else {
        if ($GatesAlreadyPassed) {
            Write-Host ">>> Running build.ps1 -SkipGates (gates already passed by gate.ps1)"
        } else {
            Write-Host ">>> Running build.ps1"
        }
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "build.ps1") @buildArgs
        if ($LASTEXITCODE -ne 0) { throw "RELEASE_FAIL: build.ps1 failed" }
        $resolvedSrcExe = Resolve-SourceBetaExe
        $distExe = $resolvedSrcExe.FullPath
        $distExeRel = $resolvedSrcExe.RelPath
        Write-Host ">>> Running tools\run_tests.ps1 -Strict"
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $toolsDir "run_tests.ps1") -Strict
        if ($LASTEXITCODE -ne 0) { throw "RELEASE_FAIL: run_tests.ps1 failed" }
    }
} else {
    # -Promote: strictly require and verify build\state\last_test_build.json and artifacts
    if ($DryRun) {
        Write-Host ("[DRY-RUN] Promote mode: would verify " + $lastBuildJson + ", " + $distExe + ", and " + $engineDll)
        if (-not (Test-Path -LiteralPath $lastBuildJson)) {
            Write-Host ("[DRY-RUN WARN] Missing " + $lastBuildJson + " (run build.ps1 before real -Promote).")
        }
    } else {
        if (-not (Test-Path -LiteralPath $distExe)) {
            throw ("RELEASE_FAIL: Missing dist executable for -Promote: " + $distExe)
        }
        if (-not (Test-Path -LiteralPath $engineDll)) {
            throw ("RELEASE_FAIL: Missing engine DLL for -Promote: " + $engineDll)
        }
        if (-not (Test-Path -LiteralPath $lastBuildJson)) {
            throw ("RELEASE_FAIL: Missing " + $lastBuildJson + ". Run build.ps1 first before -Promote.")
        }
        $actualEngineSha = Get-FileSha256Upper -Path $engineDll
        $actualHostSha = Get-FileSha256Upper -Path $distExe
        if (Test-Path -LiteralPath $genHashFile) {
            $genText = [System.IO.File]::ReadAllText($genHashFile, [System.Text.Encoding]::UTF8)
            if (-not $genText.Contains($actualEngineSha)) {
                throw "RELEASE_FAIL: EmbeddedPluginHash.cs does not match build\PureCS.Engine.dll SHA256."
            }
        }
        $lb = [System.IO.File]::ReadAllText($lastBuildJson, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
        if ([string]$lb.version -ne $verLabel) {
            throw ("RELEASE_FAIL: last_test_build.json version mismatch (state=" + $lb.version + ", current=" + $verLabel + "). Run build.ps1 first.")
        }
        if ([string]::IsNullOrEmpty([string]$lb.source_sha256) -or ([string]$lb.source_sha256).ToLowerInvariant() -ne $srcSha) {
            throw "RELEASE_FAIL: last_test_build.json source_sha256 does not match current src\. Run build.ps1 or use -Release."
        }
        if ([string]::IsNullOrEmpty([string]$lb.engine_sha256) -or ([string]$lb.engine_sha256).ToUpperInvariant() -ne $actualEngineSha) {
            throw "RELEASE_FAIL: last_test_build.json engine_sha256 does not match build\PureCS.Engine.dll. Run build.ps1 first."
        }
        if ([string]::IsNullOrEmpty([string]$lb.host_sha256) -or ([string]$lb.host_sha256).ToUpperInvariant() -ne $actualHostSha) {
            throw ("RELEASE_FAIL: last_test_build.json host_sha256 does not match " + $distExeRel + ". Run build.ps1 first.")
        }
    }
}

$sealDocs = @("README.md", "START_HERE_FOR_AI.md", "AI_HANDOFF.md", "VERSION_SUMMARY.md", "CHANGELOG.md", "AGENTS.md")

if ($DryRun) {
    $tmplPreview = Join-Path $root "README_TEMPLATE.txt"
    if (Test-Path -LiteralPath $tmplPreview) {
        Write-Host ("[DRY-RUN] Would render README_TEMPLATE.txt (clean_hotkey=" + $cleanHotkey + ") -> " + (Join-Path $releaseDir "README_启动说明.txt"))
    }
    Write-Host ("[DRY-RUN] Would package: " + $releaseDir + " -> " + $programZip)
    Write-Host ("[DRY-RUN] Would seal " + $verLabel + " in release_history.json")
    Write-Host ("[DRY-RUN] Would sync package_info.json (release_status=released, generated_date=" + $dateIso + ") and header status in: " + ($sealDocs -join ", "))
    if ($Archive) { Write-Host ("[DRY-RUN] Would run make_ai_archive.ps1 -> " + $aiZip) }
    if ($GitTag) {
        Write-Host ("[DRY-RUN] Would commit whitelist metadata changes (if any): release(" + $verLabel + "): seal formal release")
        Write-Host ("[DRY-RUN] Would run git tag -a v" + $prodVer)
    }
    if ($Archive -and ((-not $NoGithub) -or (-not $NoGitee))) {
        Write-Host "[DRY-RUN] Would call upload_release.ps1 -DryRun"
    }
    Write-Host "RELEASE_DRY_RUN_OK"
    exit 0
}

# Package formal release directory and zip
if (Test-Path -LiteralPath $releaseDir) {
    Remove-Item -LiteralPath $releaseDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
Copy-Item -LiteralPath $distExe -Destination (Join-Path $releaseDir $releaseExeName) -Force
$readmeTemplate = Join-Path $root "README_TEMPLATE.txt"
$readmeDest = Join-Path $releaseDir "README_启动说明.txt"
if (Test-Path -LiteralPath $readmeTemplate) {
    $tmplText = [System.IO.File]::ReadAllText($readmeTemplate, [System.Text.Encoding]::UTF8)
    $rendered = $tmplText.Replace("%(name)s", $releaseDirName)
    $rendered = $rendered.Replace("%(exe_name)s", $releaseExeName)
    $rendered = $rendered.Replace("%(status)s", $formalLabel)
    $rendered = $rendered.Replace("%(clean_hotkey)s", $cleanHotkey)
    $rendered = $rendered.Replace("%%LOCALAPPDATA%%", "%LOCALAPPDATA%")
    # Write UTF-8 with BOM so Windows XP Notepad renders Chinese cleanly.
    [System.IO.File]::WriteAllText($readmeDest, $rendered, (New-Object System.Text.UTF8Encoding($true)))
    Write-Host ("README_RENDERED: " + $readmeDest + " clean_hotkey=" + $cleanHotkey)
} else {
    $readmeTxt = Join-Path $root "dist\README_启动说明.txt"
    if (Test-Path -LiteralPath $readmeTxt) {
        Copy-Item -LiteralPath $readmeTxt -Destination $readmeDest -Force
    }
}

Zip-DirectoryWithVerify -FolderPath $releaseDir -ZipPath $programZip
$exeInfo = Get-Item -LiteralPath $distExe
$exeSha = Get-FileSha256Upper -Path $distExe
$exeMd5 = Get-FileMd5Lower -Path $distExe
$progZipSha = Get-FileSha256Upper -Path $programZip
$progZipInfo = Get-Item -LiteralPath $programZip

# Seal in release_history.json
$sealEntry = [PSCustomObject]@{
    version = $verLabel
    product_version = $prodVer
    executable_version = $exeVer
    sealed_at_utc = [DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
    mode = $(if ($Promote) { "promote" } else { "release" })
    source_sha256 = $srcSha
    exe_sha256 = $exeSha
    program_zip = $progZipInfo.Name
    program_zip_sha256 = $progZipSha
    program_zip_bytes = $progZipInfo.Length
}
if ($null -ne $histObj.PSObject.Properties[$verLabel]) {
    $histObj.$verLabel = $sealEntry
} else {
    Add-Member -InputObject $histObj -MemberType NoteProperty -Name $verLabel -Value $sealEntry
}
Write-Utf8Atomic -Path $histPath -Content (($histObj | ConvertTo-Json -Depth 10) + "`n")
Write-Host ("RELEASE_SEALED: " + $verLabel + " zip=" + $programZip + " sha256=" + $progZipSha)

# Sync package_info.json
$pkgPath = Join-Path $root "package_info.json"
if (Test-Path -LiteralPath $pkgPath) {
    $pkgObj = [System.IO.File]::ReadAllText($pkgPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    Set-JsonProp -Obj $pkgObj -Name "release_status" -Value "released"
    Set-JsonProp -Obj $pkgObj -Name "release_status_label" -Value $sealedStatusLabel
    if ($null -ne $pkgObj.PSObject.Properties["status"]) {
        Set-JsonProp -Obj $pkgObj -Name "status" -Value $sealedStatusLabel
    }
    Set-JsonProp -Obj $pkgObj -Name "generated_date" -Value $dateIso
    $formalRef = [PSCustomObject]@{
        directory = ("dist/" + $releaseDirName)
        exe = ("dist/" + $releaseDirName + "/" + $releaseExeName)
        exe_md5 = $exeMd5
        exe_sha256 = $exeSha
        exe_size = $exeInfo.Length
        program_zip = $progZipInfo.Name
        program_zip_sha256 = $progZipSha
        program_zip_bytes = $progZipInfo.Length
    }
    Set-JsonProp -Obj $pkgObj -Name "formal_release_reference" -Value $formalRef
    Write-Utf8Atomic -Path $pkgPath -Content (($pkgObj | ConvertTo-Json -Depth 10) + "`n")
    Write-Host ("PACKAGE_INFO_SYNCED: " + $pkgPath)
}

# Sync current-version header status in core docs (without touching historical versions)
foreach ($dn in $sealDocs) {
    $dp = Join-Path $root $dn
    if (-not (Test-Path -LiteralPath $dp)) { continue }
    $dt = [System.IO.File]::ReadAllText($dp, [System.Text.Encoding]::UTF8)
    $updated = Update-DocSealedStatus -Content $dt -DocName $dn -VersionLabel $verLabel -DevPattern $devStatusPattern -SealedLabel $sealedStatusLabel
    if ($updated -ne $dt) {
        Write-Utf8Atomic -Path $dp -Content $updated
        Write-Host ("DOC_STATUS_SYNCED: " + $dn)
    }
}

# Optional archive
if ($Archive) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $toolsDir "make_ai_archive.ps1") -OutputDir $releaseOutDir -ReuseProgramZip $programZip
    if ($LASTEXITCODE -ne 0) { throw "RELEASE_FAIL: make_ai_archive.ps1 failed" }
}

# Optional git commit (metadata whitelist only) + git tag
if ($GitTag) {
    $stageFiles = @()
    foreach ($mf in $releaseMetaWhitelist) {
        $mfPath = Join-Path $root ($mf.Replace("/", "\"))
        if (Test-Path -LiteralPath $mfPath) {
            $stageFiles += $mf
        }
    }
    if ($stageFiles.Count -gt 0) {
        & git -C $root add -- @stageFiles
        if ($LASTEXITCODE -ne 0) { throw "RELEASE_FAIL: git add failed for release metadata files" }
        $stagedDiff = @(& git -C $root diff --cached --name-only 2>&1)
        if ($LASTEXITCODE -ne 0) { throw "RELEASE_FAIL: git diff --cached failed" }
        $hasStaged = @($stagedDiff | Where-Object { ([string]$_).Trim().Length -gt 0 }).Count -gt 0
        if ($hasStaged) {
            $commitMsg = "release(" + $verLabel + "): seal formal release"
            & git -C $root commit -m $commitMsg
            if ($LASTEXITCODE -ne 0) { throw ("RELEASE_FAIL: git commit failed: " + $commitMsg) }
            Write-Host ("GIT_COMMIT_OK: " + $commitMsg)
        }
    }

    $tagName = "v" + $prodVer
    & git -C $root tag -a $tagName -m ("Release " + $verLabel)
    if ($LASTEXITCODE -ne 0) { throw ("RELEASE_FAIL: git tag failed for " + $tagName) }
    Write-Host ("GIT_TAG_OK: " + $tagName)
}

# Optional upload
if ($Archive -and ((-not $NoGithub) -or (-not $NoGitee))) {
    $uParams = @{
        Tag = ("v" + $prodVer)
        Assets = @($programZip, $aiZip)
    }
    if ($NoGithub) { $uParams["NoGithub"] = $true }
    if ($NoGitee) { $uParams["NoGitee"] = $true }
    if ($NoPush) { $uParams["NoPush"] = $true }
    & (Join-Path $toolsDir "upload_release.ps1") @uParams
    if ($LASTEXITCODE -ne 0) { throw "RELEASE_FAIL: upload_release.ps1 failed" }
}

Write-Host ("RELEASE_ALL_OK: " + $verLabel)
exit 0
