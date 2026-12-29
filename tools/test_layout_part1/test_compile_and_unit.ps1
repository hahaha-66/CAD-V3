$ErrorActionPreference = 'Stop'

$csc = 'C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe'
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $scriptDir)

$sources = @()
$sources += (Get-ChildItem (Join-Path $root 'src\Contracts') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += (Join-Path $root 'src\Infra\Storage\MiniJson.cs')
$sources += (Get-ChildItem (Join-Path $root 'src\Core\Common') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += (Get-ChildItem (Join-Path $root 'src\Core\Align') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += (Get-ChildItem (Join-Path $root 'src\Core\Layout') -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$sources += (Join-Path $scriptDir 'LayoutPart1UnitRunner.cs')

$outExe = Join-Path $scriptDir 'LayoutPart1UnitRunner.exe'
if (Test-Path $outExe) {
    Remove-Item $outExe -Force
}

Write-Host ("Compiling {0} C# files with /platform:x86 /warn:4 /warnaserror+ ..." -f $sources.Count)
$compileArgs = @(
    '/nologo',
    '/target:exe',
    '/platform:x86',
    '/warn:4',
    '/warnaserror+',
    '/codepage:65001',
    "/out:$outExe",
    '/r:System.dll',
    '/r:System.Drawing.dll'
) + $sources

$compileOut = & $csc @compileArgs 2>&1
$compileExit = $LASTEXITCODE
if ($compileOut) {
    $compileOut | ForEach-Object { Write-Host $_ }
}
Write-Host ("CSC_EXIT={0}" -f $compileExit)
if ($compileExit -ne 0) {
    if (Test-Path $outExe) { Remove-Item $outExe -Force }
    exit $compileExit
}

try {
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
        Remove-Item $outExe -Force
    }
}