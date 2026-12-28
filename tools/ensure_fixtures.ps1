[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Force,
    [string]$TargetDir,
    [ValidateSet("auto", "gitee", "github")]
    [string]$Source = "auto",
    [switch]$Pack,
    [string]$SourceDir,
    [string]$OutZip
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$parent = Split-Path -Parent $root
$manifestPath = Join-Path $toolsDir "fixtures_manifest.json"
$defaultTargetDir = Join-Path $root "tests\live\fixtures\real_dwg"
$defaultTag = "test-fixtures-real-dwg"
$defaultFilename = "real_dwg_fixtures.zip"
$defaultGithubRepo = "hahaha-66/CAD"
$defaultGiteeRepo = "hahaha1998/cad"
$maxUnzipBytes = [int64](512 * 1024 * 1024)

$v2RepoName = [regex]::Unescape('CAD\u63D2\u4EF6_V1.7.16_T3\u4EA4\u63A5\u72EC\u7ACB\u7248')
$siblingFixturesDir = Join-Path (Join-Path $parent $v2RepoName) "tests\live\fixtures\real_dwg"

if ([string]::IsNullOrEmpty($TargetDir)) {
    $TargetDir = $defaultTargetDir
}
if ([string]::IsNullOrEmpty($SourceDir)) {
    $SourceDir = $defaultTargetDir
}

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

function Read-Manifest {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw ("Fixtures manifest not found: " + $Path)
    }
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    $obj = $text | ConvertFrom-Json
    if ($null -eq $obj) {
        throw ("Invalid fixtures manifest JSON: " + $Path)
    }
    return $obj
}

function Write-ManifestAtomic {
    param(
        [string]$Path,
        $ManifestObj
    )
    $dir = Split-Path -Parent $Path
    if ($dir -and (-not (Test-Path -LiteralPath $dir))) {
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
    }
    $json = ($ManifestObj | ConvertTo-Json -Depth 10) + "`n"
    $tmp = $Path + ".tmp." + [Guid]::NewGuid().ToString("N")
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    try {
        [System.IO.File]::WriteAllText($tmp, $json, $utf8NoBom)
        if (Test-Path -LiteralPath $Path) {
            [System.IO.File]::Replace($tmp, $Path, [System.Management.Automation.Language.NullString]::Value)
        } else {
            Move-Item -LiteralPath $tmp -Destination $Path -Force
        }
    } catch {
        if (Test-Path -LiteralPath $tmp) {
            Remove-Item -LiteralPath $tmp -Force
        }
        throw
    }
}

