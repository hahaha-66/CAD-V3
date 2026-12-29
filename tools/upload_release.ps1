[CmdletBinding()]
param(
    [string]$Tag,
    [string[]]$Assets,
    [string]$GithubRepo = "",
    [string]$GiteeRepo = "",
    [switch]$NoGithub,
    [switch]$NoGitee,
    [switch]$NoPush,
    [switch]$AllowMainPush,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir

$GH_REMOTE = "github"
$GT_REMOTE = "gitee"

$formalToken = [regex]::Unescape('_\u6B63\u5F0F\u7248_')
$archiveToken = [regex]::Unescape('_AI\u4EA4\u63A5\u4E0E\u7A0B\u5E8F\u5B58\u6863_')

function Redact-Secret {
    param(
        [string]$Text,
        [string]$Secret
    )
    if ([string]::IsNullOrEmpty($Text)) { return "" }
    $out = $Text
    if ($Secret) {
        $out = $out.Replace($Secret, "***")
        $enc = [Uri]::EscapeDataString($Secret)
        if ($enc -and $enc -ne $Secret) {
            $out = $out.Replace($enc, "***")
        }
    }
    $out = [regex]::Replace($out, '(access_token=)([^&\s''"}\]]+)', '${1}***')
    $out = [regex]::Replace($out, '("access_token"\s*:\s*")([^"]*)(")', '${1}***${3}')
    $out = [regex]::Replace($out, '(Bearer\s+)([^\s''"]+)', '${1}***')
    return $out
}

function Escape-CurlConfigValue {
    param([string]$Value)
    if ($null -eq $Value) { return "" }
    if ($Value.Contains("`r") -or $Value.Contains("`n")) {
        throw "UPLOAD_FAIL: Secret or config value must not contain newline characters."
    }
    return $Value.Replace("\", "\\").Replace('"', '\"')
}

function Get-GithubSanitizedAssetName {
    param([string]$Name)
    if ([string]::IsNullOrEmpty($Name)) { return "" }
    $san = [regex]::Replace($Name, '[^A-Za-z0-9._-]+', '.')
    $san = [regex]::Replace($san, '\.{2,}', '.')
    return $san.Trim('.')
}

function Get-CurlExe {
    $cmd = Get-Command curl.exe -ErrorAction SilentlyContinue
    if ($null -eq $cmd) {
        throw "curl.exe not found in PATH"
    }
    return $cmd.Source
}

function Get-GithubToken {
    if ($env:GITHUB_TOKEN) { return $env:GITHUB_TOKEN.Trim() }
    if ($env:GH_TOKEN) { return $env:GH_TOKEN.Trim() }
    $tokenPath = Join-Path $env:USERPROFILE ".github_token"
    if (Test-Path -LiteralPath $tokenPath) {
        return ([System.IO.File]::ReadAllText($tokenPath, [System.Text.Encoding]::UTF8)).Trim()
    }
    return ""
}

function Get-GiteeToken {
    if ($env:GITEE_TOKEN) { return $env:GITEE_TOKEN.Trim() }
    if ($env:GITEE_ACCESS_TOKEN) { return $env:GITEE_ACCESS_TOKEN.Trim() }
    $tokenPath = Join-Path $env:USERPROFILE ".gitee_token"
    if (Test-Path -LiteralPath $tokenPath) {
        return ([System.IO.File]::ReadAllText($tokenPath, [System.Text.Encoding]::UTF8)).Trim()
    }
    return ""
}

function Invoke-CurlJsonWithConfig {
    param(
        [string]$CurlExe,
        [string[]]$ConfigLines,
        [string[]]$CurlArgs,
        [string]$Secret
    )
    $cfgFile = [System.IO.Path]::GetTempFileName()
    $prevEap = $ErrorActionPreference
    try {
        $cfgContent = ($ConfigLines -join "`r`n") + "`r`n"
        [System.IO.File]::WriteAllText($cfgFile, $cfgContent, (New-Object System.Text.UTF8Encoding($false)))
        $allArgs = @("--config", $cfgFile)
        if ($CurlArgs) {
            $allArgs += $CurlArgs
        }
        $ErrorActionPreference = "Continue"
        $raw = & $CurlExe @allArgs 2>&1
        $rc = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prevEap
        if (Test-Path -LiteralPath $cfgFile) {
            Remove-Item -LiteralPath $cfgFile -Force -ErrorAction SilentlyContinue
        }
    }
    $text = ($raw | ForEach-Object { [string]$_ }) -join "`n"
    if ($rc -ne 0) {
        throw ("curl failed (exit " + $rc + "): " + (Redact-Secret -Text $text -Secret $Secret))
    }
    return $text
}

function Parse-RepoSpec {
    param(
        [string]$Platform,
        [string]$RawSpec,
        [string]$DefaultHost
    )
    if ([string]::IsNullOrEmpty($RawSpec)) { return $null }
    $spec = $RawSpec.Trim()
    if ($spec.Length -eq 0) { return $null }

    $slug = ""
    $remoteUrl = $spec
    $hostEsc = [regex]::Escape($DefaultHost)

    if ($spec -imatch ('^https?://' + $hostEsc + '/([^/\s]+)/([^/\s]+?)(?:\.git)?/?$')) {
        $slug = $Matches[1] + "/" + $Matches[2]
        $remoteUrl = $spec
    } elseif ($spec -imatch ('^git@' + $hostEsc + ':([^/\s]+)/([^/\s]+?)(?:\.git)?/?$')) {
        $slug = $Matches[1] + "/" + $Matches[2]
        $remoteUrl = $spec
    } elseif ($spec -imatch ('^ssh://git@' + $hostEsc + '(?::\d+)?/([^/\s]+)/([^/\s]+?)(?:\.git)?/?$')) {
        $slug = $Matches[1] + "/" + $Matches[2]
        $remoteUrl = $spec
    } elseif ($spec -imatch '^([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+?)(?:\.git)?$') {
        $slug = $Matches[1] + "/" + $Matches[2]
        $remoteUrl = "https://" + $DefaultHost + "/" + $slug + ".git"
    } else {
        throw ("UPLOAD_FAIL: Invalid " + $Platform + " repository spec: " + $RawSpec + " (expected owner/repo or " + $DefaultHost + " URL).")
    }

    return [PSCustomObject]@{
        Slug = $slug
        RemoteUrl = $remoteUrl
    }
}

function Resolve-TargetRemote {
    param(
        [string]$Platform,
        [string]$RemoteName,
        [string]$DefaultHost,
        [string]$ParamValue,
        [string]$EnvVarName
    )
    $raw = ""
    if (-not [string]::IsNullOrEmpty($ParamValue) -and $ParamValue.Trim().Length -gt 0) {
        $raw = $ParamValue.Trim()
    } else {
        $envVal = [Environment]::GetEnvironmentVariable($EnvVarName)
        if (-not [string]::IsNullOrEmpty($envVal) -and $envVal.Trim().Length -gt 0) {
            $raw = $envVal.Trim()
        } else {
            $prevEap = $ErrorActionPreference
            try {
                $ErrorActionPreference = "Continue"
                $gitUrlOut = @(& git -C $root remote get-url $RemoteName 2>&1)
                if ($LASTEXITCODE -eq 0 -and $gitUrlOut.Count -gt 0) {
                    $candidate = ([string]$gitUrlOut[0]).Trim()
                    if ($candidate.Length -gt 0) {
                        $raw = $candidate
                    }
                }
            } finally {
                $ErrorActionPreference = $prevEap
            }
        }
    }

    if ([string]::IsNullOrEmpty($raw)) {
        throw ("UPLOAD_BLOCKED: V3 独立项目尚未绑定新的 " + $Platform + " 远端仓库，请先执行 git remote add " + $RemoteName + " <URL>（严禁复用旧 V2 仓库）")
    }

    return (Parse-RepoSpec -Platform $Platform -RawSpec $raw -DefaultHost $DefaultHost)
}

function Ensure-GitRemote {
    param([string]$Name, [string]$Url)
    $remotes = @(& git -C $root remote 2>&1 | ForEach-Object { ([string]$_).Trim() })
    if ($remotes -contains $Name) {
        & git -C $root remote set-url $Name $Url | Out-Null
    } else {
        & git -C $root remote add $Name $Url | Out-Null
    }
    if ($LASTEXITCODE -ne 0) {
        throw ("Failed to configure git remote: " + $Name)
    }
}

function Test-RemoteHasMainBranch {
    param(
        [string]$RemoteName,
        [string]$RemoteUrl,
        [switch]$OfflineOnly
    )
    $prevEap = $ErrorActionPreference
    try {
        $ErrorActionPreference = "Continue"
        if (-not $OfflineOnly) {
            $lsOut = @(& git -C $root ls-remote --heads $RemoteUrl "main" 2>&1)
            if ($LASTEXITCODE -eq 0) {
                foreach ($line in $lsOut) {
                    if (([string]$line) -match '\brefs/heads/main\s*$') {
                        return $true
                    }
                }
                return $false
            }
        }
        & git -C $root rev-parse --verify --quiet ("refs/remotes/" + $RemoteName + "/main") 2>&1 | Out-Null
        return ($LASTEXITCODE -eq 0)
    } finally {
        $ErrorActionPreference = $prevEap
    }
}

function Assert-MainPushAllowed {
    param(
        [string]$Branch,
        [string]$RemoteName,
        [string]$RemoteUrl,
        [switch]$OfflineOnly
    )
    if ($Branch -ne "main" -or $AllowMainPush) {
        return
    }
    if (Test-RemoteHasMainBranch -RemoteName $RemoteName -RemoteUrl $RemoteUrl -OfflineOnly:$OfflineOnly) {
        throw ("UPLOAD_BLOCKED: Remote '" + $RemoteName + "' already has a 'main' branch (likely V2 legacy main). Switch to a feature/v3 branch, pass -NoPush, or explicitly pass -AllowMainPush to confirm.")
    }
}

# Read current git branch explicitly; disallow empty or detached HEAD
$branchOut = & git -C $root rev-parse --abbrev-ref HEAD 2>&1
if ($LASTEXITCODE -ne 0) {
    throw ("UPLOAD_FAIL: Unable to determine current git branch: " + ($branchOut -join " "))
}
$branch = ([string]($branchOut | Select-Object -First 1)).Trim()
if ([string]::IsNullOrEmpty($branch) -or $branch -eq "HEAD") {
    throw "UPLOAD_FAIL: Detached HEAD or empty branch name is not allowed for release upload. Check out a named branch first."
}

# Validate dual zip assets strictly (support both array and comma-separated string)
$expandedAssets = @()
if ($Assets) {
    foreach ($entry in $Assets) {
        if ($entry) {
            foreach ($part in ($entry -split ',')) {
                $trimmed = $part.Trim()
                if ($trimmed) { $expandedAssets += $trimmed }
            }
        }
    }
}
if ($expandedAssets.Count -ne 2) {
    throw "UPLOAD_FAIL: Exactly 2 zip assets are required (1 *_正式版_*.zip + 1 *_AI交接与程序存档_*.zip)."
}

$formalZips = @()
$archiveZips = @()
$resolvedAssets = @()
foreach ($a in $expandedAssets) {
    if (-not (Test-Path -LiteralPath $a)) {
        throw ("UPLOAD_FAIL: Asset file not found: " + $a)
    }
    $fi = Get-Item -LiteralPath $a
    if (-not $fi.Extension.Equals(".zip", [System.StringComparison]::OrdinalIgnoreCase)) {
        throw ("UPLOAD_FAIL: Asset must be a .zip file: " + $fi.FullName)
    }
    $resolvedAssets += $fi
    if ($fi.Name.Contains($formalToken)) { $formalZips += $fi }
    if ($fi.Name.Contains($archiveToken)) { $archiveZips += $fi }
}
if ($formalZips.Count -ne 1 -or $archiveZips.Count -ne 1) {
    throw ("UPLOAD_FAIL: Dual-zip check failed (formal=" + $formalZips.Count + ", archive=" + $archiveZips.Count + ").")
}

if ([string]::IsNullOrEmpty($Tag)) {
    $verText = [System.IO.File]::ReadAllText((Join-Path $root "src\Contracts\Version.cs"), [System.Text.Encoding]::UTF8)
    $mP = [regex]::Match($verText, 'const\s+string\s+PRODUCT_VERSION\s*=\s*"([^"]+)"')
    if (-not $mP.Success) {
        throw "UPLOAD_FAIL: Cannot determine tag from Version.cs; specify -Tag explicitly."
    }
    $Tag = "v" + $mP.Groups[1].Value
}

$ghTarget = $null
$gtTarget = $null
if (-not $NoGithub) {
    $ghTarget = Resolve-TargetRemote -Platform "github" -RemoteName $GH_REMOTE -DefaultHost "github.com" -ParamValue $GithubRepo -EnvVarName "CAD_V3_GITHUB_REPO"
}
if (-not $NoGitee) {
    $gtTarget = Resolve-TargetRemote -Platform "gitee" -RemoteName $GT_REMOTE -DefaultHost "gitee.com" -ParamValue $GiteeRepo -EnvVarName "CAD_V3_GITEE_REPO"
}

Write-Host ("UPLOAD_PLAN: branch=" + $branch + " tag=" + $Tag + " formal=" + $formalZips[0].Name + " archive=" + $archiveZips[0].Name + " allow_main_push=" + [bool]$AllowMainPush + " dry_run=" + [bool]$DryRun)

if ($DryRun) {
    if (-not $NoPush) {
        if (-not $NoGithub) {
            Assert-MainPushAllowed -Branch $branch -RemoteName $GH_REMOTE -RemoteUrl $ghTarget.RemoteUrl -OfflineOnly
        }
        if (-not $NoGitee) {
            Assert-MainPushAllowed -Branch $branch -RemoteName $GT_REMOTE -RemoteUrl $gtTarget.RemoteUrl -OfflineOnly
        }
    }
    Write-Host "UPLOAD_DRY_RUN_OK: dual-zip validation passed; no network/git mutation executed."
    exit 0
}

$curlExe = Get-CurlExe

# 1. GitHub upload & verify
if (-not $NoGithub) {
    $ghToken = Get-GithubToken
    if (-not $ghToken) {
        throw "UPLOAD_FAIL: Missing GITHUB_TOKEN / GH_TOKEN environment variable."
    }
    if (-not $NoPush) {
        Assert-MainPushAllowed -Branch $branch -RemoteName $GH_REMOTE -RemoteUrl $ghTarget.RemoteUrl
        Ensure-GitRemote -Name $GH_REMOTE -Url $ghTarget.RemoteUrl
        & git -C $root push $GH_REMOTE $branch
        if ($LASTEXITCODE -ne 0) { throw ("GitHub git push branch failed: " + $branch) }
        & git -C $root push $GH_REMOTE $Tag
        if ($LASTEXITCODE -ne 0) { throw ("GitHub git push tag failed: " + $Tag) }
    }

    $ghApiBase = "https://api.github.com/repos/" + $ghTarget.Slug
    $ghAuthConfig = @('header = "Authorization: Bearer ' + (Escape-CurlConfigValue -Value $ghToken) + '"')
    $relJson = ""
    try {
        $relJson = Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $ghAuthConfig -Secret $ghToken -CurlArgs @(
            "-sS", "-f", "-H", "Accept: application/vnd.github+json",
            ($ghApiBase + "/releases/tags/" + $Tag)
        )
    } catch {
        $body = (@{ tag_name = $Tag; name = $Tag; body = ("Release " + $Tag); draft = $false; prerelease = $false } | ConvertTo-Json -Compress)
        $bodyFile = [System.IO.Path]::GetTempFileName()
        try {
            [System.IO.File]::WriteAllText($bodyFile, $body, (New-Object System.Text.UTF8Encoding($false)))
            $relJson = Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $ghAuthConfig -Secret $ghToken -CurlArgs @(
                "-sS", "-f", "-X", "POST", "-H", "Accept: application/vnd.github+json",
                "-H", "Content-Type: application/json", "--data-binary", ("@" + $bodyFile),
                ($ghApiBase + "/releases")
            )
        } finally {
            Remove-Item -LiteralPath $bodyFile -Force -ErrorAction SilentlyContinue
        }
    }

    $relObj = $relJson | ConvertFrom-Json
    $uploadBase = ([string]$relObj.upload_url) -replace '\{[^}]+\}$', ''
    $deletedGhAssetIds = @{}
    foreach ($asset in $resolvedAssets) {
        $encodedName = [Uri]::EscapeDataString($asset.Name)
        $sanitizedName = Get-GithubSanitizedAssetName -Name $asset.Name
        if ($relObj.assets) {
            foreach ($ea in @($relObj.assets)) {
                if ($null -eq $ea) { continue }
                $eaId = [string]$ea.id
                if ($eaId -and $deletedGhAssetIds.ContainsKey($eaId)) { continue }
                $eaName = [string]$ea.name
                $eaLabel = [string]$ea.label
                if ($eaName -eq $asset.Name -or $eaLabel -eq $asset.Name -or ($sanitizedName -and $eaName -eq $sanitizedName)) {
                    [void](Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $ghAuthConfig -Secret $ghToken -CurlArgs @(
                        "-sS", "-f", "-X", "DELETE", "-H", "Accept: application/vnd.github+json",
                        [string]$ea.url
                    ))
                    if ($eaId) { $deletedGhAssetIds[$eaId] = $true }
                    Write-Host ("[GITHUB] deleted old asset " + $eaName + " (id=" + $eaId + ")")
                }
            }
        }
        [void](Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $ghAuthConfig -Secret $ghToken -CurlArgs @(
            "-sS", "-f", "--retry", "3", "--retry-delay", "2",
            "-X", "POST", "-H", "Content-Type: application/zip",
            "--data-binary", ("@" + $asset.FullName),
            ($uploadBase + "?name=" + $encodedName + "&label=" + $encodedName)
        ))
        Write-Host ("[GITHUB] uploaded " + $asset.Name + " (" + $asset.Length + " bytes)")
    }

    # Verify via API (check name/label/sanitized name, uploaded state, and byte size)
    $verifyJson = Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $ghAuthConfig -Secret $ghToken -CurlArgs @(
        "-sS", "-f", "-H", "Accept: application/vnd.github+json",
        ($ghApiBase + "/releases/tags/" + $Tag)
    )
    $verifyObj = $verifyJson | ConvertFrom-Json
    $ghAssets = @()
    if ($verifyObj.assets) {
        $ghAssets = @($verifyObj.assets | Where-Object { $null -ne $_ })
    }
    foreach ($asset in $resolvedAssets) {
        $sanitizedName = Get-GithubSanitizedAssetName -Name $asset.Name
        $matched = $null
        foreach ($ga in $ghAssets) {
            $gaName = [string]$ga.name
            $gaLabel = [string]$ga.label
            if ($gaName -eq $asset.Name -or $gaLabel -eq $asset.Name) {
                $matched = $ga
                break
            }
        }
        if ($null -eq $matched -and $sanitizedName) {
            foreach ($ga in $ghAssets) {
                if ([string]$ga.name -eq $sanitizedName) {
                    $matched = $ga
                    break
                }
            }
        }
        if ($null -eq $matched) {
            throw ("GITHUB_VERIFY_FAIL: missing uploaded asset " + $asset.Name)
        }
        if ([string]$matched.state -ne "uploaded") {
            throw ("GITHUB_VERIFY_FAIL: invalid state for " + $asset.Name + " (state=" + $matched.state + ")")
        }
        if ($null -eq $matched.size -or [int64]$matched.size -ne [int64]$asset.Length) {
            throw ("GITHUB_VERIFY_FAIL: size mismatch for " + $asset.Name + " (remote=" + $matched.size + ", local=" + $asset.Length + ")")
        }
        Write-Host ("[GITHUB] verified " + $asset.Name + " -> name=" + $matched.name + " label=" + $matched.label + " size=" + $matched.size + " state=" + $matched.state)
    }
    Write-Host ("[GITHUB] VERIFY_OK assets=" + $ghAssets.Count)
}

# 2. Gitee upload & verify
if (-not $NoGitee) {
    $gtToken = Get-GiteeToken
    if (-not $gtToken) {
        throw "UPLOAD_FAIL: Missing GITEE_TOKEN / GITEE_ACCESS_TOKEN / ~/.gitee_token."
    }
    $gtTokenEnc = [Uri]::EscapeDataString($gtToken)
    if (-not $NoPush) {
        Assert-MainPushAllowed -Branch $branch -RemoteName $GT_REMOTE -RemoteUrl $gtTarget.RemoteUrl
        Ensure-GitRemote -Name $GT_REMOTE -Url $gtTarget.RemoteUrl
        & git -C $root push $GT_REMOTE $branch
        if ($LASTEXITCODE -ne 0) { throw ("Gitee git push branch failed: " + $branch) }
        & git -C $root push $GT_REMOTE $Tag
        if ($LASTEXITCODE -ne 0) { throw ("Gitee git push tag failed: " + $Tag) }
    }

    $gtApiBase = "https://gitee.com/api/v5/repos/" + $gtTarget.Slug
    $gtFormAuthConfig = @('form = "access_token=' + (Escape-CurlConfigValue -Value $gtToken) + '"')
    $gtRelObj = $null
    try {
        $gtGetRelCfg = @('url = "' + (Escape-CurlConfigValue -Value ($gtApiBase + "/releases/tags/" + $Tag + "?access_token=" + $gtTokenEnc)) + '"')
        $gtRelJson = Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $gtGetRelCfg -Secret $gtToken -CurlArgs @(
            "-sS", "-f"
        )
        if ($gtRelJson -and $gtRelJson.Trim() -ne "null") {
            $gtRelObj = $gtRelJson | ConvertFrom-Json
        }
    } catch {
        $gtRelObj = $null
    }
    if ($null -eq $gtRelObj -or [string]::IsNullOrEmpty([string]$gtRelObj.id)) {
        $gtRelJson = Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $gtFormAuthConfig -Secret $gtToken -CurlArgs @(
            "-sS", "-f", "-X", "POST",
            "-F", ("tag_name=" + $Tag),
            "-F", ("name=" + $Tag),
            "-F", ("body=Release " + $Tag),
            "-F", ("target_commitish=" + $branch),
            ($gtApiBase + "/releases")
        )
        $gtRelObj = $gtRelJson | ConvertFrom-Json
    }

    $gtRelId = [string]$gtRelObj.id
    if (-not $gtRelId) {
        throw "GITEE_FAIL: unable to obtain release id."
    }

    # Fetch existing attachments and delete any same-name old files before uploading
    $gtListCfg = @('url = "' + (Escape-CurlConfigValue -Value ($gtApiBase + "/releases/" + $gtRelId + "/attach_files?page=1&per_page=100&access_token=" + $gtTokenEnc)) + '"')
    $gtExistingJson = Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $gtListCfg -Secret $gtToken -CurlArgs @(
        "-sS", "-f"
    )
    $gtExistingObj = $gtExistingJson | ConvertFrom-Json
    $gtExistingAssets = @()
    if ($null -ne $gtExistingObj) {
        $gtExistingAssets = @($gtExistingObj | Where-Object { $null -ne $_ })
    }

    foreach ($asset in $resolvedAssets) {
        foreach ($ea in $gtExistingAssets) {
            if ([string]$ea.name -eq $asset.Name) {
                $eaId = [string]$ea.id
                if (-not $eaId) {
                    throw ("GITEE_FAIL: existing attachment '" + $asset.Name + "' has no id; cannot delete before re-upload.")
                }
                $gtDelCfg = @('url = "' + (Escape-CurlConfigValue -Value ($gtApiBase + "/releases/" + $gtRelId + "/attach_files/" + $eaId + "?access_token=" + $gtTokenEnc)) + '"')
                [void](Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $gtDelCfg -Secret $gtToken -CurlArgs @(
                    "-sS", "-f", "-X", "DELETE"
                ))
                Write-Host ("[GITEE] deleted old attachment " + $asset.Name + " (id=" + $eaId + ")")
            }
        }

        [void](Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $gtFormAuthConfig -Secret $gtToken -CurlArgs @(
            "-sS", "-f", "--retry", "3", "--retry-delay", "2",
            "-X", "POST",
            "-F", ("file=@" + $asset.FullName),
            ($gtApiBase + "/releases/" + $gtRelId + "/attach_files")
        ))
        Write-Host ("[GITEE] uploaded " + $asset.Name + " (" + $asset.Length + " bytes)")
    }

    # Verify via API (page=1&per_page=100; check both filename and byte size)
    $gtVerifyJson = Invoke-CurlJsonWithConfig -CurlExe $curlExe -ConfigLines $gtListCfg -Secret $gtToken -CurlArgs @(
        "-sS", "-f"
    )
    $gtVerifyObj = $gtVerifyJson | ConvertFrom-Json
    $gtVerifyAssets = @()
    if ($null -ne $gtVerifyObj) {
        $gtVerifyAssets = @($gtVerifyObj | Where-Object { $null -ne $_ })
    }
    foreach ($asset in $resolvedAssets) {
        $matched = $null
        foreach ($ga in $gtVerifyAssets) {
            if ([string]$ga.name -eq $asset.Name) {
                $matched = $ga
                break
            }
        }
        if ($null -eq $matched) {
            throw ("GITEE_VERIFY_FAIL: missing uploaded asset " + $asset.Name)
        }
        if ($null -eq $matched.size -or [int64]$matched.size -ne [int64]$asset.Length) {
            throw ("GITEE_VERIFY_FAIL: size mismatch for " + $asset.Name + " (remote=" + $matched.size + ", local=" + $asset.Length + ")")
        }
    }
    Write-Host ("[GITEE] VERIFY_OK assets=" + $gtVerifyAssets.Count)
}

Write-Host "UPLOAD_RELEASE_OK"
exit 0
