[CmdletBinding()]
param(
    [switch]$Verify,
    [switch]$Write,
    [string]$WaiveReason,
    [int]$ExeE2ECases = 18,
    [string[]]$ScreenshotPaths,
    [string]$Notes
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$receiptPath = Join-Path $root "build\state\xp_pass_receipt.json"

function Get-FileSha256Hex {
    param([string]$Path)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $fs = [System.IO.File]::OpenRead($Path)
    try {
        $hashBytes = $sha.ComputeHash($fs)
    } finally {
        $fs.Close()
        $sha.Clear()
    }
    return ([System.BitConverter]::ToString($hashBytes).Replace("-", "").ToLowerInvariant())
}

function Get-CombinedSha256 {
    param([string[]]$RelPaths)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $ms = New-Object System.IO.MemoryStream
    try {
        foreach ($rel in ($RelPaths | Sort-Object)) {
            $full = Join-Path $root ($rel.Replace("/", "\"))
            if (-not (Test-Path -LiteralPath $full)) {
                throw ("Missing file for fingerprint: " + $rel)
            }
            $header = [System.Text.Encoding]::UTF8.GetBytes($rel + "`n")
            $ms.Write($header, 0, $header.Length)
            $bytes = [System.IO.File]::ReadAllBytes($full)
            $ms.Write($bytes, 0, $bytes.Length)
            $ms.WriteByte(10)
        }
        $ms.Position = 0
        $hashBytes = $sha.ComputeHash($ms)
        return ([System.BitConverter]::ToString($hashBytes).Replace("-", "").ToLowerInvariant())
    } finally {
        $ms.Dispose()
        $sha.Clear()
    }
}

function Get-SourceSha256 {
    $srcDir = Join-Path $root "src"
    if (-not (Test-Path -LiteralPath $srcDir)) {
        throw "Missing src directory"
    }
    $rels = @()
    foreach ($f in (Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs" | Sort-Object FullName)) {
        $rels += $f.FullName.Substring($root.Length + 1).Replace("\", "/")
    }
    return Get-CombinedSha256 -RelPaths $rels
}

function Get-BuildInputsSha256 {
    return Get-CombinedSha256 -RelPaths @("build.ps1", "tools/parity_gate.ps1", "README_TEMPLATE.txt")
}

function Get-VersionTriple {
    $verFile = Join-Path $root "src\Contracts\Version.cs"
    if (-not (Test-Path -LiteralPath $verFile)) {
        throw "Missing src\Contracts\Version.cs"
    }
    $text = [System.IO.File]::ReadAllText($verFile, [System.Text.Encoding]::UTF8)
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

function Write-JsonAtomic {
    param(
        [string]$Path,
        [string]$Json
    )
    $parent = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Force -Path $parent | Out-Null
    }
    $tmp = Join-Path $parent (".tmp_receipt_" + [Guid]::NewGuid().ToString("N") + ".json")
    try {
        $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
        [System.IO.File]::WriteAllText($tmp, $Json, $utf8NoBom)
        if (Test-Path -LiteralPath $Path) {
            [System.IO.File]::Replace($tmp, $Path, [System.Management.Automation.Language.NullString]::Value)
        } else {
            Move-Item -LiteralPath $tmp -Destination $Path -Force
        }
    } catch {
        if (Test-Path -LiteralPath $tmp) {
            Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
        }
        throw
    }
}

if ((-not $Verify) -and (-not $Write)) {
    Write-Host "Usage: tools\xp_receipt.ps1 <-Verify|-Write> [-WaiveReason <text>] [-ExeE2ECases <n>] [-ScreenshotPaths <paths>] [-Notes <text>]"
    exit 2
}

$ver = Get-VersionTriple
$srcHash = Get-SourceSha256
$buildHash = Get-BuildInputsSha256

if ($Write) {
    $shotsObj = New-Object PSObject
    if ($ScreenshotPaths) {
        foreach ($sp in $ScreenshotPaths) {
            if (-not $sp) { continue }
            $full = $sp
            if (-not [System.IO.Path]::IsPathRooted($full)) {
                $full = Join-Path $root $sp
            }
            if (-not (Test-Path -LiteralPath $full)) {
                throw ("Screenshot not found: " + $full)
            }
            $name = [System.IO.Path]::GetFileName($full)
            $hash = Get-FileSha256Hex -Path $full
            Add-Member -InputObject $shotsObj -MemberType NoteProperty -Name $name -Value ([PSCustomObject]@{
                path = $full
                sha256 = $hash
            })
        }
    }

    $payload = [PSCustomObject]@{
        VERSION = $ver.VERSION
        PRODUCT_VERSION = $ver.PRODUCT_VERSION
        EXECUTABLE_VERSION = $ver.EXECUTABLE_VERSION
        source_sha256 = $srcHash
        build_inputs_sha256 = $buildHash
        cleanup_ok = $true
        exe_e2e = [PSCustomObject]@{
            passed = ($ExeE2ECases -ge 18)
            cases = $ExeE2ECases
        }
        screenshots = $shotsObj
        notes = $(if ($Notes) { $Notes } else { "" })
        written_at_utc = [DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
    }
    $json = ($payload | ConvertTo-Json -Depth 10) + "`n"
    Write-JsonAtomic -Path $receiptPath -Json $json
    Write-Host ("XP_RECEIPT_WRITTEN: " + $receiptPath + " version=" + $ver.VERSION + " source_sha256=" + $srcHash)
    exit 0
}

# -Verify mode
if ($WaiveReason -and $WaiveReason.Trim().Length -ge 4) {
    Write-Host ("XP_RECEIPT_WAIVED: reason='" + $WaiveReason.Trim() + "' version=" + $ver.VERSION)
    exit 0
}
if ($WaiveReason -and $WaiveReason.Trim().Length -lt 4) {
    Write-Host "XP_RECEIPT_FAIL: -WaiveReason must be at least 4 characters."
    exit 1
}

if (-not (Test-Path -LiteralPath $receiptPath)) {
    Write-Host ("XP_RECEIPT_FAIL: Missing receipt file at " + $receiptPath)
    exit 1
}

$raw = [System.IO.File]::ReadAllText($receiptPath, [System.Text.Encoding]::UTF8)
$rec = $raw | ConvertFrom-Json
$errs = New-Object System.Collections.Generic.List[string]

if ([string]$rec.VERSION -ne $ver.VERSION) {
    [void]$errs.Add("VERSION mismatch: receipt=" + $rec.VERSION + " current=" + $ver.VERSION)
}
if ([string]$rec.PRODUCT_VERSION -ne $ver.PRODUCT_VERSION) {
    [void]$errs.Add("PRODUCT_VERSION mismatch: receipt=" + $rec.PRODUCT_VERSION + " current=" + $ver.PRODUCT_VERSION)
}
if ([string]$rec.EXECUTABLE_VERSION -ne $ver.EXECUTABLE_VERSION) {
    [void]$errs.Add("EXECUTABLE_VERSION mismatch: receipt=" + $rec.EXECUTABLE_VERSION + " current=" + $ver.EXECUTABLE_VERSION)
}
if (([string]$rec.source_sha256).ToLowerInvariant() -ne $srcHash) {
    [void]$errs.Add("source_sha256 mismatch: receipt=" + $rec.source_sha256 + " current=" + $srcHash)
}
if (([string]$rec.build_inputs_sha256).ToLowerInvariant() -ne $buildHash) {
    [void]$errs.Add("build_inputs_sha256 mismatch: receipt=" + $rec.build_inputs_sha256 + " current=" + $buildHash)
}
if ($rec.cleanup_ok -ne $true) {
    [void]$errs.Add("cleanup_ok is not true")
}
if ($null -eq $rec.exe_e2e -or $rec.exe_e2e.passed -ne $true -or ([int]$rec.exe_e2e.cases) -lt 18) {
    [void]$errs.Add("exe_e2e did not pass with >=18 cases")
}

$requiredShots = @(
    "xp_exe_cad_home.png",
    "xp_exe_jd_home.png",
    "xp_exe_jd_toggled.png",
    "xp_exe_settings.png"
)
$hexRx = [regex]'^[0-9a-fA-F]{64}$'
if ($null -eq $rec.screenshots) {
    [void]$errs.Add("Missing screenshots object in receipt")
} else {
    $shotProps = @{}
    foreach ($prop in $rec.screenshots.PSObject.Properties) {
        $shotProps[$prop.Name] = $prop.Value
    }
    $checkedNames = @{}
    foreach ($reqKey in $requiredShots) {
        $altKey = [System.IO.Path]::GetFileNameWithoutExtension($reqKey)
        $matchedKey = $null
        if ($shotProps.ContainsKey($reqKey)) {
            $matchedKey = $reqKey
        } elseif ($shotProps.ContainsKey($altKey)) {
            $matchedKey = $altKey
        }
        if (-not $matchedKey) {
            [void]$errs.Add("Missing required screenshot in receipt: " + $reqKey)
            continue
        }
        $checkedNames[$matchedKey] = $true
        $entry = $shotProps[$matchedKey]
        $recSha = [string]$entry.sha256
        if (-not $hexRx.IsMatch($recSha)) {
            [void]$errs.Add("Invalid screenshot sha256 for " + $matchedKey)
            continue
        }
        $p = [string]$entry.path
        if (-not $p) {
            [void]$errs.Add("Missing screenshot path for " + $matchedKey)
            continue
        }
        if (-not (Test-Path -LiteralPath $p)) {
            [void]$errs.Add("Screenshot file missing on disk for " + $matchedKey + ": " + $p)
            continue
        }
        $actualSha = Get-FileSha256Hex -Path $p
        if ($actualSha -ne $recSha.ToLowerInvariant()) {
            [void]$errs.Add("Screenshot sha256 mismatch for " + $matchedKey)
        }
    }
    foreach ($prop in $rec.screenshots.PSObject.Properties) {
        if ($checkedNames.ContainsKey($prop.Name)) {
            continue
        }
        $entry = $prop.Value
        $recSha = [string]$entry.sha256
        if (-not $hexRx.IsMatch($recSha)) {
            [void]$errs.Add("Invalid screenshot sha256 for " + $prop.Name)
            continue
        }
        $p = [string]$entry.path
        if (-not $p) {
            [void]$errs.Add("Missing screenshot path for " + $prop.Name)
            continue
        }
        if (-not (Test-Path -LiteralPath $p)) {
            [void]$errs.Add("Screenshot file missing on disk for " + $prop.Name + ": " + $p)
            continue
        }
        $actualSha = Get-FileSha256Hex -Path $p
        if ($actualSha -ne $recSha.ToLowerInvariant()) {
            [void]$errs.Add("Screenshot sha256 mismatch for " + $prop.Name)
        }
    }
}

if ($errs.Count -gt 0) {
    foreach ($e in $errs) {
        Write-Host ("XP_RECEIPT_FAIL: " + $e)
    }
    exit 1
}

Write-Host ("XP_RECEIPT_OK: version=" + $ver.VERSION + " cases=" + $rec.exe_e2e.cases + " source_sha256=" + $srcHash)
exit 0
