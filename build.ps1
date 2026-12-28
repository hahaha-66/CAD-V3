[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"

if (-not (Test-Path -LiteralPath $csc)) {
    throw "Missing .NET 2.0 csc.exe: $csc"
}

$buildDir = Join-Path $root "build"
$genDir = Join-Path $buildDir "gen"
$distDir = Join-Path $root "dist"
foreach ($dir in @($buildDir, $genDir, $distDir)) {
    if (-not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
    }
}

$engineDll = Join-Path $buildDir "PureCS.Engine.dll"
$hostExeName = "CAD" + [char]0x63D2 + [char]0x4EF6 + ".exe"
$hostExe = Join-Path $distDir $hostExeName
$legacyHostExe = Join-Path $distDir "PureCS.exe"

$acadRoot = "C:\Program Files (x86)\AutoCAD 2007"
$acdbmgd = Join-Path $acadRoot "acdbmgd.dll"
$acmgd = Join-Path $acadRoot "acmgd.dll"
if (-not (Test-Path -LiteralPath $acdbmgd) -or
    -not (Test-Path -LiteralPath $acmgd)) {
    throw "Missing AutoCAD 2007 managed references in $acadRoot"
}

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
    "src\Tasks\Common",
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

$sha = [System.Security.Cryptography.SHA256]::Create()
$stream = [System.IO.File]::OpenRead($engineDll)
try {
    $hashBytes = $sha.ComputeHash($stream)
}
finally {
    $stream.Close()
    $sha.Clear()
}
$engineHash = [System.BitConverter]::ToString($hashBytes).Replace("-", "").ToUpperInvariant()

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

if (Test-Path -LiteralPath $legacyHostExe) {
    Remove-Item -LiteralPath $legacyHostExe -Force
    Write-Host ("CLEANUP_OK removed=" + $legacyHostExe)
}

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

$engineInfo = Get-Item -LiteralPath $engineDll
$hostInfo = Get-Item -LiteralPath $hostExe
$shaHost = [System.Security.Cryptography.SHA256]::Create()
$streamHost = [System.IO.File]::OpenRead($hostExe)
try {
    $hostHashBytes = $shaHost.ComputeHash($streamHost)
}
finally {
    $streamHost.Close()
    $shaHost.Clear()
}
$hostHash = [System.BitConverter]::ToString($hostHashBytes).Replace("-", "").ToUpperInvariant()

Write-Host ("BUILD_OK engine=" + $engineDll + " bytes=" + $engineInfo.Length + " files=" + $engineSources.Count)
Write-Host ("BUILD_OK engine_sha256=" + $engineHash)
Write-Host ("BUILD_OK host=" + $hostExe + " bytes=" + $hostInfo.Length + " files=" + $hostSources.Count)
Write-Host ("BUILD_OK host_sha256=" + $hostHash)
Write-Host ("BUILD_OK warnings=0 sha256=" + $engineHash)
exit 0
