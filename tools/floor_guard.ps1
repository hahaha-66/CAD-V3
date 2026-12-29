[CmdletBinding()]
param(
    [switch]$Staged,
    [string]$RepoRoot,
    [switch]$Quiet
)

$ErrorActionPreference = "Stop"

# Force UTF-8 for external tool (git) stdout/stderr decoding in PS 5.1
$prevConsoleOutputEncoding = [Console]::OutputEncoding
$hasConsoleEncoding = $false
try {
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $hasConsoleEncoding = $true
} catch {
    $hasConsoleEncoding = $false
}

function Restore-ConsoleEncoding {
    if ($script:hasConsoleEncoding) {
        try {
            [Console]::OutputEncoding = $script:prevConsoleOutputEncoding
        } catch {
            # Non-interactive host without console handle
        }
    }
}

function Exit-WithCode {
    param([int]$Code)
    Restore-ConsoleEncoding
    exit $Code
}

function Write-Bail {
    param([string]$Message)
    [Console]::Error.WriteLine("floor-guard: " + $Message)
    Exit-WithCode 2
}

function Invoke-Git {
    param(
        [string]$WorkDir,
        [string[]]$GitArgs
    )
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $tmpErr = [System.IO.Path]::GetTempFileName()
    try {
        $rawOut = @(& git -C $WorkDir -c core.quotepath=false -c core.safecrlf=false @GitArgs 2>$tmpErr)
        $rc = $LASTEXITCODE
        $errText = ""
        if (Test-Path -LiteralPath $tmpErr) {
            try {
                $errText = [System.IO.File]::ReadAllText($tmpErr, [System.Text.Encoding]::UTF8).Trim()
            } catch {
                $errText = ""
            }
        }
        $lines = New-Object System.Collections.Generic.List[string]
        foreach ($item in $rawOut) {
            $s = ([string]$item).TrimEnd("`r")
            [void]$lines.Add($s)
        }
        return @{
            ExitCode = $rc
            Lines = $lines
            Text = ($lines -join "`n")
            StdErr = $errText
        }
    } catch {
        return @{
            ExitCode = 127
            Lines = (New-Object System.Collections.Generic.List[string])
            Text = ""
            StdErr = $_.Exception.Message
        }
    } finally {
        $ErrorActionPreference = $prevEap
        if (Test-Path -LiteralPath $tmpErr) {
            try { Remove-Item -LiteralPath $tmpErr -Force -ErrorAction SilentlyContinue } catch { }
        }
    }
}

function Normalize-RelPath {
    param([string]$RawPath)
    if ([string]::IsNullOrEmpty($RawPath)) { return "" }
    $p = $RawPath.TrimEnd("`r").TrimEnd("`t")
    if ($p.Length -ge 2 -and $p.StartsWith('"') -and $p.EndsWith('"')) {
        $p = $p.Substring(1, $p.Length - 2)
    }
    $p = $p.Replace("\", "/")
    if ($p.StartsWith("a/") -or $p.StartsWith("b/")) {
        $p = $p.Substring(2)
    }
    if ($p.StartsWith("./")) {
        $p = $p.Substring(2)
    }
    return $p
}

function Read-TextFileUtf8 {
    param([string]$FullPath)
    if (-not (Test-Path -LiteralPath $FullPath -PathType Leaf)) {
        return $null
    }
    $bytes = [System.IO.File]::ReadAllBytes($FullPath)
    $checkLen = [Math]::Min($bytes.Length, 8192)
    for ($i = 0; $i -lt $checkLen; $i++) {
        if ($bytes[$i] -eq 0) {
            return $null # binary file
        }
    }
    $offset = 0
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        $offset = 3
    }
    return [System.Text.Encoding]::UTF8.GetString($bytes, $offset, $bytes.Length - $offset)
}

function Split-PhysicalLines {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) {
        return ,([string[]]@())
    }
    $norm = ($Text -replace "`r`n", "`n") -replace "`r", "`n"
    if ($norm.EndsWith("`n")) {
        $norm = $norm.Substring(0, $norm.Length - 1)
    }
    if ($norm.Length -eq 0) {
        return ,([string[]]@())
    }
    return ,([string[]]$norm.Split("`n"))
}

function Test-IsCsSource {
    param([string]$RelPath)
    return ($RelPath -match '(?i)^src/.*\.cs$')
}

