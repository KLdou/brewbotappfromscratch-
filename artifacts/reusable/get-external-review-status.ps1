# Read-only inventory. A changed report is a new review even if its name stayed the same.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$inbox = Join-Path $root 'ExternalReview'
$register = Join-Path $root 'docs/development/external-reviews.csv'
$index = @{}
foreach ($row in Import-Csv -LiteralPath $register -Encoding UTF8) {
    $key = "$($row.Path)|$($row.SHA256)"
    if (!$row.Path -or $row.SHA256 -notmatch '^[0-9a-f]{64}$' -or
        $row.Status -cnotin @('NEW', 'IN_REVIEW', 'PARTIAL', 'DONE') -or
        ($row.Status -ne 'NEW' -and [string]::IsNullOrWhiteSpace($row.Notes)) -or
        $index.ContainsKey($key)) {
        throw "Invalid or duplicate review register entry for $($row.Path)"
    }
    $index[$key] = $row
}
if (!(Test-Path -LiteralPath $inbox -PathType Container)) {
    Write-Warning 'ExternalReview/ is absent in this checkout. Register unchanged.'
    return
}
foreach ($file in Get-ChildItem -LiteralPath $inbox -File -Recurse | Sort-Object FullName) {
    $path = $file.FullName.Substring($inbox.Length + 1).Replace('\', '/')
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $match = $index["$path|$hash"]
    [pscustomobject]@{
        Status = if ($match) { $match.Status } else { 'NEW' }
        Path = $path
        Registered = $null -ne $match
        SHA256 = $hash
        Updated = $match.Updated
        Notes = $match.Notes
    }
}
