[CmdletBinding()]
param(
    [switch]$Offline,
    [switch]$RequireLive
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$parent = Split-Path -Parent $root
$v2RepoName = [regex]::Unescape('CAD\u63D2\u4EF6_V1.7.16_T3\u4EA4\u63A5\u72EC\u7ACB\u7248')
$v2Python = Join-Path (Join-Path $parent $v2RepoName) "ACut\python\python.exe"

$passed = 0
$failed = 0
$skipped = 0
$swTotal = [System.Diagnostics.Stopwatch]::StartNew()

function Record-Check {
    param(
        [string]$Status,
        [string]$Name,
        [string]$Detail
    )
    if ($Status -eq "PASS") {
        $script:passed++
    } elseif ($Status -eq "SKIP") {
        $script:skipped++
    } else {
        $script:failed++
    }
    $suffix = if ([string]::IsNullOrEmpty($Detail)) { "" } else { " -> " + $Detail }
    Write-Host ("[" + $Status + "] " + $Name + $suffix)
}

function Invoke-PsScriptCheck {
    param(
        [string]$Name,
        [string]$ScriptPath
    )
    if (-not (Test-Path -LiteralPath $ScriptPath -PathType Leaf)) {
        Record-Check -Status "FAIL" -Name $Name -Detail ("script not found: " + $ScriptPath)
        return
    }
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $out = @(& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $ScriptPath 2>&1)
    $rc = $LASTEXITCODE
    $sw.Stop()
    $sec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    if ($rc -eq 0) {
        Record-Check -Status "PASS" -Name $Name -Detail ($sec.ToString() + "s")
    } else {
        $tail = @($out | Select-Object -Last 6 | ForEach-Object { [string]$_ }) -join " | "
        Record-Check -Status "FAIL" -Name $Name -Detail ("exit=" + $rc + " (" + $sec + "s) " + $tail)
    }
}

Write-Host "=== PURECS JDPAINT REGRESSION START ==="

# 1. Data parity test (requires sibling V2 Python 3.4)
$dataCompare = Join-Path $toolsDir "test_jdpaint_data\compare_v2.py"
if (-not (Test-Path -LiteralPath $dataCompare -PathType Leaf)) {
    Record-Check -Status "FAIL" -Name "jd_data_compare_v2" -Detail ("missing: " + $dataCompare)
} elseif (-not (Test-Path -LiteralPath $v2Python -PathType Leaf)) {
    Record-Check -Status "SKIP" -Name "jd_data_compare_v2" -Detail ("V2 Python 3.4 not found: " + $v2Python)
} else {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    Push-Location $root
    try {
        $out = @(& $v2Python $dataCompare 2>&1)
        $rc = $LASTEXITCODE
    } finally {
        Pop-Location
    }
    $sw.Stop()
    $sec = [math]::Round($sw.Elapsed.TotalSeconds, 2)
    if ($rc -eq 0) {
        Record-Check -Status "PASS" -Name "jd_data_compare_v2" -Detail ($sec.ToString() + "s")
    } else {
        $tail = @($out | Select-Object -Last 6 | ForEach-Object { [string]$_ }) -join " | "
        Record-Check -Status "FAIL" -Name "jd_data_compare_v2" -Detail ("exit=" + $rc + " (" + $sec + "s) " + $tail)
    }
}

# 2. Win32 unit tests
Invoke-PsScriptCheck -Name "jd_win32_unit" -ScriptPath (Join-Path $toolsDir "test_jdpaint_win32\test_compile_and_unit.ps1")

# 3. Wizard unit tests
Invoke-PsScriptCheck -Name "jd_wizard_unit" -ScriptPath (Join-Path $toolsDir "test_jdpaint_wizard\test_compile_and_unit.ps1")

# 4. Offscreen UI compile & smoke test
Invoke-PsScriptCheck -Name "jd_ui_offscreen" -ScriptPath (Join-Path $toolsDir "test_jdpaint_ui\compile_check.ps1")

# 5. Static contract: default trigger key single source is "Alt"
$startpointFile = Join-Path $root "src\Jdpaint\StartpointClick.cs"
$taskRegistryFile = Join-Path $root "src\App\TaskRegistry.cs"
$defaultsFile = Join-Path $root "src\Contracts\Defaults.cs"
$pathTemplateP2 = Join-Path $root "src\Jdpaint\PathTemplate.Part2.cs"
$keyIssues = New-Object System.Collections.Generic.List[string]

if (Test-Path -LiteralPath $startpointFile -PathType Leaf) {
    $spText = [System.IO.File]::ReadAllText($startpointFile, [System.Text.Encoding]::UTF8)
    if ($spText -notmatch 'public\s+const\s+string\s+DEFAULT_TRIGGER_KEY\s*=\s*"Alt"\s*;') {
        [void]$keyIssues.Add("StartpointClick.cs DEFAULT_TRIGGER_KEY is not `"Alt`"")
    }
} else {
    [void]$keyIssues.Add("missing src\Jdpaint\StartpointClick.cs")
}
if (Test-Path -LiteralPath $taskRegistryFile -PathType Leaf) {
    $trText = [System.IO.File]::ReadAllText($taskRegistryFile, [System.Text.Encoding]::UTF8)
    if ($trText -notmatch '(?s)"jdpaint_samecolor".*?"jdpaint",\s*"Alt"') {
        [void]$keyIssues.Add("TaskRegistry.cs jdpaint_samecolor default hotkey is not `"Alt`"")
    }
} else {
    [void]$keyIssues.Add("missing src\App\TaskRegistry.cs")
}
if (Test-Path -LiteralPath $defaultsFile -PathType Leaf) {
    $dfText = [System.IO.File]::ReadAllText($defaultsFile, [System.Text.Encoding]::UTF8)
    if ($dfText -match 'DEFAULT_TRIGGER_KEY\s*=\s*"(?!Alt")') {
        [void]$keyIssues.Add("Defaults.cs contains conflicting DEFAULT_TRIGGER_KEY")
    }
} else {
    [void]$keyIssues.Add("missing src\Contracts\Defaults.cs")
}
if (Test-Path -LiteralPath $pathTemplateP2 -PathType Leaf) {
    $ptText = [System.IO.File]::ReadAllText($pathTemplateP2, [System.Text.Encoding]::UTF8)
    if ($ptText -notmatch 'StartpointClick\.DEFAULT_TRIGGER_KEY') {
        [void]$keyIssues.Add("PathTemplate.Part2.cs does not reference StartpointClick.DEFAULT_TRIGGER_KEY")
    }
} else {
    [void]$keyIssues.Add("missing src\Jdpaint\PathTemplate.Part2.cs")
}

if ($keyIssues.Count -eq 0) {
    Record-Check -Status "PASS" -Name "jd_default_trigger_key_single_source" -Detail 'StartpointClick.DEFAULT_TRIGGER_KEY="Alt", TaskRegistry="Alt", PathTemplate wired'
} else {
    Record-Check -Status "FAIL" -Name "jd_default_trigger_key_single_source" -Detail ($keyIssues -join "; ")
}

# 6. Static contract: home 2 cards + ToolpathWizardBridge.Register()
$homePanelFile = Join-Path $root "src\Ui\Jdpaint\JdpaintHomePanel.cs"
$controllerFile = Join-Path $root "src\Ui\Jdpaint\JdpaintWorkspaceController.cs"
$programFile = Join-Path $root "src\App\Host\Program.cs"
$coordFile = Join-Path $root "src\App\Host\HostCoordinator.cs"
$wireIssues = New-Object System.Collections.Generic.List[string]

$card1Title = [regex]::Unescape('\u8BBE\u8D77\u70B9\u5E76\u751F\u6210\u5200\u8DEF')
$card2Title = [regex]::Unescape('\u6A21\u677F\u60AC\u6D6E\u7A97')
if (Test-Path -LiteralPath $homePanelFile -PathType Leaf) {
    $hpText = [System.IO.File]::ReadAllText($homePanelFile, [System.Text.Encoding]::UTF8)
    if ($hpText -notmatch 'new\s+JdpaintTaskCard\s*\(\s*"generate"') {
        [void]$wireIssues.Add("JdpaintHomePanel.cs missing 'generate' card")
    }
    if (-not $hpText.Contains($card1Title)) {
        [void]$wireIssues.Add("JdpaintHomePanel.cs missing card 1 title")
    }
    if ($hpText -notmatch 'new\s+JdpaintTaskCard\s*\(\s*"floating_bar"') {
        [void]$wireIssues.Add("JdpaintHomePanel.cs missing 'floating_bar' card")
    }
    if (-not $hpText.Contains($card2Title)) {
        [void]$wireIssues.Add("JdpaintHomePanel.cs missing card 2 title")
    }
} else {
    [void]$wireIssues.Add("missing src\Ui\Jdpaint\JdpaintHomePanel.cs")
}

foreach ($entry in @(
    @{ Path = $controllerFile; Label = "JdpaintWorkspaceController.cs" },
    @{ Path = $programFile; Label = "Program.cs" },
    @{ Path = $coordFile; Label = "HostCoordinator.cs" }
)) {
    if (-not (Test-Path -LiteralPath $entry.Path -PathType Leaf)) {
        [void]$wireIssues.Add("missing " + $entry.Label)
    } else {
        $txt = [System.IO.File]::ReadAllText($entry.Path, [System.Text.Encoding]::UTF8)
        if ($txt -notmatch 'ToolpathWizardBridge\.Register\s*\(\s*\)\s*;') {
            [void]$wireIssues.Add($entry.Label + " missing ToolpathWizardBridge.Register()")
        }
    }
}

if ($wireIssues.Count -eq 0) {
    Record-Check -Status "PASS" -Name "jd_home_two_cards_and_wizard_bridge" -Detail "2 cards + 3 Register() call sites verified"
} else {
    Record-Check -Status "FAIL" -Name "jd_home_two_cards_and_wizard_bridge" -Detail ($wireIssues -join "; ")
}

# 7. Live window probe (unless -Offline)
if ($Offline) {
    Record-Check -Status "SKIP" -Name "jd_live_window_probe" -Detail "-Offline specified"
} else {
    if (-not ("PureCsJdWinProbe" -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

public class PureCsJdWinInfo {
    public IntPtr Hwnd;
    public int Pid;
    public string ProcessName;
    public string ClassName;
    public string Title;
}

public static class PureCsJdWinProbe {
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    public static List<PureCsJdWinInfo> FindJdpaintWindows() {
        List<PureCsJdWinInfo> results = new List<PureCsJdWinInfo>();
        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam) {
            if (!IsWindowVisible(hWnd)) return true;
            StringBuilder titleSb = new StringBuilder(512);
            GetWindowTextW(hWnd, titleSb, titleSb.Capacity);
            string title = titleSb.ToString();
            if (string.IsNullOrEmpty(title)) return true;
            uint pidVal = 0;
            GetWindowThreadProcessId(hWnd, out pidVal);
            string procName = "";
            try {
                Process p = Process.GetProcessById((int)pidVal);
                procName = p.ProcessName ?? "";
            } catch (Exception) {
                return true;
            }
            string pLow = procName.ToLowerInvariant();
            string tLow = title.ToLowerInvariant();
            bool procMatch = pLow.Contains("jdpaint") || pLow.Contains("jd_") || pLow == "jd";
            bool titleMatch = tLow.Contains("jdpaint") || title.Contains("\u7CBE\u96D5");
            if (procMatch || titleMatch) {
                StringBuilder clsSb = new StringBuilder(256);
                GetClassNameW(hWnd, clsSb, clsSb.Capacity);
                PureCsJdWinInfo info = new PureCsJdWinInfo();
                info.Hwnd = hWnd;
                info.Pid = (int)pidVal;
                info.ProcessName = procName;
                info.ClassName = clsSb.ToString();
                info.Title = title;
                results.Add(info);
            }
            return true;
        }, IntPtr.Zero);
        return results;
    }
}
"@
    }

    $wins = @([PureCsJdWinProbe]::FindJdpaintWindows())
    if ($wins.Count -gt 0) {
        $w = $wins[0]
        $alive = [PureCsJdWinProbe]::IsWindow($w.Hwnd)
        if ($alive) {
            Record-Check -Status "PASS" -Name "jd_live_window_probe" -Detail ("hwnd=" + $w.Hwnd + " pid=" + $w.Pid + " proc=" + $w.ProcessName + " title=" + $w.Title)
        } else {
            Record-Check -Status "FAIL" -Name "jd_live_window_probe" -Detail ("IsWindow returned false for hwnd=" + $w.Hwnd)
        }
    } elseif ($RequireLive) {
        Record-Check -Status "FAIL" -Name "jd_live_window_probe" -Detail "JDPaint 5.21 window not found (-RequireLive specified)"
    } else {
        Record-Check -Status "SKIP" -Name "jd_live_window_probe" -Detail "JDPaint 5.21 window not running"
    }
}

$swTotal.Stop()
$totalSec = [math]::Round($swTotal.Elapsed.TotalSeconds, 2)
Write-Host ("=== SUMMARY: PASSED=" + $passed + " FAILED=" + $failed + " SKIPPED=" + $skipped + " in " + $totalSec + "s ===")
if ($failed -gt 0) {
    Write-Host "JDPAINT_REGRESSION_FAIL"
    exit 1
}
Write-Host "JDPAINT_REGRESSION_OK"
exit 0
