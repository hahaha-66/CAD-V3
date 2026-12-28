[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$To
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$verFile = Join-Path $root "src\Contracts\Version.cs"
$histFile = Join-Path $root "release_history.json"

function Write-Utf8Atomic {
    param(
        [string]$Path,
        [string]$Content
    )
    $parent = Split-Path -Parent $Path
    if ($parent -and (-not (Test-Path -LiteralPath $parent))) {
        New-Item -ItemType Directory -Force -Path $parent | Out-Null
    }
    $tmp = Join-Path $parent (".tmp_bump_" + [Guid]::NewGuid().ToString("N") + ".tmp")
    try {
        $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
        [System.IO.File]::WriteAllText($tmp, $Content, $utf8NoBom)
        if (Test-Path -LiteralPath $Path) {
            [System.IO.File]::Replace($tmp, $Path, $null)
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

function Parse-SemVer {
    param([string]$Ver)
    $m = [regex]::Match($Ver.Trim(), '^V(\d+)\.(\d+)\.(\d+)$')
    if (-not $m.Success) {
        throw ("Invalid version format (expected V<major>.<minor>.<patch>): " + $Ver)
    }
    return @{
        Major = [int]$m.Groups[1].Value
        Minor = [int]$m.Groups[2].Value
        Patch = [int]$m.Groups[3].Value
    }
}

function Compare-SemVer {
    param($A, $B)
    if ($A.Major -ne $B.Major) { return [Math]::Sign($A.Major - $B.Major) }
    if ($A.Minor -ne $B.Minor) { return [Math]::Sign($A.Minor - $B.Minor) }
    return [Math]::Sign($A.Patch - $B.Patch)
}

if (-not (Test-Path -LiteralPath $verFile)) {
    throw ("Missing version file: " + $verFile)
}

$vText = [System.IO.File]::ReadAllText($verFile, [System.Text.Encoding]::UTF8)
$mCur = [regex]::Match($vText, 'const\s+string\s+VERSION\s*=\s*"(V\d+\.\d+\.\d+)"')
if (-not $mCur.Success) {
    throw "Cannot find VERSION constant in src\Contracts\Version.cs"
}
$oldVer = $mCur.Groups[1].Value
$oldParsed = Parse-SemVer -Ver $oldVer
$oldProd = "" + $oldParsed.Major + "." + $oldParsed.Minor + "." + $oldParsed.Patch
$oldExe = $oldProd + ".0"

if ([string]::IsNullOrEmpty($To)) {
    $targetVer = "V" + $oldParsed.Major + "." + $oldParsed.Minor + "." + ($oldParsed.Patch + 1)
} else {
    $targetVer = $To.Trim()
}

$newParsed = Parse-SemVer -Ver $targetVer
if ((Compare-SemVer -A $newParsed -B $oldParsed) -le 0) {
    throw ("Target version " + $targetVer + " must be strictly greater than current version " + $oldVer)
}

$newProd = "" + $newParsed.Major + "." + $newParsed.Minor + "." + $newParsed.Patch
$newExe = $newProd + ".0"

if (Test-Path -LiteralPath $histFile) {
    $histRaw = [System.IO.File]::ReadAllText($histFile, [System.Text.Encoding]::UTF8)
    $histObj = $histRaw | ConvertFrom-Json
    if ($null -ne $histObj -and $null -ne $histObj.PSObject.Properties[$targetVer]) {
        throw ("Target version " + $targetVer + " already exists (sealed) in release_history.json")
    }
}

# Build replacement plan first before mutating any file
$plan = New-Object System.Collections.Generic.List[PSObject]

$newVText = $vText
$newVText = [regex]::Replace($newVText, '(const\s+string\s+VERSION\s*=\s*")[^"]+(")', ('${1}' + $targetVer + '${2}'))
$newVText = [regex]::Replace($newVText, '(const\s+string\s+PRODUCT_VERSION\s*=\s*")[^"]+(")', ('${1}' + $newProd + '${2}'))
$newVText = [regex]::Replace($newVText, '(const\s+string\s+EXECUTABLE_VERSION\s*=\s*")[^"]+(")', ('${1}' + $newExe + '${2}'))
if ($newVText -eq $vText) {
    throw "Failed to update version constants in src\Contracts\Version.cs"
}
[void]$plan.Add([PSCustomObject]@{ Path = $verFile; Content = $newVText; Label = "src\Contracts\Version.cs" })

$sealedTag = [regex]::Unescape('\u5DF2\u5C01\u7248\u6B63\u5F0F\u7248')
$devTag = [regex]::Unescape('\u5F00\u53D1\u8054\u8C03\u4E2D / \u672A\u5C01\u7248')

$docNames = @("README.md", "START_HERE_FOR_AI.md", "AI_HANDOFF.md", "VERSION_SUMMARY.md")
foreach ($dn in $docNames) {
    $dp = Join-Path $root $dn
    if (-not (Test-Path -LiteralPath $dp)) {
        Write-Host ("[BUMP WARN] Optional doc not found, skipping: " + $dn)
        continue
    }
    $dt = [System.IO.File]::ReadAllText($dp, [System.Text.Encoding]::UTF8)
    $updated = $dt.Replace($oldVer, $targetVer).Replace($oldExe, $newExe).Replace($oldProd, $newProd)
    $updated = $updated.Replace($sealedTag, $devTag)
    [void]$plan.Add([PSCustomObject]@{ Path = $dp; Content = $updated; Label = $dn })
}

$pkgFile = Join-Path $root "package_info.json"
if (Test-Path -LiteralPath $pkgFile) {
    $pkgRaw = [System.IO.File]::ReadAllText($pkgFile, [System.Text.Encoding]::UTF8)
    $pkgObj = $pkgRaw | ConvertFrom-Json
    if ($null -ne $pkgObj.PSObject.Properties["product_version_label"]) { $pkgObj.product_version_label = $targetVer } else { Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "product_version_label" -Value $targetVer }
    if ($null -ne $pkgObj.PSObject.Properties["version"]) { $pkgObj.version = $targetVer }
    if ($null -ne $pkgObj.PSObject.Properties["product_version"]) { $pkgObj.product_version = $newProd } else { Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "product_version" -Value $newProd }
    if ($null -ne $pkgObj.PSObject.Properties["executable_version"]) { $pkgObj.executable_version = $newExe } else { Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "executable_version" -Value $newExe }
    if ($null -ne $pkgObj.PSObject.Properties["jdpaint_module_version"]) { $pkgObj.jdpaint_module_version = $newProd }
    if ($null -ne $pkgObj.PSObject.Properties["release_status"]) { $pkgObj.release_status = "unreleased_dev" }
    if ($null -ne $pkgObj.PSObject.Properties["release_status_label"]) { $pkgObj.release_status_label = $devTag }
    if ($null -ne $pkgObj.PSObject.Properties["status"]) { $pkgObj.status = $devTag }
    $pkgJson = $pkgObj | ConvertTo-Json -Depth 10
    [void]$plan.Add([PSCustomObject]@{ Path = $pkgFile; Content = ($pkgJson + "`n"); Label = "package_info.json" })
} else {
    Write-Host "[BUMP WARN] package_info.json not found, skipping."
}

$smokeCs = Join-Path $root "tools\test_ui_part1\OffscreenSmokeTest.cs"
if (Test-Path -LiteralPath $smokeCs) {
    $st = [System.IO.File]::ReadAllText($smokeCs, [System.Text.Encoding]::UTF8)
    if ($st.Contains($oldVer) -or $st.Contains($oldProd)) {
        $stNew = $st.Replace($oldVer, $targetVer).Replace($oldExe, $newExe).Replace($oldProd, $newProd)
        [void]$plan.Add([PSCustomObject]@{ Path = $smokeCs; Content = $stNew; Label = "tools\test_ui_part1\OffscreenSmokeTest.cs" })
    } else {
        Write-Host "[BUMP INFO] tools\test_ui_part1\OffscreenSmokeTest.cs uses VersionInfo.VERSION (no hardcoded literal)."
    }
}

foreach ($entry in $plan) {
    Write-Utf8Atomic -Path $entry.Path -Content $entry.Content
    Write-Host ("[BUMP OK] updated " + $entry.Label)
}

Write-Host ("BUMP_DONE: " + $oldVer + " -> " + $targetVer + " (product=" + $newProd + ", exe=" + $newExe + ", status=unsealed)")
exit 0