function Test-SafeFlatDwgName {
    param([string]$Name)
    if ([string]::IsNullOrEmpty($Name)) { return $false }
    if ($Name.Contains("/") -or $Name.Contains("\") -or $Name.Contains(":")) { return $false }
    if ($Name -eq "." -or $Name -eq "..") { return $false }
    if (-not $Name.ToLowerInvariant().EndsWith(".dwg")) { return $false }
    return $true
}

function Test-FixturesDir {
    param(
        [string]$DirPath,
        $Manifest,
        [bool]$VerifySha256 = $true
    )
    $missing = New-Object System.Collections.Generic.List[string]
    if ([string]::IsNullOrEmpty($DirPath)) {
        return [PSCustomObject]@{ Ok = $false; Count = 0; ExpectedCount = 0; Missing = $missing; Reason = "missing target directory path" }
    }
    $absDir = [System.IO.Path]::GetFullPath($DirPath)
    if ($null -eq $Manifest -or $null -eq $Manifest.files) {
        return [PSCustomObject]@{ Ok = $false; Count = 0; ExpectedCount = 0; Missing = $missing; Reason = "invalid or empty manifest files" }
    }
    $props = @($Manifest.files.PSObject.Properties | Sort-Object Name)
    if ($props.Count -eq 0) {
        return [PSCustomObject]@{ Ok = $false; Count = 0; ExpectedCount = 0; Missing = $missing; Reason = "empty manifest files" }
    }
    if (-not (Test-Path -LiteralPath $absDir -PathType Container)) {
        foreach ($p in $props) {
            [void]$missing.Add($p.Name + " (directory missing)")
        }
        return [PSCustomObject]@{
            Ok = $false
            Count = 0
            ExpectedCount = $props.Count
            Missing = $missing
            Reason = ("target directory does not exist: " + $absDir)
        }
    }

    $validCount = 0
    foreach ($p in $props) {
        $name = [string]$p.Name
        $meta = $p.Value
        if (-not (Test-SafeFlatDwgName -Name $name)) {
            [void]$missing.Add($name + " (invalid filename in manifest)")
            continue
        }
        $full = Join-Path $absDir $name
        if (-not (Test-Path -LiteralPath $full -PathType Leaf)) {
            [void]$missing.Add($name + " (missing)")
            continue
        }
        $expectedSize = [int64]$meta.size
        $actualSize = (Get-Item -LiteralPath $full).Length
        if ($actualSize -ne $expectedSize) {
            [void]$missing.Add($name + " (size mismatch: expected " + $expectedSize + ", actual " + $actualSize + ")")
            continue
        }
        if ($VerifySha256) {
            $wantSha = ([string]$meta.sha256).Trim().ToUpperInvariant()
            if ([string]::IsNullOrEmpty($wantSha)) {
                [void]$missing.Add($name + " (missing expected sha256)")
                continue
            }
            $actualSha = Get-FileSha256Upper -Path $full
            if ($actualSha -ne $wantSha) {
                [void]$missing.Add($name + " (sha256 mismatch: expected " + $wantSha + ", actual " + $actualSha + ")")
                continue
            }
        }
        $validCount++
    }

    $ok = ($missing.Count -eq 0 -and $validCount -eq $props.Count)
    $reason = if ($ok) { "ok (" + $validCount + " files)" } else { ($missing -join "; ") }
    return [PSCustomObject]@{
        Ok = $ok
        Count = $validCount
        ExpectedCount = $props.Count
        Missing = $missing
        Reason = $reason
    }
}

function Remove-TreeSafe {
    param(
        [string]$PathToRemove,
        [string]$AllowedRoot
    )
    if ([string]::IsNullOrEmpty($PathToRemove)) { return }
    if (-not (Test-Path -LiteralPath $PathToRemove)) { return }
    $rootAbs = [System.IO.Path]::GetFullPath($AllowedRoot).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    $targetAbs = [System.IO.Path]::GetFullPath($PathToRemove)
    if (-not $targetAbs.ToLowerInvariant().StartsWith($rootAbs.ToLowerInvariant())) {
        throw ("Refusing to delete path outside allowed root: " + $targetAbs)
    }
    Remove-Item -LiteralPath $targetAbs -Recurse -Force
}

function Install-StagingDir {
    param(
        [string]$TargetAbs,
        [string]$StagingDir,
        [string]$BackupDir,
        $Manifest
    )
    $parentDir = Split-Path -Parent $TargetAbs
    $hadOld = Test-Path -LiteralPath $TargetAbs
    $movedOld = $false
    try {
        if ($hadOld) {
            if (Test-Path -LiteralPath $BackupDir) {
                Remove-TreeSafe -PathToRemove $BackupDir -AllowedRoot $parentDir
            }
            Move-Item -LiteralPath $TargetAbs -Destination $BackupDir
            $movedOld = $true
        }
        Move-Item -LiteralPath $StagingDir -Destination $TargetAbs
        $recheck = Test-FixturesDir -DirPath $TargetAbs -Manifest $Manifest -VerifySha256 $true
        if (-not $recheck.Ok) {
            Remove-TreeSafe -PathToRemove $TargetAbs -AllowedRoot $parentDir
            if ($movedOld -and (Test-Path -LiteralPath $BackupDir)) {
                Move-Item -LiteralPath $BackupDir -Destination $TargetAbs
                $movedOld = $false
            }
            throw ("Post-install fixtures verification failed: " + $recheck.Reason)
        }
        $movedOld = $false
    } catch {
        if ($movedOld -and (Test-Path -LiteralPath $BackupDir) -and (-not (Test-Path -LiteralPath $TargetAbs))) {
            Move-Item -LiteralPath $BackupDir -Destination $TargetAbs
        }
        throw
    }
    if (Test-Path -LiteralPath $BackupDir) {
        Remove-TreeSafe -PathToRemove $BackupDir -AllowedRoot $parentDir
    }
}

function Expand-FixturesZipSafely {
    param(
        [string]$ZipPath,
        [string]$StagingDir
    )
    $stagingAbs = [System.IO.Path]::GetFullPath($StagingDir)
    if (-not (Test-Path -LiteralPath $stagingAbs)) {
        New-Item -ItemType Directory -Force -Path $stagingAbs | Out-Null
    }
    $prefix = $stagingAbs.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    $zf = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        if ($zf.Entries.Count -eq 0) {
            throw ("Fixtures zip is empty: " + $ZipPath)
        }
        $totalBytes = [int64]0
        foreach ($entry in $zf.Entries) {
            $name = $entry.FullName
            if (-not (Test-SafeFlatDwgName -Name $name)) {
                throw ("Rejected zip entry (only flat top-level .dwg allowed): " + $name)
            }
            if ($entry.Length -lt 0) {
                throw ("Invalid zip entry length for " + $name)
            }
            $totalBytes += [int64]$entry.Length
            if ($totalBytes -gt $maxUnzipBytes) {
                throw ("Fixtures zip exceeds uncompressed size limit: " + $totalBytes + " > " + $maxUnzipBytes)
            }
            $dest = [System.IO.Path]::GetFullPath((Join-Path $stagingAbs $name))
            if (-not $dest.ToLowerInvariant().StartsWith($prefix.ToLowerInvariant())) {
                throw ("Zip entry path traversal detected: " + $name)
            }
        }
        $buf = New-Object byte[] 65536
        foreach ($entry in $zf.Entries) {
            $dest = [System.IO.Path]::GetFullPath((Join-Path $stagingAbs $entry.FullName))
            $inStream = $entry.Open()
            $outStream = [System.IO.File]::Create($dest)
            try {
                while ($true) {
                    $read = $inStream.Read($buf, 0, $buf.Length)
                    if ($read -le 0) { break }
                    $outStream.Write($buf, 0, $read)
                }
            } finally {
                $outStream.Close()
                $inStream.Close()
            }
        }
    } finally {
        $zf.Dispose()
    }
}

function Get-DownloadCandidates {
    param(
        $Manifest,
        [string]$SourceMode
    )
    $list = New-Object System.Collections.Generic.List[PSObject]
    $seen = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)

    $addUrl = {
        param([string]$Label, [string]$Url)
        if ([string]::IsNullOrEmpty($Url)) { return }
        $u = $Url.Trim()
        if ($u.Length -eq 0) { return }
        if ($seen.Add($u)) {
            [void]$list.Add([PSCustomObject]@{ Label = $Label; Url = $u })
        }
    }

    if (-not [string]::IsNullOrEmpty($env:CAD_PLUGIN_FIXTURES_URL)) {
        & $addUrl "CAD_PLUGIN_FIXTURES_URL" $env:CAD_PLUGIN_FIXTURES_URL
    }
    $urls = @()
    if ($null -ne $Manifest.urls) {
        $urls = @($Manifest.urls)
    }
    if ($SourceMode -eq "auto" -or $SourceMode -eq "gitee") {
        foreach ($u in $urls) {
            if (([string]$u).ToLowerInvariant().Contains("gitee.com")) {
                & $addUrl "Gitee" ([string]$u)
            }
        }
    }
    if ($SourceMode -eq "auto" -or $SourceMode -eq "github") {
        foreach ($u in $urls) {
            if (([string]$u).ToLowerInvariant().Contains("github.com")) {
                & $addUrl "GitHub" ([string]$u)
            }
        }
    }
    return $list
}

