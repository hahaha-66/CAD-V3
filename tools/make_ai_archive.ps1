[CmdletBinding()]
param(
    [string]$OutputDir,
    [string]$ReuseProgramZip
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir

if ([string]::IsNullOrEmpty($OutputDir)) {
    $OutputDir = Join-Path $root "releases"
}
if (-not (Test-Path -LiteralPath $OutputDir)) {
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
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

function Test-ZipIntegrity {
    param([string]$ZipPath)
    $zf = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    $buf = New-Object byte[] 65536
    $count = 0
    try {
        foreach ($entry in $zf.Entries) {
            $stream = $entry.Open()
            try {
                while (($stream.Read($buf, 0, $buf.Length)) -gt 0) {
                    # Decompress fully to verify CRC/stream integrity
                }
            } finally {
                $stream.Close()
            }
            $count++
        }
    } finally {
        $zf.Dispose()
    }
    return $count
}

function Should-ExcludeRelPath {
    param([string]$RelPath)
    $norm = $RelPath.Replace("\", "/")
    $parts = $norm -split '/'
    foreach ($p in $parts) {
        if ($p -eq ".git" -or $p -eq "__pycache__" -or $p -eq ".idea" -or $p -eq ".vscode") {
            return $true
        }
    }
    if ($norm -imatch '^(build|dist|releases)/') { return $true }
    if ($norm -imatch '^current_task\.md$') { return $true }
    if ($norm -match '^tests/golden/') { return $true }
    if ($norm -match '^tests/live/fixtures/real_dwg/') { return $true }
    if ($norm -match '^tools/test_[^/]+/(out|shots)/') { return $true }
    if ($norm -match '^tools/test_[^/]+/compare_report\.txt$') { return $true }
    if ($norm -match '^tools/probe_[^/]+/') { return $true }
    if ($norm -match '^tools/(test|probe)_[^/]+/.*\.(exe|dll|pdb)$') { return $true }
    if ($norm -match '\.(pyc|pyo|tmp|log|zip)$') { return $true }

    $leaf = $parts[$parts.Length - 1].ToLowerInvariant()
    if ($leaf -eq "settings.json" -or $leaf -eq "settings.json.bak") { return $true }
    if ($leaf -eq "archive_manifest_sha256.txt") { return $true }
    if ($leaf -eq "gui_settings.json" -or $leaf -eq "gui_settings.json.bak") { return $true }
    if ($leaf.StartsWith("gui_settings_") -and ($leaf.EndsWith(".json") -or $leaf.EndsWith(".json.bak"))) { return $true }
    return $false
}

$verFile = Join-Path $root "src\Contracts\Version.cs"
$vText = [System.IO.File]::ReadAllText($verFile, [System.Text.Encoding]::UTF8)
$mV = [regex]::Match($vText, 'const\s+string\s+VERSION\s*=\s*"([^"]+)"')
if (-not $mV.Success) {
    throw "Cannot find VERSION in src\Contracts\Version.cs"
}
$verLabel = $mV.Groups[1].Value
$dateStr = [DateTime]::Now.ToString("yyyyMMdd")
$archiveLabel = [regex]::Unescape('AI\u4EA4\u63A5\u4E0E\u7A0B\u5E8F\u5B58\u6863')
$pluginLabel = [regex]::Unescape('CAD\u63D2\u4EF6')
$zipName = $pluginLabel + "_" + $verLabel + "_" + $archiveLabel + "_" + $dateStr + ".zip"
$zipPath = Join-Path $OutputDir $zipName
$rootEntryName = [System.IO.Path]::GetFileName($root)

$allFiles = Get-ChildItem -LiteralPath $root -Recurse -File -Force | Sort-Object FullName
$selected = New-Object System.Collections.Generic.List[PSObject]
foreach ($f in $allFiles) {
    $rel = $f.FullName.Substring($root.Length + 1).Replace("\", "/")
    if (Should-ExcludeRelPath -RelPath $rel) { continue }
    [void]$selected.Add([PSCustomObject]@{
        FullPath = $f.FullName
        RelPath = $rel
        Length = $f.Length
    })
}

if ($selected.Count -eq 0) {
    throw "No files selected for AI archive."
}

$tmpZip = $zipPath + ".tmp"
if (Test-Path -LiteralPath $tmpZip) {
    Remove-Item -LiteralPath $tmpZip -Force
}

$manifestLines = New-Object System.Collections.Generic.List[string]
[void]$manifestLines.Add("# ARCHIVE_MANIFEST_SHA256")
[void]$manifestLines.Add("# version=" + $verLabel + " date=" + $dateStr)

$archive = [System.IO.Compression.ZipFile]::Open($tmpZip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($item in $selected) {
        $entryPath = $rootEntryName + "/" + $item.RelPath
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive,
            $item.FullPath,
            $entryPath,
            [System.IO.Compression.CompressionLevel]::Optimal
        )
        $sha = Get-FileSha256Upper -Path $item.FullPath
        [void]$manifestLines.Add($sha + "  " + $item.Length + "  " + $item.RelPath)
    }

    $manifestEntry = $archive.CreateEntry($rootEntryName + "/ARCHIVE_MANIFEST_SHA256.txt", [System.IO.Compression.CompressionLevel]::Optimal)
    $ms = $manifestEntry.Open()
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $manifestBytes = $utf8NoBom.GetBytes(($manifestLines -join "`n") + "`n")
    try {
        $ms.Write($manifestBytes, 0, $manifestBytes.Length)
    } finally {
        $ms.Close()
    }
} finally {
    $archive.Dispose()
}

if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
Move-Item -LiteralPath $tmpZip -Destination $zipPath -Force

$verifiedEntries = Test-ZipIntegrity -ZipPath $zipPath
$zipSha = Get-FileSha256Upper -Path $zipPath
$zipInfo = Get-Item -LiteralPath $zipPath

# Refresh package_info.json
$pkgPath = Join-Path $root "package_info.json"
$pkgObj = $null
if (Test-Path -LiteralPath $pkgPath) {
    $pkgObj = [System.IO.File]::ReadAllText($pkgPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
} else {
    $pkgObj = New-Object PSObject
    Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "product_version_label" -Value $verLabel
}

function Set-JsonProp {
    param($Obj, [string]$Name, $Value)
    if ($null -ne $Obj.PSObject.Properties[$Name]) {
        $Obj.$Name = $Value
    } else {
        Add-Member -InputObject $Obj -MemberType NoteProperty -Name $Name -Value $Value
    }
}

Set-JsonProp -Obj $pkgObj -Name "ai_archive_name" -Value $zipName
Set-JsonProp -Obj $pkgObj -Name "ai_archive_bytes" -Value $zipInfo.Length
Set-JsonProp -Obj $pkgObj -Name "ai_archive_sha256" -Value $zipSha
Set-JsonProp -Obj $pkgObj -Name "ai_archive_date" -Value $dateStr

if ($ReuseProgramZip -and (Test-Path -LiteralPath $ReuseProgramZip)) {
    $progInfo = Get-Item -LiteralPath $ReuseProgramZip
    Set-JsonProp -Obj $pkgObj -Name "program_zip_name" -Value $progInfo.Name
    Set-JsonProp -Obj $pkgObj -Name "program_zip_bytes" -Value $progInfo.Length
    Set-JsonProp -Obj $pkgObj -Name "program_zip_sha256" -Value (Get-FileSha256Upper -Path $ReuseProgramZip)
}

$utf8Out = New-Object System.Text.UTF8Encoding($false)
$pkgTmp = $pkgPath + ".tmp"
[System.IO.File]::WriteAllText($pkgTmp, (($pkgObj | ConvertTo-Json -Depth 10) + "`n"), $utf8Out)
if (Test-Path -LiteralPath $pkgPath) {
    [System.IO.File]::Replace($pkgTmp, $pkgPath, [System.Management.Automation.Language.NullString]::Value)
} else {
    Move-Item -LiteralPath $pkgTmp -Destination $pkgPath -Force
}

Write-Host ("AI_ARCHIVE_OK: path=" + $zipPath + " entries=" + $verifiedEntries + " bytes=" + $zipInfo.Length + " sha256=" + $zipSha)
exit 0