function Test-IsTestFile {
    param([string]$RelPath)
    if ($RelPath -match '(?i)^tools/test_floor_guard/') {
        return $false
    }
    return (($RelPath -match '(?i)^tools/test_[^/]+/.*\.(cs|ps1)$') -or ($RelPath -match '(?i)^tests/.*\.(cs|ps1)$'))
}

function Test-IsConstraintsFile {
    param([string]$RelPath)
    return ($RelPath -match '(?i)(?:^|/)CONSTRAINTS\.md$')
}

function Test-IsBaselineFile {
    param([string]$RelPath)
    return ($RelPath -ieq "tools/capability_baseline.json")
}

function Test-IsSecretScanTarget {
    param([string]$RelPath)
    if ($RelPath -match '(?i)^tools/test_floor_guard/') {
        return $false
    }
    if ($RelPath -ieq "tools/floor_guard.ps1") {
        return $false
    }
    return (($RelPath -match '(?i)^(src|tools)/') -or ($RelPath -match '(?i)\.md$'))
}

function Test-IsRelevantUntracked {
    param([string]$RelPath)
    return (
        (Test-IsCsSource $RelPath) -or
        (Test-IsTestFile $RelPath) -or
        (Test-IsConstraintsFile $RelPath) -or
        (Test-IsBaselineFile $RelPath) -or
        (Test-IsSecretScanTarget $RelPath)
    )
}

function Test-IsExceptionRow {
    param([string]$Text)
    return ($Text.Trim() -match '^\|\s*(?:W|E)\d+\s*\|')
}

function Get-ConstraintRuleKey {
    param([string]$Text)
    $s = $Text.Trim()
    if ($s.Length -eq 0) { return $null }
    if ($s.StartsWith("|")) {
        # Skip markdown table separator rows such as | :--- | :---: |
        if ($s -match '^\|[\s:\-\|]+\|$') { return $null }
        $cells = $s.Split("|")
        foreach ($c in $cells) {
            $trimmed = $c.Trim()
            if ($trimmed.Length -gt 0) {
                return $trimmed
            }
        }
        return $null
    }
    if ($s -match '^[-*]\s+(.+)$') {
        $body = $Matches[1].Trim()
        # Split on ASCII colon or fullwidth Chinese colon
        $idxAscii = $body.IndexOf(':')
        $idxFull = $body.IndexOf([char]0xFF1A)
        $splitIdx = -1
        if ($idxAscii -ge 0 -and $idxFull -ge 0) {
            $splitIdx = [Math]::Min($idxAscii, $idxFull)
        } elseif ($idxAscii -ge 0) {
            $splitIdx = $idxAscii
        } elseif ($idxFull -ge 0) {
            $splitIdx = $idxFull
        }
        if ($splitIdx -gt 0) {
            return $body.Substring(0, $splitIdx).Trim()
        }
        if ($body -match '^\*\*([^*]+)\*\*') {
            return ("**" + $Matches[1].Trim() + "**")
        }
        return $body
    }
    return $null
}

$rxNumber = [regex]'\d+(?:\.\d+)?'
$rxMinBefore = [regex]'(?i)(>=|>|≥|at least|minimum|\bmin\b|no less than|not fall|not drop|至少|不低于|不少于)\s*$'
$rxMaxBefore = [regex]'(?i)(<=|<|≤|at most|maximum|\bmax\b|no more than|under|below|not grow|not exceed|至多|不超过|不得超过)\s*$'
$rxMinAfter = [regex]'(?i)^\s*\S*\s*(?:\|\s*)?(or more|or higher|must not fall|must not drop|只增不减)'
$rxMaxAfter = [regex]'(?i)^\s*\S*\s*(?:\|\s*)?(or less|or lower|must not grow|must not exceed|只减不增|不得增加)'

function Get-ConstraintThresholds {
    param([string]$Text)
    $out = New-Object System.Collections.Generic.List[object]
    $matches = $script:rxNumber.Matches($Text)
    foreach ($m in $matches) {
        $bStart = [Math]::Max(0, $m.Index - 24)
        $before = $Text.Substring($bStart, $m.Index - $bStart)
        $aStart = $m.Index + $m.Length
        $aLen = [Math]::Min(40, $Text.Length - $aStart)
        $after = ""
        if ($aLen -gt 0) {
            $after = $Text.Substring($aStart, $aLen)
        }
        $dir = "none"
        if ($script:rxMinBefore.IsMatch($before) -or $script:rxMinAfter.IsMatch($after)) {
            $dir = "min"
        } elseif ($script:rxMaxBefore.IsMatch($before) -or $script:rxMaxAfter.IsMatch($after)) {
            $dir = "max"
        }
        [void]$out.Add([PSCustomObject]@{
            Value = [double]::Parse($m.Value, [System.Globalization.CultureInfo]::InvariantCulture)
            Dir = $dir
        })
    }
    return $out
}