function Invoke-FixturesPack {
    param(
        [string]$SrcDir,
        [string]$ZipOut,
        [string]$ManifestFile
    )
    $srcAbs = [System.IO.Path]::GetFullPath($SrcDir)
    if (-not (Test-Path -LiteralPath $srcAbs -PathType Container)) {
        throw ("Source directory not found: " + $srcAbs)
    }
    $dwgFiles = @(Get-ChildItem -LiteralPath $srcAbs -File | Where-Object { $_.Name.ToLowerInvariant().EndsWith(".dwg") } | Sort-Object Name)
    if ($dwgFiles.Count -eq 0) {
        throw ("No .dwg files found in source directory: " + $srcAbs)
    }

    if ([string]::IsNullOrEmpty($ZipOut)) {
        $ZipOut = Join-Path ([System.IO.Path]::GetTempPath()) $defaultFilename
    }
    $zipAbs = [System.IO.Path]::GetFullPath($ZipOut)
    $zipParent = Split-Path -Parent $zipAbs
    if ($zipParent -and (-not (Test-Path -LiteralPath $zipParent))) {
        New-Item -ItemType Directory -Force -Path $zipParent | Out-Null
    }
    $tmpZip = $zipAbs + ".tmp." + [Guid]::NewGuid().ToString("N")
    if (Test-Path -LiteralPath $tmpZip) {
        Remove-Item -LiteralPath $tmpZip -Force
    }

    $filesMap = New-Object PSObject
    $archive = [System.IO.Compression.ZipFile]::Open($tmpZip, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($f in $dwgFiles) {
            if (-not (Test-SafeFlatDwgName -Name $f.Name)) {
                throw ("Unsafe DWG filename: " + $f.Name)
            }
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive,
                $f.FullName,
                $f.Name,
                [System.IO.Compression.CompressionLevel]::Optimal
            )
            $entryMeta = [PSCustomObject]@{
                sha256 = (Get-FileSha256Upper -Path $f.FullName)
                size   = [int64]$f.Length
            }
            Add-Member -InputObject $filesMap -MemberType NoteProperty -Name $f.Name -Value $entryMeta
        }
    } finally {
        $archive.Dispose()
    }

    # Verify zip CRC integrity by reading every entry stream
    $verifyZip = [System.IO.Compression.ZipFile]::OpenRead($tmpZip)
    $buf = New-Object byte[] 65536
    try {
        foreach ($entry in $verifyZip.Entries) {
            $s = $entry.Open()
            try {
                while ($s.Read($buf, 0, $buf.Length) -gt 0) { }
            } finally {
                $s.Close()
            }
        }
    } finally {
        $verifyZip.Dispose()
    }

    if (Test-Path -LiteralPath $zipAbs) {
        Remove-Item -LiteralPath $zipAbs -Force
    }
    Move-Item -LiteralPath $tmpZip -Destination $zipAbs -Force

    $oldManifest = $null
    if (Test-Path -LiteralPath $ManifestFile -PathType Leaf) {
        $oldManifest = Read-Manifest -Path $ManifestFile
    }
    $tag = if ($oldManifest -and $oldManifest.tag) { [string]$oldManifest.tag } else { $defaultTag }
    $githubRepo = if ($oldManifest -and $oldManifest.github_repo) { [string]$oldManifest.github_repo } else { $defaultGithubRepo }
    $giteeRepo = if ($oldManifest -and $oldManifest.gitee_repo) { [string]$oldManifest.gitee_repo } else { $defaultGiteeRepo }
    $githubAssetId = if ($oldManifest -and $null -ne $oldManifest.github_asset_id) { $oldManifest.github_asset_id } else { $null }

    $manifestName = [regex]::Unescape('CAD\u63D2\u4EF6\u771F\u5B9E\u56FE\u7EB8\u5B9E\u6D4B\u56FA\u5B9A\u5939\u5177') + " (" + $dwgFiles.Count + " DWG)"
    $newManifest = [PSCustomObject]@{
        filename        = $defaultFilename
        files           = $filesMap
        gitee_repo      = $giteeRepo
        github_asset_id = $githubAssetId
        github_repo     = $githubRepo
        name            = $manifestName
        sha256          = (Get-FileSha256Upper -Path $zipAbs)
        size            = [int64](Get-Item -LiteralPath $zipAbs).Length
        tag             = $tag
        urls            = @(
            ("https://gitee.com/" + $giteeRepo + "/releases/download/" + $tag + "/" + $defaultFilename),
            ("https://github.com/" + $githubRepo + "/releases/download/" + $tag + "/" + $defaultFilename)
        )
    }
    Write-ManifestAtomic -Path $ManifestFile -ManifestObj $newManifest
    Write-Host ("PACK_OK: " + $zipAbs + " count=" + $dwgFiles.Count + " size=" + $newManifest.size + " sha256=" + $newManifest.sha256)
}

