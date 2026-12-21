param(
    [Parameter(Mandatory)][string]$LogPath,
    [Parameter(Mandatory)][string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-R09ObserverLocalPath([string]$Path) {
    if (![IO.Path]::IsPathFullyQualified($Path) -or $Path.StartsWith('\\') -or $Path.StartsWith('//')) {
        throw 'Readiness observer evidence requires an absolute local path.'
    }
    $existing = [IO.Path]::GetFullPath($Path)
    while (!(Test-Path -LiteralPath $existing)) {
        $parent = [IO.Path]::GetDirectoryName($existing)
        if (!$parent -or $parent -ceq $existing) { throw 'Evidence ancestor is unavailable.' }
        $existing = $parent
    }
    for ($item=Get-Item -LiteralPath $existing; $null -ne $item;
        $item=if($item -is [IO.FileInfo]){$item.Directory}else{$item.Parent}) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Readiness observer evidence rejects reparse paths.' }
    }
}

function Read-R09ObserverLog([string]$Path) {
    Assert-R09ObserverLocalPath $Path
    $source=Get-Item -LiteralPath $Path
    if ($source.PSIsContainer) { throw 'Expected an observer log file.' }
    $stream=[IO.File]::Open($source.FullName,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if ($stream.Length -gt 67108864) { throw 'Observer log exceeds 64 MiB.' }
        $bytes=[byte[]]::new([int]$stream.Length)
        $stream.ReadExactly($bytes,0,$bytes.Length)
    } finally { $stream.Dispose() }
    $text=[Text.UTF8Encoding]::new($false,$true).GetString($bytes)
    if ($text.Length -and $text[0] -eq [char]0xFEFF) { $text=$text.Substring(1) }
    if ($text -match '[\x00\x0B\x0C\x1C-\x1E\x85\u2028\u2029]' -or $text.Replace("`r`n",'').Contains("`r")) {
        throw 'Observer log contains a nonphysical record separator.'
    }
    [string[]]$lines=$text.Split([char]10)
    if ($lines.Length -and $lines[-1].Length -eq 0) { $lines=if($lines.Length -gt 1){$lines[0..($lines.Length-2)]}else{@()} }
    if ($lines.Length -gt 200000) { throw 'Observer log line limit exceeded.' }
    $result=[Collections.Generic.List[string]]::new()
    foreach ($line in $lines) {
        $physical=if($line.EndsWith("`r",[StringComparison]::Ordinal)){$line.Substring(0,$line.Length-1)}else{$line}
        if ($physical.Length -gt 131072) { throw 'Observer log line length exceeded.' }
        $result.Add($physical)
    }
    [pscustomobject]@{ Lines=$result.ToArray(); RawSha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) }
}

function Convert-R09ObserverValue([System.Text.Json.JsonElement]$Element) {
    switch ($Element.ValueKind.ToString()) {
        'Object' {
            $object=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
            foreach ($property in $Element.EnumerateObject()) {
                if (!$object.TryAdd($property.Name,(Convert-R09ObserverValue $property.Value))) { throw 'Duplicate observer JSON field.' }
            }
            return ,$object
        }
        'Array' {
            if ($Element.GetArrayLength() -gt 256) { throw 'Observer row capacity exceeded.' }
            $array=[Collections.Generic.List[object]]::new()
            foreach ($value in $Element.EnumerateArray()) { $array.Add((Convert-R09ObserverValue $value)) }
            return ,$array.ToArray()
        }
        'String' { return $Element.GetString() }
        'True' { return $true }
        'False' { return $false }
        'Number' {
            if ($Element.GetRawText() -cnotmatch '^(0|[1-9][0-9]*)$') { throw 'Observer counters require integer JSON tokens.' }
            return $Element.GetUInt64()
        }
        default { throw 'Unsupported observer JSON value.' }
    }
}

function Assert-R09ObserverFields($Value,[string[]]$Names) {
    if ($Value -isnot [Collections.Generic.Dictionary[string,object]] -or $Value.Count -ne $Names.Count) { throw 'Unexpected observer object or field count.' }
    foreach ($name in $Names) { if (!$Value.ContainsKey($name)) { throw "Missing observer field: $name" } }
}

function Assert-R09ObserverInteger($Value,[uint64]$Minimum=0,[uint64]$Maximum=[long]::MaxValue) {
    if ($Value -isnot [uint64] -or $Value -lt $Minimum -or $Value -gt $Maximum) { throw 'Invalid observer integer.' }
}

