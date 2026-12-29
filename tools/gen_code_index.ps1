[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Quiet
)

$ErrorActionPreference = "Stop"

$prevConsoleOutputEncoding = $null
try {
    $prevConsoleOutputEncoding = [Console]::OutputEncoding
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
} catch {
    # Non-interactive host without console handle
}

$toolsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $toolsDir
$srcDir = Join-Path $root "src"
$docsDir = Join-Path $root "docs"
$outPath = Join-Path $docsDir "CODE_INDEX.md"

$highThreshold = 1100
$maxLineLimit = 1200
$maxTypesShown = 5
$preferredLayers = @("Contracts", "Infra", "Core", "Tasks", "App", "Ui", "Jdpaint")

$stripRx = [regex]'(/\*[\s\S]*?\*/)|(//[^\r\n]*)|(@"(?:""|[^"])*")|("(?:\\.|[^"\\])*")|(''(?:\\.|[^''\\])*'')'
$stripEval = [System.Text.RegularExpressions.MatchEvaluator]{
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

$typeRx = [regex]'(?m)^[ \t]*(?:\[[^\]]*\][ \t]*)*(?<mods>(?:(?:public|internal|private|protected|abstract|sealed|static|new|unsafe|partial)\s+)*)(?<kind>class|interface|struct|enum)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)'

function Get-DeclaredTypesSummary {
    param([string]$RawText)

    $cleaned = $stripRx.Replace($RawText, $stripEval)
    $matches = $typeRx.Matches($cleaned)
    if ($matches.Count -eq 0) {
        return "-"
    }

    $order = New-Object System.Collections.Generic.List[string]
    $isPartialMap = @{}
    foreach ($m in $matches) {
        $name = $m.Groups["name"].Value
        $mods = $m.Groups["mods"].Value
        $isPartial = ($mods -match '\bpartial\b')
        if (-not $isPartialMap.ContainsKey($name)) {
            [void]$order.Add($name)
            $isPartialMap[$name] = $isPartial
        } elseif ($isPartial) {
            $isPartialMap[$name] = $true
        }
    }

    $formatted = New-Object System.Collections.Generic.List[string]
    $totalTypes = $order.Count
    $takeCount = $totalTypes
    if ($takeCount -gt $maxTypesShown) {
        $takeCount = $maxTypesShown
    }
    for ($i = 0; $i -lt $takeCount; $i++) {
        $tName = $order[$i]
        if ($isPartialMap[$tName]) {
            [void]$formatted.Add($tName + " (partial)")
        } else {
            [void]$formatted.Add($tName)
        }
    }

    $result = [string]::Join(", ", $formatted.ToArray())
    if ($totalTypes -gt $maxTypesShown) {
        $extra = $totalTypes - $maxTypesShown
        $result = $result + " ... (+" + $extra + ")"
    }
    return $result
}

function Escape-MdCell {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) {
        return "-"
    }
    return $Text.Replace("|", "\|")
}