function Copy-FromSiblingVerified {
    param(
        [string]$SiblingDir,
        [string]$StagingDir,
        $Manifest
    )
    if (-not (Test-Path -LiteralPath $SiblingDir -PathType Container)) {
        return $false
    }
    $check = Test-FixturesDir -DirPath $SiblingDir -Manifest $Manifest -VerifySha256 $true
    if (-not $check.Ok) {
        Write-Host ("[INFO] Sibling fixtures directory incomplete/mismatch, skipping reuse: " + $check.Reason)
        return $false
    }
    if (-not (Test-Path -LiteralPath $StagingDir)) {
        New-Item -ItemType Directory -Force -Path $StagingDir | Out-Null
    }
    foreach ($p in $Manifest.files.PSObject.Properties) {
        $src = Join-Path $SiblingDir $p.Name
        $dst = Join-Path $StagingDir $p.Name
        Copy-Item -LiteralPath $src -Destination $dst -Force
    }
    $stagedCheck = Test-FixturesDir -DirPath $StagingDir -Manifest $Manifest -VerifySha256 $true
    if (-not $stagedCheck.Ok) {
        throw ("Copied sibling fixtures failed verification: " + $stagedCheck.Reason)
    }
    Write-Host ("[OK] Reused verified fixtures from sibling repo (zero traffic): " + $SiblingDir)
    return $true
}

