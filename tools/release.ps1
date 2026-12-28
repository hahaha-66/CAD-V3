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
    [switch]$NoPush
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$parent = Split-Path -Parent $root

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
            [System.IO.File]::Replace($tmp, $Path, $null)
        } else {
            Move-Item -LiteralPath $tmp -Destination $Path -Force
        }
    } catch {
        if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue }
        throw
    }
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
$srcSha = Get-SourceSha256Lower

# Block overwriting already-sealed version
$histPath = Join-Path $root "release_history.json"
$histObj = $null
if (Test-Path -LiteralPath $histPath) {
    $histObj = [System.IO.File]::ReadAllText($histPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    if ($null -ne $histObj -and $null -ne $histObj.PSObject.Properties[$verLabel]) {
        throw ("RELEASE_FAIL: Version " + $verLabel + " is already sealed in release_history.json. Run tools\bump_version.ps1 first.")
    }
} else {
    $histObj = New-Object PSObject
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
$formalLabel = [regex]::Unescape('\u6B63\u5F0F\u7248')
$archiveLabel = [regex]::Unescape('AI\u4EA4\u63A5\u4E0E\u7A0B\u5E8F\u5B58\u6863')
$exeName = $pluginLabel + ".exe"
$distExe = Join-Path $root ("dist\" + $exeName)
$engineDll = Join-Path $root "build\PureCS.Engine.dll"
$genHashFile = Join-Path $root "build\gen\EmbeddedPluginHash.cs"
$releaseDirName = $pluginLabel + "_" + $verLabel + "_" + $formalLabel + "_" + $dateStr
$releaseDir = Join-Path $root ("dist\" + $releaseDirName)
$programZip = Join-Path $parent ($releaseDirName + ".zip")
$aiZip = Join-Path $parent ($pluginLabel + "_" + $verLabel + "_" + $archiveLabel + "_" + $dateStr + ".zip")

if ($Release) {
    if ($DryRun) {
        Write-Host "[DRY-RUN] Would run build.ps1 and tools\run_tests.ps1"
    } else {
        Write-Host ">>> Running build.ps1"
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root "build.ps1")
        if ($LASTEXITCODE -ne 0) { throw "RELEASE_FAIL: build.ps1 failed" }
        Write-Host ">>> Running tools\run_tests.ps1"
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $toolsDir "run_tests.ps1")
        if ($LASTEXITCODE -ne 0) { throw "RELEASE_FAIL: run_tests.ps1 failed" }
    }
} else {
    # -Promote: verify existing build artifacts and optional last_test_build.json fingerprint
    if ($DryRun) {
        Write-Host ("[DRY-RUN] Promote mode: would verify " + $distExe + " and " + $engineDll)
    } else {
        if (-not (Test-Path -LiteralPath $distExe)) {
            throw ("RELEASE_FAIL: Missing dist executable for -Promote: " + $distExe)
        }
        if (-not (Test-Path -LiteralPath $engineDll)) {
            throw ("RELEASE_FAIL: Missing engine DLL for -Promote: " + $engineDll)
        }
        if (Test-Path -LiteralPath $genHashFile) {
            $genText = [System.IO.File]::ReadAllText($genHashFile, [System.Text.Encoding]::UTF8)
            $actualEngineSha = Get-FileSha256Upper -Path $engineDll
            if (-not $genText.Contains($actualEngineSha)) {
                throw "RELEASE_FAIL: EmbeddedPluginHash.cs does not match build\PureCS.Engine.dll SHA256."
            }
        }
        $lastBuildJson = Join-Path $root "build\state\last_test_build.json"
        if (Test-Path -LiteralPath $lastBuildJson) {
            $lb = [System.IO.File]::ReadAllText($lastBuildJson, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
            if ($lb.source_sha256 -and ([string]$lb.source_sha256).ToLowerInvariant() -ne $srcSha) {
                throw "RELEASE_FAIL: last_test_build.json source_sha256 does not match current src\. Run build.ps1 or use -Release."
            }
        }
    }
}

if ($DryRun) {
    $tmplPreview = Join-Path $root "README_TEMPLATE.txt"
    if (Test-Path -LiteralPath $tmplPreview) {
        Write-Host ("[DRY-RUN] Would render README_TEMPLATE.txt -> " + (Join-Path $releaseDir "README_启动说明.txt"))
    }
    Write-Host ("[DRY-RUN] Would package: " + $releaseDir + " -> " + $programZip)
    Write-Host ("[DRY-RUN] Would seal " + $verLabel + " in release_history.json")
    if ($Archive) { Write-Host ("[DRY-RUN] Would run make_ai_archive.ps1 -> " + $aiZip) }
    if ($GitTag) { Write-Host ("[DRY-RUN] Would run git tag -a v" + $prodVer) }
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
Copy-Item -LiteralPath $distExe -Destination (Join-Path $releaseDir $exeName) -Force
$readmeTemplate = Join-Path $root "README_TEMPLATE.txt"
$readmeDest = Join-Path $releaseDir "README_启动说明.txt"
if (Test-Path -LiteralPath $readmeTemplate) {
    $tmplText = [System.IO.File]::ReadAllText($readmeTemplate, [System.Text.Encoding]::UTF8)
    $rendered = $tmplText.Replace("%(name)s", $releaseDirName)
    $rendered = $rendered.Replace("%(status)s", $formalLabel)
    $rendered = $rendered.Replace("%(clean_hotkey)s", "Alt+Q")
    $rendered = $rendered.Replace("%%LOCALAPPDATA%%", "%LOCALAPPDATA%")
    # Write UTF-8 with BOM so Windows XP Notepad renders Chinese cleanly.
    [System.IO.File]::WriteAllText($readmeDest, $rendered, (New-Object System.Text.UTF8Encoding($true)))
    Write-Host ("README_RENDERED: " + $readmeDest)
} else {
    $readmeTxt = Join-Path $root "dist\README_启动说明.txt"
    if (Test-Path -LiteralPath $readmeTxt) {
        Copy-Item -LiteralPath $readmeTxt -Destination $readmeDest -Force
    }
}

Zip-DirectoryWithVerify -FolderPath $releaseDir -ZipPath $programZip
$exeSha = Get-FileSha256Upper -Path $distExe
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

# Optional archive
if ($Archive) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $toolsDir "make_ai_archive.ps1") -OutputDir $parent -ReuseProgramZip $programZip
    if ($LASTEXITCODE -ne 0) { throw "RELEASE_FAIL: make_ai_archive.ps1 failed" }
}

# Optional git tag
if ($GitTag) {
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
