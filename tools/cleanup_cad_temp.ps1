[CmdletBinding()]
param(
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

$acadProcs = @(Get-Process -Name "acad" -ErrorAction SilentlyContinue)
if ($acadProcs.Count -eq 0) {
    Write-Host "AutoCAD (acad.exe) is not running; nothing to clean."
    exit 0
}

$acad = $null
$docs = $null
try {
    try {
        $acad = [System.Runtime.InteropServices.Marshal]::GetActiveObject("AutoCAD.Application")
    } catch {
        Write-Host ("AutoCAD COM instance not reachable: " + $_.Exception.Message)
        exit 1
    }

    $docs = $acad.Documents
    $targets = New-Object System.Collections.Generic.List[PSObject]
    $count = [int]$docs.Count
    for ($i = 0; $i -lt $count; $i++) {
        $doc = $docs.Item($i)
        $fullName = ""
        $name = ""
        if ($null -ne $doc.FullName) { $fullName = ([string]$doc.FullName).Trim() }
        if ($null -ne $doc.Name) { $name = ([string]$doc.Name).Trim() }
        if ([string]::IsNullOrEmpty($fullName) -and ($name -match '^Drawing\d+\.dwg$')) {
            [void]$targets.Add([PSCustomObject]@{ Name = $name; Doc = $doc })
        }
    }

    if ($targets.Count -eq 0) {
        Write-Host ("No unsaved temporary DrawingN.dwg documents found (open docs=" + $count + ").")
        exit 0
    }

    if ($DryRun) {
        Write-Host ("[DRYRUN] Would close " + $targets.Count + " unsaved temporary document(s) without saving:")
        foreach ($t in $targets) {
            Write-Host ("  - " + $t.Name)
        }
        exit 0
    }

    $closed = 0
    foreach ($t in $targets) {
        Write-Host ("[INFO] Closing unsaved temporary document without saving: " + $t.Name)
        $t.Doc.Close($false)
        $closed++
    }
    Write-Host ("CLEANUP_CAD_TEMP_OK closed=" + $closed)
    exit 0
} finally {
    if ($null -ne $docs) {
        [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($docs)
    }
    if ($null -ne $acad) {
        [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($acad)
    }
}
