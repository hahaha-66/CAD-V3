$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Resolve-Path (Join-Path $here "..\..")
$csc = "C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
$sources = @()
$sources += Get-ChildItem (Join-Path $root "src\Contracts\*.cs") | ForEach-Object { $_.FullName }
$sources += Join-Path $root "src\Infra\Storage\MiniJson.cs"
$sources += Get-ChildItem (Join-Path $root "src\Core\Common\*.cs") | ForEach-Object { $_.FullName }
$sources += Get-ChildItem (Join-Path $root "src\Core\Align\*.cs") | ForEach-Object { $_.FullName }
$sources += Join-Path $here "AlignPart1Tests.cs"
$exe = Join-Path $here "AlignPart1Tests.exe"
& $csc /nologo /platform:x86 /warn:4 /warnaserror- /codepage:65001 /r:System.dll /r:System.Drawing.dll /out:$exe $sources
exit $LASTEXITCODE
