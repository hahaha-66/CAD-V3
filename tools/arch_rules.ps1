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

    # Rule 1: Core purity
    if ($info.Name -eq "Core") {
        foreach ($ns in $usings) {
            if ((Test-NsMatch $ns "System.Windows.Forms") -or
                (Test-NsMatch $ns "Autodesk") -or
                (Test-NsMatch $ns "PureCS.Infra") -or
                (Test-NsMatch $ns "PureCS.Tasks") -or
                (Test-NsMatch $ns "PureCS.App") -or
                (Test-NsMatch $ns "PureCS.Ui") -or
                (Test-NsMatch $ns "PureCS.Jdpaint")) {
                Add-Violation ("[Rule 1 CorePurity] " + $rel + " forbidden using: " + $ns)
            }
        }
    }

    # Rule 1b: L0-L4 zero UI (with explicit composition-root whitelist for App\Host\Program.cs and HostCoordinator.cs)
    if ($info.Rank -ge 0 -and $info.Rank -le 4 -and (-not $info.IsHostRoot)) {
        foreach ($ns in $usings) {
            if ((Test-NsMatch $ns "System.Windows.Forms") -or (Test-NsMatch $ns "PureCS.Ui")) {
                Add-Violation ("[Rule 1b ZeroUI] " + $rel + " forbidden UI using: " + $ns)
            }
        }
    }

    # App\Host\* (including Program.cs and HostCoordinator.cs) must never reference Autodesk.*, Infra.Cad, Core*, Tasks*
    if ($info.Name -eq "App.Host") {
        foreach ($ns in $usings) {
            if ((Test-NsMatch $ns "Autodesk") -or
                (Test-NsMatch $ns "PureCS.Infra.Cad") -or
                (Test-NsMatch $ns "PureCS.Core") -or
                (Test-NsMatch $ns "PureCS.Tasks")) {
                Add-Violation ("[Rule 1b HostIsolation] " + $rel + " forbidden using: " + $ns)
            }
        }
    }

    # Rule 2: No upward dependencies across PureCS.* layers
    foreach ($ns in $usings) {
        if (-not (Test-NsMatch $ns "PureCS")) { continue }

        if ($info.Name -eq "Contracts") {
            if (-not (Test-NsMatch $ns "PureCS.Contracts")) {
                Add-Violation ("[Rule 2 Upward] " + $rel + " (Contracts/L0) forbidden using: " + $ns)
            }
        }
        elseif ($info.Name -eq "Infra") {
            if ((Test-NsMatch $ns "PureCS.Core") -or
                (Test-NsMatch $ns "PureCS.Tasks") -or
                (Test-NsMatch $ns "PureCS.App") -or
                (Test-NsMatch $ns "PureCS.Ui") -or
                (Test-NsMatch $ns "PureCS.Jdpaint")) {
                Add-Violation ("[Rule 2 Upward] " + $rel + " (Infra/L1) forbidden using: " + $ns)
            }
        }
        elseif ($info.Name -eq "Core") {
            if ((Test-NsMatch $ns "PureCS.Tasks") -or
                (Test-NsMatch $ns "PureCS.App") -or
                (Test-NsMatch $ns "PureCS.Ui") -or
                (Test-NsMatch $ns "PureCS.Jdpaint") -or
                (Test-NsMatch $ns "PureCS.Infra")) {
                # Covered by Rule 1; kept explicit for defense in depth without duplicating
                continue
            }
        }
        elseif ($info.Name -eq "Tasks" -or $info.Name -eq "Tasks.Common") {
            if ((Test-NsMatch $ns "PureCS.App") -or
                (Test-NsMatch $ns "PureCS.Ui") -or
                (Test-NsMatch $ns "PureCS.Jdpaint")) {
                Add-Violation ("[Rule 2 Upward] " + $rel + " (Tasks/L3) forbidden using: " + $ns)
            }
        }
        elseif ($info.Name -eq "App") {
            if (Test-NsMatch $ns "PureCS.Ui") {
                Add-Violation ("[Rule 2 Upward] " + $rel + " (App/L4) forbidden using: " + $ns)
            }
        }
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

    # Rule 4: UI must not directly reference Autodesk.*, PureCS.Infra.Cad, or PureCS.Tasks*
    if ($info.Name -eq "Ui") {
        foreach ($ns in $usings) {
            if ((Test-NsMatch $ns "Autodesk") -or
                (Test-NsMatch $ns "PureCS.Infra.Cad") -or
                (Test-NsMatch $ns "PureCS.Tasks")) {
                Add-Violation ("[Rule 4 UiIsolation] " + $rel + " forbidden using: " + $ns)
            }
        }
    }

    # Rule 5: Jdpaint domain isolation (实测 src\Jdpaint\ 无 System.Windows.Forms 引用，一并禁导)
    if ($info.Name -eq "Jdpaint") {
        foreach ($ns in $usings) {
            if ((Test-NsMatch $ns "Autodesk") -or
                (Test-NsMatch $ns "PureCS.Infra.Cad") -or
                (Test-NsMatch $ns "PureCS.Tasks") -or
                (Test-NsMatch $ns "PureCS.Ui") -or
                (Test-NsMatch $ns "System.Windows.Forms")) {
                Add-Violation ("[Rule 5 JdpaintIsolation] " + $rel + " forbidden using: " + $ns)
            }
        }
    }
}

if ($violations.Count -gt 0) {
    foreach ($v in $violations) {
        Write-Host ("ARCH_RULE_FAIL: " + $v)
    }
    exit 1
}

Write-Host ("ARCH_RULES_OK (files=" + $targets.Count + ")")
exit 0
