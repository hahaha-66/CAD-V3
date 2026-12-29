[CmdletBinding()]
param(
    [switch]$SkipGates,
    [switch]$AllowSealed,
    [switch]$Incremental
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"

if (-not (Test-Path -LiteralPath $csc)) {
    throw "Missing .NET 2.0 csc.exe: $csc"
}

function Get-FileSha256Upper {
    param([string]$Path)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $stream = [System.IO.File]::OpenRead($Path)
    try {
        $hashBytes = $sha.ComputeHash($stream)
    }
    finally {
        $stream.Close()
        $sha.Clear()
    }
    return ([System.BitConverter]::ToString($hashBytes).Replace("-", "").ToUpperInvariant())
}

function Get-CombinedSha256Lower {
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
    }
    finally {
        $ms.Dispose()
        $sha.Clear()
    }
}

function Get-SourceSha256Lower {
    $srcDir = Join-Path $root "src"
    if (-not (Test-Path -LiteralPath $srcDir)) {
        throw "Missing src directory: $srcDir"
    }
    $rels = @()
    foreach ($f in (Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs" | Sort-Object FullName)) {
        $rels += $f.FullName.Substring($root.Length + 1).Replace("\", "/")
    }
    return Get-CombinedSha256Lower -RelPaths $rels
}

function Get-BuildInputsSha256Lower {
    return Get-CombinedSha256Lower -RelPaths @("build.ps1", "tools/parity_gate.ps1", "README_TEMPLATE.txt")
}

function Write-Utf8Atomic {
    param(
        [string]$Path,
        [string]$Content
    )
    $parentDir = Split-Path -Parent $Path
    if ($parentDir -and (-not (Test-Path -LiteralPath $parentDir))) {
        New-Item -ItemType Directory -Force -Path $parentDir | Out-Null
    }
    $tmp = Join-Path $parentDir (".tmp_build_" + [Guid]::NewGuid().ToString("N") + ".tmp")
    try {
        [System.IO.File]::WriteAllText($tmp, $Content, (New-Object System.Text.UTF8Encoding($false)))
        if (Test-Path -LiteralPath $Path) {
            [System.IO.File]::Replace($tmp, $Path, [System.Management.Automation.Language.NullString]::Value)
        } else {
            Move-Item -LiteralPath $tmp -Destination $Path -Force
        }
    }
    catch {
        if (Test-Path -LiteralPath $tmp) {
            Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
        }
        throw
    }
}

function Escape-CSharpStringLiteral {
    param([string]$Value)
    return $Value.Replace("\", "\\").Replace('"', '\"')
}

# Parse version triple from single source of truth
$verFile = Join-Path $root "src\Contracts\Version.cs"
if (-not (Test-Path -LiteralPath $verFile)) {
    throw "Missing src\Contracts\Version.cs"
}
$verText = [System.IO.File]::ReadAllText($verFile, [System.Text.Encoding]::UTF8)
$mV = [regex]::Match($verText, 'const\s+string\s+VERSION\s*=\s*"([^"]+)"')
$mP = [regex]::Match($verText, 'const\s+string\s+PRODUCT_VERSION\s*=\s*"([^"]+)"')
$mE = [regex]::Match($verText, 'const\s+string\s+EXECUTABLE_VERSION\s*=\s*"([^"]+)"')
if ((-not $mV.Success) -or (-not $mP.Success) -or (-not $mE.Success)) {
    throw "Cannot parse version triple from src\Contracts\Version.cs"
}
$verLabel = $mV.Groups[1].Value
$prodVer = $mP.Groups[1].Value
$exeVer = $mE.Groups[1].Value

# Sealed-version lock: block rebuilding over an already sealed release unless -AllowSealed is passed
$histPath = Join-Path $root "release_history.json"
if (Test-Path -LiteralPath $histPath) {
    $histRaw = [System.IO.File]::ReadAllText($histPath, [System.Text.Encoding]::UTF8)
    if ($histRaw.Trim().Length -gt 0) {
        $histObj = $histRaw | ConvertFrom-Json
        if ($null -ne $histObj -and $null -ne $histObj.PSObject.Properties[$verLabel] -and (-not $AllowSealed)) {
            throw ("BUILD_BLOCKED: Version " + $verLabel + " is already sealed in release_history.json. Run tools\bump_version.ps1 first (or pass -AllowSealed to override explicitly).")
        }
    }
}

$buildDir = Join-Path $root "build"
$genDir = Join-Path $buildDir "gen"
$stateDir = Join-Path $buildDir "state"
$distDir = Join-Path $root "dist"
foreach ($dir in @($buildDir, $genDir, $stateDir, $distDir)) {
    if (-not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
    }
}

$engineDll = Join-Path $buildDir "PureCS.Engine.dll"
$hostExeName = "CAD" + [char]0x63D2 + [char]0x4EF6 + ".exe"
$hostExe = Join-Path $distDir $hostExeName
$legacyHostExe = Join-Path $distDir "PureCS.exe"
$lastBuildPath = Join-Path $stateDir "last_test_build.json"

# Fast incremental exit when version, source/build fingerprints, and artifact SHA256 all match
if ($Incremental) {
    if ((Test-Path -LiteralPath $lastBuildPath) -and (Test-Path -LiteralPath $engineDll) -and (Test-Path -LiteralPath $hostExe)) {
        $lb = $null
        try {
            $lb = [System.IO.File]::ReadAllText($lastBuildPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
        }
        catch {
            Write-Host ("[BUILD WARN] Incremental state parse failed, rebuilding: " + $_.Exception.Message)
        }
        if ($null -ne $lb) {
            $curSrcSha = Get-SourceSha256Lower
            $curBuildInputsSha = Get-BuildInputsSha256Lower
            $recVer = [string]$lb.version
            $recSrcSha = ([string]$lb.source_sha256).ToLowerInvariant()
            $recInputsSha = ([string]$lb.build_inputs_sha256).ToLowerInvariant()
            $recEngineSha = ([string]$lb.engine_sha256).ToUpperInvariant()
            $recHostSha = ([string]$lb.host_sha256).ToUpperInvariant()
            if ($recVer -eq $verLabel -and
                $recSrcSha.Length -gt 0 -and $recSrcSha -eq $curSrcSha -and
                $recInputsSha.Length -gt 0 -and $recInputsSha -eq $curBuildInputsSha) {
                $curEngineSha = Get-FileSha256Upper -Path $engineDll
                $curHostSha = Get-FileSha256Upper -Path $hostExe
                if ($recEngineSha.Length -gt 0 -and $recEngineSha -eq $curEngineSha -and
                    $recHostSha.Length -gt 0 -and $recHostSha -eq $curHostSha) {
                    Write-Host ("BUILD_INCREMENTAL_HIT version=" + $verLabel + " source_sha256=" + $curSrcSha + " engine_sha256=" + $curEngineSha + " host_sha256=" + $curHostSha)
                    exit 0
                }
            }
        }
    }
    Write-Host "BUILD_INFO incremental=miss (full rebuild)"
}

# Resolve AutoCAD 2007 managed reference directory without hardcoding a single path
$acadCandidates = New-Object System.Collections.Generic.List[string]
if ($env:ACAD_DIR -and $env:ACAD_DIR.Trim().Length -gt 0) {
    [void]$acadCandidates.Add($env:ACAD_DIR.Trim())
}
if ($env:ACAD2007_DIR -and $env:ACAD2007_DIR.Trim().Length -gt 0) {
    [void]$acadCandidates.Add($env:ACAD2007_DIR.Trim())
}
[void]$acadCandidates.Add("C:\Program Files (x86)\AutoCAD 2007")
[void]$acadCandidates.Add("C:\Program Files\AutoCAD 2007")

$acadRoot = ""
$acdbmgd = ""
$acmgd = ""
foreach ($candidate in $acadCandidates) {
    $candDb = Join-Path $candidate "acdbmgd.dll"
    $candUi = Join-Path $candidate "acmgd.dll"
    if ((Test-Path -LiteralPath $candDb) -and (Test-Path -LiteralPath $candUi)) {
        $acadRoot = $candidate
        $acdbmgd = $candDb
        $acmgd = $candUi
        break
    }
}
if (-not $acadRoot) {
    throw ("Missing AutoCAD 2007 managed references (acdbmgd.dll / acmgd.dll). Checked: " + ($acadCandidates -join "; "))
}
Write-Host ("BUILD_INFO acad_root=" + $acadRoot + " version=" + $verLabel + " exe_ver=" + $exeVer)

# Generate PE version metadata outside src\ so static_check orphan check is unaffected
$asmVerFile = Join-Path $genDir "AssemblyVersionInfo.cs"
$escExeVer = Escape-CSharpStringLiteral -Value $exeVer
$escInfoVer = Escape-CSharpStringLiteral -Value $prodVer
$asmVerContent = @"
using System.Reflection;

[assembly: AssemblyTitle("CAD\u63D2\u4EF6")]
[assembly: AssemblyProduct("CAD\u63D2\u4EF6")]
[assembly: AssemblyVersion("$escExeVer")]
[assembly: AssemblyFileVersion("$escExeVer")]
[assembly: AssemblyInformationalVersion("$escInfoVer")]
"@
[System.IO.File]::WriteAllText($asmVerFile, $asmVerContent, [System.Text.Encoding]::ASCII)

$engineSourceDirs = @(
    "src\Contracts",
    "src\Infra\Storage",
    "src\Infra\Cad",
    "src\Infra\Graphics",
    "src\Core\Bh",
    "src\Core\Inset",
    "src\Core\Cut",
    "src\Core\Align",
    "src\Core\Layout",
    "src\Core\Dimension",
    "src\Core\Overlap",
    "src\Core\Impurity",
    "src\Tasks\Common", # Auto-collects CadScanner.cs, CadScanner.Part2.cs, DimAssocProtector.cs, CadEntityUtils.cs
    "src\Tasks",
    "src\App",
    "src\App\Engine"
)
$engineSources = @()
foreach ($relativeDir in $engineSourceDirs) {
    $sourceDir = Join-Path $root $relativeDir
    if (-not (Test-Path -LiteralPath $sourceDir)) {
        throw "Missing engine source directory: $sourceDir"
    }
    $found = @(Get-ChildItem -LiteralPath $sourceDir -Filter "*.cs" |
        Sort-Object FullName)
    foreach ($file in $found) {
        $engineSources += $file.FullName
    }
}
if ($engineSources.Count -eq 0) {
    throw "No engine C# sources found under $root\src"
}
$engineSources += $asmVerFile

$engineArgs = @(
    "/nologo",
    "/target:library",
    "/platform:x86",
    "/warn:4",
    "/warnaserror+",
    "/optimize+",
    "/codepage:65001",
    "/r:System.dll",
    "/r:System.Drawing.dll",
    "/r:$acdbmgd",
    "/r:$acmgd",
    "/out:$engineDll"
)
foreach ($src in $engineSources) {
    $engineArgs += $src
}

$engineOutput = & $csc @engineArgs 2>&1
$engineExit = $LASTEXITCODE
$engineLines = @()
foreach ($line in $engineOutput) {
    $engineLines += [string]$line
}
foreach ($line in $engineLines) {
    Write-Host $line
}
if ($engineExit -ne 0) {
    throw "Engine compile failed (exit $engineExit)"
}
if (@($engineLines | Where-Object { $_ -match "warning CS\d+" }).Count -gt 0) {
    throw "Engine compile produced warnings"
}

$engineHash = Get-FileSha256Upper -Path $engineDll

$genFile = Join-Path $genDir "EmbeddedPluginHash.cs"
$genContent = @"
namespace PureCS.Host
{
    internal static class EmbeddedPluginHash
    {
        internal const string Sha256 = "$engineHash";
    }
}
"@
[System.IO.File]::WriteAllText($genFile, $genContent, [System.Text.Encoding]::ASCII)

$hostSources = @()
$hostSourceDirs = @(
    "src\Contracts",
    "src\Infra\Storage"
)
foreach ($relativeDir in $hostSourceDirs) {
    $sourceDir = Join-Path $root $relativeDir
    if (-not (Test-Path -LiteralPath $sourceDir)) {
        throw "Missing host source directory: $sourceDir"
    }
    foreach ($file in (Get-ChildItem -LiteralPath $sourceDir -Filter "*.cs" | Sort-Object FullName)) {
        $hostSources += $file.FullName
    }
}
$hostExplicitFiles = @(
    "src\App\AppStateMachine.cs",
    "src\App\SettingsService.cs",
    "src\App\TaskRegistry.cs"
)
foreach ($relativeFile in $hostExplicitFiles) {
    $fullFile = Join-Path $root $relativeFile
    if (-not (Test-Path -LiteralPath $fullFile)) {
        throw "Missing host source file: $fullFile"
    }
    $hostSources += $fullFile
}
$hostMoreDirs = @(
    "src\Jdpaint",
    "src\Ui",
    "src\Ui\Controls",
    "src\Ui\Jdpaint",
    "src\App\Host"
)
foreach ($relativeDir in $hostMoreDirs) {
    $sourceDir = Join-Path $root $relativeDir
    if (-not (Test-Path -LiteralPath $sourceDir)) {
        throw "Missing host source directory: $sourceDir"
    }
    foreach ($file in (Get-ChildItem -LiteralPath $sourceDir -Filter "*.cs" | Sort-Object FullName)) {
        $hostSources += $file.FullName
    }
}
$hostSources += $genFile
$hostSources += $asmVerFile
$hostSources = @($hostSources | Select-Object -Unique)
if ($hostSources.Count -eq 0) {
    throw "No host C# sources found under $root\src"
}

$hostArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:x86",
    "/warn:4",
    "/warnaserror+",
    "/optimize+",
    "/codepage:65001",
    "/r:System.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Xml.dll",
    "/out:$hostExe",
    ("/resource:" + $engineDll + ",PureCS.Engine.dll")
)
foreach ($src in $hostSources) {
    $hostArgs += $src
}

$hostOutput = & $csc @hostArgs 2>&1
$hostExit = $LASTEXITCODE
$hostLines = @()
foreach ($line in $hostOutput) {
    $hostLines += [string]$line
}
foreach ($line in $hostLines) {
    Write-Host $line
}
if ($hostExit -ne 0) {
    throw "Host compile failed (exit $hostExit)"
}
if (@($hostLines | Where-Object { $_ -match "warning CS\d+" }).Count -gt 0) {
    throw "Host compile produced warnings"
}

# Verify embedded PureCS.Engine.dll resource stream matches build\PureCS.Engine.dll SHA256
# Uses Assembly.Load(byte[]) (non-locking, allows repeated runs in the same PowerShell session)
$hostBytesForCheck = [System.IO.File]::ReadAllBytes($hostExe)
$hostAsmCheck = [System.Reflection.Assembly]::Load($hostBytesForCheck)
$resStream = $hostAsmCheck.GetManifestResourceStream("PureCS.Engine.dll")
if ($null -eq $resStream) {
    throw ("Embedded resource check failed: missing 'PureCS.Engine.dll' in " + $hostExe)
}
$resShaObj = [System.Security.Cryptography.SHA256]::Create()
try {
    $resHashBytes = $resShaObj.ComputeHash($resStream)
}
finally {
    $resStream.Close()
    $resShaObj.Clear()
}
$embeddedEngineHash = ([System.BitConverter]::ToString($resHashBytes).Replace("-", "").ToUpperInvariant())
if ($embeddedEngineHash -ne $engineHash) {
    throw ("Embedded resource SHA256 mismatch: embedded=" + $embeddedEngineHash + " expected=" + $engineHash)
}
Write-Host ("BUILD_VERIFY embedded_engine_sha256=" + $embeddedEngineHash + " match=OK")

if (Test-Path -LiteralPath $legacyHostExe) {
    Remove-Item -LiteralPath $legacyHostExe -Force
    Write-Host ("CLEANUP_OK removed=" + $legacyHostExe)
}

if (-not $SkipGates) {
    & (Join-Path $root "tools\parity_gate.ps1")
    if ($LASTEXITCODE -ne 0) {
        throw "Parity gate failed (exit $LASTEXITCODE)"
    }

    & (Join-Path $root "tools\arch_rules.ps1")
    if ($LASTEXITCODE -ne 0) {
        throw "Arch rules failed (exit $LASTEXITCODE)"
    }

    & (Join-Path $root "tools\static_check.ps1")
    if ($LASTEXITCODE -ne 0) {
        throw "Static check failed (exit $LASTEXITCODE)"
    }
} else {
    Write-Host "BUILD_INFO gates=skipped (-SkipGates)"
}

$engineInfo = Get-Item -LiteralPath $engineDll
$hostInfo = Get-Item -LiteralPath $hostExe
$hostHash = Get-FileSha256Upper -Path $hostExe
$srcSha = Get-SourceSha256Lower
$buildInputsSha = Get-BuildInputsSha256Lower

$lastBuildObj = [PSCustomObject]@{
    version = $verLabel
    product_version = $prodVer
    executable_version = $exeVer
    source_sha256 = $srcSha
    build_inputs_sha256 = $buildInputsSha
    engine_sha256 = $engineHash
    host_sha256 = $hostHash
    engine_bytes = $engineInfo.Length
    host_bytes = $hostInfo.Length
    built_at_utc = [DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
}
Write-Utf8Atomic -Path $lastBuildPath -Content (($lastBuildObj | ConvertTo-Json -Depth 5) + "`n")
Write-Host ("BUILD_STATE_OK path=" + $lastBuildPath)

Write-Host ("BUILD_OK engine=" + $engineDll + " bytes=" + $engineInfo.Length + " files=" + $engineSources.Count)
Write-Host ("BUILD_OK engine_sha256=" + $engineHash)
Write-Host ("BUILD_OK host=" + $hostExe + " bytes=" + $hostInfo.Length + " files=" + $hostSources.Count)
Write-Host ("BUILD_OK host_sha256=" + $hostHash)
Write-Host ("BUILD_OK source_sha256=" + $srcSha)
Write-Host ("BUILD_OK warnings=0 sha256=" + $engineHash)
exit 0