function Read-R09ReadinessObserver([string[]]$Lines) {
    # The unchanged upload reader remains authority for original identities and intervals.
    $uploads=@(Read-R09UploadLatency $Lines)
    $observers=@{}
    if ($Lines.Count -gt 200000) { throw 'Observer line limit exceeded.' }
    foreach ($line in $Lines) {
        if ($line.Length -gt 131072 -or $line -match '[\x00\x0B\x0C\x1C-\x1E\x85\u2028\u2029\r\n]') { throw 'Invalid physical observer line.' }
        if (!$line.StartsWith('WYU R09 OBSERVER',[StringComparison]::Ordinal)) { continue }
        if ($line -cnotmatch '^WYU R09 OBSERVER v1 (\{.*\})$') { throw 'Unsupported readiness observer record.' }
        $document=[System.Text.Json.JsonDocument]::Parse($Matches[1])
        try { $observer=Convert-R09ObserverValue $document.RootElement } finally { $document.Dispose() }
        Assert-R09ObserverFields $observer @('Path','RendererEpoch','Generation','Frequency','ReleaseRequested','ObservedReady',
            'PollCount','Overflow','CaptureFailed','Attributable','Instrumented','Rows')
        if ($observer['Path'] -isnot [string] -or $observer['Path'] -cnotin @('Movement','FirstEdit','Recovery') -or
            $observers.ContainsKey($observer['Path'])) { throw 'Invalid or duplicate observer path.' }
        foreach ($name in 'RendererEpoch','Generation') { Assert-R09ObserverInteger $observer[$name] 1 ([uint64]::MaxValue) }
        foreach ($name in 'Frequency','ReleaseRequested','ObservedReady') { Assert-R09ObserverInteger $observer[$name] 1 }
        Assert-R09ObserverInteger $observer['PollCount'] 1 128
        foreach ($name in 'Overflow','CaptureFailed','Attributable','Instrumented') {
            if ($observer[$name] -isnot [bool]) { throw 'Invalid observer boolean.' }
        }
        if (!$observer['Instrumented'] -or $observer['Overflow'] -or $observer['CaptureFailed']) { throw 'Observer capture incomplete; attribution unavailable.' }
        $rows=$observer['Rows']
        if ($rows -isnot [object[]] -or $rows.Length -lt 1 -or $rows.Length -gt 256 -or
            $observer['ObservedReady'] -lt $observer['ReleaseRequested']) { throw 'Invalid observer rows or interval.' }
        $previous=$null; $last=$observer['ReleaseRequested']; $poll=0; $timeout=$false; $managed=0; $native=0; $notificationWait=$null
        $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($row in $rows) {
            Assert-R09ObserverFields $row @('Phase','Qpc','ManagedThreadId','OsThreadId','Poll','TimeoutCheck')
            if ($row['Phase'] -isnot [string] -or $row['Phase'] -cnotin @('PollEntered','PollFalse','PollTrue','PollFault','DelayRequested','DelayResumed','Cancelled','Faulted','ReadinessWaitRequested','ReadinessNotificationResumed','ReadinessTickResumed')) { throw 'Unknown observer phase.' }
            Assert-R09ObserverInteger $row['Qpc'] $last $observer['ObservedReady']
            Assert-R09ObserverInteger $row['ManagedThreadId'] 1 ([int]::MaxValue)
            Assert-R09ObserverInteger $row['OsThreadId'] 1 ([uint32]::MaxValue)
            Assert-R09ObserverInteger $row['Poll'] 1 128
            if ($row['TimeoutCheck'] -isnot [bool]) { throw 'Invalid observer timeout flag.' }
            $key=($row['Phase'],$row['Qpc'],$row['ManagedThreadId'],$row['OsThreadId'],$row['Poll'],$row['TimeoutCheck']) -join ':'
            if (!$seen.Add($key)) { throw 'Duplicate observer event.' }
            $allowed=if($null -eq $previous){@('PollEntered')}else{switch -CaseSensitive ($previous) {
                'PollEntered' { @('PollFalse','PollTrue','PollFault'); break }
                'PollFalse' { if($timeout){@('Faulted')}else{@('DelayRequested','ReadinessWaitRequested','Faulted')}; break }
                'PollTrue' { if($timeout){@('PollEntered')}else{@()}; break }
                'DelayRequested' { @('DelayResumed','Cancelled','Faulted'); break }
                'DelayResumed' { @('PollEntered','Faulted'); break }
                'ReadinessWaitRequested' { @('ReadinessNotificationResumed','ReadinessTickResumed','Cancelled','Faulted'); break }
                'ReadinessNotificationResumed' { @('PollEntered','Faulted'); break }
                'ReadinessTickResumed' { @('PollEntered','Faulted'); break }
                'PollFault' { @('Faulted'); break }
                default { @() }
            }}
            if ($row['Phase'] -cnotin $allowed -or ($null -eq $previous -and $row['TimeoutCheck']) -or
                ($previous -ceq 'PollTrue' -and $row['TimeoutCheck'])) { throw 'Invalid observer state transition.' }
            if($row['Phase'] -cin @('DelayRequested','ReadinessWaitRequested')) {
                $kind=$row['Phase'] -ceq 'ReadinessWaitRequested'
                if($null -ne $notificationWait -and $notificationWait -ne $kind){throw 'Mixed timer and notification wait protocols.'}
                $notificationWait=$kind
            }
            if ($row['Phase'] -ceq 'PollEntered') {
                $poll++; $timeout=$row['TimeoutCheck']; $managed=$row['ManagedThreadId']; $native=$row['OsThreadId']
            } elseif ($row['TimeoutCheck'] -ne $timeout) { throw 'Observer timeout identity changed.' }
            if ($row['Phase'] -cin @('PollFalse','PollTrue','PollFault') -and
                ($row['ManagedThreadId'] -ne $managed -or $row['OsThreadId'] -ne $native)) { throw 'Predicate thread identity changed.' }
            if ($row['Poll'] -ne $poll) { throw 'Observer poll sequence mismatch.' }
            $previous=$row['Phase']; $last=$row['Qpc']
        }
        $attributable=$previous -ceq 'PollTrue' -and !$timeout -and $poll -eq $observer['PollCount']
        if (!$attributable -or $observer['Attributable'] -ne $attributable) { throw 'Observer terminal/attribution mismatch.' }
        $observers[$observer['Path']]=$observer
    }
    if ($observers.Count -ne 3) { throw 'Expected exactly three readiness observer paths.' }
    $generations=[Collections.Generic.HashSet[uint64]]::new()
    foreach ($upload in $uploads) {
        $observer=$observers[$upload.Path]
        foreach ($name in 'RendererEpoch','Generation','Frequency','ReleaseRequested','ObservedReady') {
            if ($observer[$name] -ne $upload.$name) { throw "Observer does not match original evidence: $name" }
        }
        if (!$generations.Add($observer['Generation'])) { throw 'Duplicate observer generation.' }
        if ($observer['Path'] -ceq 'FirstEdit' -and $observer['RendererEpoch'] -ne $observers['Movement']['RendererEpoch'] -or
            $observer['Path'] -ceq 'Recovery' -and $observer['RendererEpoch'] -le $observers['Movement']['RendererEpoch']) { throw 'Observer recovery epoch mismatch.' }
        # NativeReadyWritten is recorded under the same volume gate that the
        # readiness predicate acquires. PollTrue is recorded after that predicate
        # returns, so a successful poll cannot precede the native-ready stamp.
        foreach ($event in $observer['Rows']) {
            if ($event['Phase'] -ceq 'PollTrue' -and $event['Qpc'] -lt $upload.NativeReadyWritten) {
                throw 'Successful readiness poll precedes native readiness.'
            }
        }
        $frequency=[decimal]$observer['Frequency']; $last=[decimal]$observer['ReleaseRequested']; $label='ReleaseToFirstPoll'
        $segments=[Collections.Generic.List[object]]::new(); $within=$false; $delays=0
        $readinessWaits=0; $notificationWakes=0; $tickWakes=0; $withinReadiness=$false
        $events=$observer['Rows']
        for ($i=0; $i -lt $events.Length; $i++) {
            $event=$events[$i]; $qpc=[decimal]$event['Qpc']
            $segments.Add([pscustomobject]@{Kind=$label;StartQpc=$last;EndQpc=$qpc;Milliseconds=($qpc-$last)*1000/$frequency})
            if ($event['Phase'] -ceq 'DelayRequested' -and $i+1 -lt $events.Length -and $events[$i+1]['Phase'] -ceq 'DelayResumed') {
                $delays++; $within=$within -or ($upload.NativeReadyWritten -ge $event['Qpc'] -and $upload.NativeReadyWritten -le $events[$i+1]['Qpc'])
            }
            if ($event['Phase'] -ceq 'ReadinessWaitRequested' -and $i+1 -lt $events.Length -and
                $events[$i+1]['Phase'] -cin @('ReadinessNotificationResumed','ReadinessTickResumed')) {
                $readinessWaits++
                if($events[$i+1]['Phase'] -ceq 'ReadinessNotificationResumed'){$notificationWakes++}else{$tickWakes++}
                $withinReadiness=$withinReadiness -or ($upload.NativeReadyWritten -ge $event['Qpc'] -and $upload.NativeReadyWritten -le $events[$i+1]['Qpc'])
            }
            $last=$qpc
            $label=switch -CaseSensitive ($event['Phase']) {
                'PollEntered' {'Predicate'} 'PollFalse' {'AfterFalse'} 'DelayRequested' {'DelayRequestedToResumed'}
                'DelayResumed' {'ResumeToPoll'} 'PollTrue' {'TrueToObservedReady'}
                'ReadinessWaitRequested' {'ReadinessWaitToResumed'}
                'ReadinessNotificationResumed' {'NotificationResumeToPoll'}
                'ReadinessTickResumed' {'HealthTickResumeToPoll'}
                default {'Other'}
            }
        }
        $segments.Add([pscustomobject]@{Kind=$label;StartQpc=$last;EndQpc=$observer['ObservedReady'];Milliseconds=([decimal]$observer['ObservedReady']-$last)*1000/$frequency})
        [pscustomobject]@{
            Path=$upload.Path; RendererEpoch=$upload.RendererEpoch; Generation=$upload.Generation; Frequency=$upload.Frequency
            ReleaseRequested=$upload.ReleaseRequested; ObservedReady=$upload.ObservedReady; NativeReadyWritten=$upload.NativeReadyWritten
            OriginalTotalMs=$upload.OriginalTotalMs; Above50ms=$upload.Above50ms; PollCount=$observer['PollCount']; DelayCount=$delays
            NativeReadyToObservedMs=([decimal]$upload.ObservedReady-[decimal]$upload.NativeReadyWritten)*1000/$frequency
            NativeReadyWithinDelay=$within; Instrumented=$true; ProducerAttributable=$observer['Attributable']; IndependentlyAttributable=$true
            ReadinessWaitCount=$readinessWaits; NotificationWakeCount=$notificationWakes; HealthTickWakeCount=$tickWakes
            NativeReadyWithinReadinessWait=$withinReadiness
            Scope=if($readinessWaits){'READINESS_NOTIFICATION_DIAGNOSTIC_ONLY'}else{'READINESS_POLL_DIAGNOSTIC_ONLY'}
            Qualification='BLOCKED'; HistoricalFailuresResolved=$false
            RowsJson=ConvertTo-Json -InputObject $events -Depth 6 -Compress
            SegmentsJson=ConvertTo-Json -InputObject $segments.ToArray() -Depth 6 -Compress
        }
    }
}

