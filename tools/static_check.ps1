[CmdletBinding()]
param(
    [switch]$Staged,
    [switch]$DiffGuard,
    [switch]$SkipCopyFreshness
)

$ErrorActionPreference = "Stop"

# Force UTF-8 when reading external tool (git) stdout
$prevConsoleOutputEncoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
} catch {
    # Non-interactive host without console handle
}

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
. (Join-Path $PSScriptRoot "_common.ps1")
$docSyncCfg = Get-ProjectDocSyncConfig
$srcDir = Join-Path $root "src"

$errors = New-Object System.Collections.Generic.List[string]

function Add-CheckError {
    param([string]$Message)
    [void]$errors.Add($Message)
}

function Strip-CSharpCommentsAndStrings {
    param([string]$Text)
    $pattern = '(/\*[\s\S]*?\*/)|(//[^\r\n]*)|(@"(?:""|[^"])*")|("(?:\\.|[^"\\])*")|(''(?:\\.|[^''\\])*'')'
    $evaluator = [System.Text.RegularExpressions.MatchEvaluator]{
        param($m)
        if ($m.Groups[1].Success) {
            return ([regex]::Replace($m.Groups[1].Value, '[^\r\n]', ' '))
        }
        if ($m.Groups[2].Success) {
            return ""
        }
        if ($m.Groups[3].Success -or $m.Groups[4].Success) {
            return '""'
        }
        if ($m.Groups[5].Success) {
            return "''"
        }
        return $m.Value
    }
    return [regex]::Replace($Text, $pattern, $evaluator)
}

function Strip-CSharpCommentsOnly {
    param([string]$Text)
    $pattern = '(/\*[\s\S]*?\*/)|(//[^\r\n]*)|(@"(?:""|[^"])*")|("(?:\\.|[^"\\])*")|(''(?:\\.|[^''\\])*'')'
    $evaluator = [System.Text.RegularExpressions.MatchEvaluator]{
        param($m)
        if ($m.Groups[1].Success) {
            return ([regex]::Replace($m.Groups[1].Value, '[^\r\n]', ' '))
        }
        if ($m.Groups[2].Success) {
            return ""
        }
        return $m.Value
    }
    return [regex]::Replace($Text, $pattern, $evaluator)
}

function Test-PathCombineThreePlusArgs {
    param([string]$CodeOnly)
    $rx = [regex]'(?<![A-Za-z0-9_])(?:System\.IO\.)?Path\s*\.\s*Combine\s*\('
    foreach ($m in $rx.Matches($CodeOnly)) {
        $i = $m.Index + $m.Length
        $depth = 1
        $commas = 0
        while ($i -lt $CodeOnly.Length -and $depth -gt 0) {
            $ch = $CodeOnly[$i]
            if ($ch -eq '(') { $depth++ }
            elseif ($ch -eq ')') { $depth-- }
            elseif ($ch -eq ',' -and $depth -eq 1) { $commas++ }
            $i++
        }
        if ($commas -ge 2) { return $true }
    }
    return $false
}

