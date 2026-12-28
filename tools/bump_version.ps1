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

function Replace-VersionTokenAnchored {
    param(
        [string]$Line,
        [string]$OldValue,
        [string]$NewValue
    )
    $rx = '(?<![A-Za-z0-9.])' + [regex]::Escape($OldValue) + '(?![A-Za-z0-9.])'
    $eval = [System.Text.RegularExpressions.MatchEvaluator]{
        param($m)
        return $NewValue
    }
    return [regex]::Replace($Line, $rx, $eval)
}

function Update-DocHeaderAnchored {
    param(
        [string]$Content,
        [string]$DocName,
        [string]$OldVer,
        [string]$NewVer,
        [string]$OldProd,
        [string]$NewProd,
        [string]$OldExe,
        [string]$NewExe,
        [string]$SealedPattern,
        [string]$DevTag
    )
    # Match line tokens preserving exact line endings; only inspect top 15 header lines.
    $parts = [regex]::Split($Content, '(\r?\n)')
    $lineIdx = 0
    for ($i = 0; $i -lt $parts.Length; $i += 2) {
        $lineIdx++
        if ($lineIdx -gt 15) {
            break
        }
        $line = $parts[$i]
        $isCurrentVerLine = ($line -match '^>\s*(?:\*\*)?\u5F53\u524D\u7248\u672C(?:\*\*)?\s*[\uFF1A:]')
        $isH1TitleLine = ($DocName -ne "VERSION_SUMMARY.md" -and $DocName -ne "CHANGELOG.md" -and ($line -match '^#\s+'))
        if ($isH1TitleLine -or $isCurrentVerLine) {
            $newLine = $line
            $newLine = Replace-VersionTokenAnchored -Line $newLine -OldValue $OldVer -NewValue $NewVer
            $newLine = Replace-VersionTokenAnchored -Line $newLine -OldValue $OldExe -NewValue $NewExe
            $newLine = Replace-VersionTokenAnchored -Line $newLine -OldValue $OldProd -NewValue $NewProd
            if ($isCurrentVerLine) {
                $evalDev = [System.Text.RegularExpressions.MatchEvaluator]{
                    param($m)
                    return $DevTag
                }
                $newLine = [regex]::Replace($newLine, $SealedPattern, $evalDev)
            }
            $parts[$i] = $newLine
        }
    }
    return ($parts -join "")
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
$dateIso = [DateTime]::Now.ToString("yyyy-MM-dd")

if (Test-Path -LiteralPath $histFile) {
    $histRaw = [System.IO.File]::ReadAllText($histFile, [System.Text.Encoding]::UTF8)
    if ($histRaw.Trim().Length -gt 0) {
        $histObj = $histRaw | ConvertFrom-Json
        if ($null -ne $histObj -and $null -ne $histObj.PSObject.Properties[$targetVer]) {
            throw ("Target version " + $targetVer + " already exists (sealed) in release_history.json")
        }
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

$sealedPattern = '\u5DF2\u5C01\u7248\u6B63\u5F0F\u7248'
$devTag = [regex]::Unescape('\u5F00\u53D1\u8054\u8C03\u4E2D / \u672A\u5C01\u7248')

# Only update anchored header title / current-version declarations; never rewrite historical sections.
$docNames = @("README.md", "START_HERE_FOR_AI.md", "AI_HANDOFF.md", "AGENTS.md")
foreach ($dn in $docNames) {
    $dp = Join-Path $root $dn
    if (-not (Test-Path -LiteralPath $dp)) {
        Write-Host ("[BUMP WARN] Optional doc not found, skipping: " + $dn)
        continue
    }
    $dt = [System.IO.File]::ReadAllText($dp, [System.Text.Encoding]::UTF8)
    $updated = Update-DocHeaderAnchored -Content $dt -DocName $dn `
        -OldVer $oldVer -NewVer $targetVer `
        -OldProd $oldProd -NewProd $newProd `
        -OldExe $oldExe -NewExe $newExe `
        -SealedPattern $sealedPattern -DevTag $devTag
    if ($updated -ne $dt) {
        [void]$plan.Add([PSCustomObject]@{ Path = $dp; Content = $updated; Label = $dn })
    } else {
        Write-Host ("[BUMP INFO] No anchored header version line changed in: " + $dn)
    }
}

Write-Host ("[BUMP INFO] Preserved historical version sections in VERSION_SUMMARY.md / CHANGELOG.md; add a new " + $targetVer + " entry manually when ready.")

$pkgFile = Join-Path $root "package_info.json"
if (Test-Path -LiteralPath $pkgFile) {
    $pkgRaw = [System.IO.File]::ReadAllText($pkgFile, [System.Text.Encoding]::UTF8)
    $pkgObj = $pkgRaw | ConvertFrom-Json
    if ($null -ne $pkgObj.PSObject.Properties["product_version_label"]) { $pkgObj.product_version_label = $targetVer } else { Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "product_version_label" -Value $targetVer }
    if ($null -ne $pkgObj.PSObject.Properties["version"]) { $pkgObj.version = $targetVer }
    if ($null -ne $pkgObj.PSObject.Properties["product_version"]) { $pkgObj.product_version = $newProd } else { Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "product_version" -Value $newProd }
    if ($null -ne $pkgObj.PSObject.Properties["executable_version"]) { $pkgObj.executable_version = $newExe } else { Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "executable_version" -Value $newExe }
    if ($null -ne $pkgObj.PSObject.Properties["jdpaint_module_version"]) { $pkgObj.jdpaint_module_version = $newProd }
    if ($null -ne $pkgObj.PSObject.Properties["release_status"]) { $pkgObj.release_status = "unreleased_dev" } else { Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "release_status" -Value "unreleased_dev" }
    if ($null -ne $pkgObj.PSObject.Properties["release_status_label"]) { $pkgObj.release_status_label = $devTag } else { Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "release_status_label" -Value $devTag }
    if ($null -ne $pkgObj.PSObject.Properties["status"]) { $pkgObj.status = $devTag }
    if ($null -ne $pkgObj.PSObject.Properties["generated_date"]) { $pkgObj.generated_date = $dateIso } else { Add-Member -InputObject $pkgObj -MemberType NoteProperty -Name "generated_date" -Value $dateIso }
    $pkgJson = $pkgObj | ConvertTo-Json -Depth 10
    [void]$plan.Add([PSCustomObject]@{ Path = $pkgFile; Content = ($pkgJson + "`n"); Label = "package_info.json" })
} else {
    Write-Host "[BUMP WARN] package_info.json not found, skipping."
}

$smokeCs = Join-Path $root "tools\test_ui_part1\OffscreenSmokeTest.cs"
if (Test-Path -LiteralPath $smokeCs) {
    $st = [System.IO.File]::ReadAllText($smokeCs, [System.Text.Encoding]::UTF8)
    if ($st.Contains($oldVer) -or $st.Contains($oldProd)) {
        $stNew = Replace-VersionTokenAnchored -Line $st -OldValue $oldVer -NewValue $targetVer
        $stNew = Replace-VersionTokenAnchored -Line $stNew -OldValue $oldExe -NewValue $newExe
        $stNew = Replace-VersionTokenAnchored -Line $stNew -OldValue $oldProd -NewValue $newProd
        [void]$plan.Add([PSCustomObject]@{ Path = $smokeCs; Content = $stNew; Label = "tools\test_ui_part1\OffscreenSmokeTest.cs" })
    } else {
        Write-Host "[BUMP INFO] tools\test_ui_part1\OffscreenSmokeTest.cs uses VersionInfo.VERSION (no hardcoded literal)."
    }
}

foreach ($entry in $plan) {
    Write-Utf8Atomic -Path $entry.Path -Content $entry.Content
    Write-Host ("[BUMP OK] updated " + $entry.Label)
}

Write-Host ("BUMP_DONE: " + $oldVer + " -> " + $targetVer + " (product=" + $newProd + ", exe=" + $newExe + ", generated_date=" + $dateIso + ", status=unsealed)")
exit 0
