[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$gitDir = Join-Path $root ".git"
$hookFile = Join-Path $root ".githooks\pre-commit"

if (-not (Test-Path -LiteralPath $gitDir)) {
    throw "HOOKS_INSTALL_FAIL: Missing .git directory at $gitDir (run git init first)"
}
if (-not (Test-Path -LiteralPath $hookFile)) {
    throw "HOOKS_INSTALL_FAIL: Missing hook file at $hookFile"
}

$cfgOutput = & git -C $root config core.hooksPath .githooks 2>&1
if ($LASTEXITCODE -ne 0) {
    throw ("HOOKS_INSTALL_FAIL: git config core.hooksPath failed (exit " + $LASTEXITCODE + "): " + ($cfgOutput -join " "))
}

$verify = & git -C $root config --get core.hooksPath 2>&1
if ($LASTEXITCODE -ne 0) {
    throw ("HOOKS_INSTALL_FAIL: failed to read back core.hooksPath (exit " + $LASTEXITCODE + "): " + ($verify -join " "))
}
$verifyVal = ([string]($verify -join "")).Trim()
if ($verifyVal -ne ".githooks") {
    throw ("HOOKS_INSTALL_FAIL: unexpected core.hooksPath value: " + $verifyVal)
}

Write-Host "HOOKS_INSTALLED: core.hooksPath=.githooks"
exit 0
