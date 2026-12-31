$ErrorActionPreference = 'Stop'

$csc = 'C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe'
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $scriptDir)

$tempStub = $null
$outExe = Join-Path $env:TEMP 'PureCS_HostExitTests.exe'
if (Test-Path $outExe) {
    Remove-Item $outExe -Force
}

try {
    $genHashCs = Join-Path $root 'build\gen\EmbeddedPluginHash.cs'
    if (-not (Test-Path $genHashCs)) {
        $tempStub = Join-Path $env:TEMP 'PureCS_HostExit_EmbeddedPluginHash.cs'
        $stubCode = @"
namespace PureCS.Host
{
    internal static class EmbeddedPluginHash
    {
        internal const string Sha256 = "0000000000000000000000000000000000000000000000000000000000000000";
    }
}
"@
        [System.IO.File]::WriteAllText($tempStub, $stubCode, (New-Object System.Text.UTF8Encoding($false)))
        $genHashCs = $tempStub
    }

    $sources = @()
    $sources += (Get-ChildItem (Join-Path $root 'src\Contracts') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
    $sources += (Get-ChildItem (Join-Path $root 'src\Infra\Storage') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
    $sources += (Get-ChildItem (Join-Path $root 'src\Jdpaint') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
    $sources += (Join-Path $root 'src\App\Host\EmbeddedPluginCache.cs')
    $sources += (Join-Path $root 'src\App\Host\AcadComLauncher.cs')
    $sources += (Join-Path $root 'src\App\Host\CadHotkeyController.cs')
    $sources += $genHashCs
    $sources += (Join-Path $scriptDir 'HostExitTests.cs')

    Write-Host ("Compiling {0} C# files with /platform:x86 /warn:4 /warnaserror+ /optimize+ ..." -f $sources.Count)
    $compileArgs = @(
        '/nologo',
        '/target:exe',
        '/platform:x86',
        '/warn:4',
        '/warnaserror+',
        '/optimize+',
        '/codepage:65001',
        "/out:$outExe",
        '/r:System.dll',
        '/r:System.Drawing.dll',
        '/r:System.Windows.Forms.dll',
        '/r:System.Xml.dll'
    ) + $sources

    $compileOut = & $csc @compileArgs 2>&1
    $compileExit = $LASTEXITCODE
    if ($compileOut) {
        $compileOut | ForEach-Object { Write-Host $_ }
    }
    Write-Host ("CSC_EXIT={0}" -f $compileExit)
    if ($compileExit -ne 0) {
        exit $compileExit
    }

    $runOut = & $outExe 2>&1
    $runExit = $LASTEXITCODE
    if ($runOut) {
        $runOut | ForEach-Object { Write-Host $_ }
    }
    Write-Host ("RUN_EXIT={0}" -f $runExit)
    exit $runExit
}
finally {
    if (Test-Path $outExe) {
        Remove-Item $outExe -Force -ErrorAction SilentlyContinue
    }
    if ($tempStub -and (Test-Path $tempStub)) {
        Remove-Item $tempStub -Force -ErrorAction SilentlyContinue
    }
}
