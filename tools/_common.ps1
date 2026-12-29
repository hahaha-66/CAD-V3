# Shared PowerShell 5.1 helpers for PureCS release, bump, and archive scripts.
# Must remain compatible with Windows PowerShell 5.1 and saved as UTF-8 with BOM.

function Get-FileSha256Upper {
    param([string]$Path)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $fs = [System.IO.File]::OpenRead($Path)
    try {
        $bytes = $sha.ComputeHash($fs)
    } finally {
        $fs.Close()
        $sha.Clear()
    }
    return ([System.BitConverter]::ToString($bytes).Replace("-", "").ToUpperInvariant())
}

function Write-Utf8Atomic {
    param(
        [string]$Path,
        [string]$Content,
        [switch]$Bom
    )
    $parentDir = Split-Path -Parent $Path
    if ($parentDir -and (-not (Test-Path -LiteralPath $parentDir))) {
        New-Item -ItemType Directory -Force -Path $parentDir | Out-Null
    }
    $tmp = $Path + ".tmp." + [Guid]::NewGuid().ToString("N")
    try {
        $encoding = New-Object System.Text.UTF8Encoding([bool]$Bom)
        [System.IO.File]::WriteAllText($tmp, $Content, $encoding)
        if (Test-Path -LiteralPath $Path) {
            [System.IO.File]::Replace($tmp, $Path, [System.Management.Automation.Language.NullString]::Value)
        } else {
            Move-Item -LiteralPath $tmp -Destination $Path -Force
        }
    } catch {
        if (Test-Path -LiteralPath $tmp) {
            Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
        }
        throw
    }
}

function Set-JsonProp {
    param(
        [PSObject]$Object,
        [string]$Name,
        $Value
    )
    if ($null -ne $Object.PSObject.Properties[$Name]) {
        $Object.$Name = $Value
    } else {
        Add-Member -InputObject $Object -MemberType NoteProperty -Name $Name -Value $Value
    }
}

function Test-ZipIntegrity {
    param([string]$ZipPath)
    if (-not ("System.IO.Compression.ZipFile" -as [type])) {
        Add-Type -AssemblyName System.IO.Compression
        Add-Type -AssemblyName System.IO.Compression.FileSystem
    }
    $zf = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    $buf = New-Object byte[] 65536
    $count = 0
    try {
        foreach ($entry in $zf.Entries) {
            $stream = $entry.Open()
            try {
                while (($stream.Read($buf, 0, $buf.Length)) -gt 0) {
                    # Decompress fully to verify CRC/stream integrity
                }
            } finally {
                $stream.Close()
            }
            $count++
        }
    } finally {
        $zf.Dispose()
    }
    return $count
}

function Get-ProjectVersionInfo {
    param([string]$RootDir)
    $verFile = Join-Path $RootDir "src\Contracts\Version.cs"
    if (-not (Test-Path -LiteralPath $verFile)) {
        throw ("Missing version file: " + $verFile)
    }
    $verText = [System.IO.File]::ReadAllText($verFile, [System.Text.Encoding]::UTF8)
    $mV = [regex]::Match($verText, 'const\s+string\s+VERSION\s*=\s*"([^"]+)"')
    $mP = [regex]::Match($verText, 'const\s+string\s+PRODUCT_VERSION\s*=\s*"([^"]+)"')
    $mE = [regex]::Match($verText, 'const\s+string\s+EXECUTABLE_VERSION\s*=\s*"([^"]+)"')
    if ((-not $mV.Success) -or (-not $mP.Success) -or (-not $mE.Success)) {
        throw "Cannot parse version triple from src\Contracts\Version.cs"
    }
    return @{
        VERSION            = $mV.Groups[1].Value
        PRODUCT_VERSION    = $mP.Groups[1].Value
        EXECUTABLE_VERSION = $mE.Groups[1].Value
    }
}
