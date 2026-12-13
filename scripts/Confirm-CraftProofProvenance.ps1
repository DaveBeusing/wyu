param(
    [Parameter(Mandatory)][string]$Report,
    [Parameter(Mandatory)][string]$ExpectedVersion,
    [Parameter(Mandatory)][string]$ExpectedSourceCommit,
    [Parameter(Mandatory)][string]$ExpectedManifestSha256
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($ExpectedVersion -notmatch '^0\.1\.0-dev\.[0-9A-Za-z.-]+$' -or
    $ExpectedSourceCommit -notmatch '^[a-fA-F0-9]{40}$' -or
    $ExpectedManifestSha256 -notmatch '^[a-fA-F0-9]{64}$') {
    throw 'Expected craft provenance must be a complete verified consumer tuple.'
}
$bytes = [byte[]]::new(65537)
$stream = [IO.File]::Open($Report, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
try {
    $count = 0
    while ($count -lt $bytes.Length) {
        $read = $stream.Read($bytes, $count, $bytes.Length - $count)
        if ($read -eq 0) { break }
        $count += $read
    }
} finally { $stream.Dispose() }
if ($count -gt 65536) { throw 'Craft proof report exceeds 64 KiB.' }
$text = [Text.UTF8Encoding]::new($false,$true).GetString($bytes,0,$count)
$record = ConvertFrom-Json -InputObject $text -AsHashtable -Depth 16
if ($record -isnot [Collections.IDictionary] -or !$record.Contains('schema') -or
    $record['schema'] -isnot [string] -or $record['schema'] -cne 'wyu.modular-craft.v1') { throw 'Unexpected craft proof schema.' }
if (!$record.Contains('groundworkVersion') -or $record['groundworkVersion'] -isnot [string] -or $record['groundworkVersion'] -cne $ExpectedVersion -or
    !$record.Contains('groundworkSource') -or $record['groundworkSource'] -isnot [string] -or $record['groundworkSource'] -ine $ExpectedSourceCommit -or
    !$record.Contains('groundworkManifestSha256') -or $record['groundworkManifestSha256'] -isnot [string] -or $record['groundworkManifestSha256'] -ine $ExpectedManifestSha256) {
    throw 'Craft proof provenance does not match the verified consumer package.'
}
Write-Host 'PASS: craft proof provenance matches the verified consumer tuple.'
