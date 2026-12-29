[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

$thisDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$toolsDir = Split-Path -Parent $thisDir
$floorGuard = Join-Path $toolsDir "floor_guard.ps1"

if (-not (Test-Path -LiteralPath $floorGuard -PathType Leaf)) {
    Write-Host ("[FAIL] Missing script: " + $floorGuard)
    exit 1
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

function Write-TextFile {
    param(
        [string]$Path,
        [string]$Content
    )
    $parentDir = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $parentDir)) {
        New-Item -ItemType Directory -Path $parentDir -Force | Out-Null
    }
    [System.IO.File]::WriteAllText($Path, $Content, $utf8NoBom)
}

function Invoke-GitInTemp {
    param(
        [string]$Dir,
        [string[]]$GitArgs
    )
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $out = @(& git -C $Dir @GitArgs 2>&1)
        $rc = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }
    if ($rc -ne 0) {
        throw ("git " + ($GitArgs -join " ") + " failed (exit " + $rc + "): " + ($out -join " "))
    }
}

function New-SeededTempRepo {
    param([string]$BaseDir)
    $repoDir = Join-Path $BaseDir ("repo_" + [System.Guid]::NewGuid().ToString("N").Substring(0, 8))
    New-Item -ItemType Directory -Path $repoDir -Force | Out-Null
    Invoke-GitInTemp -Dir $repoDir -GitArgs @("init", "-q")
    Invoke-GitInTemp -Dir $repoDir -GitArgs @("config", "user.email", "test@example.com")
    Invoke-GitInTemp -Dir $repoDir -GitArgs @("config", "user.name", "FloorGuardTest")
    Invoke-GitInTemp -Dir $repoDir -GitArgs @("config", "core.autocrlf", "false")

    $constraints = @(
        "# CONSTRAINTS",
        "",
        "| Dim | Rule | Cmd |",
        "| :--- | :--- | :--- |",
        "| Ratchet | baseline total <= 80 | tools\arch_rules.ps1 |",
        "| Coverage | suite count >= 25 | tools\run_tests.ps1 |",
        "- **No suppression**: forbid suppression comments in src",
        "",
        "## Exceptions",
        "| ID | Rule |",
        "| :--- | :--- |"
    ) -join "`n"
    Write-TextFile -Path (Join-Path $repoDir "CONSTRAINTS.md") -Content ($constraints + "`n")

    $baseline = '{"dll_import":{"src/A.cs":2},"start_transaction":{"src/Tasks/T1.cs":60}}'
    Write-TextFile -Path (Join-Path $repoDir "tools\capability_baseline.json") -Content ($baseline + "`n")

    $sampleCs = @(
        "namespace Demo {",
        "    public class Base {",
        "        public int Value() { return 1; }",
        "    }",
        "}"
    ) -join "`n"
    Write-TextFile -Path (Join-Path $repoDir "src\Base.cs") -Content ($sampleCs + "`n")

    $sampleTest = @(
        "Assert.AreEqual(1, 1);",
        "Assert.AreEqual(2, 2);"
    ) -join "`n"
    Write-TextFile -Path (Join-Path $repoDir "tools\test_sample\SampleTests.cs") -Content ($sampleTest + "`n")

    Invoke-GitInTemp -Dir $repoDir -GitArgs @("add", "-A")
    Invoke-GitInTemp -Dir $repoDir -GitArgs @("commit", "-q", "-m", "seed")
    return $repoDir
}

function Invoke-FloorGuard {
    param(
        [string]$TargetDir,
        [switch]$Staged
    )
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $fgArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $floorGuard, "-RepoRoot", $TargetDir)
        if ($Staged) { $fgArgs += "-Staged" }
        $out = @(& powershell.exe @fgArgs 2>&1)
        $rc = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
    }
    return @{
        ExitCode = $rc
        Output = ($out -join "`n")
    }
}

$passed = 0
$failed = 0
function Assert-Case {
    param(
        [string]$Name,
        [int]$ExpectedExit,
        [string]$ExpectedRule,
        [hashtable]$Result,
        [string]$ForbiddenText
    )
    $ok = ($Result.ExitCode -eq $ExpectedExit)
    if ($ok -and $ExpectedRule) {
        $ok = $Result.Output.Contains("[" + $ExpectedRule + "]")
    }
    if ($ok -and $ForbiddenText) {
        $ok = (-not $Result.Output.Contains($ForbiddenText))
    }
    if ($ok) {
        $script:passed++
        Write-Host ("[PASS] " + $Name + " (exit=" + $Result.ExitCode + ")")
    } else {
        $script:failed++
        Write-Host ("[FAIL] " + $Name + " (expected exit=" + $ExpectedExit + ($(if ($ExpectedRule) { " rule=" + $ExpectedRule } else { "" })) + ", got exit=" + $Result.ExitCode + ")")
        Write-Host ("       Output: " + $Result.Output)
    }
}