function ConvertTo-BaselineSummary {
    param([object]$Obj)
    $hasExplicitTotal = $false
    $explicitTotal = 0.0
    $ruleTotals = @{}
    $fileCounts = @{}
    $grandTotal = 0.0

    if ($null -eq $Obj) {
        return @{
            HasExplicitTotal = $false
            ExplicitTotal = 0.0
            GrandTotal = 0.0
            RuleTotals = $ruleTotals
            FileCounts = $fileCounts
        }
    }

    foreach ($prop in $Obj.PSObject.Properties) {
        $name = [string]$prop.Name
        $val = $prop.Value
        if ($null -eq $val) { continue }
        if ($val -is [int] -or $val -is [long] -or $val -is [double] -or $val -is [decimal]) {
            $num = [double]$val
            if ($name -ieq "total") {
                $hasExplicitTotal = $true
                $explicitTotal = $num
            } else {
                $ruleTotals[$name] = $num
                $grandTotal += $num
            }
        } elseif ($val -is [System.Management.Automation.PSCustomObject]) {
            $rSum = 0.0
            foreach ($fp in $val.PSObject.Properties) {
                $fName = [string]$fp.Name
                $fVal = $fp.Value
                if ($fVal -is [int] -or $fVal -is [long] -or $fVal -is [double] -or $fVal -is [decimal]) {
                    $fn = [double]$fVal
                    $rSum += $fn
                    $fileCounts[($name + "/" + $fName)] = $fn
                } else {
                    throw ("Non-numeric entry under rule '" + $name + "'")
                }
            }
            $ruleTotals[$name] = $rSum
            $grandTotal += $rSum
        } else {
            throw ("Unsupported JSON value type for key '" + $name + "'")
        }
    }

    return @{
        HasExplicitTotal = $hasExplicitTotal
        ExplicitTotal = $explicitTotal
        GrandTotal = $grandTotal
        RuleTotals = $ruleTotals
        FileCounts = $fileCounts
    }
}

# 1. Resolve repository root and verify git work tree
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
if ([string]::IsNullOrEmpty($RepoRoot)) {
    $targetRoot = Split-Path -Parent $toolsDir
} else {
    $targetRoot = $RepoRoot
}

if (-not (Test-Path -LiteralPath $targetRoot -PathType Container)) {
    Write-Bail ("repository path does not exist: " + $targetRoot)
}

$resolvedRoot = (Resolve-Path -LiteralPath $targetRoot).Path
$topRes = Invoke-Git -WorkDir $resolvedRoot -GitArgs @("rev-parse", "--show-toplevel")
if ($topRes.ExitCode -ne 0 -or $topRes.Lines.Count -eq 0 -or [string]::IsNullOrEmpty($topRes.Lines[0].Trim())) {
    Write-Bail "not inside a git work tree"
}
$gitTop = $topRes.Lines[0].Trim().Replace("/", "\")

# 2. Check whether HEAD exists
$headRes = Invoke-Git -WorkDir $gitTop -GitArgs @("rev-parse", "--verify", "HEAD")
$hasHead = ($headRes.ExitCode -eq 0)

# 3. Collect diff lines
$diffLines = New-Object System.Collections.Generic.List[string]
if ($Staged) {
    $dRes = Invoke-Git -WorkDir $gitTop -GitArgs @("diff", "--cached", "--unified=0", "--")
    if ($dRes.ExitCode -ne 0) {
        Write-Bail ("git diff --cached failed (exit " + $dRes.ExitCode + ")")
    }
    foreach ($l in $dRes.Lines) { [void]$diffLines.Add($l) }
} else {
    if ($hasHead) {
        $dRes = Invoke-Git -WorkDir $gitTop -GitArgs @("diff", "--unified=0", "HEAD", "--")
        if ($dRes.ExitCode -ne 0) {
            Write-Bail ("git diff HEAD failed (exit " + $dRes.ExitCode + ")")
        }
        foreach ($l in $dRes.Lines) { [void]$diffLines.Add($l) }
    } else {
        $dCached = Invoke-Git -WorkDir $gitTop -GitArgs @("diff", "--cached", "--unified=0", "--")
        if ($dCached.ExitCode -ne 0) {
            Write-Bail ("git diff --cached failed (exit " + $dCached.ExitCode + ")")
        }
        foreach ($l in $dCached.Lines) { [void]$diffLines.Add($l) }
        $dWork = Invoke-Git -WorkDir $gitTop -GitArgs @("diff", "--unified=0", "--")
        if ($dWork.ExitCode -ne 0) {
            Write-Bail ("git diff failed (exit " + $dWork.ExitCode + ")")
        }
        foreach ($l in $dWork.Lines) { [void]$diffLines.Add($l) }
    }
}

# 4. Parse unified=0 diff
$added = New-Object System.Collections.Generic.List[object]
$removed = New-Object System.Collections.Generic.List[object]
$deletedFiles = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
$newFiles = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)
$touchedFiles = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::OrdinalIgnoreCase)

