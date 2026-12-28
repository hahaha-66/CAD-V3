# Offline compile verification for Slice 2F-1 (Task07Dedup + Task06Dimension).
# Does NOT launch, connect to, or automate AutoCAD in any way.

$ErrorActionPreference = 'Stop'

$toolDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = Split-Path -Parent (Split-Path -Parent $toolDir)

$csc = 'C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe (.NET 2.0) not found: $csc"
}

$acadDir = 'C:\Program Files (x86)\AutoCAD 2007'
$refs = @(
    (Join-Path $acadDir 'acdbmgd.dll'),
    (Join-Path $acadDir 'acmgd.dll'),
    'System.dll'
)
foreach ($ref in $refs) {
    if (($ref -match '^[A-Za-z]:') -and (-not (Test-Path -LiteralPath $ref))) {
        throw "Reference not found: $ref"
    }
}

$sourcePatterns = @(
    (Join-Path $repoRoot 'src\Contracts\*.cs'),
    (Join-Path $repoRoot 'src\Infra\Storage\*.cs'),
    (Join-Path $repoRoot 'src\Infra\Cad\*.cs'),
    (Join-Path $repoRoot 'src\Core\Align\*.cs'),
    (Join-Path $repoRoot 'src\Core\Overlap\*.cs'),
    (Join-Path $repoRoot 'src\Core\Dimension\*.cs'),
    (Join-Path $repoRoot 'src\Tasks\Task07Dedup*.cs'),
    (Join-Path $repoRoot 'src\Tasks\Task06Dimension*.cs')
)

$sources = @()
foreach ($pattern in $sourcePatterns) {
    $matches = @(Get-ChildItem -Path $pattern -File -ErrorAction SilentlyContinue)
    if ($matches.Count -eq 0) {
        throw "No source files matched: $pattern"
    }
    foreach ($item in $matches) {
        $sources += $item.FullName
    }
}

$outputDll = Join-Path $toolDir 'Task06_07Check.dll'

$arguments = @(
    '/nologo',
    '/target:library',
    '/platform:x86',
    '/warn:4',
    '/warnaserror+',
    '/optimize+',
    '/codepage:65001',
    ('/out:' + $outputDll)
)
foreach ($ref in $refs) {
    $arguments += ('/r:' + $ref)
}
foreach ($source in $sources) {
    $arguments += $source
}

Write-Host ("csc:     " + $csc)
Write-Host ("sources: " + $sources.Count)
Write-Host ("output:  " + $outputDll)
Write-Host ''

& $csc $arguments
$exitCode = $LASTEXITCODE
Write-Host ''
Write-Host ("csc exit code: " + $exitCode)

if (Test-Path -LiteralPath $outputDll) {
    Remove-Item -LiteralPath $outputDll -Force
    Write-Host ("cleaned: " + $outputDll)
}

exit $exitCode
