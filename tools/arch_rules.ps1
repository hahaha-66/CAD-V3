[CmdletBinding()]
param(
    [switch]$Staged
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$srcDir = Join-Path $root "src"

$violations = New-Object System.Collections.Generic.List[string]

function Add-Violation {
    param([string]$Message)
    [void]$violations.Add($Message)
}

function Strip-CSharpCommentsAndStrings {
    param([string]$Text)
    # Remove verbatim strings, regular strings, char literals, block comments, line comments.
    # Preserve newlines so line-based checks stay aligned.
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

function Get-LineCount {
    param([string]$Content)
    if ($null -eq $Content -or $Content.Length -eq 0) {
        return 0
    }
    $normalized = $Content -replace "`r`n", "`n"
    $normalized = $normalized -replace "`r", "`n"
    if ($normalized.EndsWith("`n")) {
        $normalized = $normalized.Substring(0, $normalized.Length - 1)
    }
    if ($normalized.Length -eq 0) {
        return 0
    }
    return ($normalized.Split("`n")).Count
}

function Get-TargetFiles {
    param([bool]$UseStaged)
    $items = New-Object System.Collections.Generic.List[PSObject]

    if ($UseStaged) {
        $gitDir = Join-Path $root ".git"
        if (-not (Test-Path -LiteralPath $gitDir)) {
            Write-Host "[ARCH WARN] -Staged requested but .git not found; falling back to disk scan."
            $UseStaged = $false
        }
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
            $spec = ":" + $rel
            $rawBytes = & git -C $root show $spec 2>&1
            if ($LASTEXITCODE -ne 0) {
                throw ("git show " + $spec + " failed (exit " + $LASTEXITCODE + "): " + ($rawBytes -join " "))
            }
            $content = ($rawBytes -join "`n")
            [void]$items.Add([PSCustomObject]@{
                RelPath = $rel
                Content = $content
            })
        }
        return $items
    }

    if (-not (Test-Path -LiteralPath $srcDir)) {
        throw "Missing src directory: $srcDir"
    }
    $files = Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs" | Sort-Object FullName
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($root.Length + 1).Replace("\", "/")
        $content = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
        [void]$items.Add([PSCustomObject]@{
            RelPath = $rel
            Content = $content
        })
    }
    return $items
}

function Get-UsingNamespaces {
    param([string]$CodeOnly)
    $list = New-Object System.Collections.Generic.List[string]
    $rx = [regex]'(?m)^\s*using\s+(?:[A-Za-z_][A-Za-z0-9_]*\s*=\s*)?([A-Za-z_][A-Za-z0-9_\.]*)\s*;'
    foreach ($m in $rx.Matches($CodeOnly)) {
        $ns = $m.Groups[1].Value.Trim()
        if ($ns) {
            [void]$list.Add($ns)
        }
    }
    return $list
}

function Test-NsMatch {
    param(
        [string]$Ns,
        [string]$Prefix
    )
    if ($Ns.Equals($Prefix, [System.StringComparison]::Ordinal)) {
        return $true
    }
    if ($Ns.StartsWith($Prefix + ".", [System.StringComparison]::Ordinal)) {
        return $true
    }
    return $false
}

function Test-FqnRef {
    param(
        [string]$Body,
        [string]$Prefix
    )
    $escaped = [regex]::Escape($Prefix)
    $pattern = '(?<![A-Za-z0-9_\.])' + $escaped + '(?=\.)'
    return ([regex]::IsMatch($Body, $pattern))
}

function Add-ForbiddenRefViolations {
    param(
        [string]$RuleTag,
        [string]$RelPath,
        [string[]]$Usings,
        [string]$BodyNoDecl,
        [string[]]$Prefixes,
        [string]$MessagePrefix
    )
    foreach ($prefix in $Prefixes) {
        $hitUsing = $false
        foreach ($ns in $Usings) {
            if (Test-NsMatch $ns $prefix) {
                Add-Violation ($RuleTag + " " + $RelPath + " " + $MessagePrefix + " using: " + $ns)
                $hitUsing = $true
            }
        }
        if (-not $hitUsing) {
            if (Test-FqnRef -Body $BodyNoDecl -Prefix $prefix) {
                Add-Violation ($RuleTag + " " + $RelPath + " " + $MessagePrefix + " FQN reference: " + $prefix)
            }
        }
    }
}

function Get-LayerInfo {
    param([string]$RelPath)
    # Returns LayerName, Rank (0..5, or -1 for Jdpaint domain), IsHostRoot, IsTaskCommon, TaskPrefix
    if ($RelPath -match '^src/Contracts/') {
        return @{ Name = "Contracts"; Rank = 0; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
    }
    if ($RelPath -match '^src/Infra/') {
        return @{ Name = "Infra"; Rank = 1; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
    }
    if ($RelPath -match '^src/Core/') {
        return @{ Name = "Core"; Rank = 2; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
    }
    if ($RelPath -match '^src/Tasks/Common/') {
        return @{ Name = "Tasks.Common"; Rank = 3; IsHostRoot = $false; IsTaskCommon = $true; TaskPrefix = "" }
    }
    if ($RelPath -match '^src/Tasks/(Task0[1-8])') {
        return @{ Name = "Tasks"; Rank = 3; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = $Matches[1] }
    }
    if ($RelPath -match '^src/Tasks/') {
        return @{ Name = "Tasks"; Rank = 3; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
    }
    if ($RelPath -eq 'src/App/Host/Program.cs' -or $RelPath -eq 'src/App/Host/HostCoordinator.cs') {
        return @{ Name = "App.Host"; Rank = 4; IsHostRoot = $true; IsTaskCommon = $false; TaskPrefix = "" }
    }
    if ($RelPath -match '^src/App/Host/') {
        return @{ Name = "App.Host"; Rank = 4; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
    }
    if ($RelPath -match '^src/App/Engine/') {
        return @{ Name = "App.Engine"; Rank = 4; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
    }
    if ($RelPath -match '^src/App/') {
        return @{ Name = "App"; Rank = 4; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
    }
    if ($RelPath -match '^src/Ui/') {
        return @{ Name = "Ui"; Rank = 5; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
    }
    if ($RelPath -match '^src/Jdpaint/') {
        return @{ Name = "Jdpaint"; Rank = -1; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
    }
    return @{ Name = "Unknown"; Rank = -9; IsHostRoot = $false; IsTaskCommon = $false; TaskPrefix = "" }
}

$targets = Get-TargetFiles -UseStaged ([bool]$Staged)
$taskClassRx = [regex]'\b(Task0[1-8])[A-Za-z0-9_]*'

foreach ($item in $targets) {
    $rel = $item.RelPath
    $content = $item.Content
    $codeOnly = Strip-CSharpCommentsAndStrings -Text $content
    $usings = Get-UsingNamespaces -CodeOnly $codeOnly
    $bodyNoDecl = [regex]::Replace($codeOnly, '(?m)^\s*(?:namespace\s+[A-Za-z0-9_\.]+|using\s+(?:[A-Za-z_][A-Za-z0-9_]*\s*=\s*)?[A-Za-z0-9_\.]+\s*;)', '')
    $info = Get-LayerInfo -RelPath $rel

    # Rule 6: Single file <= 1,200 lines (zero waiver baseline)
    $lineCount = Get-LineCount -Content $content
    if ($lineCount -gt 1200) {
        Add-Violation ("[Rule 6 MaxLines] " + $rel + " has " + $lineCount + " lines (limit 1200)")
    }

    if ($info.Name -eq "Unknown") {
        Add-Violation ("[Rule 0 Layer] " + $rel + " is outside recognized 6-layer + Jdpaint directories")
        continue
    }

    # Rule 1: Core purity (using + FQN)
    if ($info.Name -eq "Core") {
        Add-ForbiddenRefViolations -RuleTag "[Rule 1 CorePurity]" -RelPath $rel -Usings $usings -BodyNoDecl $bodyNoDecl `
            -Prefixes @("System.Windows.Forms", "Autodesk", "PureCS.Infra", "PureCS.Tasks", "PureCS.App", "PureCS.Ui", "PureCS.Jdpaint") `
            -MessagePrefix "forbidden"

        # Rule 7: Core zero reflection (forbid using System.Reflection and body \bSystem\.Reflection\b)
        $coreHasReflUsing = $false
        foreach ($ns in $usings) {
            if (Test-NsMatch $ns "System.Reflection") {
                Add-Violation ("[Rule 7 CoreNoReflection] " + $rel + " forbidden using: " + $ns)
                $coreHasReflUsing = $true
            }
        }
        if ((-not $coreHasReflUsing) -and [regex]::IsMatch($bodyNoDecl, '\bSystem\.Reflection\b')) {
            Add-Violation ("[Rule 7 CoreNoReflection] " + $rel + " forbidden reflection reference: System.Reflection")
        }
    }

    # Rule 1b: L0-L4 zero UI (with explicit composition-root whitelist for App\Host\Program.cs and HostCoordinator.cs)
    if ($info.Rank -ge 0 -and $info.Rank -le 4 -and (-not $info.IsHostRoot)) {
        Add-ForbiddenRefViolations -RuleTag "[Rule 1b ZeroUI]" -RelPath $rel -Usings $usings -BodyNoDecl $bodyNoDecl `
            -Prefixes @("System.Windows.Forms", "PureCS.Ui") `
            -MessagePrefix "forbidden UI"
    }

    # App\Host\* (including Program.cs and HostCoordinator.cs) must never reference Autodesk.*, Infra.Cad, Core*, Tasks*
    if ($info.Name -eq "App.Host") {
        Add-ForbiddenRefViolations -RuleTag "[Rule 1b HostIsolation]" -RelPath $rel -Usings $usings -BodyNoDecl $bodyNoDecl `
            -Prefixes @("Autodesk", "PureCS.Infra.Cad", "PureCS.Core", "PureCS.Tasks") `
            -MessagePrefix "forbidden"
    }

    # App\Engine\* must never reference PureCS.Jdpaint (App\Host\* is allowed to reference PureCS.Jdpaint)
    if ($info.Name -eq "App.Engine") {
        Add-ForbiddenRefViolations -RuleTag "[Rule 1c EngineIsolation]" -RelPath $rel -Usings $usings -BodyNoDecl $bodyNoDecl `
            -Prefixes @("PureCS.Jdpaint") `
            -MessagePrefix "forbidden"
    }

    # Rule 2: No upward dependencies across PureCS.* layers (using + FQN)
    if ($info.Name -eq "Contracts") {
        foreach ($ns in $usings) {
            if ((Test-NsMatch $ns "PureCS") -and (-not (Test-NsMatch $ns "PureCS.Contracts"))) {
                Add-Violation ("[Rule 2 Upward] " + $rel + " (Contracts/L0) forbidden using: " + $ns)
            }
        }
        Add-ForbiddenRefViolations -RuleTag "[Rule 2 Upward]" -RelPath $rel -Usings @() -BodyNoDecl $bodyNoDecl `
            -Prefixes @("PureCS.Infra", "PureCS.Core", "PureCS.Tasks", "PureCS.App", "PureCS.Ui", "PureCS.Jdpaint") `
            -MessagePrefix "(Contracts/L0) forbidden"
    }
    elseif ($info.Name -eq "Infra") {
        Add-ForbiddenRefViolations -RuleTag "[Rule 2 Upward]" -RelPath $rel -Usings $usings -BodyNoDecl $bodyNoDecl `
            -Prefixes @("PureCS.Core", "PureCS.Tasks", "PureCS.App", "PureCS.Ui", "PureCS.Jdpaint") `
            -MessagePrefix "(Infra/L1) forbidden"
    }
    elseif ($info.Name -eq "Tasks" -or $info.Name -eq "Tasks.Common") {
        Add-ForbiddenRefViolations -RuleTag "[Rule 2 Upward]" -RelPath $rel -Usings $usings -BodyNoDecl $bodyNoDecl `
            -Prefixes @("PureCS.App", "PureCS.Ui", "PureCS.Jdpaint") `
            -MessagePrefix "(Tasks/L3) forbidden"
    }
    elseif ($info.Name -eq "App" -or $info.Name -eq "App.Engine") {
        Add-ForbiddenRefViolations -RuleTag "[Rule 2 Upward]" -RelPath $rel -Usings $usings -BodyNoDecl $bodyNoDecl `
            -Prefixes @("PureCS.Ui") `
            -MessagePrefix "(App/L4) forbidden"
    }

    # Rule 3: Cross-task isolation (Task0X must not reference Task0Y; Tasks.Common must not reference Task01..08)
    if ($info.IsTaskCommon) {
        $seen = @{}
        foreach ($m in $taskClassRx.Matches($codeOnly)) {
            $token = $m.Value
            if (-not $seen.ContainsKey($token)) {
                $seen[$token] = $true
                Add-Violation ("[Rule 3 TaskIsolation] " + $rel + " (Tasks.Common) must not reference " + $token)
            }
        }
    }
    elseif ($info.TaskPrefix) {
        $seen = @{}
        foreach ($m in $taskClassRx.Matches($codeOnly)) {
            $prefix = $m.Groups[1].Value
            if ($prefix -ne $info.TaskPrefix) {
                $token = $m.Value
                if (-not $seen.ContainsKey($token)) {
                    $seen[$token] = $true
                    Add-Violation ("[Rule 3 TaskIsolation] " + $rel + " (" + $info.TaskPrefix + ") references " + $token)
                }
            }
        }
    }

    # Rule 4: UI must not directly reference Autodesk.*, PureCS.Infra.Cad, or PureCS.Tasks* (using + FQN)
    if ($info.Name -eq "Ui") {
        Add-ForbiddenRefViolations -RuleTag "[Rule 4 UiIsolation]" -RelPath $rel -Usings $usings -BodyNoDecl $bodyNoDecl `
            -Prefixes @("Autodesk", "PureCS.Infra.Cad", "PureCS.Tasks") `
            -MessagePrefix "forbidden"
    }

    # Rule 5: Jdpaint domain isolation (using + FQN, incl. PureCS.App and PureCS.Core)
    if ($info.Name -eq "Jdpaint") {
        Add-ForbiddenRefViolations -RuleTag "[Rule 5 JdpaintIsolation]" -RelPath $rel -Usings $usings -BodyNoDecl $bodyNoDecl `
            -Prefixes @("Autodesk", "PureCS.Infra.Cad", "PureCS.Tasks", "PureCS.Ui", "System.Windows.Forms", "PureCS.App", "PureCS.Core") `
            -MessagePrefix "forbidden"
    }
}

# Rule 8: Logical class (aggregated partial classes) anti-bloat baseline check
$maxLogicalClassLines = 5000
$logicalTargets = if ($Staged) { Get-TargetFiles -UseStaged $false } else { $targets }
$nsDeclRx = [regex]'(?m)^\s*namespace\s+([A-Za-z_][A-Za-z0-9_\.]*)'
$partialClassRx = [regex]'(?m)^\s*(?:(?:public|internal|private|protected|static|abstract|sealed|new)\s+)*partial\s+class\s+([A-Za-z_][A-Za-z0-9_]*)\b'
$classTotals = @{}
foreach ($lItem in $logicalTargets) {
    $lCode = Strip-CSharpCommentsAndStrings -Text $lItem.Content
    $lLines = Get-LineCount -Content $lItem.Content
    $lNs = ""
    $nsMatch = $nsDeclRx.Match($lCode)
    if ($nsMatch.Success) {
        $lNs = $nsMatch.Groups[1].Value.Trim()
    }
    $seenInFile = @{}
    foreach ($cm in $partialClassRx.Matches($lCode)) {
        $cName = $cm.Groups[1].Value
        $cKey = if ($lNs) { $lNs + "." + $cName } else { $cName }
        if (-not $seenInFile.ContainsKey($cKey)) {
            $seenInFile[$cKey] = $true
            if (-not $classTotals.ContainsKey($cKey)) {
                $classTotals[$cKey] = [PSCustomObject]@{
                    Key = $cKey
                    Name = $cName
                    Lines = 0
                    Files = New-Object System.Collections.Generic.List[string]
                }
            }
            $classTotals[$cKey].Lines += $lLines
            [void]$classTotals[$cKey].Files.Add($lItem.RelPath + "(" + $lLines + ")")
        }
    }
}

$topLogicalClass = $null
foreach ($entry in ($classTotals.Values | Sort-Object Lines -Descending)) {
    if ($null -eq $topLogicalClass) {
        $topLogicalClass = $entry
    }
    if ($entry.Lines -gt $maxLogicalClassLines) {
        Add-Violation ("[Rule 8 MaxLogicalClassLines] " + $entry.Key + " has " + $entry.Lines + " lines across " + $entry.Files.Count + " files (limit " + $maxLogicalClassLines + "): " + ($entry.Files -join ", "))
    }
}

if ($violations.Count -gt 0) {
    if ($null -ne $topLogicalClass) {
        Write-Host ("ARCH_RULES_STATS (files=" + $targets.Count + ", max_class=" + $topLogicalClass.Name + ":" + $topLogicalClass.Lines + "/" + $maxLogicalClassLines + ")")
    }
    foreach ($v in $violations) {
        Write-Host ("ARCH_RULE_FAIL: " + $v)
    }
    exit 1
}

$okSummary = "ARCH_RULES_OK (files=" + $targets.Count
if ($null -ne $topLogicalClass) {
    $okSummary += ", max_class=" + $topLogicalClass.Name + ":" + $topLogicalClass.Lines + "/" + $maxLogicalClassLines
}
$okSummary += ")"
Write-Host $okSummary
exit 0