$rxHunk = [regex]'^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@'
$inHeader = $false
$oldFile = ""
$newFile = ""
$curFile = ""
$oldLine = 0
$newLine = 0

foreach ($line in $diffLines) {
    if ($line.StartsWith("diff ")) {
        $inHeader = $true
        $oldFile = ""
        $newFile = ""
        $curFile = ""
    } elseif ($line.StartsWith("@@")) {
        $inHeader = $false
        $hm = $rxHunk.Match($line)
        if ($hm.Success) {
            $oldLine = [int]$hm.Groups[1].Value
            $newLine = [int]$hm.Groups[2].Value
        } else {
            $oldLine = 0
            $newLine = 0
        }
    } elseif ($inHeader) {
        if ($line.StartsWith("--- ")) {
            $oldFile = Normalize-RelPath ($line.Substring(4))
        } elseif ($line.StartsWith("+++ ")) {
            $newFile = Normalize-RelPath ($line.Substring(4))
            if ($oldFile -eq "/dev/null" -and $newFile -ne "/dev/null") {
                $curFile = $newFile
                [void]$newFiles.Add($curFile)
                [void]$touchedFiles.Add($curFile)
            } elseif ($newFile -eq "/dev/null" -and $oldFile -ne "/dev/null") {
                $curFile = $oldFile
                [void]$deletedFiles.Add($curFile)
                [void]$touchedFiles.Add($curFile)
            } else {
                $curFile = $newFile
                if ($curFile.Length -gt 0) {
                    [void]$touchedFiles.Add($curFile)
                }
            }
        }
    } else {
        if ($line.StartsWith("+")) {
            [void]$added.Add([PSCustomObject]@{
                File = $curFile
                Line = $newLine
                Text = $line.Substring(1)
            })
            $newLine++
        } elseif ($line.StartsWith("-")) {
            [void]$removed.Add([PSCustomObject]@{
                File = $curFile
                OldPath = $oldFile
                Line = $oldLine
                Text = $line.Substring(1)
            })
            $oldLine++
        } elseif ($line.StartsWith(" ")) {
            $oldLine++
            $newLine++
        }
    }
}