# --- Main ---
if ($Pack) {
    Invoke-FixturesPack -SrcDir $SourceDir -ZipOut $OutZip -ManifestFile $manifestPath
    exit 0
}

$manifest = Read-Manifest -Path $manifestPath
foreach ($req in @("filename", "sha256", "size", "urls", "files")) {
    if ($null -eq $manifest.PSObject.Properties[$req]) {
        throw ("Fixtures manifest missing required field '" + $req + "': " + $manifestPath)
    }
}

$targetAbs = [System.IO.Path]::GetFullPath($TargetDir)

if ($Check) {
    $res = Test-FixturesDir -DirPath $targetAbs -Manifest $manifest -VerifySha256 $true
    if ($res.Ok) {
        Write-Host ("FIXTURES_OK count=" + $res.Count + " dir=" + $targetAbs)
        exit 0
    }
    Write-Host ("FIXTURES_FAIL count=" + $res.Count + "/" + $res.ExpectedCount + " dir=" + $targetAbs)
    foreach ($item in $res.Missing) {
        Write-Host ("  - " + $item)
    }
    exit 1
}

if (-not $Force) {
    $res = Test-FixturesDir -DirPath $targetAbs -Manifest $manifest -VerifySha256 $true
    if ($res.Ok) {
        Write-Host ("FIXTURES_OK count=" + $res.Count + " dir=" + $targetAbs)
        exit 0
    }
}

$parentDir = Split-Path -Parent $targetAbs
if ($parentDir -and (-not (Test-Path -LiteralPath $parentDir))) {
    New-Item -ItemType Directory -Force -Path $parentDir | Out-Null
}

$backupDir = Join-Path $parentDir ("_fixtures_backup_" + $PID)
if (Test-Path -LiteralPath $backupDir) {
    if (-not (Test-Path -LiteralPath $targetAbs)) {
        Move-Item -LiteralPath $backupDir -Destination $targetAbs
        Write-Host "[OK] Restored fixtures backup from previous interrupted run"
        if (-not $Force) {
            $restored = Test-FixturesDir -DirPath $targetAbs -Manifest $manifest -VerifySha256 $true
            if ($restored.Ok) {
                Write-Host ("FIXTURES_OK count=" + $restored.Count + " dir=" + $targetAbs)
                exit 0
            }
        }
    } else {
        Remove-TreeSafe -PathToRemove $backupDir -AllowedRoot $parentDir
    }
}

$tmpRoot = Join-Path $parentDir ("_fixtures_tmp_" + [Guid]::NewGuid().ToString("N"))
$downloadDir = Join-Path $tmpRoot "download"
$stagingDir = Join-Path $tmpRoot "staging"
New-Item -ItemType Directory -Force -Path $downloadDir | Out-Null
New-Item -ItemType Directory -Force -Path $stagingDir | Out-Null