function Import-R09ObserverUploadReader([string]$Directory) {
    $path=Join-Path $Directory 'Read-R09UploadLatency.ps1'
    Assert-R09ObserverLocalPath $path
    $stream=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if ($stream.Length -gt 1048576) { throw 'Upload decoder source exceeds limit.' }
        $bytes=[byte[]]::new([int]$stream.Length); $stream.ReadExactly($bytes,0,$bytes.Length)
    } finally { $stream.Dispose() }
    $tokens=$null; $errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseInput([Text.UTF8Encoding]::new($false,$true).GetString($bytes),[ref]$tokens,[ref]$errors)
    if ($errors.Count) { throw 'Invalid upload decoder source.' }
    $definitions=@($ast.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.FunctionDefinitionAst] })
    if (($definitions.Name | Sort-Object) -join ',' -cne 'Assert-R09TraceFields,Assert-R09TraceLong,Convert-R09TraceObject,Read-R09UploadLatency') { throw 'Unexpected upload decoder definitions.' }
    foreach ($definition in $definitions) {
        . ([scriptblock]::Create($definition.Extent.Text.Replace('function '+$definition.Name,'function script:'+$definition.Name)))
    }
}

$log=Read-R09ObserverLog $LogPath
Import-R09ObserverUploadReader $PSScriptRoot
$rows=@(Read-R09ReadinessObserver $log.Lines)
Assert-R09ObserverLocalPath $OutputPath
$stream=[IO.File]::Open([IO.Path]::GetFullPath($OutputPath),[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
try {
    $writer=[IO.StreamWriter]::new($stream,[Text.UTF8Encoding]::new($false))
    try { foreach ($line in @($rows | ConvertTo-Csv -NoTypeInformation)) { $writer.WriteLine($line) } } finally { $writer.Dispose() }
} finally { $stream.Dispose() }