# 5. Include untracked files in non-Staged mode
if (-not $Staged) {
    $uRes = Invoke-Git -WorkDir $gitTop -GitArgs @("ls-files", "--others", "--exclude-standard")
    if ($uRes.ExitCode -ne 0) {
        Write-Bail ("git ls-files --others failed (exit " + $uRes.ExitCode + ")")
    }
    foreach ($rawU in $uRes.Lines) {
        $relU = Normalize-RelPath $rawU
        if ([string]::IsNullOrEmpty($relU)) { continue }
        if (-not (Test-IsRelevantUntracked $relU)) { continue }
        [void]$newFiles.Add($relU)
        [void]$touchedFiles.Add($relU)
        $fullU = Join-Path $gitTop ($relU.Replace("/", "\"))
        $contentU = Read-TextFileUtf8 $fullU
        if ($null -eq $contentU) { continue }
        $uLines = Split-PhysicalLines $contentU
        for ($li = 0; $li -lt $uLines.Length; $li++) {
            [void]$added.Add([PSCustomObject]@{
                File = $relU
                Line = ($li + 1)
                Text = $uLines[$li]
            })
        }
    }
}

# 6. Findings list (strictly redacted: only rule + file:line, never code content)
$findings = New-Object System.Collections.Generic.List[object]
function Add-Finding {
    param(
        [string]$Rule,
        [string]$Where
    )
    [void]$script:findings.Add([PSCustomObject]@{
        Rule = $Rule
        Where = $Where
    })
}

# Regex patterns (explicit options where case matters)
$rxSuppression = [regex]'(?i)(#pragma\s+warning\s+disable|SkipGate|floor-guard-ignore|noqa)'
$rxStubNotImpl = [regex]'throw\s+new\s+(?:System\.)?NotImplementedException\b'
$rxEmptyCatch = [regex]'catch\s*(?:\([^)]*\))?\s*\{\s*\}'
$rxTodoComment = [regex]'(?://.*\b(?:TODO|FIXME)\b|/\*.*\b(?:TODO|FIXME)\b)'
$rxTestSkip = [regex]'(\[Ignore\]|-SkipTests|#\s*SKIP_TEST)'
$rxAssertion = [regex]'(\bAssert\b|Fail\s*\(|throw\s+new\s+(?:System\.)?Exception\s*\(|(?i)\bexit\s+1\b)'
$rxPartFile = [regex]'(?i)\.Part\d*\.cs$'
$rxSecretToken = [regex]'ghp_[A-Za-z0-9]{20,}'
$rxSecretPrivKey = [regex]'-----BEGIN .*PRIVATE KEY-----'
$rxSecretXpPass = [regex]'(?i)XP_VM_PASS\s*=\s*["''][^"''\$\s]{4,}["'']'

# Per-test-file assertion counters
$testAssertRemoved = @{}
$testAssertAdded = @{}

# Track CONSTRAINTS.md edits (skipped if newly created)
$removedConstraintRules = New-Object System.Collections.Generic.List[object]
$addedConstraintRules = New-Object System.Collections.Generic.List[object]

# Walk added lines
foreach ($entry in $added) {
    $f = $entry.File
    $ln = $entry.Line
    $t = $entry.Text
    $loc = ($f + ":" + $ln)

    # Check 1 & 2: silenced-checker & unfinished-work in src\*.cs
    if (Test-IsCsSource $f) {
        if ($rxSuppression.IsMatch($t)) {
            Add-Finding -Rule "silenced-checker" -Where $loc
        }
        if ($rxStubNotImpl.IsMatch($t) -or $rxEmptyCatch.IsMatch($t) -or $rxTodoComment.IsMatch($t)) {
            Add-Finding -Rule "unfinished-work" -Where $loc
        }
    }

    # Check 3: test-made-easier & added assertion count
    if (Test-IsTestFile $f) {
        if ($rxTestSkip.IsMatch($t)) {
            Add-Finding -Rule "test-made-easier" -Where $loc
        }
        if ((-not $deletedFiles.Contains($f)) -and (-not $newFiles.Contains($f)) -and $rxAssertion.IsMatch($t)) {
            if (-not $testAssertAdded.ContainsKey($f)) { $testAssertAdded[$f] = 0 }
            $testAssertAdded[$f]++
        }
    }

    # Check 4: CONSTRAINTS.md new-exception & rule rows
    if ((Test-IsConstraintsFile $f) -and (-not $newFiles.Contains($f))) {
        if (Test-IsExceptionRow $t) {
            Add-Finding -Rule "new-exception" -Where $loc
        }
        $rk = Get-ConstraintRuleKey $t
        if ($null -ne $rk) {
            [void]$addedConstraintRules.Add([PSCustomObject]@{
                File = $f
                Line = $ln
                Key = $rk
                Text = $t
            })
        }
    }

    # Check 7: hardcoded-secret (strictly redacted)
    if (Test-IsSecretScanTarget $f) {
        if ($rxSecretToken.IsMatch($t) -or $rxSecretPrivKey.IsMatch($t) -or $rxSecretXpPass.IsMatch($t)) {
            Add-Finding -Rule "hardcoded-secret" -Where $loc
        }
    }
}

# Check 3b: deleted test files
foreach ($df in $deletedFiles) {
    if (Test-IsTestFile $df) {
        Add-Finding -Rule "test-deleted" -Where ($df + " (file deleted)")
    }
}

# Walk removed lines
foreach ($entry in $removed) {
    $f = $entry.File
    $oldP = $entry.OldPath
    $ln = $entry.Line
    $t = $entry.Text

    # Check 3c: removed assertions from existing test files
    if ((Test-IsTestFile $f) -and (-not $deletedFiles.Contains($f)) -and (-not $newFiles.Contains($f))) {
        if ($rxAssertion.IsMatch($t)) {
            if (-not $testAssertRemoved.ContainsKey($f)) { $testAssertRemoved[$f] = 0 }
            $testAssertRemoved[$f]++
        }
    }

    # Check 4b: removed CONSTRAINTS.md rule rows
    if ((Test-IsConstraintsFile $f) -and (-not $newFiles.Contains($f))) {
        $rk = Get-ConstraintRuleKey $t
        if ($null -ne $rk) {
            [void]$removedConstraintRules.Add([PSCustomObject]@{
                File = $f
                OldPath = $oldP
                Line = $ln
                Key = $rk
                Text = $t
            })
        }
    }
}

# Check 3d: net assertion count drop per existing test file
foreach ($tf in ($testAssertRemoved.Keys | Sort-Object)) {
    $remCnt = [int]$testAssertRemoved[$tf]
    $addCnt = 0
    if ($testAssertAdded.ContainsKey($tf)) {
        $addCnt = [int]$testAssertAdded[$tf]
    }
    if ($remCnt -gt $addCnt) {
        Add-Finding -Rule "assertion-count-dropped" -Where ($tf + " (assertions -" + $remCnt + "/+" + $addCnt + ")")
    }
}

# Check 4c: pair removed/added CONSTRAINTS.md rules
$usedAddedIdx = New-Object System.Collections.Generic.HashSet[int]
foreach ($r in $removedConstraintRules) {
    $matchIdx = -1
    for ($ai = 0; $ai -lt $addedConstraintRules.Count; $ai++) {
        if ($usedAddedIdx.Contains($ai)) { continue }
        if ($addedConstraintRules[$ai].Key -eq $r.Key) {
            $matchIdx = $ai
            break
        }
    }
    $rLoc = ($r.OldPath + ":" + $r.Line + " (removed)")
    if ($matchIdx -lt 0) {
        # Dropping an exception row tightens the floor: silent
        if (-not (Test-IsExceptionRow $r.Text)) {
            Add-Finding -Rule "rule-removed" -Where $rLoc
        }
        continue
    }
    [void]$usedAddedIdx.Add($matchIdx)
    $a = $addedConstraintRules[$matchIdx]
    $aLoc = ($a.File + ":" + $a.Line)
    $beforeTh = Get-ConstraintThresholds $r.Text
    $afterTh = Get-ConstraintThresholds $a.Text
    foreach ($dir in @("min", "max")) {
        $was = @($beforeTh | Where-Object { $_.Dir -eq $dir })
        $now = @($afterTh | Where-Object { $_.Dir -eq $dir })
        for ($ti = 0; $ti -lt $was.Count; $ti++) {
            if ($ti -ge $now.Count) {
                Add-Finding -Rule "threshold-loosened" -Where ($rLoc + " -> " + $aLoc + " (" + $dir + " threshold removed)")
                break
            }
            $bv = [double]$was[$ti].Value
            $nv = [double]$now[$ti].Value
            if ($dir -eq "min" -and $nv -lt $bv) {
                Add-Finding -Rule "threshold-loosened" -Where ($rLoc + " -> " + $aLoc + " (min " + $bv + " -> " + $nv + ")")
                break
            }
            if ($dir -eq "max" -and $nv -gt $bv) {
                Add-Finding -Rule "threshold-loosened" -Where ($rLoc + " -> " + $aLoc + " (max " + $bv + " -> " + $nv + ")")
                break
            }
        }
    }
}

# Check 5: tools/capability_baseline.json ratchet
$baselineRel = "tools/capability_baseline.json"
if ($hasHead -and $touchedFiles.Contains($baselineRel)) {
    $oldBRes = Invoke-Git -WorkDir $gitTop -GitArgs @("show", ("HEAD:" + $baselineRel))
    if ($oldBRes.ExitCode -eq 0) {
        $newRaw = $null
        if ($deletedFiles.Contains($baselineRel)) {
            Add-Finding -Rule "baseline-increased" -Where ($baselineRel + " (file deleted)")
        } else {
            if ($Staged) {
                $newBRes = Invoke-Git -WorkDir $gitTop -GitArgs @("show", (":" + $baselineRel))
                if ($newBRes.ExitCode -ne 0) {
                    Write-Bail ("unable to read staged " + $baselineRel)
                }
                $newRaw = $newBRes.Text
            } else {
                $fullB = Join-Path $gitTop ($baselineRel.Replace("/", "\"))
                $newRaw = Read-TextFileUtf8 $fullB
                if ($null -eq $newRaw) {
                    Write-Bail ("unable to read " + $baselineRel)
                }
            }
            $parseOk = $true
            $oldSum = $null
            $newSum = $null
            try {
                $oldObj = $oldBRes.Text | ConvertFrom-Json
                $oldSum = ConvertTo-BaselineSummary $oldObj
            } catch {
                Write-Bail ("failed to parse HEAD " + $baselineRel)
            }
            try {
                $newObj = $newRaw | ConvertFrom-Json
                $newSum = ConvertTo-BaselineSummary $newObj
            } catch {
                $parseOk = $false
                Add-Finding -Rule "baseline-increased" -Where ($baselineRel + " (invalid JSON)")
            }
            if ($parseOk) {
                if ($oldSum.HasExplicitTotal -or $newSum.HasExplicitTotal) {
                    if ($newSum.ExplicitTotal -gt $oldSum.ExplicitTotal) {
                        Add-Finding -Rule "baseline-increased" -Where ($baselineRel + ":total (" + $oldSum.ExplicitTotal + " -> " + $newSum.ExplicitTotal + ")")
                    }
                }
                if ($newSum.GrandTotal -gt $oldSum.GrandTotal) {
                    Add-Finding -Rule "baseline-increased" -Where ($baselineRel + ":grand_total (" + $oldSum.GrandTotal + " -> " + $newSum.GrandTotal + ")")
                }
                foreach ($rk in ($newSum.RuleTotals.Keys | Sort-Object)) {
                    $nv = [double]$newSum.RuleTotals[$rk]
                    $ov = 0.0
                    if ($oldSum.RuleTotals.ContainsKey($rk)) {
                        $ov = [double]$oldSum.RuleTotals[$rk]
                    }
                    if ($nv -gt $ov) {
                        Add-Finding -Rule "baseline-increased" -Where ($baselineRel + ":" + $rk + " (" + $ov + " -> " + $nv + ")")
                    }
                }
                foreach ($fk in ($newSum.FileCounts.Keys | Sort-Object)) {
                    $nv = [double]$newSum.FileCounts[$fk]
                    $ov = 0.0
                    if ($oldSum.FileCounts.ContainsKey($fk)) {
                        $ov = [double]$oldSum.FileCounts[$fk]
                    }
                    if ($nv -gt $ov) {
                        Add-Finding -Rule "baseline-increased" -Where ($baselineRel + ":" + $fk + " (" + $ov + " -> " + $nv + ")")
                    }
                }
            }
        }
    }
}

# Check 6: new src\*.cs bloat and mechanical *.Part*.cs split files
foreach ($nf in ($newFiles | Sort-Object)) {
    if (-not (Test-IsCsSource $nf)) { continue }
    if ($rxPartFile.IsMatch($nf)) {
        Add-Finding -Rule "new-part-file" -Where $nf
    }
    $nfText = $null
    if ($Staged) {
        $showRes = Invoke-Git -WorkDir $gitTop -GitArgs @("show", (":" + $nf))
        if ($showRes.ExitCode -eq 0) {
            $nfText = $showRes.Text
        }
    } else {
        $fullNf = Join-Path $gitTop ($nf.Replace("/", "\"))
        $nfText = Read-TextFileUtf8 $fullNf
    }
    if ($null -ne $nfText) {
        $nfLines = Split-PhysicalLines $nfText
        if ($nfLines.Length -gt 800) {
            Add-Finding -Rule "new-file-over-800-lines" -Where ($nf + " (" + $nfLines.Length + " lines)")
        }
    }
}

# Output summary
if ($findings.Count -eq 0) {
    if (-not $Quiet) {
        Write-Host "floor-guard: clean"
    }
    Exit-WithCode 0
}

[Console]::Error.WriteLine("floor-guard: " + $findings.Count + " floor violation(s):")
foreach ($fi in $findings) {
    [Console]::Error.WriteLine("  [" + $fi.Rule + "] " + $fi.Where)
}
[Console]::Error.WriteLine("Each finding is a move that lowers the quality floor. Fix the change rather than weakening the bar.")
Exit-WithCode 1
