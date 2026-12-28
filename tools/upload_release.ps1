[CmdletBinding()]
param(
    [string]$Tag,
    [string[]]$Assets,
    [switch]$NoGithub,
    [switch]$NoGitee,
    [switch]$NoPush,
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir

$GH_REPO = "hahaha-66/CAD"
$GH_REMOTE = "github"
$GH_REMOTE_URL = "https://github.com/hahaha-66/CAD.git"

$GT_REPO = "hahaha1998/cad"
$GT_REMOTE = "gitee"
$GT_REMOTE_URL = "https://gitee.com/hahaha1998/cad.git"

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

function Invoke-CurlJson {
    param(
        [string]$CurlExe,
        [string[]]$CurlArgs,
        [string]$Secret
    )
    $raw = & $CurlExe @CurlArgs 2>&1
    $rc = $LASTEXITCODE
    $text = ($raw | ForEach-Object { [string]$_ }) -join "`n"
    if ($rc -ne 0) {
        throw ("curl failed (exit " + $rc + "): " + (Redact-Secret -Text $text -Secret $Secret))
    }
    return $text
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

Write-Host ("UPLOAD_PLAN: tag=" + $Tag + " formal=" + $formalZips[0].Name + " archive=" + $archiveZips[0].Name + " dry_run=" + [bool]$DryRun)

if ($DryRun) {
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
        Ensure-GitRemote -Name $GH_REMOTE -Url $GH_REMOTE_URL
        & git -C $root push $GH_REMOTE HEAD
        if ($LASTEXITCODE -ne 0) { throw "GitHub git push HEAD failed" }
        & git -C $root push $GH_REMOTE $Tag
        if ($LASTEXITCODE -ne 0) { throw ("GitHub git push tag failed: " + $Tag) }
    }

    $ghApiBase = "https://api.github.com/repos/" + $GH_REPO
    $ghAuth = "Authorization: Bearer " + $ghToken
    $relJson = ""
    try {
        $relJson = Invoke-CurlJson -CurlExe $curlExe -Secret $ghToken -CurlArgs @(
            "-sS", "-f", "-H", $ghAuth, "-H", "Accept: application/vnd.github+json",
            ($ghApiBase + "/releases/tags/" + $Tag)
        )
    } catch {
        $body = (@{ tag_name = $Tag; name = $Tag; body = ("Release " + $Tag); draft = $false; prerelease = $false } | ConvertTo-Json -Compress)
        $bodyFile = [System.IO.Path]::GetTempFileName()
        try {
            [System.IO.File]::WriteAllText($bodyFile, $body, (New-Object System.Text.UTF8Encoding($false)))
            $relJson = Invoke-CurlJson -CurlExe $curlExe -Secret $ghToken -CurlArgs @(
                "-sS", "-f", "-X", "POST", "-H", $ghAuth, "-H", "Accept: application/vnd.github+json",
                "-H", "Content-Type: application/json", "--data-binary", ("@" + $bodyFile),
                ($ghApiBase + "/releases")
            )
        } finally {
            Remove-Item -LiteralPath $bodyFile -Force -ErrorAction SilentlyContinue
        }
    }

    $relObj = $relJson | ConvertFrom-Json
    $uploadBase = ([string]$relObj.upload_url) -replace '\{[^}]+\}$', ''
    foreach ($asset in $resolvedAssets) {
        $encodedName = [Uri]::EscapeDataString($asset.Name)
        $existing = $null
        if ($relObj.assets) {
            foreach ($ea in $relObj.assets) {
                if ([string]$ea.name -eq $asset.Name) { $existing = $ea; break }
            }
        }
        if ($null -ne $existing) {
            [void](Invoke-CurlJson -CurlExe $curlExe -Secret $ghToken -CurlArgs @(
                "-sS", "-f", "-X", "DELETE", "-H", $ghAuth, "-H", "Accept: application/vnd.github+json",
                [string]$existing.url
            ))
        }
        [void](Invoke-CurlJson -CurlExe $curlExe -Secret $ghToken -CurlArgs @(
            "-sS", "-f", "--retry", "3", "--retry-delay", "2",
            "-X", "POST", "-H", $ghAuth, "-H", "Content-Type: application/zip",
            "--data-binary", ("@" + $asset.FullName),
            ($uploadBase + "?name=" + $encodedName)
        ))
        Write-Host ("[GITHUB] uploaded " + $asset.Name)
    }

    # Verify via API
    $verifyJson = Invoke-CurlJson -CurlExe $curlExe -Secret $ghToken -CurlArgs @(
        "-sS", "-f", "-H", $ghAuth, "-H", "Accept: application/vnd.github+json",
        ($ghApiBase + "/releases/tags/" + $Tag)
    )
    $verifyObj = $verifyJson | ConvertFrom-Json
    $ghNames = @($verifyObj.assets | ForEach-Object { [string]$_.name })
    foreach ($asset in $resolvedAssets) {
        if ($ghNames -notcontains $asset.Name) {
            throw ("GITHUB_VERIFY_FAIL: missing uploaded asset " + $asset.Name)
        }
    }
    Write-Host ("[GITHUB] VERIFY_OK assets=" + $ghNames.Count)
}

# 2. Gitee upload & verify
if (-not $NoGitee) {
    $gtToken = Get-GiteeToken
    if (-not $gtToken) {
        throw "UPLOAD_FAIL: Missing GITEE_TOKEN / GITEE_ACCESS_TOKEN / ~/.gitee_token."
    }
    if (-not $NoPush) {
        Ensure-GitRemote -Name $GT_REMOTE -Url $GT_REMOTE_URL
        & git -C $root push $GT_REMOTE HEAD
        if ($LASTEXITCODE -ne 0) { throw "Gitee git push HEAD failed" }
        & git -C $root push $GT_REMOTE $Tag
        if ($LASTEXITCODE -ne 0) { throw ("Gitee git push tag failed: " + $Tag) }
    }

    $gtApiBase = "https://gitee.com/api/v5/repos/" + $GT_REPO
    $gtRelJson = ""
    try {
        $gtRelJson = Invoke-CurlJson -CurlExe $curlExe -Secret $gtToken -CurlArgs @(
            "-sS", "-f", ($gtApiBase + "/releases/tags/" + $Tag + "?access_token=" + [Uri]::EscapeDataString($gtToken))
        )
    } catch {
        $gtRelJson = Invoke-CurlJson -CurlExe $curlExe -Secret $gtToken -CurlArgs @(
            "-sS", "-f", "-X", "POST",
            "-F", ("access_token=" + $gtToken),
            "-F", ("tag_name=" + $Tag),
            "-F", ("name=" + $Tag),
            "-F", ("body=Release " + $Tag),
            "-F", "target_commitish=HEAD",
            ($gtApiBase + "/releases")
        )
    }

    $gtRelObj = $gtRelJson | ConvertFrom-Json
    $gtRelId = [string]$gtRelObj.id
    if (-not $gtRelId) {
        throw "GITEE_FAIL: unable to obtain release id."
    }

    foreach ($asset in $resolvedAssets) {
        [void](Invoke-CurlJson -CurlExe $curlExe -Secret $gtToken -CurlArgs @(
            "-sS", "-f", "--retry", "3", "--retry-delay", "2",
            "-X", "POST",
            "-F", ("access_token=" + $gtToken),
            "-F", ("file=@" + $asset.FullName),
            ($gtApiBase + "/releases/" + $gtRelId + "/attach_files")
        ))
        Write-Host ("[GITEE] uploaded " + $asset.Name)
    }

    # Verify via API
    $gtVerifyJson = Invoke-CurlJson -CurlExe $curlExe -Secret $gtToken -CurlArgs @(
        "-sS", "-f", ($gtApiBase + "/releases/" + $gtRelId + "/attach_files?access_token=" + [Uri]::EscapeDataString($gtToken))
    )
    $gtVerifyObj = $gtVerifyJson | ConvertFrom-Json
    $gtNames = @($gtVerifyObj | ForEach-Object { [string]$_.name })
    foreach ($asset in $resolvedAssets) {
        if ($gtNames -notcontains $asset.Name) {
            throw ("GITEE_VERIFY_FAIL: missing uploaded asset " + $asset.Name)
        }
    }
    Write-Host ("[GITEE] VERIFY_OK assets=" + $gtNames.Count)
}

Write-Host "UPLOAD_RELEASE_OK"
exit 0
