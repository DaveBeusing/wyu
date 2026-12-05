param(
    [Parameter(Mandatory)][string]$LogPath,
    [Parameter(Mandatory)][string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Convert-R09TraceObject([System.Text.Json.JsonElement]$Element) {
    if ($Element.ValueKind -ne [System.Text.Json.JsonValueKind]::Object) { throw 'Expected JSON object.' }
    $result = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($property in $Element.EnumerateObject()) {
        $value = $property.Value
        switch ($value.ValueKind.ToString()) {
            'Object' { $converted = Convert-R09TraceObject $value }
            'String' { $converted = $value.GetString() }
            'True' { $converted = $true }
            'False' { $converted = $false }
            'Number' {
                # Integer JSON tokens only: decimal, exponential and string coercions are invalid.
                if ($value.GetRawText() -cnotmatch '^(0|[1-9][0-9]*)$') { throw 'Invalid counter token.' }
                $converted = $value.GetUInt64()
            }
            default { throw 'Unsupported JSON value.' }
        }
        if (!$result.TryAdd($property.Name, $converted)) { throw "Duplicate JSON field: $($property.Name)" }
    }
    return ,$result
}

function Assert-R09TraceFields($Object, [string[]]$Names) {
    if ($Object.Count -ne $Names.Count) { throw 'Unexpected trace field count.' }
    foreach ($name in $Names) { if (!$Object.ContainsKey($name)) { throw "Missing trace field: $name" } }
}

function Assert-R09TraceLong($Value) {
    if ($Value -isnot [uint64] -or $Value -gt [long]::MaxValue) { throw 'Invalid signed counter.' }
}

function Read-R09UploadLatency([string[]]$Lines) {
    if ($Lines.Count -gt 200000) { throw 'Log line limit exceeded.' }
    $traces = @{}; $identities = @{}; $intervals = @{}
    foreach ($line in $Lines) {
        if ($line.Length -gt 131072) { throw 'Log line length limit exceeded.' }
        if ($line.StartsWith('WYU R09 UPLOADTRACE', [StringComparison]::Ordinal)) {
            if ($line -cnotmatch '^WYU R09 UPLOADTRACE v1 (\{.*\})$') { throw 'Unsupported upload trace record.' }
            $document = [System.Text.Json.JsonDocument]::Parse($Matches[1])
            try { $trace = Convert-R09TraceObject $document.RootElement } finally { $document.Dispose() }
            $stamps = @('ReleaseRequested','ReleaseSignalReturned','OwnerResumed','PreparationStarted','Prepared',
                'ConfirmationRequested','ConfirmationEntered','NativeReadyWritten','Completed','ObservedReady')
            Assert-R09TraceFields $trace (@('Path','RendererEpoch','Generation','Frequency','ServiceComplete','Before','After') + $stamps)
            if ($trace['Path'] -isnot [string] -or $trace['Path'] -cnotin @('Movement','FirstEdit','Recovery')) { throw 'Foreign trace path.' }
            $path = $trace['Path']
            if ($traces.ContainsKey($path)) { throw 'Duplicate upload trace.' }
            foreach ($name in 'RendererEpoch','Generation') {
                if ($trace[$name] -isnot [uint64] -or !$trace[$name]) { throw 'Invalid trace identity.' }
            }
            foreach ($name in (@('Frequency') + $stamps)) { Assert-R09TraceLong $trace[$name] }
            if (!$trace['Frequency'] -or $trace['ServiceComplete'] -isnot [bool]) { throw 'Invalid frequency/completion flag.' }
            foreach ($point in 'Before','After') {
                $counter = $trace[$point]
                if ($counter -isnot [Collections.Generic.Dictionary[string,object]]) { throw 'Invalid process counter object.' }
                Assert-R09TraceFields $counter @('Qpc','TotalGcPauseTimeSpanTicks','Gen0Collections','Gen1Collections','Gen2Collections',
                    'ApproximateAllocatedBytes','ThreadPoolThreads','ThreadPoolPending','ThreadPoolCompleted')
                foreach ($name in $counter.Keys) { Assert-R09TraceLong $counter[$name] }
                foreach ($name in 'Gen0Collections','Gen1Collections','Gen2Collections','ThreadPoolThreads') {
                    if ($counter[$name] -gt [int]::MaxValue) { throw 'Counter exceeds runtime type bounds.' }
                }
            }
            $traces[$path] = $trace
        } elseif ($line -cmatch '^WYU R09 IDENTITY (Movement|FirstEdit|Recovery) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+)$') {
            $path = $Matches[1]
            if ($identities.ContainsKey($path)) { throw 'Duplicate identity.' }
            $values = @(2..7 | ForEach-Object { [uint64]::Parse($Matches[$_]) })
            if ($values -contains [uint64]0 -or $values[5] -le $values[4]) { throw 'Invalid identity.' }
            $identities[$path] = $values
        } elseif ($line.StartsWith('WYU R09 IDENTITY', [StringComparison]::Ordinal)) {
            throw 'Unsupported or malformed identity record.'
        } elseif ($line.Contains('held-upload-release-to-ready')) {
            if ($line -cnotmatch '^WYU R09 (Movement|FirstEdit|Recovery) held-upload-release-to-ready ([0-9]+) ([0-9]+) ([0-9]+) 0 0$') { throw 'Invalid original release interval.' }
            $path = $Matches[1]
            if ($intervals.ContainsKey($path)) { throw 'Duplicate original interval.' }
            $values = @(2..4 | ForEach-Object { [long]::Parse($Matches[$_]) })
            if (!$values[0] -or $values[1] -lt $values[0] -or !$values[2]) { throw 'Invalid original timing.' }
            $intervals[$path] = $values
        }
    }
    if ($traces.Count -ne 3 -or $identities.Count -ne 3 -or $intervals.Count -ne 3) { throw 'Expected exactly three correlated upload paths.' }
    $flightFrequency = $null
    foreach ($path in 'Movement','FirstEdit','Recovery') {
        $t = $traces[$path]; $id = $identities[$path]; $original = $intervals[$path]
        if ($t['Generation'] -ne $id[0] -or $t['RendererEpoch'] -ne $id[3] -or $t['Frequency'] -ne $original[2] -or
            $t['ReleaseRequested'] -ne $original[0] -or $t['ObservedReady'] -ne $original[1]) { throw 'Trace does not match original evidence.' }
        if ($null -ne $flightFrequency -and $flightFrequency -ne $t['Frequency']) { throw 'Mixed clock frequency.' }
        $flightFrequency = $t['Frequency']
        $order = @('ReleaseRequested','OwnerResumed','PreparationStarted','Prepared','ConfirmationRequested','ConfirmationEntered','NativeReadyWritten','ObservedReady')
        for ($i = 1; $i -lt $order.Count; $i++) {
            if ($t[$order[$i]] -lt $t[$order[$i-1]]) { throw 'Out-of-order upload trace.' }
        }
        if ($t['ReleaseSignalReturned'] -lt $t['ReleaseRequested'] -or $t['ReleaseSignalReturned'] -gt $t['ObservedReady'] -or
            $t['Before']['Qpc'] -gt $t['ReleaseRequested'] -or $t['After']['Qpc'] -lt $t['ObservedReady']) { throw 'Invalid observation bracket.' }
        if (($t['ServiceComplete'] -and $t['Completed'] -lt $t['NativeReadyWritten']) -or
            (!$t['ServiceComplete'] -and $t['Completed'] -ne 0)) { throw 'Invalid completion stamp.' }
        foreach ($name in 'TotalGcPauseTimeSpanTicks','Gen0Collections','Gen1Collections','Gen2Collections','ApproximateAllocatedBytes','ThreadPoolCompleted') {
            if ($t['After'][$name] -lt $t['Before'][$name]) { throw 'Cumulative counter regressed.' }
        }
        $scale = 1000.0 / $t['Frequency']
        $row = [ordered]@{
            Path = $path; RendererEpoch = $t['RendererEpoch']; Generation = $t['Generation']; Frequency = $t['Frequency']
            OriginalTotalMs = ([decimal]$original[1] - [decimal]$original[0]) * $scale
            Above50ms = (([decimal]$original[1] - [decimal]$original[0]) * 1000 -gt [decimal]$original[2] * 50)
            OwnerWakeMs = ([decimal]$t['OwnerResumed'] - [decimal]$t['ReleaseRequested']) * $scale
            PreparationDispatchMs = ([decimal]$t['PreparationStarted'] - [decimal]$t['OwnerResumed']) * $scale
            NativePrepareMs = ([decimal]$t['Prepared'] - [decimal]$t['PreparationStarted']) * $scale
            PreparedToConfirmationMs = ([decimal]$t['ConfirmationRequested'] - [decimal]$t['Prepared']) * $scale
            VolumeLockWaitMs = ([decimal]$t['ConfirmationEntered'] - [decimal]$t['ConfirmationRequested']) * $scale
            ConfirmMs = ([decimal]$t['NativeReadyWritten'] - [decimal]$t['ConfirmationEntered']) * $scale
            ObservationLagMs = ([decimal]$t['ObservedReady'] - [decimal]$t['NativeReadyWritten']) * $scale
            SignalReturnMs = ([decimal]$t['ReleaseSignalReturned'] - [decimal]$t['ReleaseRequested']) * $scale
            ServiceComplete = $t['ServiceComplete']; Completed = $t['Completed']
        }
        foreach ($name in $order + @('ReleaseSignalReturned')) { $row[$name] = $t[$name] }
        # Process-wide cumulative deltas are observations, not causal GC/CPU/GPU attribution.
        foreach ($name in $t['Before'].Keys) {
            $row["Before$name"] = $t['Before'][$name]; $row["After$name"] = $t['After'][$name]
        }
        [pscustomobject]$row
    }
}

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
        $rows = @(Read-R09UploadLatency $lines.ToArray())
    } finally { $reader.Dispose() }
} finally { $inputStream.Dispose() }
# CreateNew prevents replacement of any existing output, including the input.
$csv = @($rows | ConvertTo-Csv -NoTypeInformation)
$stream = [IO.File]::Open([IO.Path]::GetFullPath($OutputPath), [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try {
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { foreach ($line in $csv) { $writer.WriteLine($line) } } finally { $writer.Dispose() }
} finally { $stream.Dispose() }