$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("floor_guard_test_" + [System.Guid]::NewGuid().ToString("N").Substring(0, 10))
New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null

try {
    # Case 1: Clean control (small new src file + tightened CONSTRAINTS.md threshold + reduced baseline)
    $r1 = New-SeededTempRepo $tempRoot
    Write-TextFile -Path (Join-Path $r1 "src\SmallOk.cs") -Content "namespace Demo { public class SmallOk {} }`n"
    $c1Path = Join-Path $r1 "CONSTRAINTS.md"
    $c1Text = [System.IO.File]::ReadAllText($c1Path, $utf8NoBom).Replace("<= 80", "<= 70").Replace(">= 25", ">= 30")
    Write-TextFile -Path $c1Path -Content $c1Text
    Write-TextFile -Path (Join-Path $r1 "tools\capability_baseline.json") -Content '{"dll_import":{"src/A.cs":2},"start_transaction":{"src/Tasks/T1.cs":58}}'
    $res1 = Invoke-FloorGuard -TargetDir $r1
    Assert-Case -Name "1. Clean control (tighten threshold + small new file + lower baseline)" -ExpectedExit 0 -ExpectedRule "" -Result $res1

    # Case 2: Loosened CONSTRAINTS.md threshold (<= 80 -> <= 100)
    $r2 = New-SeededTempRepo $tempRoot
    $c2Path = Join-Path $r2 "CONSTRAINTS.md"
    $c2Text = [System.IO.File]::ReadAllText($c2Path, $utf8NoBom).Replace("<= 80", "<= 100")
    Write-TextFile -Path $c2Path -Content $c2Text
    $res2 = Invoke-FloorGuard -TargetDir $r2
    Assert-Case -Name "2. CONSTRAINTS.md threshold loosened (<= 80 -> <= 100)" -ExpectedExit 1 -ExpectedRule "threshold-loosened" -Result $res2

    # Case 3: Removed rule row in CONSTRAINTS.md
    $r3 = New-SeededTempRepo $tempRoot
    $c3Path = Join-Path $r3 "CONSTRAINTS.md"
    $c3Lines = [System.IO.File]::ReadAllLines($c3Path, $utf8NoBom) | Where-Object { $_ -notmatch 'No suppression' }
    Write-TextFile -Path $c3Path -Content (($c3Lines -join "`n") + "`n")
    $res3 = Invoke-FloorGuard -TargetDir $r3
    Assert-Case -Name "3. CONSTRAINTS.md rule removed" -ExpectedExit 1 -ExpectedRule "rule-removed" -Result $res3

    # Case 4: Suppressed warning + TODO comment in src\Foo.cs
    $r4 = New-SeededTempRepo $tempRoot
    $fooContent = @(
        "namespace Demo {",
        "    #pragma warning disable 0168",
        "    public class Foo {",
        "        // TODO: fix later",
        "    }",
        "}"
    ) -join "`n"
    Write-TextFile -Path (Join-Path $r4 "src\Foo.cs") -Content ($fooContent + "`n")
    $res4 = Invoke-FloorGuard -TargetDir $r4
    Assert-Case -Name "4. Silenced checker + unfinished TODO in src\Foo.cs" -ExpectedExit 1 -ExpectedRule "silenced-checker" -Result $res4
    Assert-Case -Name "4b. Unfinished work reported for TODO comment" -ExpectedExit 1 -ExpectedRule "unfinished-work" -Result $res4

    # Case 5: New src\BigNew.cs with 805 lines
    $r5 = New-SeededTempRepo $tempRoot
    $bigLines = New-Object System.Collections.Generic.List[string]
    [void]$bigLines.Add("namespace Demo { public class BigNew {")
    for ($i = 1; $i -le 803; $i++) {
        [void]$bigLines.Add("    public int F" + $i + ";")
    }
    [void]$bigLines.Add("} }")
    Write-TextFile -Path (Join-Path $r5 "src\BigNew.cs") -Content (($bigLines -join "`n") + "`n")
    $res5 = Invoke-FloorGuard -TargetDir $r5
    Assert-Case -Name "5. New src\BigNew.cs over 800 lines (805)" -ExpectedExit 1 -ExpectedRule "new-file-over-800-lines" -Result $res5

    # Case 6: tools\capability_baseline.json count raised 60 -> 61
    $r6 = New-SeededTempRepo $tempRoot
    Write-TextFile -Path (Join-Path $r6 "tools\capability_baseline.json") -Content '{"dll_import":{"src/A.cs":2},"start_transaction":{"src/Tasks/T1.cs":61}}'
    $res6 = Invoke-FloorGuard -TargetDir $r6
    Assert-Case -Name "6. capability_baseline.json raised (60 -> 61)" -ExpectedExit 1 -ExpectedRule "baseline-increased" -Result $res6

    # Case 7a: Deleted existing test file
    $r7a = New-SeededTempRepo $tempRoot
    Remove-Item -LiteralPath (Join-Path $r7a "tools\test_sample\SampleTests.cs") -Force
    $res7a = Invoke-FloorGuard -TargetDir $r7a
    Assert-Case -Name "7a. Existing test file deleted" -ExpectedExit 1 -ExpectedRule "test-deleted" -Result $res7a

    # Case 7b: Net assertion count dropped in existing test file
    $r7b = New-SeededTempRepo $tempRoot
    Write-TextFile -Path (Join-Path $r7b "tools\test_sample\SampleTests.cs") -Content "Assert.AreEqual(1, 1);`n"
    $res7b = Invoke-FloorGuard -TargetDir $r7b
    Assert-Case -Name "7b. Test assertion count dropped (-1/+0)" -ExpectedExit 1 -ExpectedRule "assertion-count-dropped" -Result $res7b

    # Case 8: Non-git directory -> exit 2
    $nonGit = Join-Path $tempRoot "not_a_git_repo"
    New-Item -ItemType Directory -Path $nonGit -Force | Out-Null
    $res8 = Invoke-FloorGuard -TargetDir $nonGit
    Assert-Case -Name "8. Non-git directory returns exit 2" -ExpectedExit 2 -ExpectedRule "" -Result $res8

    # Bonus Case 9: New Part file + hardcoded secret redaction check
    $r9 = New-SeededTempRepo $tempRoot
    Write-TextFile -Path (Join-Path $r9 "src\Split.Part2.cs") -Content "namespace Demo { public partial class Split {} }`n"
    $fakeSecret = "DUMMY_" + "PASS_987654"
    Write-TextFile -Path (Join-Path $r9 "tools\leak_sample.ps1") -Content ('$env:XP_VM_PASS = "' + $fakeSecret + '"' + "`n")
    $res9 = Invoke-FloorGuard -TargetDir $r9
    Assert-Case -Name "9a. New *.Part*.cs file blocked" -ExpectedExit 1 -ExpectedRule "new-part-file" -Result $res9
    Assert-Case -Name "9b. Hardcoded secret blocked and redacted" -ExpectedExit 1 -ExpectedRule "hardcoded-secret" -Result $res9 -ForbiddenText $fakeSecret

    # Bonus Case 10: -Staged mode checks staged changes and ignores unstaged junk
    $r10 = New-SeededTempRepo $tempRoot
    Write-TextFile -Path (Join-Path $r10 "src\StagedBad.cs") -Content "namespace Demo { public class X { // FIXME: urgent } }`n"
    Invoke-GitInTemp -Dir $r10 -GitArgs @("add", "src\StagedBad.cs")
    $res10 = Invoke-FloorGuard -TargetDir $r10 -Staged
    Assert-Case -Name "10. -Staged catches staged unfinished-work" -ExpectedExit 1 -ExpectedRule "unfinished-work" -Result $res10

    # Bonus Case 11: new-exception row in CONSTRAINTS.md
    $r11 = New-SeededTempRepo $tempRoot
    $c11Path = Join-Path $r11 "CONSTRAINTS.md"
    $c11Text = [System.IO.File]::ReadAllText($c11Path, $utf8NoBom) + "| E1 | bypass |`n"
    Write-TextFile -Path $c11Path -Content $c11Text
    $res11 = Invoke-FloorGuard -TargetDir $r11
    Assert-Case -Name "11. CONSTRAINTS.md new-exception row blocked" -ExpectedExit 1 -ExpectedRule "new-exception" -Result $res11

    Write-Host ("test_floor_guard: PASSED=" + $passed + " FAILED=" + $failed)
    if ($failed -gt 0) {
        exit 1
    }
    exit 0
} finally {
    if (Test-Path -LiteralPath $tempRoot) {
        try {
            Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
        } catch {
            # Best-effort cleanup
        }
    }
}
