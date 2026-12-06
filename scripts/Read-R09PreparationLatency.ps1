param(
    [Parameter(Mandatory)][string]$LogPath,
    [Parameter(Mandatory)][string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Reuse the immutable-v1 reader without running its CLI. These files are trusted collector code.
function Import-R09OriginalReader([string]$Directory) {
    $tokens = $null; $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile(
        (Join-Path $Directory 'Read-R09UploadLatency.ps1'), [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw 'Invalid original R09 reader.' }
    foreach ($definition in $ast.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.FunctionDefinitionAst] }) {
        . ([scriptblock]::Create($definition.Extent.Text.Replace('function ' + $definition.Name, 'function script:' + $definition.Name)))
    }
}

function Read-R09PreparationLatency([string[]]$Lines) {
    # The original reader remains the authority for identity, original intervals and 50-ms result.
    $original = @(Read-R09UploadLatency $Lines)
    $details = @{}
    $stamps = @('PreparationStarted','LayoutCompleted','AllocationQueryStarted','AllocationQueryCompleted',
        'ResourceCreationStarted','ResourceCreationCompleted','MappingStarted','MappingCompleted',
        'PackingCompleted','UnmappingCompleted')
    foreach ($line in $Lines) {
        if (!$line.StartsWith('WYU R09 PREPARATION', [StringComparison]::Ordinal)) { continue }
        if ($line -cnotmatch '^WYU R09 PREPARATION v2 (\{.*\})$') { throw 'Unsupported preparation record.' }
        $document = [System.Text.Json.JsonDocument]::Parse($Matches[1])
        try { $detail = Convert-R09TraceObject $document.RootElement } finally { $document.Dispose() }
        Assert-R09TraceFields $detail (@('Path','RendererEpoch','Generation','Frequency','Empty','Complete','Valid') + $stamps)
        if ($detail['Path'] -isnot [string] -or $detail['Path'] -cnotin @('Movement','FirstEdit','Recovery')) { throw 'Foreign preparation path.' }
        if ($details.ContainsKey($detail['Path'])) { throw 'Duplicate preparation path.' }
        foreach ($name in @('Frequency') + $stamps) { Assert-R09TraceLong $detail[$name] }
        foreach ($name in 'RendererEpoch','Generation') {
            if ($detail[$name] -isnot [uint64] -or !$detail[$name]) { throw 'Invalid preparation identity.' }
        }
        foreach ($name in 'Empty','Complete','Valid') {
            if ($detail[$name] -isnot [bool]) { throw 'Invalid preparation disposition.' }
        }
        if (!$detail['Valid'] -or !$detail['Complete']) { throw 'Unfinished or rejected preparation.' }
        $details[$detail['Path']] = $detail
    }
    if ($details.Count -ne 3) { throw 'Expected exactly three detailed preparations.' }
    foreach ($base in $original) {
        $t = $details[$base.Path]
        if ($t['RendererEpoch'] -ne $base.RendererEpoch -or $t['Generation'] -ne $base.Generation -or
            $t['Frequency'] -ne $base.Frequency -or $t['PreparationStarted'] -ne $base.PreparationStarted) {
            throw 'Preparation does not match original evidence.'
        }
        if ($t['LayoutCompleted'] -lt $t['PreparationStarted'] -or $t['LayoutCompleted'] -gt $base.Prepared) {
            throw 'Layout outside original preparation interval.'
        }
        for ($index = 2; $index -lt $stamps.Count; $index++) {
            if ($t['Empty']) {
                if ($t[$stamps[$index]] -ne 0) { throw 'Empty preparation invents a native operation.' }
            } elseif ($t[$stamps[$index]] -lt $t[$stamps[$index - 1]] -or $t[$stamps[$index]] -gt $base.Prepared) {
                throw 'Native preparation ordering outside original interval.'
            }
        }
        $row = [ordered]@{}
        foreach ($property in $base.PSObject.Properties) { $row[$property.Name] = $property.Value }
        $row['Empty'] = $t['Empty']
        foreach ($name in $stamps) { $row[$name] = $t[$name] }
        $segments = [ordered]@{ Layout = @('PreparationStarted','LayoutCompleted') }
        if (!$t['Empty']) {
            $segments['AllocationQueryDispatch'] = @('LayoutCompleted','AllocationQueryStarted')
            $segments['AllocationQuery'] = @('AllocationQueryStarted','AllocationQueryCompleted')
            $segments['ResourceCreationDispatch'] = @('AllocationQueryCompleted','ResourceCreationStarted')
            $segments['ResourceCreation'] = @('ResourceCreationStarted','ResourceCreationCompleted')
            $segments['MappingDispatch'] = @('ResourceCreationCompleted','MappingStarted')
            $segments['Mapping'] = @('MappingStarted','MappingCompleted')
            $segments['Packing'] = @('MappingCompleted','PackingCompleted')
            $segments['Unmapping'] = @('PackingCompleted','UnmappingCompleted')
        }
        $last = if ($t['Empty']) { 'LayoutCompleted' } else { 'UnmappingCompleted' }
        $ticks = [decimal]0
        foreach ($name in $segments.Keys) {
            $pair = $segments[$name]
            $delta = [decimal]$t[$pair[1]] - [decimal]$t[$pair[0]]
            $ticks += $delta
            $row[$name + 'Ticks'] = $delta
            $row[$name + 'Ms'] = $delta * 1000 / [decimal]$base.Frequency
        }
        $tail = [decimal]$base.Prepared - [decimal]$t[$last]
        $ticks += $tail
        $row['PreparedMetadataTicks'] = $tail
        $row['PreparedMetadataMs'] = $tail * 1000 / [decimal]$base.Frequency
        if ($ticks -ne ([decimal]$base.Prepared - [decimal]$base.PreparationStarted)) { throw 'Preparation segments do not conserve original ticks.' }
        $row['NativePreparationTicks'] = $ticks
        [pscustomobject]$row
    }
}

Import-R09OriginalReader $PSScriptRoot

$source = Get-Item -LiteralPath $LogPath
if ($source.PSIsContainer -or ($source.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid log file.' }
# Keep the bounded input handle read-only and disallow concurrent writers.
$inputStream = [IO.File]::Open($source.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
try {
    if ($inputStream.Length -gt 67108864) { throw 'Log file limit exceeded.' }
    $reader = [IO.StreamReader]::new($inputStream)
    try {
        $lines = [Collections.Generic.List[string]]::new()
        while ($null -ne ($line = $reader.ReadLine())) {
            if ($line.Length -gt 131072 -or $lines.Count -ge 200000) { throw 'Log line limit exceeded.' }
            $lines.Add($line)
        }
        $rows = @(Read-R09PreparationLatency $lines.ToArray())
    } finally { $reader.Dispose() }
} finally { $inputStream.Dispose() }
# CreateNew prevents replacement of any existing output, including the input.
$csv = @($rows | ConvertTo-Csv -NoTypeInformation)
$stream = [IO.File]::Open([IO.Path]::GetFullPath($OutputPath), [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try {
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { foreach ($line in $csv) { $writer.WriteLine($line) } } finally { $writer.Dispose() }
} finally { $stream.Dispose() }
