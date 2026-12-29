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

function Get-FileMd5Lower {
    param([string]$Path)
    $md5 = [System.Security.Cryptography.MD5]::Create()
    $stream = [System.IO.File]::OpenRead($Path)
    try {
        $hashBytes = $md5.ComputeHash($stream)
    }
    finally {
        $stream.Close()
        $md5.Clear()
    }
    return ([System.BitConverter]::ToString($hashBytes).Replace("-", "").ToLowerInvariant())
}

function Get-SourceStats {
    $srcDir = Join-Path $root "src"
    if (-not (Test-Path -LiteralPath $srcDir)) {
        throw "Missing src directory: $srcDir"
    }
    $files = @(Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs" | Sort-Object FullName)
    $totalLines = 0
    foreach ($f in $files) {
        $lines = [System.IO.File]::ReadAllLines($f.FullName, [System.Text.Encoding]::UTF8)
        $totalLines += $lines.Length
    }
    return [PSCustomObject]@{
        FileCount = $files.Count
        TotalLines = $totalLines
    }
}

function Sync-AiHandoffBuildInfo {
    param(
        [PSObject]$BuildInfo
    )
    $handoffPath = Join-Path $root "AI_HANDOFF.md"
    if (-not (Test-Path -LiteralPath $handoffPath)) {
        throw ("Missing AI_HANDOFF.md: " + $handoffPath)
    }
    $beginMarker = "<!-- AUTO_BUILD_INFO:BEGIN -->"
    $endMarker = "<!-- AUTO_BUILD_INFO:END -->"
    $text = [System.IO.File]::ReadAllText($handoffPath, [System.Text.Encoding]::UTF8)

    $beginIdx = $text.IndexOf($beginMarker, [System.StringComparison]::Ordinal)
    if ($beginIdx -lt 0) {
        throw ("Missing begin marker in AI_HANDOFF.md: " + $beginMarker)
    }
    $beginSecondIdx = $text.IndexOf($beginMarker, $beginIdx + $beginMarker.Length, [System.StringComparison]::Ordinal)
    if ($beginSecondIdx -ge 0) {
        throw ("Duplicate begin marker in AI_HANDOFF.md: " + $beginMarker)
    }

    $endIdx = $text.IndexOf($endMarker, [System.StringComparison]::Ordinal)
    if ($endIdx -lt 0) {
        throw ("Missing end marker in AI_HANDOFF.md: " + $endMarker)
    }
    $endSecondIdx = $text.IndexOf($endMarker, $endIdx + $endMarker.Length, [System.StringComparison]::Ordinal)
    if ($endSecondIdx -ge 0) {
        throw ("Duplicate end marker in AI_HANDOFF.md: " + $endMarker)
    }
    if ($endIdx -le $beginIdx) {
        throw "Invalid marker order in AI_HANDOFF.md: END appears before BEGIN"
    }

    $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $inv = [System.Globalization.CultureInfo]::InvariantCulture
    $hostBytesFmt = [string]::Format($inv, "{0:N0}", [long]$BuildInfo.host_bytes)
    $engineBytesFmt = [string]::Format($inv, "{0:N0}", [long]$BuildInfo.engine_bytes)
    $totalLinesFmt = [string]::Format($inv, "{0:N0}", [long]$BuildInfo.cs_total_lines)

    $col1 = [regex]::Unescape('\u4EA7\u7269')
    $col2 = [regex]::Unescape('\u8DEF\u5F84')
    $col3 = [regex]::Unescape('\u4F53\u79EF')
    $col4 = [regex]::Unescape('\u6821\u9A8C\u503C')
    $lblHost = [regex]::Unescape('\u5355\u6587\u4EF6\u4FBF\u643A\u7248\u4E3B\u7A0B\u5E8F')
    $lblHostExe = if ($null -ne $BuildInfo.PSObject.Properties["host_exe_rel"] -and ([string]$BuildInfo.host_exe_rel).Trim().Length -gt 0) {
        ([string]$BuildInfo.host_exe_rel).Trim()
    } else {
        [regex]::Unescape('dist\\CAD\u63D2\u4EF6.exe')
    }
    $lblEngine = [regex]::Unescape('\u5185\u5D4C CAD \u5F15\u64CE DLL')
    $lblBytes = [regex]::Unescape('\u5B57\u8282')
    $colon = [regex]::Unescape('\uFF1A')
    $lblScale = [regex]::Unescape('\u6E90\u7801\u89C4\u6A21')
    $lblGe = [regex]::Unescape('\u4E2A')
    $lblSrcFile = [regex]::Unescape('\u6E90\u6587\u4EF6')
    $lblTotal = [regex]::Unescape('\u5171')
    $lblLine = [regex]::Unescape('\u884C')
    $lblAll = [regex]::Unescape('\u5168')
    $lblSingleStrict = [regex]::Unescape('\u5355\u6587\u4EF6\u4E25\u683C')
    $lblLe = [regex]::Unescape('\u2264')
    $lblZeroWarn = [regex]::Unescape('\u96F6\u8D85\u9650\u3001\u96F6\u7F16\u8BD1\u8B66\u544A')
    $lblBuildInfo = [regex]::Unescape('\u6784\u5EFA\u4FE1\u606F')
    $lblBuildTime = [regex]::Unescape('\u6784\u5EFA\u65F6\u95F4')
    $lblSrcFp = [regex]::Unescape('\u6E90\u7801\u6307\u7EB9')
    $dot = [regex]::Unescape('\u00B7')
    $comma = [regex]::Unescape('\uFF0C')
    $period = [regex]::Unescape('\u3002')
    $lparen = [regex]::Unescape('\uFF08')
    $rparen = [regex]::Unescape('\uFF09')

    $blockLines = @(
        $beginMarker,
        ("| " + $col1 + " | " + $col2 + " | " + $col3 + " | " + $col4 + " |"),
        "| :--- | :--- | ---: | :--- |",
        ("| " + $lblHost + " | ``" + $lblHostExe + "`` | ``" + $hostBytesFmt + "`` " + $lblBytes + " | MD5" + $colon + "``" + [string]$BuildInfo.host_md5 + "``<br>SHA256" + $colon + "``" + [string]$BuildInfo.host_sha256 + "`` |"),
        ("| " + $lblEngine + " | ``build\PureCS.Engine.dll`` | ``" + $engineBytesFmt + "`` " + $lblBytes + " | MD5" + $colon + "``" + [string]$BuildInfo.engine_md5 + "``<br>SHA256" + $colon + "``" + [string]$BuildInfo.engine_sha256 + "`` |"),
        "",
        ("- " + $lblScale + $colon + [string]$BuildInfo.cs_file_count + " " + $lblGe + " ``.cs`` " + $lblSrcFile + $lparen + $lblTotal + " " + $totalLinesFmt + " " + $lblLine + $rparen + $comma + $lblAll + " ``src\`` " + $lblSingleStrict + " ``" + $lblLe + " 1,200`` " + $lblLine + $comma + $lblZeroWarn + $lparen + "``/warn:4 /warnaserror+``" + $rparen + $period),
        ("- " + $lblBuildInfo + $colon + $lblBuildTime + $lparen + "UTC" + $rparen + "``" + [string]$BuildInfo.built_at_utc + "`` " + $dot + " " + $lblSrcFp + " ``" + [string]$BuildInfo.source_sha256 + "``"),
        $endMarker
    )
    $newBlock = ($blockLines -join $nl)
    $updated = $text.Substring(0, $beginIdx) + $newBlock + $text.Substring($endIdx + $endMarker.Length)
    if ($updated -ne $text) {
        Write-Utf8Atomic -Path $handoffPath -Content $updated
        Write-Host ("AI_HANDOFF_SYNC_OK path=" + $handoffPath + " updated=true")
    } else {
        Write-Host ("AI_HANDOFF_SYNC_OK path=" + $handoffPath + " updated=false")
    }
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
    return Get-CombinedSha256Lower -RelPaths @("build.ps1", "tools/parity_gate.ps1", "README_TEMPLATE.txt", "resources/app.ico")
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
$pluginLabel = [regex]::Unescape('CAD\u63D2\u4EF6')
$betaLabel = [regex]::Unescape('\u6D4B\u8BD5\u7248')
$buildDate = (Get-Date).ToString("yyyyMMdd")
$hostExeName = $pluginLabel + "_" + $verLabel + "_" + $betaLabel + "_" + $buildDate + ".exe"
$hostExeRel = "dist\" + $hostExeName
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
                    $hasEngineMd5 = ($null -ne $lb.PSObject.Properties["engine_md5"] -and ([string]$lb.engine_md5).Trim().Length -gt 0)
                    $hasHostMd5 = ($null -ne $lb.PSObject.Properties["host_md5"] -and ([string]$lb.host_md5).Trim().Length -gt 0)
                    $hasCsCount = ($null -ne $lb.PSObject.Properties["cs_file_count"] -and [int]$lb.cs_file_count -gt 0)
                    $hasCsLines = ($null -ne $lb.PSObject.Properties["cs_total_lines"] -and [int]$lb.cs_total_lines -gt 0)
                    $hasHostExeName = ($null -ne $lb.PSObject.Properties["host_exe_name"] -and ([string]$lb.host_exe_name).Trim() -eq $hostExeName)
                    $hasHostExeRel = ($null -ne $lb.PSObject.Properties["host_exe_rel"] -and ([string]$lb.host_exe_rel).Trim() -eq $hostExeRel)
                    if ((-not $hasEngineMd5) -or (-not $hasHostMd5) -or (-not $hasCsCount) -or (-not $hasCsLines) -or (-not $hasHostExeName) -or (-not $hasHostExeRel)) {
                        $incEngineInfo = Get-Item -LiteralPath $engineDll
                        $incHostInfo = Get-Item -LiteralPath $hostExe
                        $incStats = Get-SourceStats
                        $incBuiltAt = if ($null -ne $lb.PSObject.Properties["built_at_utc"] -and ([string]$lb.built_at_utc).Trim().Length -gt 0) {
                            [string]$lb.built_at_utc
                        } else {
                            [DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
                        }
                        $lb = [PSCustomObject]@{
                            version = $verLabel
                            product_version = $prodVer
                            executable_version = $exeVer
                            host_exe_name = $hostExeName
                            host_exe_rel = $hostExeRel
                            source_sha256 = $curSrcSha
                            build_inputs_sha256 = $curBuildInputsSha
                            engine_sha256 = $curEngineSha
                            host_sha256 = $curHostSha
                            engine_md5 = (Get-FileMd5Lower -Path $engineDll)
                            host_md5 = (Get-FileMd5Lower -Path $hostExe)
                            engine_bytes = $incEngineInfo.Length
                            host_bytes = $incHostInfo.Length
                            cs_file_count = $incStats.FileCount
                            cs_total_lines = $incStats.TotalLines
                            built_at_utc = $incBuiltAt
                        }
                        Write-Utf8Atomic -Path $lastBuildPath -Content (($lb | ConvertTo-Json -Depth 5) + "`n")
                        Write-Host ("BUILD_STATE_BACKFILL_OK path=" + $lastBuildPath)
                    }
                    Sync-AiHandoffBuildInfo -BuildInfo $lb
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

$appIconPath = Join-Path $root "resources\app.ico"
if (-not (Test-Path -LiteralPath $appIconPath)) {
    throw "Missing application icon: $appIconPath"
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
    ("/win32icon:" + $appIconPath),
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
$pluginExeFilter = $pluginLabel + "*.exe"
foreach ($staleExe in (Get-ChildItem -LiteralPath $distDir -Filter $pluginExeFilter | Where-Object { (-not $_.PSIsContainer) -and ($_.Name -ne $hostExeName) })) {
    Remove-Item -LiteralPath $staleExe.FullName -Force
    Write-Host ("CLEANUP_OK removed=" + $staleExe.FullName)
}

$engineInfo = Get-Item -LiteralPath $engineDll
$hostInfo = Get-Item -LiteralPath $hostExe
$hostHash = Get-FileSha256Upper -Path $hostExe
$engineMd5 = Get-FileMd5Lower -Path $engineDll
$hostMd5 = Get-FileMd5Lower -Path $hostExe
$srcSha = Get-SourceSha256Lower
$srcStats = Get-SourceStats
$buildInputsSha = Get-BuildInputsSha256Lower

$lastBuildObj = [PSCustomObject]@{
    version = $verLabel
    product_version = $prodVer
    executable_version = $exeVer
    host_exe_name = $hostExeName
    host_exe_rel = $hostExeRel
    source_sha256 = $srcSha
    build_inputs_sha256 = $buildInputsSha
    engine_sha256 = $engineHash
    host_sha256 = $hostHash
    engine_md5 = $engineMd5
    host_md5 = $hostMd5
    engine_bytes = $engineInfo.Length
    host_bytes = $hostInfo.Length
    cs_file_count = $srcStats.FileCount
    cs_total_lines = $srcStats.TotalLines
    built_at_utc = [DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
}
Write-Utf8Atomic -Path $lastBuildPath -Content (($lastBuildObj | ConvertTo-Json -Depth 5) + "`n")
Write-Host ("BUILD_STATE_OK path=" + $lastBuildPath)
Sync-AiHandoffBuildInfo -BuildInfo $lastBuildObj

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

Write-Host ("BUILD_OK engine=" + $engineDll + " bytes=" + $engineInfo.Length + " files=" + $engineSources.Count)
Write-Host ("BUILD_OK engine_sha256=" + $engineHash)
Write-Host ("BUILD_OK host=" + $hostExe + " bytes=" + $hostInfo.Length + " files=" + $hostSources.Count)
Write-Host ("BUILD_OK host_sha256=" + $hostHash)
Write-Host ("BUILD_OK source_sha256=" + $srcSha)
Write-Host ("BUILD_OK warnings=0 sha256=" + $engineHash)
exit 0
