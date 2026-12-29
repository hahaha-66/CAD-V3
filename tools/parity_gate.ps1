[CmdletBinding()]
param(
    [switch]$SkipDuplicateStaticChecks
)

$ErrorActionPreference = "Stop"
$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$srcDir = Join-Path $root "src"

function Unescape-Text([string]$text) {
    return [regex]::Unescape($text)
}

function Read-Utf8([string]$relativePath) {
    $fullPath = Join-Path $root $relativePath
    if (-not (Test-Path -LiteralPath $fullPath)) {
        throw ("PARITY_GATE_FAIL: Missing file: " + $relativePath)
    }
    return [System.IO.File]::ReadAllText($fullPath, [System.Text.Encoding]::UTF8)
}

function Fail-Rule([int]$ruleNo, [string]$detail) {
    throw ("PARITY_GATE_FAIL [Rule " + $ruleNo + "]: " + $detail)
}

function Pass-Rule([int]$ruleNo, [string]$summary) {
    Write-Host ("PARITY_OK [Rule " + $ruleNo + "/12] " + $summary)
}

$allCsFiles = @(Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs" | Sort-Object FullName)
if ($allCsFiles.Count -eq 0) {
    Fail-Rule 1 "No .cs files found under src\\"
}

# Rule 1: Every .cs file under src\ <= 1200 lines (warn 1001..1200)
$overLimit = @()
$nearLimit = @()
$maxLines = 0
$maxFile = ""
foreach ($file in $allCsFiles) {
    $lineCount = [System.IO.File]::ReadAllLines($file.FullName).Length
    $rel = $file.FullName.Substring($root.Length + 1)
    if ($lineCount -gt $maxLines) {
        $maxLines = $lineCount
        $maxFile = $rel
    }
    if ($lineCount -gt 1200) {
        $overLimit += ($rel + " (" + $lineCount + " lines)")
    } elseif ($lineCount -gt 1000) {
        $nearLimit += [PSCustomObject]@{
            RelPath = $rel.Replace("\", "/")
            Lines = $lineCount
        }
    }
}
if ($overLimit.Count -gt 0) {
    Fail-Rule 1 ("Files exceed 1200 lines: " + ($overLimit -join "; "))
}
Pass-Rule 1 ("max_lines=" + $maxLines + " (" + $maxFile + "), checked=" + $allCsFiles.Count)
if ($nearLimit.Count -gt 0) {
    $topNear = @($nearLimit | Sort-Object @{ Expression = "Lines"; Descending = $true }, @{ Expression = "RelPath"; Ascending = $true } | Select-Object -First 5)
    $topNearText = ($topNear | ForEach-Object { $_.RelPath + "(" + $_.Lines + ")" }) -join ", "
    Write-Host ("PARITY_WARN [Rule 1/12] " + $nearLimit.Count + " files in 1001..1200 lines (near cap): " + $topNearText)
}

# Rule 2: Zero silent empty catch blocks in src\**\*.cs
if ($SkipDuplicateStaticChecks) {
    Write-Host "PARITY_SKIP [Rule 2/12] skipped (already covered by full static_check.ps1 Check 2)"
} else {
    $emptyCatchRx = [regex]'catch\s*(\([^)]*\))?\s*\{\s*(//[^\r\n]*\s*)*\}'
    $catchHits = @()
    foreach ($file in $allCsFiles) {
        $content = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)
        $matches = $emptyCatchRx.Matches($content)
        if ($matches.Count -gt 0) {
            $rel = $file.FullName.Substring($root.Length + 1)
            $catchHits += ($rel + " (" + $matches.Count + ")")
        }
    }
    if ($catchHits.Count -gt 0) {
        Fail-Rule 2 ("Empty catch block(s) found: " + ($catchHits -join "; "))
    }
    Pass-Rule 2 ("zero empty catch blocks across " + $allCsFiles.Count + " files")
}

# Rule 3: Readonly reference repo must have clean git status
if ($SkipDuplicateStaticChecks) {
    Write-Host "PARITY_SKIP [Rule 3/12] skipped (already covered by full static_check.ps1 Check 5)"
} else {
    $refRepoName = Unescape-Text 'CAD\u63D2\u4EF6_V1.7.16_T3\u4EA4\u63A5\u72EC\u7ACB\u7248'
    $refRepoPath = Join-Path (Split-Path -Parent $root) $refRepoName
    if (Test-Path -LiteralPath $refRepoPath) {
        $gitStatus = & git -C $refRepoPath status --short 2>&1
        $gitExit = $LASTEXITCODE
        if ($gitExit -ne 0) {
            Fail-Rule 3 ("git status failed on reference repo (exit " + $gitExit + "): " + ($gitStatus -join " "))
        }
        $dirtyLines = @($gitStatus | Where-Object { $_ -and ([string]$_).Trim().Length -gt 0 })
        if ($dirtyLines.Count -gt 0) {
            Fail-Rule 3 ("Reference repo is dirty: " + ($dirtyLines -join "; "))
        }
        Pass-Rule 3 "readonly reference repo git status is clean"
    } else {
        Pass-Rule 3 "readonly reference repo not present on disk (skipped)"
    }
}

# Rule 4: Jdpaint wizard bridge must be registered
foreach ($rel in @(
    "src\Jdpaint\PathTemplateWizardOps.cs",
    "src\Ui\Jdpaint\JdpaintWorkspaceController.cs"
)) {
    $txt = Read-Utf8 $rel
    if (-not $txt.Contains("ToolpathWizardBridge.Register()")) {
        Fail-Rule 4 ($rel + " missing ToolpathWizardBridge.Register()")
    }
}
Pass-Rule 4 "ToolpathWizardBridge.Register() present in both files"

# Rule 5: Jdpaint execution must not auto-pop large fault dialog
$jdExecPath = "src\Ui\Jdpaint\JdpaintWorkspaceController.Execution.cs"
$jdExecText = Read-Utf8 $jdExecPath
$badFaultMatches = [regex]::Matches($jdExecText, 'RaiseFaultAdvice\([^;]*,\s*true\s*\)')
if ($badFaultMatches.Count -gt 0) {
    Fail-Rule 5 ($jdExecPath + " contains RaiseFaultAdvice(..., true)")
}
Pass-Rule 5 "no RaiseFaultAdvice(..., true) in Jdpaint execution"

# Rule 6: Jdpaint sync must run async & RequestCancel must check residual wizard
$jdEditorPath = "src\Ui\Jdpaint\JdpaintSchemeEditorForm.cs"
$jdEditorText = Read-Utf8 $jdEditorPath
if (-not $jdEditorText.Contains("ThreadPool.QueueUserWorkItem")) {
    Fail-Rule 6 ($jdEditorPath + " missing ThreadPool.QueueUserWorkItem")
}
$cancelIdx = $jdExecText.IndexOf("public void RequestCancel()")
if ($cancelIdx -lt 0) {
    $cancelIdx = $jdExecText.IndexOf("RequestCancel(")
}
if ($cancelIdx -lt 0) {
    Fail-Rule 6 ($jdExecPath + " missing RequestCancel")
}
$nextMethodIdx = $jdExecText.IndexOf("public ", $cancelIdx + 10)
if ($nextMethodIdx -lt 0) {
    $nextMethodIdx = $jdExecText.Length
}
$cancelBody = $jdExecText.Substring($cancelIdx, $nextMethodIdx - $cancelIdx)
if (-not $cancelBody.Contains("FindOpenWizard")) {
    Fail-Rule 6 ($jdExecPath + " RequestCancel missing FindOpenWizard cleanup")
}
Pass-Rule 6 "Jdpaint async sync and RequestCancel wizard cleanup verified"

# Rule 7: All 8 CAD task cards clear implied selection & Task03Cut prompt order
$r7Files = @(
    "src\App\Engine\PluginCommands.cs",
    "src\Tasks\Task02Inset.Scan.cs",
    "src\Tasks\Task03Cut.Select.cs",
    "src\Tasks\Task04Align.Part3.cs",
    "src\Tasks\Task05Layout.Select.cs",
    "src\Tasks\Task06Dimension.Part2.cs",
    "src\Tasks\Task07Dedup.cs",
    "src\Tasks\Task08CleanImpurity.Pick.cs"
)
foreach ($rel in $r7Files) {
    $txt = Read-Utf8 $rel
    if (-not $txt.Contains("CadSelectionGuard.ClearImpliedSelection")) {
        Fail-Rule 7 ($rel + " missing CadSelectionGuard.ClearImpliedSelection")
    }
}
$task03Text = Read-Utf8 "src\Tasks\Task03Cut.cs"
$resolveIdx = $task03Text.IndexOf("ResolveInputs(")
$undoIdx = $task03Text.IndexOf("UndoGuard.Begin()")
$hlIdx = $task03Text.IndexOf('SetWorkingValue("HIGHLIGHT", 0)')
if ($resolveIdx -lt 0 -or $undoIdx -lt 0 -or $hlIdx -lt 0) {
    Fail-Rule 7 ("Task03Cut.cs missing expected markers: ResolveInputs=" + $resolveIdx + " UndoGuard.Begin=" + $undoIdx + " HIGHLIGHT=" + $hlIdx)
}
if (-not ($resolveIdx -lt $undoIdx -and $resolveIdx -lt $hlIdx)) {
    Fail-Rule 7 ("Task03Cut.cs order violated: ResolveInputs(" + $resolveIdx + ") must precede UndoGuard.Begin(" + $undoIdx + ") and HIGHLIGHT(" + $hlIdx + ")")
}
Pass-Rule 7 "8/8 CAD cards call ClearImpliedSelection and Task03Cut selection order valid"

# Rule 8: All 9 CAD commands wire CadRunning / AppendRunElapsed timing
$cmd1Text = Read-Utf8 "src\App\Engine\PluginCommands.cs"
$cmd2Text = Read-Utf8 "src\App\Engine\PluginCommands.Part2.cs"
if (-not $cmd1Text.Contains("CadRunning") -or -not $cmd1Text.Contains("AppendRunElapsed")) {
    Fail-Rule 8 "PluginCommands.cs missing CadRunning or AppendRunElapsed"
}
if (-not $cmd2Text.Contains("AppendRunElapsed")) {
    Fail-Rule 8 "PluginCommands.Part2.cs missing AppendRunElapsed"
}
Pass-Rule 8 "CadRunning and AppendRunElapsed wired in PluginCommands*.cs"

# Rule 9: QuickParamDialog deactivate dismiss & layout trimmed to 3 fields
$qpPath = "src\Ui\QuickParamDialog.cs"
$qpText = Read-Utf8 $qpPath
if (-not $qpText.Contains("OnDeactivate") -or -not $qpText.Contains("IsAnyComboDroppedDown")) {
    Fail-Rule 9 ($qpPath + " missing OnDeactivate or IsAnyComboDroppedDown")
}
foreach ($reqKey in @("layout_material", "layout_quantity", "layout_customer")) {
    if (-not $qpText.Contains($reqKey)) {
        Fail-Rule 9 ($qpPath + " layout editor missing " + $reqKey)
    }
}
foreach ($bannedKey in @("layout_strategy", "layout_board_width")) {
    if ($qpText.Contains($bannedKey)) {
        Fail-Rule 9 ($qpPath + " contains banned layout field " + $bannedKey)
    }
}
Pass-Rule 9 "QuickParamDialog OnDeactivate/IsAnyComboDroppedDown and 3-field layout verified"

# Rule 10: MainForm RefreshQuickParamChips covers all 8 CAD task IDs
$mfPath = "src\Ui\MainForm.cs"
$mfText = Read-Utf8 $mfPath
$chipIdx = $mfText.IndexOf("void RefreshQuickParamChips()")
if ($chipIdx -lt 0) {
    Fail-Rule 10 ($mfPath + " missing void RefreshQuickParamChips()")
}
$chipEndIdx = $mfText.IndexOf("private static string ShortColorLabel", $chipIdx)
if ($chipEndIdx -lt 0) {
    $chipEndIdx = [Math]::Min($mfText.Length, $chipIdx + 5000)
}
$chipBody = $mfText.Substring($chipIdx, $chipEndIdx - $chipIdx)
$requiredChipTokens = @(
    '"bh"',
    (Unescape-Text '\u540C\u8272\u5339\u914D'),
    '"inset"',
    '"cut"',
    '"align"',
    '"layout"',
    'layout_material',
    'layout_quantity',
    'layout_customer',
    '"dimension"',
    (Unescape-Text '\u6574\u6570'),
    '"overlap"',
    '"clean_impurity"'
)
foreach ($tok in $requiredChipTokens) {
    if (-not $chipBody.Contains($tok)) {
        Fail-Rule 10 ("RefreshQuickParamChips missing token: " + $tok)
    }
}
Pass-Rule 10 "RefreshQuickParamChips covers all 8 task IDs and required summaries"

# Rule 11: Font clarity, 3 font tiers, AutoScaleMode.None, and Settings auto-save
$themeText = Read-Utf8 "src\Ui\ThemePalette.cs"
if (-not $themeText.Contains('FONT_SCALE_XLARGE = "xlarge"')) {
    Fail-Rule 11 'ThemePalette.cs missing FONT_SCALE_XLARGE = "xlarge"'
}
foreach ($rel in @(
    "src\Ui\MainForm.cs",
    "src\Ui\SettingsForm.cs",
    "src\Ui\QuickParamDialog.cs",
    "src\Ui\LogViewerForm.cs",
    "src\Ui\FaultAdvisorForm.cs",
    "src\Ui\CadHomeGrid.cs"
)) {
    $txt = Read-Utf8 $rel
    if (-not ($txt -match 'AutoScaleMode\s*=\s*AutoScaleMode\.None')) {
        Fail-Rule 11 ($rel + " missing AutoScaleMode = AutoScaleMode.None")
    }
}
foreach ($rel in @("src\Ui\CadHomeGrid.cs", "src\Ui\SideRail.cs")) {
    $txt = Read-Utf8 $rel
    if (-not $txt.Contains("ClearTypeGridFit")) {
        Fail-Rule 11 ($rel + " missing ClearTypeGridFit")
    }
}
$autoSaveText = Read-Utf8 "src\Ui\SettingsForm.AutoSave.cs"
$savedLabel = Unescape-Text '\u5DF2\u81EA\u52A8\u4FDD\u5B58'
if (-not $autoSaveText.Contains($savedLabel)) {
    Fail-Rule 11 "SettingsForm.AutoSave.cs missing auto-saved status text"
}
$settingsText = Read-Utf8 "src\Ui\SettingsForm.cs"
$oldNavLabel = Unescape-Text '1.1 \u901A\u7528\u53C2\u6570'
if ($settingsText.Contains($oldNavLabel)) {
    Fail-Rule 11 "SettingsForm.cs still contains removed nav item 1.1"
}
Pass-Rule 11 "font tiers, AutoScaleMode.None, ClearTypeGridFit, and auto-save verified"

# Rule 12: Pure Chinese error formatting across UI/Host boundaries
$fmtPath = "src\Contracts\ChineseErrorFormatter.cs"
if (-not (Test-Path -LiteralPath (Join-Path $root $fmtPath))) {
    Fail-Rule 12 ("Missing " + $fmtPath)
}
foreach ($rel in @(
    "src\App\Host\AcadComLauncher.cs",
    "src\App\Host\HostCoordinator.cs",
    "src\Ui\LogViewerForm.cs",
    "src\Ui\QuickParamDialog.cs",
    "src\Ui\SettingsForm.AutoSave.cs"
)) {
    $txt = Read-Utf8 $rel
    if (-not $txt.Contains("ChineseErrorFormatter")) {
        Fail-Rule 12 ($rel + " does not reference ChineseErrorFormatter")
    }
}
$logViewerText = Read-Utf8 "src\Ui\LogViewerForm.cs"
if ($logViewerText.Contains('+ "pt"')) {
    Fail-Rule 12 'LogViewerForm.cs still contains + "pt" English unit'
}
Pass-Rule 12 "ChineseErrorFormatter coverage and LogViewerForm Chinese unit verified"

if ($SkipDuplicateStaticChecks) {
    Write-Host "PARITY_GATE_ALL_OK rules=12 (skipped=2: Rule 2, Rule 3)"
} else {
    Write-Host "PARITY_GATE_ALL_OK rules=12"
}
exit 0