try {
    $usedSibling = $false
    if ([System.IO.Path]::GetFullPath($siblingFixturesDir).ToLowerInvariant() -ne $targetAbs.ToLowerInvariant()) {
        $usedSibling = Copy-FromSiblingVerified -SiblingDir $siblingFixturesDir -StagingDir $stagingDir -Manifest $manifest
    }

    if (-not $usedSibling) {
        if ($env:CAD_PLUGIN_NO_AUTO_FIXTURES -eq "1") {
            throw ("CAD_PLUGIN_NO_AUTO_FIXTURES=1 blocks automatic download. Run tools\ensure_fixtures.ps1 manually or copy fixtures into: " + $targetAbs)
        }
        $curlCmd = Get-Command "curl.exe" -ErrorAction SilentlyContinue
        if ($null -eq $curlCmd) {
            throw "curl.exe not found on PATH; cannot download fixtures zip."
        }
        $candidates = Get-DownloadCandidates -Manifest $manifest -SourceMode $Source
        if ($candidates.Count -eq 0) {
            throw ("No download URLs available for source=" + $Source)
        }
        $zipPath = Join-Path $downloadDir ([string]$manifest.filename)
        $expectedSize = [int64]$manifest.size
        $expectedSha = ([string]$manifest.sha256).Trim().ToUpperInvariant()
        $downloaded = $false
        $errors = New-Object System.Collections.Generic.List[string]

        foreach ($cand in $candidates) {
            if (Test-Path -LiteralPath $zipPath) {
                Remove-Item -LiteralPath $zipPath -Force
            }
            Write-Host ("[INFO] Downloading fixtures from " + $cand.Label + ": " + $cand.Url)
            $curlArgs = @(
                "-fL",
                "--retry", "2",
                "--connect-timeout", "15",
                "--speed-time", "60",
                "--speed-limit", "1024",
                "--max-time", "1800",
                "-o", $zipPath,
                $cand.Url
            )
            $curlErr = & $curlCmd.Source @curlArgs 2>&1
            if ($LASTEXITCODE -ne 0) {
                $errText = ($curlErr | ForEach-Object { [string]$_ }) -join " "
                $msg = $cand.Label + ": curl exit " + $LASTEXITCODE + " " + $errText.Trim()
                [void]$errors.Add($msg)
                Write-Warning ("Fixtures download failed - " + $msg)
                if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
                continue
            }
            $actualSize = (Get-Item -LiteralPath $zipPath).Length
            if ($actualSize -ne $expectedSize) {
                $msg = $cand.Label + ": size mismatch (expected " + $expectedSize + ", actual " + $actualSize + ")"
                [void]$errors.Add($msg)
                Write-Warning ("Fixtures download failed - " + $msg)
                Remove-Item -LiteralPath $zipPath -Force
                continue
            }
            $actualSha = Get-FileSha256Upper -Path $zipPath
            if ($actualSha -ne $expectedSha) {
                $msg = $cand.Label + ": sha256 mismatch (expected " + $expectedSha + ", actual " + $actualSha + ")"
                [void]$errors.Add($msg)
                Write-Warning ("Fixtures download failed - " + $msg)
                Remove-Item -LiteralPath $zipPath -Force
                continue
            }
            Write-Host ("[OK] Downloaded and verified zip from " + $cand.Label)
            $downloaded = $true
            break
        }

        if (-not $downloaded) {
            throw ("All fixture download sources failed:`n  - " + ($errors -join "`n  - "))
        }

        Write-Host "[INFO] Extracting fixtures zip with flat-DWG and traversal checks..."
        Expand-FixturesZipSafely -ZipPath $zipPath -StagingDir $stagingDir
        $stagedRes = Test-FixturesDir -DirPath $stagingDir -Manifest $manifest -VerifySha256 $true
        if (-not $stagedRes.Ok) {
            throw ("Extracted fixtures failed verification: " + $stagedRes.Reason)
        }
    }

    Install-StagingDir -TargetAbs $targetAbs -StagingDir $stagingDir -BackupDir $backupDir -Manifest $manifest
} finally {
    Remove-TreeSafe -PathToRemove $tmpRoot -AllowedRoot $parentDir
}

$finalRes = Test-FixturesDir -DirPath $targetAbs -Manifest $manifest -VerifySha256 $true
if (-not $finalRes.Ok) {
    throw ("Final fixtures verification failed: " + $finalRes.Reason)
}
Write-Host ("FIXTURES_OK count=" + $finalRes.Count + " dir=" + $targetAbs)
exit 0