function Get-TargetCsFiles {
    param([bool]$UseStaged)
    $items = New-Object System.Collections.Generic.List[PSObject]
    $gitDir = Join-Path $root ".git"
    if ($UseStaged -and (-not (Test-Path -LiteralPath $gitDir))) {
        Write-Host "[STATIC WARN] -Staged requested but .git not found; falling back to disk scan."
        $UseStaged = $false
    }

    if ($UseStaged) {
        $rawList = & git -C $root -c core.quotepath=false diff --cached --name-only --diff-filter=ACMR 2>&1
        if ($LASTEXITCODE -ne 0) {
            throw ("git diff --cached failed (exit " + $LASTEXITCODE + "): " + ($rawList -join " "))
        }
        foreach ($line in $rawList) {
            $rel = ([string]$line).Trim().Replace("\", "/")
            if (-not $rel) { continue }
            if (-not $rel.StartsWith("src/", [System.StringComparison]::OrdinalIgnoreCase)) { continue }
            if (-not $rel.EndsWith(".cs", [System.StringComparison]::OrdinalIgnoreCase)) { continue }
            $rawBytes = & git -C $root show (":" + $rel) 2>&1
            if ($LASTEXITCODE -ne 0) {
                throw ("git show :" + $rel + " failed (exit " + $LASTEXITCODE + "): " + ($rawBytes -join " "))
            }
            [void]$items.Add([PSCustomObject]@{
                RelPath = $rel
                Content = ($rawBytes -join "`n")
            })
        }
        return $items
    }

    if (-not (Test-Path -LiteralPath $srcDir)) {
        throw "Missing src directory: $srcDir"
    }
    foreach ($f in (Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs" | Sort-Object FullName)) {
        $rel = $f.FullName.Substring($root.Length + 1).Replace("\", "/")
        $content = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
        [void]$items.Add([PSCustomObject]@{
            RelPath = $rel
            Content = $content
        })
    }
    return $items
}

# Check 1: C# 2.0 / .NET 2.0 red lines
# Check 2a: Zero empty catch blocks across scanned files
$csFiles = Get-TargetCsFiles -UseStaged ([bool]$Staged)
$emptyCatchRx = [regex]'catch\s*(\([^)]*\))?\s*\{\s*(//[^\r\n]*\s*)*\}'
$asyncRx = [regex]'(?m)\basync\s+(?:Task|void|[A-Za-z_][A-Za-z0-9_<>,\s]*\s+[A-Za-z_])'
$varDeclRx = [regex]'(?m)(?:^|[;\{\(\)])\s*var\s+[A-Za-z_][A-Za-z0-9_]*\s*='

foreach ($item in $csFiles) {
    $rel = $item.RelPath
    $raw = $item.Content
    $codeOnly = Strip-CSharpCommentsAndStrings -Text $raw

    # Check 1: C# 2.0 red lines
    if ($codeOnly -match '(?m)^\s*using\s+System\.Linq\s*;') {
        Add-CheckError ("[Check 1 C#2.0] " + $rel + ": forbidden 'using System.Linq;'")
    }
    if ($codeOnly -match '(?m)^\s*using\s+System\.Threading\.Tasks\s*;') {
        Add-CheckError ("[Check 1 C#2.0] " + $rel + ": forbidden 'using System.Threading.Tasks;'")
    }
    if ($codeOnly.Contains("=>")) {
        Add-CheckError ("[Check 1 C#2.0] " + $rel + ": forbidden lambda operator '=>'")
    }
    if ($asyncRx.IsMatch($codeOnly)) {
        Add-CheckError ("[Check 1 C#2.0] " + $rel + ": forbidden 'async' method")
    }
    # Check interpolated strings using token scan so regular strings ending with '$' never false-positive
    $interpTokenRx = [regex]'(/\*[\s\S]*?\*/)|(//[^\r\n]*)|(@"(?:""|[^"])*")|("(?:\\.|[^"\\])*")|(''(?:\\.|[^''\\])*'')|(\$")'
    foreach ($tm in $interpTokenRx.Matches($raw)) {
        if ($tm.Groups[6].Success) {
            Add-CheckError ("[Check 1 C#2.0] " + $rel + ": forbidden string interpolation `$`"")
            break
        }
    }
    if ($varDeclRx.IsMatch($codeOnly)) {
        Add-CheckError ("[Check 1 C#2.0] " + $rel + ": forbidden 'var' local declaration")
    }
    if ($codeOnly -match '(?<![A-Za-z0-9_])(?:System\.)?(?:String|string)\s*\.\s*IsNullOrWhiteSpace\s*\(') {
        Add-CheckError ("[Check 1 .NET3.5+] " + $rel + ": forbidden String.IsNullOrWhiteSpace (requires .NET 4.0+)")
    }
    if ($codeOnly -match '(?<![A-Za-z0-9_])HashSet\s*<') {
        Add-CheckError ("[Check 1 .NET3.5+] " + $rel + ": forbidden HashSet<T> (requires .NET 3.5+)")
    }
    if ($codeOnly -match '(?<![A-Za-z0-9_])Tuple\s*<') {
        Add-CheckError ("[Check 1 .NET3.5+] " + $rel + ": forbidden Tuple<...> (requires .NET 4.0+)")
    }
    if (Test-PathCombineThreePlusArgs -CodeOnly $codeOnly) {
        Add-CheckError ("[Check 1 .NET3.5+] " + $rel + ": forbidden 3+ argument Path.Combine(...) (requires .NET 4.0+)")
    }

    # Check 2a: Empty catch blocks (allow only if not empty)
    $noBlockComments = [regex]::Replace($raw, '/\*[\s\S]*?\*/', '')
    if ($emptyCatchRx.IsMatch($noBlockComments)) {
        Add-CheckError ("[Check 2 SilentCatch] " + $rel + ": empty catch block detected")
    }
}

# Check 2b: DiffGuard for newly added risks (silent catch, Part*.cs split, raw GDI+, long new method)
if ($DiffGuard) {
    $gitDir = Join-Path $root ".git"
    if (Test-Path -LiteralPath $gitDir) {
        $silentCatchBodyRx = [regex]'catch\s*(\(\s*(?:System\.)?Exception[^)]*\))?\s*\{\s*(?:return(?:\s+(?:null|false|0|""))?|continue|break)\s*;\s*\}'
        $noqaRx = [regex]'//\s*noqa:\s*silent-catch'
        $noqaPartSplitRx = [regex]'//\s*noqa:\s*part-split(?![A-Za-z0-9_-])'
        $noqaGdiRx = [regex]'//\s*noqa:\s*gdi-lifetime(?![A-Za-z0-9_-])'
        $noqaLongMethodRx = [regex]'//\s*noqa:\s*long-method(?![A-Za-z0-9_-])'
        $gdiAllocRx = [regex]'\bnew\s+(?:Font|Pen|SolidBrush|Bitmap)\s*\('
        $gdiUsingRx = [regex]'\busing\s*\('
        $gdiReturnRx = [regex]'\breturn\s+new\b'
        $hunkHeaderRx = [regex]'^@@\s+-\d+(?:,\d+)?\s+\+(\d+)(?:,\d+)?\s+@@'
        $methodSigWithModRx = [regex]'^\s*(?:(?:public|private|protected|internal|static|virtual|override|sealed|new|unsafe)\s+)+(?:[A-Za-z_][A-Za-z0-9_<>\.\[\],\s]*?\s+)?([A-Za-z_][A-Za-z0-9_]*)\s*\('
        $methodSigNoModRx = [regex]'^\s*(?:void|bool|int|long|short|byte|sbyte|uint|ulong|ushort|double|float|decimal|char|string|object)\s+([A-Za-z_][A-Za-z0-9_]*)\s*\('
        $ctrlKeywordRx = [regex]'^\s*(?:else\s+)?(?:if|for|foreach|while|switch|catch|using|lock|fixed|delegate|return|throw|new|case|default)\b'
        $partSplitFileRx = [regex]'^src/.*\.Part[0-9]+\.cs$'
        $gdiSkipFileRx = [regex]'/(?:ThemePalette|UiDrawHelper)\.cs$'

        $stripPreserveLines = {
            param([string]$Text)
            $pat = '(/\*[\s\S]*?\*/)|(//[^\r\n]*)|(@"(?:""|[^"])*")|("(?:\\.|[^"\\])*")|(''(?:\\.|[^''\\])*'')'
            $ev = [System.Text.RegularExpressions.MatchEvaluator]{
                param($m)
                if ($m.Groups[1].Success) { return ([regex]::Replace($m.Groups[1].Value, '[^\r\n]', ' ')) }
                if ($m.Groups[2].Success) { return "" }
                if ($m.Groups[3].Success) { return ('""' + [regex]::Replace($m.Groups[3].Value, '[^\r\n]', '')) }
                if ($m.Groups[4].Success) { return '""' }
                if ($m.Groups[5].Success) { return "''" }
                return $m.Value
            }
            return [regex]::Replace($Text, $pat, $ev)
        }

        $readDiffTargetText = {
            param([string]$RelPath, [bool]$PreferCached)
            if ($PreferCached) {
                $prevEap = $ErrorActionPreference
                try {
                    $ErrorActionPreference = "Continue"
                    $rawLines = & git -C $root -c core.quotepath=false show (":" + $RelPath) 2>&1
                } finally {
                    $ErrorActionPreference = $prevEap
                }
                if ($LASTEXITCODE -eq 0) {
                    return ($rawLines -join "`n")
                }
                return $null
            }
            $full = Join-Path $root ($RelPath.Replace("/", "\"))
            if (Test-Path -LiteralPath $full) {
                return [System.IO.File]::ReadAllText($full, [System.Text.Encoding]::UTF8)
            }
            return $null
        }

        $checkAddedBuffer = {
            param([string]$FilePath, [System.Collections.Generic.List[string]]$Lines)
            if (-not $FilePath -or $Lines.Count -eq 0) { return }
            $joined = ($Lines -join "`n")
            $matches = $silentCatchBodyRx.Matches($joined)
            if ($matches.Count -eq 0) { return }

            # Precompute line start offsets for accurate +/-1 line context lookup
            $lineStarts = New-Object System.Collections.Generic.List[int]
            [void]$lineStarts.Add(0)
            for ($ci = 0; $ci -lt $joined.Length; $ci++) {
                if ($joined[$ci] -eq "`n") {
                    [void]$lineStarts.Add($ci + 1)
                }
            }
            $totalLines = $Lines.Count
            foreach ($m in $matches) {
                $startLine = 0
                $endIdx = $m.Index + $m.Length
                $endLine = 0
                for ($li = 0; $li -lt $lineStarts.Count; $li++) {
                    if ($lineStarts[$li] -le $m.Index) { $startLine = $li }
                    if ($lineStarts[$li] -lt $endIdx) { $endLine = $li }
                }
                $ctxStart = [Math]::Max(0, $startLine - 1)
                $ctxEnd = [Math]::Min($totalLines - 1, $endLine + 1)
                $hasNoqa = $false
                for ($li = $ctxStart; $li -le $ctxEnd; $li++) {
                    if ($noqaRx.IsMatch($Lines[$li])) {
                        $hasNoqa = $true
                        break
                    }
                }
                if (-not $hasNoqa) {
                    Add-CheckError ("[Check 2b DiffGuard] " + $FilePath + ": newly added broad silent catch block (missing // noqa: silent-catch)")
                }
            }
        }

        $addedPartChecked = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
        $gdiChecked = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
        $longMethodChecked = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)

        $diffModes = New-Object System.Collections.Generic.List[object]
        if ($Staged) {
            [void]$diffModes.Add(@{ Cached = $true; Args = @("diff", "--cached", "-U3", "--", "src"); AddFilterArgs = @("diff", "--cached", "--name-only", "--diff-filter=A", "--", "src") })
        } else {
            [void]$diffModes.Add(@{ Cached = $true; Args = @("diff", "--cached", "-U3", "--", "src"); AddFilterArgs = @("diff", "--cached", "--name-only", "--diff-filter=A", "--", "src") })
            [void]$diffModes.Add(@{ Cached = $false; Args = @("diff", "-U3", "--", "src"); AddFilterArgs = @("diff", "--name-only", "--diff-filter=A", "--", "src") })
        }

        # 2b-1: Newly added mechanical Part*.cs split files (tag: part-split)
        foreach ($dm in $diffModes) {
            $addArgs = $dm.AddFilterArgs
            $prevEap = $ErrorActionPreference
            try {
                $ErrorActionPreference = "Continue"
                $addedFiles = & git -C $root -c core.quotepath=false @addArgs 2>&1
            } finally {
                $ErrorActionPreference = $prevEap
            }
            if ($LASTEXITCODE -ne 0) {
                throw ("git diff --diff-filter=A failed (exit " + $LASTEXITCODE + "): " + ($addedFiles -join " "))
            }
            foreach ($af in $addedFiles) {
                $relAf = ([string]$af).Trim().Replace("\", "/")
                if (-not $relAf) { continue }
                if (-not $partSplitFileRx.IsMatch($relAf)) { continue }
                if (-not $addedPartChecked.Add($relAf)) { continue }
                $afText = & $readDiffTargetText $relAf ([bool]$dm.Cached)
                if ($null -eq $afText) { continue }
                $afNorm = ($afText -replace "`r`n", "`n") -replace "`r", "`n"
                $afLines = $afNorm.Split("`n")
                $headEnd = [Math]::Min(10, $afLines.Length)
                $hasPartNoqa = $false
                for ($hi = 0; $hi -lt $headEnd; $hi++) {
                    if ($noqaPartSplitRx.IsMatch($afLines[$hi])) {
                        $hasPartNoqa = $true
                        break
                    }
                }
                if (-not $hasPartNoqa) {
                    Add-CheckError ("[Check 2b DiffGuard] " + $relAf + ": newly added mechanical Part*.cs split file (missing // noqa: part-split; split by responsibility instead)")
                }
            }
        }

        foreach ($dm in $diffModes) {
            $dargs = $dm.Args
            $isCachedMode = [bool]$dm.Cached
            $prevEap = $ErrorActionPreference
            try {
                $ErrorActionPreference = "Continue"
                $diffLines = & git -C $root -c core.quotepath=false -c core.safecrlf=false @dargs 2>&1
            } finally {
                $ErrorActionPreference = $prevEap
            }
            if ($LASTEXITCODE -ne 0) {
                throw ("git diff failed (exit " + $LASTEXITCODE + "): " + ($diffLines -join " "))
            }
            $curFile = ""
            $addedBuf = New-Object System.Collections.Generic.List[string]
            $newLineNo = 0
            $addedLinesByFile = @{}
            $addedLineTextByFile = @{}

            foreach ($dl in $diffLines) {
                $s = [string]$dl
                if ($s.StartsWith("+++ b/")) {
                    & $checkAddedBuffer $curFile $addedBuf
                    $curFile = $s.Substring(6).Trim().Replace("\", "/")
                    $addedBuf = New-Object System.Collections.Generic.List[string]
                    $newLineNo = 0
                    if (-not $addedLinesByFile.ContainsKey($curFile)) {
                        $addedLinesByFile[$curFile] = New-Object System.Collections.Generic.HashSet[int]
                        $addedLineTextByFile[$curFile] = @{}
                    }
                }
                elseif ($s.TrimEnd() -eq "+++ /dev/null") {
                    & $checkAddedBuffer $curFile $addedBuf
                    $curFile = ""
                    $addedBuf = New-Object System.Collections.Generic.List[string]
                    $newLineNo = 0
                }
                elseif ($s.StartsWith("@@ ")) {
                    & $checkAddedBuffer $curFile $addedBuf
                    $addedBuf = New-Object System.Collections.Generic.List[string]
                    $hm = $hunkHeaderRx.Match($s)
                    if ($hm.Success) {
                        $newLineNo = [int]$hm.Groups[1].Value
                    } else {
                        $newLineNo = 0
                    }
                }
                elseif ($s.StartsWith("+") -and (-not $s.StartsWith("+++"))) {
                    $lineText = $s.Substring(1)
                    [void]$addedBuf.Add($lineText)
                    if ($curFile -and $newLineNo -gt 0) {
                        [void]$addedLinesByFile[$curFile].Add($newLineNo)
                        $addedLineTextByFile[$curFile][$newLineNo] = $lineText
                        $newLineNo++
                    }
                }
                elseif ($s.StartsWith(" ")) {
                    if ($newLineNo -gt 0) {
                        $newLineNo++
                    }
                }
            }
            & $checkAddedBuffer $curFile $addedBuf

            # 2b-2: Newly added raw GDI+ allocation in src/Ui/ (tag: gdi-lifetime)
            # 2b-3: Purely newly added method > 150 lines in src/*.cs (tag: long-method)
            foreach ($relFile in ($addedLinesByFile.Keys | Sort-Object)) {
                if (-not $relFile.EndsWith(".cs", [System.StringComparison]::OrdinalIgnoreCase)) { continue }
                $lineSet = $addedLinesByFile[$relFile]
                if ($lineSet.Count -eq 0) { continue }
                $lineTextMap = $addedLineTextByFile[$relFile]

                $fileRaw = & $readDiffTargetText $relFile $isCachedMode
                $rawLinesArr = $null
                $codeLinesArr = $null
                $maxIdx = 0
                if ($null -ne $fileRaw) {
                    $fileRawNorm = ($fileRaw -replace "`r`n", "`n") -replace "`r", "`n"
                    $fileCodeNorm = ((& $stripPreserveLines $fileRawNorm) -replace "`r`n", "`n") -replace "`r", "`n"
                    $rawLinesArr = $fileRawNorm.Split("`n")
                    $codeLinesArr = $fileCodeNorm.Split("`n")
                    $maxIdx = [Math]::Min($rawLinesArr.Length, $codeLinesArr.Length)
                }

                # 2b-2 GDI+
                if ($relFile.StartsWith("src/Ui/", [System.StringComparison]::OrdinalIgnoreCase) -and (-not $gdiSkipFileRx.IsMatch($relFile))) {
                    foreach ($ln in ($lineSet | Sort-Object)) {
                        $dedupKey = $relFile + "|" + $ln
                        if ($gdiChecked.Contains($dedupKey)) { continue }
                        $rawLine = [string]$lineTextMap[$ln]
                        if ($noqaGdiRx.IsMatch($rawLine)) { continue }
                        if ($null -ne $codeLinesArr -and $ln -ge 1 -and $ln -le $maxIdx) {
                            $codePart = $codeLinesArr[$ln - 1]
                        } else {
                            $codePart = (& $stripPreserveLines $rawLine)
                        }
                        if (-not $gdiAllocRx.IsMatch($codePart)) { continue }
                        if ($gdiUsingRx.IsMatch($codePart) -or $gdiReturnRx.IsMatch($codePart)) { continue }
                        [void]$gdiChecked.Add($dedupKey)
                        Add-CheckError ("[Check 2b DiffGuard] " + $relFile + ":" + $ln + ": newly added raw GDI+ allocation without using(...) (missing // noqa: gdi-lifetime; wrap in using (...) or reuse ThemePalette cache)")
                    }
                }

                # 2b-3 Long newly added method (>150 lines)
                if ($null -eq $fileRaw) { continue }

                foreach ($ln in ($lineSet | Sort-Object)) {
                    if ($ln -lt 1 -or $ln -gt $maxIdx) { continue }
                    $mKey = $relFile + "|" + $ln
                    if ($longMethodChecked.Contains($mKey)) { continue }
                    $sigCode = $codeLinesArr[$ln - 1]
                    $sigTrim = $sigCode.Trim()
                    if (-not $sigTrim) { continue }
                    if ($sigTrim.StartsWith("#") -or $sigTrim.StartsWith("[") -or $sigTrim.EndsWith(";")) { continue }
                    if ($ctrlKeywordRx.IsMatch($sigCode)) { continue }
                    if (-not $sigTrim.Contains("(")) { continue }

                    $methodName = ""
                    $mm = $methodSigWithModRx.Match($sigCode)
                    if ($mm.Success) {
                        $methodName = $mm.Groups[1].Value
                    } else {
                        $mm2 = $methodSigNoModRx.Match($sigCode)
                        if ($mm2.Success) {
                            $methodName = $mm2.Groups[1].Value
                        }
                    }
                    if (-not $methodName) { continue }
                    # Avoid matching assignments like "Foo x = Bar("
                    $parenPos = $sigCode.IndexOf("(")
                    if ($parenPos -ge 0 -and $sigCode.Substring(0, $parenPos).Contains("=")) { continue }

                    # Locate opening brace of the method body (on signature line or next lines before ';')
                    $openLine = 0
                    $scanEnd = [Math]::Min($maxIdx, $ln + 12)
                    $aborted = $false
                    for ($sl = $ln; $sl -le $scanEnd; $sl++) {
                        $scanText = $codeLinesArr[$sl - 1]
                        if ($scanText.Contains("{")) {
                            $openLine = $sl
                            break
                        }
                        if ($scanText.Contains(";")) {
                            $aborted = $true
                            break
                        }
                    }
                    if ($aborted -or $openLine -le 0) { continue }

                    # Count matching braces to find closing line of method body
                    $depth = 0
                    $started = $false
                    $endLine = 0
                    for ($bl = $openLine; $bl -le $maxIdx; $bl++) {
                        $bText = $codeLinesArr[$bl - 1]
                        for ($ci = 0; $ci -lt $bText.Length; $ci++) {
                            $ch = $bText[$ci]
                            if ($ch -eq "{") {
                                $depth++
                                $started = $true
                            } elseif ($ch -eq "}") {
                                if ($started) {
                                    $depth--
                                    if ($depth -eq 0) {
                                        $endLine = $bl
                                        break
                                    }
                                }
                            }
                        }
                        if ($endLine -gt 0) { break }
                    }
                    if ($endLine -le $ln) { continue }

                    $methodLines = $endLine - $ln + 1
                    if ($methodLines -le 150) { continue }

                    # Only block purely newly added methods (avoid flagging edits to existing long methods)
                    $totalNonEmpty = 0
                    $addedNonEmpty = 0
                    for ($ml = $ln; $ml -le $endLine; $ml++) {
                        if ($rawLinesArr[$ml - 1].Trim().Length -gt 0) {
                            $totalNonEmpty++
                            if ($lineSet.Contains($ml)) {
                                $addedNonEmpty++
                            }
                        }
                    }
                    if ($totalNonEmpty -eq 0) { continue }
                    if (($addedNonEmpty / [double]$totalNonEmpty) -lt 0.90) { continue }

                    # Allow // noqa: long-method on signature line or preceding line
                    $hasLongNoqa = $noqaLongMethodRx.IsMatch($rawLinesArr[$ln - 1])
                    if ((-not $hasLongNoqa) -and ($ln -ge 2)) {
                        $hasLongNoqa = $noqaLongMethodRx.IsMatch($rawLinesArr[$ln - 2])
                    }
                    if ($hasLongNoqa) { continue }

                    [void]$longMethodChecked.Add($mKey)
                    Add-CheckError ("[Check 2b DiffGuard] " + $relFile + ":" + $ln + ": newly added method '" + $methodName + "' has " + $methodLines + " lines (>150; missing // noqa: long-method)")
                }
            }
        }
    }
}

# Check 3: Orphan source check (every src\**\*.cs must appear in build.ps1 Engine or Host compile list)
$buildPs1Path = Join-Path $root "build.ps1"
if (-not (Test-Path -LiteralPath $buildPs1Path)) {
    Add-CheckError "[Check 3 Orphan] Missing build.ps1"
} else {
    $buildText = [System.IO.File]::ReadAllText($buildPs1Path, [System.Text.Encoding]::UTF8)
    $coveredDirs = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
    $coveredFiles = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)

    $arrNames = @("engineSourceDirs", "hostSourceDirs", "hostMoreDirs")
    foreach ($an in $arrNames) {
        $rxArr = [regex]('\$' + $an + '\s*=\s*@\(([\s\S]*?)\)')
        $m = $rxArr.Match($buildText)
        if (-not $m.Success) {
            Add-CheckError ("[Check 3 Orphan] Cannot parse `$" + $an + " in build.ps1")
            continue
        }
        foreach ($sm in ([regex]'"([^"]+)"').Matches($m.Groups[1].Value)) {
            $dirRel = $sm.Groups[1].Value.Replace("\", "/").TrimEnd("/")
            [void]$coveredDirs.Add($dirRel)
        }
    }
    $rxExp = [regex]'\$hostExplicitFiles\s*=\s*@\(([\s\S]*?)\)'
    $mExp = $rxExp.Match($buildText)
    if ($mExp.Success) {
        foreach ($sm in ([regex]'"([^"]+)"').Matches($mExp.Groups[1].Value)) {
            $fileRel = $sm.Groups[1].Value.Replace("\", "/")
            [void]$coveredFiles.Add($fileRel)
        }
    }

    foreach ($f in (Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs" | Sort-Object FullName)) {
        $rel = $f.FullName.Substring($root.Length + 1).Replace("\", "/")
        $parentRel = (Split-Path -Parent $rel).Replace("\", "/")
        if ((-not $coveredFiles.Contains($rel)) -and (-not $coveredDirs.Contains($parentRel))) {
            Add-CheckError ("[Check 3 Orphan] " + $rel + " is NOT covered by build.ps1 Engine/Host lists")
        }
    }
}

# Check 4: Copy & Version freshness
if (-not $SkipCopyFreshness) {
    $verFile = Join-Path $root "src\Contracts\Version.cs"
    $curVer = ""
    $curProd = ""
    $curExe = ""
    if (-not (Test-Path -LiteralPath $verFile)) {
        Add-CheckError "[Check 4 Version] Missing src\Contracts\Version.cs"
    } else {
        $vText = [System.IO.File]::ReadAllText($verFile, [System.Text.Encoding]::UTF8)
        $mV = [regex]::Match($vText, 'const\s+string\s+VERSION\s*=\s*"([^"]+)"')
        $mP = [regex]::Match($vText, 'const\s+string\s+PRODUCT_VERSION\s*=\s*"([^"]+)"')
        $mE = [regex]::Match($vText, 'const\s+string\s+EXECUTABLE_VERSION\s*=\s*"([^"]+)"')
        if ($mV.Success) { $curVer = $mV.Groups[1].Value } else { Add-CheckError "[Check 4 Version] VERSION not found in Version.cs" }
        if ($mP.Success) { $curProd = $mP.Groups[1].Value } else { Add-CheckError "[Check 4 Version] PRODUCT_VERSION not found in Version.cs" }
        if ($mE.Success) { $curExe = $mE.Groups[1].Value } else { Add-CheckError "[Check 4 Version] EXECUTABLE_VERSION not found in Version.cs" }

        if ($vText.Contains("mirrored 1:1 from V2 src/version.py")) {
            Add-CheckError "[Check 4 StaleCopy] src\Contracts\Version.cs contains stale text: 'mirrored 1:1 from V2 src/version.py'"
        }
    }

    # Stale copy checks
    $readmeTpl = Join-Path $root "README_TEMPLATE.txt"
    if (-not (Test-Path -LiteralPath $readmeTpl)) {
        Add-CheckError "[Check 4 StaleCopy] Missing README_TEMPLATE.txt"
    } else {
        $tplText = [System.IO.File]::ReadAllText($readmeTpl, [System.Text.Encoding]::UTF8)
        if ($tplText -match 'PyInstaller') {
            Add-CheckError "[Check 4 StaleCopy] README_TEMPLATE.txt contains stale wording: 'PyInstaller'"
        }
    }

    $archDoc = Join-Path $root "README_ARCHITECTURE.md"
    if (Test-Path -LiteralPath $archDoc) {
        $aText = [System.IO.File]::ReadAllText($archDoc, [System.Text.Encoding]::UTF8)
        if ($aText.Contains("dist\PureCS.exe")) {
            Add-CheckError "[Check 4 StaleCopy] README_ARCHITECTURE.md contains stale text: 'dist\PureCS.exe'"
        }
        $stalePhase0 = [regex]::Unescape('\u9636\u6BB5 0 \u6784\u5EFA\u6D41\u7A0B')
        if ($aText.Contains($stalePhase0)) {
            Add-CheckError ("[Check 4 StaleCopy] README_ARCHITECTURE.md contains stale text: '" + $stalePhase0 + "'")
        }
    }

    $settingsCs = Join-Path $root "src\Ui\SettingsForm.cs"
    if (Test-Path -LiteralPath $settingsCs) {
        $sText = [System.IO.File]::ReadAllText($settingsCs, [System.Text.Encoding]::UTF8)
        $oldNav = [regex]::Unescape('1\.1 \u901A\u7528\u53C2\u6570')
        if ($sText -match $oldNav) {
            Add-CheckError "[Check 4 StaleCopy] src\Ui\SettingsForm.cs contains removed nav text: '1.1 通用参数'"
        }
    }

    if ($curVer) {
        # Docs version sync
        foreach ($docName in $docSyncCfg.VersionSyncDocs) {
            $docPath = Join-Path $root $docName
            if (-not (Test-Path -LiteralPath $docPath)) {
                Add-CheckError ("[Check 4 VersionSync] Missing required doc: " + $docName)
                continue
            }
            $dText = [System.IO.File]::ReadAllText($docPath, [System.Text.Encoding]::UTF8)
            if (-not $dText.Contains($curVer)) {
                Add-CheckError ("[Check 4 VersionSync] " + $docName + " does not reference current VERSION " + $curVer)
            }
        }

        $pkgPath = Join-Path $root "package_info.json"
        if (-not (Test-Path -LiteralPath $pkgPath)) {
            Add-CheckError "[Check 4 VersionSync] Missing package_info.json"
        } else {
            try {
                $pkgRaw = [System.IO.File]::ReadAllText($pkgPath, [System.Text.Encoding]::UTF8)
                $pkgObj = $pkgRaw | ConvertFrom-Json
                $pkgVer = ""
                if ($null -ne $pkgObj.PSObject.Properties["product_version_label"]) {
                    $pkgVer = [string]$pkgObj.product_version_label
                } elseif ($null -ne $pkgObj.PSObject.Properties["version"]) {
                    $pkgVer = [string]$pkgObj.version
                }
                if ($pkgVer -ne $curVer) {
                    Add-CheckError ("[Check 4 VersionSync] package_info.json version=" + $pkgVer + " != " + $curVer)
                }
                if ($curProd -and $null -ne $pkgObj.PSObject.Properties["product_version"] -and [string]$pkgObj.product_version -ne $curProd) {
                    Add-CheckError ("[Check 4 VersionSync] package_info.json product_version=" + $pkgObj.product_version + " != " + $curProd)
                }
                if ($curExe -and $null -ne $pkgObj.PSObject.Properties["executable_version"] -and [string]$pkgObj.executable_version -ne $curExe) {
                    Add-CheckError ("[Check 4 VersionSync] package_info.json executable_version=" + $pkgObj.executable_version + " != " + $curExe)
                }
            } catch {
                Add-CheckError ("[Check 4 VersionSync] package_info.json parse failed: " + $_.Exception.Message)
            }
        }

        # Unsealed version guard against release_history.json
        $histPath = Join-Path $root "release_history.json"
        $isSealed = $false
        if (Test-Path -LiteralPath $histPath) {
            try {
                $histRaw = [System.IO.File]::ReadAllText($histPath, [System.Text.Encoding]::UTF8)
                $histObj = $histRaw | ConvertFrom-Json
                if ($null -ne $histObj -and $null -ne $histObj.PSObject.Properties[$curVer]) {
                    $isSealed = $true
                }
            } catch {
                Add-CheckError ("[Check 4 ReleaseHistory] release_history.json parse failed: " + $_.Exception.Message)
            }
        }
        if (-not $isSealed) {
            $sealedLabel = [regex]::Unescape('\u5DF2\u5C01\u7248\u6B63\u5F0F\u7248')
            $devLabel1 = [regex]::Unescape('\u5F00\u53D1\u8054\u8C03\u4E2D')
            $devLabel2 = [regex]::Unescape('\u672A\u5C01\u7248')
            foreach ($docName in $docSyncCfg.SealStatusDocs) {
                $docPath = Join-Path $root $docName
                if (-not (Test-Path -LiteralPath $docPath)) { continue }
                $lines = @(Get-Content -LiteralPath $docPath -Encoding UTF8 -TotalCount 25)
                if ($docName -eq "VERSION_SUMMARY.md" -or $docName -eq "CHANGELOG.md") {
                    $sectionLines = New-Object System.Collections.ArrayList
                    $seenHeading = $false
                    foreach ($ln in $lines) {
                        if ($ln -match '^##\s+\[?V\d') {
                            if ($seenHeading) { break }
                            $seenHeading = $true
                        }
                        [void]$sectionLines.Add($ln)
                    }
                    $lines = @($sectionLines.ToArray())
                }
                $head = ($lines -join "`n")
                if ($head.Contains($sealedLabel)) {
                    Add-CheckError ("[Check 4 Unsealed] " + $docName + " header incorrectly marks unsealed " + $curVer + " as '" + $sealedLabel + "'")
                }
                if ((-not $head.Contains($devLabel1)) -and (-not $head.Contains($devLabel2))) {
                    Add-CheckError ("[Check 4 Unsealed] " + $docName + " header must contain '" + $devLabel1 + "' or '" + $devLabel2 + "' while " + $curVer + " is unsealed")
                }
            }
        } else {
            $devLabel1 = [regex]::Unescape('\u5F00\u53D1\u8054\u8C03\u4E2D')
            $devLabel2 = [regex]::Unescape('\u672A\u5C01\u7248')
            $sealedDocs = @()
            if ($null -ne $docSyncCfg.SealedBodyCheckDocs) {
                $sealedDocs = @($docSyncCfg.SealedBodyCheckDocs)
            } else {
                $sealedDocs = @('AI_HANDOFF.md', 'VERSION_SUMMARY.md', 'CURRENT_TASK.md', 'README_ARCHITECTURE.md')
            }
            foreach ($docName in $sealedDocs) {
                $docPath = Join-Path $root $docName
                if (-not (Test-Path -LiteralPath $docPath)) { continue }
                $lines = @(Get-Content -LiteralPath $docPath -Encoding UTF8 -TotalCount 25)
                if ($docName -eq "VERSION_SUMMARY.md" -or $docName -eq "CHANGELOG.md") {
                    $sectionLines = New-Object System.Collections.ArrayList
                    $seenHeading = $false
                    foreach ($ln in $lines) {
                        if ($ln -match '^##\s+\[?V\d') {
                            if ($seenHeading) { break }
                            $seenHeading = $true
                        }
                        if ($seenHeading) {
                            [void]$sectionLines.Add($ln)
                        }
                    }
                    $lines = @($sectionLines.ToArray())
                }
                $head = ($lines -join "`n")
                if ($head.Contains($devLabel1) -or $head.Contains($devLabel2)) {
                    Add-CheckError ("[Check 4 Sealed] " + $docName + " header/section still contains unsealed wording ('" + $devLabel1 + "' or '" + $devLabel2 + "') after " + $curVer + " is sealed")
                }
            }
            $handoffSealedPath = Join-Path $root "AI_HANDOFF.md"
            if (Test-Path -LiteralPath $handoffSealedPath) {
                $handoffFullText = [System.IO.File]::ReadAllText($handoffSealedPath, [System.Text.Encoding]::UTF8)
                $rxCurStatus = [regex]([regex]::Unescape('\u5F53\u524D\u7248\u672C\u72B6\u6001') + '.*?(?:' + $devLabel1 + '|' + $devLabel2 + ')')
                $rxCurVerUnsealed = [regex]([regex]::Escape($curVer) + '.*?(?:' + [regex]::Unescape('\u4ECD\u672A\u5C01\u7248') + '|' + [regex]::Unescape('\u5904\u4E8E') + '.*?' + $devLabel2 + ')')
                if ($rxCurStatus.IsMatch($handoffFullText)) {
                    $mCs = $rxCurStatus.Match($handoffFullText)
                    Add-CheckError ("[Check 4 Sealed] AI_HANDOFF.md body still contains stale unsealed status for " + $curVer + ": '" + $mCs.Value + "'")
                }
                if ($rxCurVerUnsealed.IsMatch($handoffFullText)) {
                    $mCv = $rxCurVerUnsealed.Match($handoffFullText)
                    Add-CheckError ("[Check 4 Sealed] AI_HANDOFF.md body still marks sealed " + $curVer + " as unsealed: '" + $mCv.Value + "'")
                }
            }
        }
    }

    # Check 4 SettingsPageCountSync: verify doc page counts match SettingsForm._pageKeys
    if (Test-Path -LiteralPath $settingsCs) {
        $sRaw = [System.IO.File]::ReadAllText($settingsCs, [System.Text.Encoding]::UTF8)
        $sNoComments = Strip-CSharpCommentsOnly -Text $sRaw
        $pageKeyMatches = [regex]::Matches($sNoComments, '_pageKeys\s*\.\s*Add\s*\(\s*"[^"]+"\s*\)')
        $actualPageCount = $pageKeyMatches.Count
        if ($actualPageCount -le 0) {
            Add-CheckError "[Check 4 SettingsPageCountSync] Unable to parse _pageKeys entries in src\Ui\SettingsForm.cs"
        } else {
            $pageCountRx = [regex]('(?:' + [regex]::Unescape('\u7EDF\u4E00') + '\s*(\d+)\s*' + [regex]::Unescape('\u9875') + '|(\d+)\s*' + [regex]::Unescape('\u9875\u8BBE\u7F6E\u7A97') + ')')
            foreach ($docName in $docSyncCfg.SettingsPageCountDocs) {
                $docPath = Join-Path $root $docName
                if (-not (Test-Path -LiteralPath $docPath)) {
                    Add-CheckError ("[Check 4 SettingsPageCountSync] Missing doc: " + $docName)
                    continue
                }
                $docText = [System.IO.File]::ReadAllText($docPath, [System.Text.Encoding]::UTF8)
                $pMatches = $pageCountRx.Matches($docText)
                if ($pMatches.Count -eq 0) {
                    Add-CheckError ("[Check 4 SettingsPageCountSync] " + $docName + ": missing settings page count wording (expected " + $actualPageCount + ")")
                    continue
                }
                foreach ($pm in $pMatches) {
                    $docCountStr = if ($pm.Groups[1].Success) { $pm.Groups[1].Value } else { $pm.Groups[2].Value }
                    $docCount = [int]$docCountStr
                    if ($docCount -ne $actualPageCount) {
                        Add-CheckError ("[Check 4 SettingsPageCountSync] " + $docName + ": found '" + $pm.Value + "' (" + $docCount + ") != actual SettingsForm._pageKeys count (" + $actualPageCount + ")")
                    }
                }
            }
        }
    } else {
        Add-CheckError "[Check 4 SettingsPageCountSync] Missing src\Ui\SettingsForm.cs"
    }

    # AI_HANDOFF.md auto-managed build info consistency check
    $handoffDoc = Join-Path $root "AI_HANDOFF.md"
    if (Test-Path -LiteralPath $handoffDoc) {
        $handoffText = [System.IO.File]::ReadAllText($handoffDoc, [System.Text.Encoding]::UTF8)
        $beginMarker = "<!-- AUTO_BUILD_INFO:BEGIN -->"
        $endMarker = "<!-- AUTO_BUILD_INFO:END -->"
        $beginIdx = $handoffText.IndexOf($beginMarker, [System.StringComparison]::Ordinal)
        $endIdx = $handoffText.IndexOf($endMarker, [System.StringComparison]::Ordinal)
        $dupBegin = ($beginIdx -ge 0 -and $handoffText.IndexOf($beginMarker, $beginIdx + $beginMarker.Length, [System.StringComparison]::Ordinal) -ge 0)
        $dupEnd = ($endIdx -ge 0 -and $handoffText.IndexOf($endMarker, $endIdx + $endMarker.Length, [System.StringComparison]::Ordinal) -ge 0)
        if ($beginIdx -lt 0 -or $endIdx -lt 0 -or $dupBegin -or $dupEnd -or $endIdx -le $beginIdx) {
            Add-CheckError ("[Check 4 BuildInfoSync] AI_HANDOFF.md must contain a single paired " + $beginMarker + " ... " + $endMarker + " block")
        } else {
            $autoBlock = $handoffText.Substring($beginIdx + $beginMarker.Length, $endIdx - ($beginIdx + $beginMarker.Length))
            $lastBuildStatePath = Join-Path $root "build\state\last_test_build.json"
            if (Test-Path -LiteralPath $lastBuildStatePath) {
                $lbObj = $null
                try {
                    $lbRaw = [System.IO.File]::ReadAllText($lastBuildStatePath, [System.Text.Encoding]::UTF8)
                    $lbObj = $lbRaw | ConvertFrom-Json
                } catch {
                    Add-CheckError ("[Check 4 BuildInfoSync] Failed to parse build\state\last_test_build.json: " + $_.Exception.Message)
                }
                if ($null -ne $lbObj) {
                    $inv = [System.Globalization.CultureInfo]::InvariantCulture
                    $hintMsg = [regex]::Unescape('\u8BF7\u5148\u8FD0\u884C .\\build.ps1 \u5237\u65B0\u6784\u5EFA\u4EA7\u7269\u4E0E AI_HANDOFF.md')
                    $lblGe = [regex]::Unescape('\u4E2A')

                    $recHostSha = if ($null -ne $lbObj.PSObject.Properties["host_sha256"]) { ([string]$lbObj.host_sha256).ToUpperInvariant() } else { "" }
                    $recHostExeRel = if ($null -ne $lbObj.PSObject.Properties["host_exe_rel"]) { ([string]$lbObj.host_exe_rel).Trim() } else { "" }
                    $recEngineSha = if ($null -ne $lbObj.PSObject.Properties["engine_sha256"]) { ([string]$lbObj.engine_sha256).ToUpperInvariant() } else { "" }
                    $recHostBytesFmt = if ($null -ne $lbObj.PSObject.Properties["host_bytes"]) { [string]::Format($inv, "{0:N0}", [long]$lbObj.host_bytes) } else { "" }
                    $recEngineBytesFmt = if ($null -ne $lbObj.PSObject.Properties["engine_bytes"]) { [string]::Format($inv, "{0:N0}", [long]$lbObj.engine_bytes) } else { "" }
                    $recCsCountStr = if ($null -ne $lbObj.PSObject.Properties["cs_file_count"] -and [int]$lbObj.cs_file_count -gt 0) { [string]$lbObj.cs_file_count } else { "" }
                    $recSrcSha = if ($null -ne $lbObj.PSObject.Properties["source_sha256"]) { ([string]$lbObj.source_sha256).Trim() } else { "" }

                    if ($recHostExeRel.Length -gt 0 -and (-not $autoBlock.Contains($recHostExeRel))) {
                        Add-CheckError ("[Check 4 BuildInfoSync] AI_HANDOFF.md missing/mismatched host_exe_rel (" + $recHostExeRel + "); " + $hintMsg)
                    }
                    if ((-not $recHostSha) -or (-not $autoBlock.Contains($recHostSha))) {
                        Add-CheckError ("[Check 4 BuildInfoSync] AI_HANDOFF.md missing/mismatched host_sha256 (" + $recHostSha + "); " + $hintMsg)
                    }
                    if ((-not $recEngineSha) -or (-not $autoBlock.Contains($recEngineSha))) {
                        Add-CheckError ("[Check 4 BuildInfoSync] AI_HANDOFF.md missing/mismatched engine_sha256 (" + $recEngineSha + "); " + $hintMsg)
                    }
                    if ((-not $recHostBytesFmt) -or (-not [regex]::IsMatch($autoBlock, ('(?<![0-9,])' + [regex]::Escape($recHostBytesFmt) + '(?![0-9,])')))) {
                        Add-CheckError ("[Check 4 BuildInfoSync] AI_HANDOFF.md missing/mismatched host_bytes (" + $recHostBytesFmt + "); " + $hintMsg)
                    }
                    if ((-not $recEngineBytesFmt) -or (-not [regex]::IsMatch($autoBlock, ('(?<![0-9,])' + [regex]::Escape($recEngineBytesFmt) + '(?![0-9,])')))) {
                        Add-CheckError ("[Check 4 BuildInfoSync] AI_HANDOFF.md missing/mismatched engine_bytes (" + $recEngineBytesFmt + "); " + $hintMsg)
                    }
                    if (-not $recCsCountStr) {
                        Add-CheckError ("[Check 4 BuildInfoSync] build\state\last_test_build.json missing cs_file_count; " + $hintMsg)
                    } elseif (-not [regex]::IsMatch($autoBlock, ('(?<!\d)' + [regex]::Escape($recCsCountStr) + '\s*' + $lblGe + '\s*`\.cs`'))) {
                        Add-CheckError ("[Check 4 BuildInfoSync] AI_HANDOFF.md missing/mismatched cs_file_count (" + $recCsCountStr + "); " + $hintMsg)
                    }
                    if ((-not $Staged) -and $recSrcSha.Length -gt 0 -and (Test-Path -LiteralPath $srcDir)) {
                        $diskCsCount = @(Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs").Count
                        if (-not [regex]::IsMatch($autoBlock, ('(?<!\d)' + [regex]::Escape([string]$diskCsCount) + '\s*' + $lblGe + '\s*`\.cs`'))) {
                            Add-CheckError ("[Check 4 BuildInfoSync] AI_HANDOFF.md .cs file count does not match disk src\ (" + $diskCsCount + "); " + $hintMsg)
                        }
                    }
                }
            }
        }
    }
}

# Check 5: Readonly V2 reference repo protection
$v2RepoName = [regex]::Unescape('CAD\u63D2\u4EF6_V1.7.16_T3\u4EA4\u63A5\u72EC\u7ACB\u7248')
$v2RepoPath = Join-Path (Split-Path -Parent $root) $v2RepoName
if (Test-Path -LiteralPath (Join-Path $v2RepoPath ".git")) {
    $v2Status = & git -C $v2RepoPath status --short 2>&1
    if ($LASTEXITCODE -ne 0) {
        Add-CheckError ("[Check 5 V2Readonly] git status failed on V2 repo (exit " + $LASTEXITCODE + "): " + ($v2Status -join " "))
    } else {
        $dirty = @($v2Status | Where-Object { $_ -and ([string]$_).Trim().Length -gt 0 })
        if ($dirty.Count -gt 0) {
            Add-CheckError ("[Check 5 V2Readonly] V2 reference repo is dirty: " + ($dirty -join "; "))
        }
    }
}

# Check 6: PowerShell scripts (build.ps1 + tools\*.ps1 + tools\**\*.ps1) must be UTF-8 with BOM
$ps1Targets = @()
if (Test-Path -LiteralPath $buildPs1Path) {
    $ps1Targets += Get-Item -LiteralPath $buildPs1Path
}
if (Test-Path -LiteralPath $toolsDir) {
    $ps1Targets += Get-ChildItem -LiteralPath $toolsDir -Recurse -Filter "*.ps1" -File | Sort-Object FullName
}
foreach ($pf in $ps1Targets) {
    $bytes = [System.IO.File]::ReadAllBytes($pf.FullName)
    $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    if (-not $hasBom) {
        $rel = $pf.FullName.Substring($root.Length + 1).Replace("\", "/")
        Add-CheckError ("[Check 6 Ps1Bom] " + $rel + ": missing UTF-8 BOM")
    }
}

# Check 7: Repo hygiene anti-regression
# 7a: No .gitkeep left inside non-empty directories under src\ and tests\
foreach ($hygieneRootName in @("src", "tests")) {
    $hygieneRoot = Join-Path $root $hygieneRootName
    if (-not (Test-Path -LiteralPath $hygieneRoot)) { continue }
    $gitkeeps = @(Get-ChildItem -LiteralPath $hygieneRoot -Recurse -Force -File -Filter ".gitkeep")
    foreach ($gk in $gitkeeps) {
        $siblings = @(Get-ChildItem -LiteralPath $gk.DirectoryName -Force | Where-Object { $_.Name -ne ".gitkeep" })
        if ($siblings.Count -gt 0) {
            $relGk = $gk.FullName.Substring($root.Length + 1).Replace("\", "/")
            Add-CheckError ("[Check 7 Hygiene] " + $relGk + ": stale .gitkeep in non-empty directory (siblings=" + $siblings.Count + ")")
        }
    }
}

# 7b: build.bat must use CRLF line endings (no bare LF)
$buildBatPath = Join-Path $root "build.bat"
if (-not (Test-Path -LiteralPath $buildBatPath)) {
    Add-CheckError "[Check 7 Hygiene] Missing build.bat"
} else {
    $batBytes = [System.IO.File]::ReadAllBytes($buildBatPath)
    $bareLfCount = 0
    for ($bi = 0; $bi -lt $batBytes.Length; $bi++) {
        if ($batBytes[$bi] -eq 10) {
            if ($bi -eq 0 -or $batBytes[$bi - 1] -ne 13) {
                $bareLfCount++
            }
        }
    }
    if ($bareLfCount -gt 0) {
        Add-CheckError ("[Check 7 Hygiene] build.bat contains bare LF line endings (count=" + $bareLfCount + "); must be CRLF")
    }
}

if ($null -ne $prevConsoleOutputEncoding) {
    try { [Console]::OutputEncoding = $prevConsoleOutputEncoding } catch { }
}

if ($errors.Count -gt 0) {
    foreach ($err in $errors) {
        Write-Host ("STATIC_CHECK_FAIL: " + $err)
    }
    exit 1
}

Write-Host ("STATIC_CHECK_OK (files=" + $csFiles.Count + ")")
exit 0
