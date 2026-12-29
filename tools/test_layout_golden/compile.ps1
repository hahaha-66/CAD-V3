param(
    [string]$OutPath
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$csc = 'C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe not found: $csc"
}

$output = if ($OutPath) { $OutPath } else { Join-Path $PSScriptRoot 'LayoutGoldenRunner.exe' }
$outParent = Split-Path -Parent $output
if ($outParent -and (-not (Test-Path -LiteralPath $outParent))) {
    New-Item -ItemType Directory -Force -Path $outParent | Out-Null
}
$arguments = @(
    '/nologo',
    '/target:exe',
    '/platform:x86',
    '/warn:4',
    '/warnaserror+',
    '/codepage:65001',
    '/r:System.dll',
    '/r:System.Drawing.dll',
    "/out:$output",
    (Join-Path $root 'src\Contracts\*.cs'),
    (Join-Path $root 'src\Infra\Storage\MiniJson.cs'),
    (Join-Path $root 'src\Core\Common\*.cs'),
    (Join-Path $root 'src\Core\Align\*.cs'),
    (Join-Path $root 'src\Core\Layout\*.cs'),
    (Join-Path $PSScriptRoot 'LayoutGoldenRunner.cs')
)

& $csc @arguments
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}
Write-Output "Compiled: $output"
