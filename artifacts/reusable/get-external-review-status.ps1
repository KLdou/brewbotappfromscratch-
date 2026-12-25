# Read-only inventory. A changed report is a new review even if its name stayed the same.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$inbox = Join-Path $root 'ExternalReview'
$register = Join-Path $root 'docs/development/external-reviews.csv'
$expectedHeader = 'Path,SHA256,Status,Updated,Notes'
$headerLine = Get-Content -LiteralPath $register -Encoding UTF8 -TotalCount 1
if ($headerLine -cne $expectedHeader) {
    throw "Invalid review register header. Expected: $expectedHeader"
}
$index = [hashtable]::new([StringComparer]::Ordinal)
foreach ($row in Import-Csv -LiteralPath $register -Encoding UTF8) {
    $sha = if ($null -ne $row.SHA256) { $row.SHA256.ToLowerInvariant() } else { '' }
    $parsedDate = [datetime]::MinValue
    $validDate =
        [string]::IsNullOrEmpty($row.Updated) -or
        [datetime]::TryParseExact(
            $row.Updated,
            'yyyy-MM-dd',
            [System.Globalization.CultureInfo]::InvariantCulture,
            [System.Globalization.DateTimeStyles]::None,
            [ref]$parsedDate
        )
    $key = "$($row.Path)|$sha"
    if (!$row.Path -or
        $row.Path.Contains('\') -or
        $sha -notmatch '^[0-9a-f]{64}$' -or
        !$validDate -or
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
        Status = if ($null -ne $match) { $match.Status } else { 'NEW' }
        Path = $path
        Registered = $null -ne $match
        SHA256 = $hash
        Updated = if ($null -ne $match) { $match.Updated } else { $null }
        Notes = if ($null -ne $match) { $match.Notes } else { $null }
    }
}