try {
    if (-not (Test-Path -LiteralPath $srcDir)) {
        Write-Host ("CODE_INDEX_FAIL: Missing src directory: " + $srcDir)
        exit 1
    }

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $allDiskFiles = Get-ChildItem -LiteralPath $srcDir -Recurse -Filter "*.cs" -File

    $relKeysList = New-Object System.Collections.Generic.List[string]
    $entryByRel = @{}
    foreach ($f in $allDiskFiles) {
        $rel = $f.FullName.Substring($root.Length + 1).Replace("\", "/")
        if ($rel -match '(^|/)(bin|obj)(/|$)') {
            continue
        }
        $linesArr = [System.IO.File]::ReadAllLines($f.FullName, [System.Text.Encoding]::UTF8)
        $lineCount = $linesArr.Length
        $rawText = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
        $typeSummary = Get-DeclaredTypesSummary -RawText $rawText

        $layer = "(root)"
        $afterSrc = ""
        if ($rel.StartsWith("src/", [System.StringComparison]::Ordinal)) {
            $afterSrc = $rel.Substring(4)
            $slashIdx = $afterSrc.IndexOf("/")
            if ($slashIdx -gt 0) {
                $layer = $afterSrc.Substring(0, $slashIdx)
            }
        }

        [void]$relKeysList.Add($rel)
        $entryByRel[$rel] = [PSCustomObject]@{
            RelPath = $rel
            Layer = $layer
            Lines = $lineCount
            Types = $typeSummary
        }
    }

    $sortedRels = $relKeysList.ToArray()
    [System.Array]::Sort($sortedRels, [System.StringComparer]::Ordinal)

    $entries = New-Object System.Collections.Generic.List[object]
    $layerStats = @{}
    $layerEntries = @{}
    $totalLines = 0
    $highFiles = New-Object System.Collections.Generic.List[object]

    foreach ($rel in $sortedRels) {
        $item = $entryByRel[$rel]
        [void]$entries.Add($item)
        $totalLines += $item.Lines

        if (-not $layerStats.ContainsKey($item.Layer)) {
            $layerStats[$item.Layer] = [PSCustomObject]@{
                Layer = $item.Layer
                Files = 0
                Lines = 0
            }
            $layerEntries[$item.Layer] = New-Object System.Collections.Generic.List[object]
        }
        $layerStats[$item.Layer].Files += 1
        $layerStats[$item.Layer].Lines += $item.Lines
        [void]$layerEntries[$item.Layer].Add($item)

        if ($item.Lines -ge $highThreshold) {
            [void]$highFiles.Add($item)
        }
    }

    # Build deterministic layer order: preferred 7 layers first, then any extra layers alphabetically
    $orderedLayers = New-Object System.Collections.Generic.List[string]
    $seenLayers = New-Object System.Collections.Generic.HashSet[string]([System.StringComparer]::Ordinal)
    foreach ($pl in $preferredLayers) {
        if ($layerStats.ContainsKey($pl)) {
            [void]$orderedLayers.Add($pl)
            [void]$seenLayers.Add($pl)
        }
    }
    $extraLayersList = New-Object System.Collections.Generic.List[string]
    foreach ($lk in $layerStats.Keys) {
        if (-not $seenLayers.Contains($lk)) {
            [void]$extraLayersList.Add($lk)
        }
    }
    if ($extraLayersList.Count -gt 0) {
        $extraArr = $extraLayersList.ToArray()
        [System.Array]::Sort($extraArr, [System.StringComparer]::Ordinal)
        foreach ($el in $extraArr) {
            [void]$orderedLayers.Add($el)
        }
    }

    # Sort high-risk files descending by line count, then ascending by relative path
    $highArr = $highFiles.ToArray()
    if ($highArr.Length -gt 1) {
        for ($i = 0; $i -lt $highArr.Length - 1; $i++) {
            for ($j = $i + 1; $j -lt $highArr.Length; $j++) {
                $swap = $false
                if ($highArr[$j].Lines -gt $highArr[$i].Lines) {
                    $swap = $true
                } elseif ($highArr[$j].Lines -eq $highArr[$i].Lines) {
                    if ([System.StringComparer]::Ordinal.Compare($highArr[$j].RelPath, $highArr[$i].RelPath) -lt 0) {
                        $swap = $true
                    }
                }
                if ($swap) {
                    $tmp = $highArr[$i]
                    $highArr[$i] = $highArr[$j]
                    $highArr[$j] = $tmp
                }
            }
        }
    }

    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append("# 代码符号地图（CODE_INDEX）`n`n")
    [void]$sb.Append('> 重新生成：`powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gen_code_index.ps1`' + "`n`n")

    # Section 1: Layer summary
    [void]$sb.Append("## 1. 层级统计`n`n")
    [void]$sb.Append("| 层级 | 文件数 | 总行数 |`n")
    [void]$sb.Append("| --- | ---: | ---: |`n")
    foreach ($ln in $orderedLayers) {
        $st = $layerStats[$ln]
        [void]$sb.Append("| " + $st.Layer + " | " + $st.Files + " | " + $st.Lines + " |`n")
    }
    [void]$sb.Append("| **合计** | **" + $entries.Count + "** | **" + $totalLines + "** |`n`n")

    # Section 2: High-risk large files
    [void]$sb.Append("## 2. 高危大文件（≥ 1,100 行，上限 1,200 行）`n`n")
    if ($highArr.Length -eq 0) {
        [void]$sb.Append("无。`n`n")
    } else {
        [void]$sb.Append("| 文件 | 行数 | 余量 | 主要类型 |`n")
        [void]$sb.Append("| --- | ---: | ---: | --- |`n")
        foreach ($hf in $highArr) {
            $headroom = $maxLineLimit - $hf.Lines
            [void]$sb.Append("| ``" + $hf.RelPath + "`` | " + $hf.Lines + " [HIGH] | " + $headroom + " | " + (Escape-MdCell $hf.Types) + " |`n")
        }
        [void]$sb.Append("`n")
    }

    # Section 3: Full file & type index
    [void]$sb.Append("## 3. 全量文件与核心类型索引`n`n")
    foreach ($ln in $orderedLayers) {
        $st = $layerStats[$ln]
        [void]$sb.Append("### " + $ln + " (" + $st.Files + " 个文件, " + $st.Lines + " 行)`n`n")
        [void]$sb.Append("| 文件 | 行数 | 主要类型 |`n")
        [void]$sb.Append("| --- | ---: | --- |`n")
        foreach ($item in $layerEntries[$ln]) {
            $lineStr = [string]$item.Lines
            if ($item.Lines -ge $highThreshold) {
                $lineStr = $lineStr + " [HIGH]"
            }
            [void]$sb.Append("| ``" + $item.RelPath + "`` | " + $lineStr + " | " + (Escape-MdCell $item.Types) + " |`n")
        }
        [void]$sb.Append("`n")
    }

    $generated = $sb.ToString().TrimEnd("`n") + "`n"

    if ($Check) {
        if (-not (Test-Path -LiteralPath $outPath)) {
            Write-Host 'CODE_INDEX_MISSING: docs/CODE_INDEX.md not found (run powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gen_code_index.ps1)'
            exit 1
        }
        $existing = [System.IO.File]::ReadAllText($outPath, [System.Text.Encoding]::UTF8)
        $existingNorm = $existing.Replace("`r`n", "`n")
        if (-not [System.String]::Equals($existingNorm, $generated, [System.StringComparison]::Ordinal)) {
            $exLines = $existingNorm.Split("`n")
            $genLines = $generated.Split("`n")
            $minLen = [Math]::Min($exLines.Length, $genLines.Length)
            $diffLine = $minLen + 1
            for ($di = 0; $di -lt $minLen; $di++) {
                if (-not [System.String]::Equals($exLines[$di], $genLines[$di], [System.StringComparison]::Ordinal)) {
                    $diffLine = $di + 1
                    break
                }
            }
            Write-Host ("CODE_INDEX_STALE: docs/CODE_INDEX.md differs at line " + $diffLine + ' (run powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gen_code_index.ps1)')
            exit 1
        }
        if ($Quiet) {
            Write-Host ("CODE_INDEX_OK files=" + $entries.Count + " lines=" + $totalLines)
        } else {
            Write-Host ("CODE_INDEX_OK files=" + $entries.Count + " lines=" + $totalLines + " (docs/CODE_INDEX.md is up to date)")
        }
        exit 0
    }

    if (-not (Test-Path -LiteralPath $docsDir)) {
        New-Item -ItemType Directory -Force -Path $docsDir | Out-Null
    }
    [System.IO.File]::WriteAllText($outPath, $generated, $utf8NoBom)

    if ($Quiet) {
        Write-Host ("CODE_INDEX_OK files=" + $entries.Count + " lines=" + $totalLines)
    } else {
        Write-Host ("CODE_INDEX_OK files=" + $entries.Count + " lines=" + $totalLines + " high=" + $highArr.Length + " -> docs/CODE_INDEX.md")
    }
    exit 0
} finally {
    if ($null -ne $prevConsoleOutputEncoding) {
        try { [Console]::OutputEncoding = $prevConsoleOutputEncoding } catch { }
    }
}
