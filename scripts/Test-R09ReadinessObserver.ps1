$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
# Portable/offline controls only. Retained raw evidence stays immutable and unqualified.
$tokens=$null; $errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Read-R09ReadinessObserver.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw ($errors -join "`n")}
foreach($definition in $ast.EndBlock.Statements | Where-Object {$_ -is [Management.Automation.Language.FunctionDefinitionAst]}){
    . ([scriptblock]::Create($definition.Extent.Text))
}
Import-R09ObserverUploadReader $PSScriptRoot
$fixture=Join-Path $PSScriptRoot 'fixtures/r09-readiness-observer-retry.stdout'
$log=Read-R09ObserverLog $fixture
if($log.RawSha256 -cne 'E8A8F09F0CBB20CBBB9F3A392C614D470E801813C69CD971A71FE4FDB0D5EB81'){throw 'Original observer fixture changed.'}
$lines=$log.Lines
$rows=@(Read-R09ReadinessObserver $lines)
if($rows.Count -ne 3 -or @($rows | Where-Object {!$_.IndependentlyAttributable -or !$_.NativeReadyWithinDelay}).Count -or
    $rows[0].OriginalTotalMs -ne [decimal]7.9669 -or $rows[1].OriginalTotalMs -ne [decimal]9.1347 -or $rows[2].OriginalTotalMs -ne [decimal]7.9805){throw 'Retained observer boundaries changed.'}
$script:passed=1
function Reject-Readiness([scriptblock]$Action,[string]$Case){
    $rejected=$false; try{& $Action | Out-Null}catch{$rejected=$true}
    if(!$rejected){throw "Readiness decoder accepted $Case"}; $script:passed++
}
$observerLines=@($lines | Where-Object {$_.StartsWith('WYU R09 OBSERVER',[StringComparison]::Ordinal)})
$first=$observerLines[0]
$movementNativeReady=[long]$rows[0].NativeReadyWritten
function Change-Observer([scriptblock]$Change){
    $value=$first.Substring('WYU R09 OBSERVER v1 '.Length) | ConvertFrom-Json -AsHashtable -DateKind String
    & $Change $value
    $replacement='WYU R09 OBSERVER v1 '+(ConvertTo-Json -InputObject $value -Depth 10 -Compress)
    return ,@($lines | ForEach-Object {if($_ -ceq $first){$replacement}else{$_}})
}
$immediate=Change-Observer {param($v)
    $v.PollCount=1
    $time=$movementNativeReady
    $v.Rows=@(@{Phase='PollEntered';Qpc=$time;ManagedThreadId=1;OsThreadId=2;Poll=1;TimeoutCheck=$false},
        @{Phase='PollTrue';Qpc=$time;ManagedThreadId=1;OsThreadId=2;Poll=1;TimeoutCheck=$false})
}
$decoded=@(Read-R09ReadinessObserver $immediate)
if($decoded[0].DelayCount -ne 0 -or $decoded[0].NativeReadyWithinDelay){throw 'Immediate ready invented a delay.'};$script:passed++
$notification=Change-Observer {param($v)
    foreach($event in $v.Rows){
        if($event.Phase -ceq 'DelayRequested'){$event.Phase='ReadinessWaitRequested'}
        elseif($event.Phase -ceq 'DelayResumed'){$event.Phase='ReadinessNotificationResumed'}
    }
}
$notificationRows=@(Read-R09ReadinessObserver $notification)
if($notificationRows[0].DelayCount -ne 0 -or $notificationRows[0].NativeReadyWithinDelay -or
    $notificationRows[0].NotificationWakeCount -lt 1 -or $notificationRows[0].HealthTickWakeCount -ne 0 -or
    !$notificationRows[0].NativeReadyWithinReadinessWait -or $notificationRows[0].Scope -cne 'READINESS_NOTIFICATION_DIAGNOSTIC_ONLY'){
    throw 'Notification wake was relabelled as a timer or lost its native interval.'
};$script:passed++
$tick=Change-Observer {param($v)
    foreach($event in $v.Rows){
        if($event.Phase -ceq 'DelayRequested'){$event.Phase='ReadinessWaitRequested'}
        elseif($event.Phase -ceq 'DelayResumed'){$event.Phase='ReadinessTickResumed'}
    }
}
$tickRows=@(Read-R09ReadinessObserver $tick)
if($tickRows[0].DelayCount -ne 0 -or $tickRows[0].NotificationWakeCount -ne 0 -or $tickRows[0].HealthTickWakeCount -lt 1){
    throw 'Health fallback was relabelled as a readiness notification.'
};$script:passed++
Reject-Readiness {Read-R09ReadinessObserver (Change-Observer {param($v)
    foreach($event in $v.Rows){if($event.Phase -ceq 'DelayResumed'){$event.Phase='ReadinessNotificationResumed'}}
})} 'notification resumed without notification request'
Reject-Readiness {Read-R09ReadinessObserver (Change-Observer {param($v)
    foreach($event in $v.Rows){if($event.Phase -ceq 'DelayRequested'){$event.Phase='ReadinessWaitRequested'}}
})} 'timer resumed after notification request'
Reject-Readiness {Read-R09ReadinessObserver (Change-Observer {param($v)
    $v.Rows[2].Phase='ReadinessWaitRequested'; $v.Rows[3].Phase='ReadinessNotificationResumed'
    $v.Rows[4].Phase='PollTrue'
})} 'notification wake without fresh predicate entry'
$equal=Change-Observer {param($v) foreach($r in $v.Rows){$r.Qpc=$movementNativeReady}}
Read-R09ReadinessObserver $equal | Out-Null; $script:passed++
$beforeNativeReady=Change-Observer {param($v)
    $v.PollCount=1
    $time=$movementNativeReady-1
    $v.Rows=@(@{Phase='PollEntered';Qpc=$time;ManagedThreadId=1;OsThreadId=2;Poll=1;TimeoutCheck=$false},
        @{Phase='PollTrue';Qpc=$time;ManagedThreadId=1;OsThreadId=2;Poll=1;TimeoutCheck=$false})
}
Reject-Readiness {Read-R09ReadinessObserver $beforeNativeReady} 'successful poll one QPC tick before native readiness'
$migrated=Change-Observer {param($v) for($i=3;$i -lt $v.Rows.Count;$i++){$v.Rows[$i].ManagedThreadId=99;$v.Rows[$i].OsThreadId=199}}
Read-R09ReadinessObserver $migrated | Out-Null; $script:passed++
$changes=@(
    {param($v)$v.Remove('Rows')}, {param($v)$v.Future=$true}, {param($v)$v.Path='Future'},
    {param($v)$v.Generation=0}, {param($v)$v.RendererEpoch=0}, {param($v)$v.Frequency=$true},
    {param($v)$v.PollCount=128}, {param($v)$v.Overflow=$true}, {param($v)$v.CaptureFailed=$true},
    {param($v)$v.Attributable=$false}, {param($v)$v.Instrumented=$false}, {param($v)$v.Rows=@()},
    {param($v)$v.Rows=$v.Rows+@($v.Rows[-1])}, {param($v)$v.Rows=@(0..256 | ForEach-Object {$v.Rows[0]})},
    {param($v)$v.Rows[0].Qpc=$v.ReleaseRequested-1}, {param($v)$v.Rows[-1].Qpc=$v.ObservedReady+1},
    {param($v)$v.Rows[1].ManagedThreadId=999}, {param($v)$v.Rows[1].OsThreadId=999},
    {param($v)$v.Rows[1].Poll=2}, {param($v)$v.Rows[1].TimeoutCheck=$true},
    {param($v)$v.Rows[1].Phase='pollFalse'}, {param($v)$v.Rows[1].Phase=1},
    {param($v)$v.Rows[1].OsThreadId=[long]4294967296}, {param($v)$v.Rows[1].ManagedThreadId=0},
    {param($v)$v.Rows[1].Poll=$true}, {param($v)$v.Rows[1].TimeoutCheck='false'},
    {param($v)$v.Rows[1].Qpc='123'}, {param($v)$v.Rows[1].Future=0},
    {param($v)$v.Rows[1].Remove('Poll')}, {param($v)$v.Rows[-1].Phase='Faulted'}
)
foreach($change in $changes){$mutated=Change-Observer $change;Reject-Readiness {Read-R09ReadinessObserver $mutated} 'observer object/state/type mutation'}
Reject-Readiness {Read-R09ReadinessObserver @($lines | Where-Object {$_ -cne $first})} 'missing path'
Reject-Readiness {Read-R09ReadinessObserver ($lines+$first)} 'duplicate path'
Reject-Readiness {Read-R09ReadinessObserver ($lines -creplace 'OBSERVER v1','OBSERVER v2')} 'future version'
Reject-Readiness {Read-R09ReadinessObserver ($lines+$first.Substring(0,$first.Length-1))} 'truncated record'
$duplicate=$first.Replace('"Instrumented":true','"Instrumented":true,"Instrumented":true')
Reject-Readiness {Read-R09ReadinessObserver @($lines | ForEach-Object {if($_ -ceq $first){$duplicate}else{$_}})} 'duplicate JSON field'
$decimal=$first -creplace '"PollCount":2','"PollCount":2.0'
Reject-Readiness {Read-R09ReadinessObserver @($lines | ForEach-Object {if($_ -ceq $first){$decimal}else{$_}})} 'decimal integer token'
foreach($name in 'Generation','RendererEpoch','Frequency','ReleaseRequested','ObservedReady'){
    $change=[scriptblock]::Create('param($v) $v.'+$name+'=$v.'+$name+'+1')
    $mutated=Change-Observer $change
    Reject-Readiness {Read-R09ReadinessObserver $mutated} "original $name mismatch"
}
$proofRoot=Join-Path ([IO.Path]::GetTempPath()) ('wyu-r09-observer-proof-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($proofRoot) | Out-Null
$bytes=[IO.File]::ReadAllBytes($fixture)
foreach($separator in [char]0,[char]11,[char]12,[char]28,[char]29,[char]30,[char]0x85,[char]0x2028,[char]0x2029,[char]13){
    $path=Join-Path $proofRoot ('separator-'+[int]$separator+'.stdout')
    [IO.File]::WriteAllBytes($path,($bytes+[Text.Encoding]::UTF8.GetBytes('prefix'+$separator+$first+"`n")))
    Reject-Readiness {Read-R09ObserverLog $path} 'nonphysical embedded observer separator'
}
$path=Join-Path $proofRoot 'invalid-utf8.stdout';[IO.File]::WriteAllBytes($path,($bytes+[byte[]]@(255,10)))
Reject-Readiness {Read-R09ObserverLog $path} 'malformed UTF8'
Reject-Readiness {Read-R09ObserverLog 'relative.stdout'} 'relative log path'
Reject-Readiness {Assert-R09ObserverLocalPath '\\server\share\future.stdout'} 'UNC path'
$crlf=Join-Path $proofRoot 'normalized-crlf.stdout'
[IO.File]::WriteAllText($crlf,($lines -join "`r`n")+"`r`n",[Text.UTF8Encoding]::new($false))
Read-R09ReadinessObserver (Read-R09ObserverLog $crlf).Lines | Out-Null; $script:passed++
Write-Host "R09 readiness observer decoder: $script:passed cases passed; synthetic/offline only, no runtime qualification. Evidence: $proofRoot"
# Additional transport/token and CLI-output controls; all remain offline.
foreach($token in '2e0','true','"2"','18446744073709551616','-1'){
    $bad=$first -creplace '"PollCount":2',('"PollCount":'+$token)
    Reject-Readiness {Read-R09ReadinessObserver @($lines | ForEach-Object {if($_ -ceq $first){$bad}else{$_}})} "strict integer $token"
}
$duplicateRow=$first -creplace '"Phase":"PollEntered"','"Phase":"PollEntered","Phase":"PollEntered"'
Reject-Readiness {Read-R09ReadinessObserver @($lines | ForEach-Object {if($_ -ceq $first){$duplicateRow}else{$_}})} 'duplicate nested JSON field'
$oversized=Join-Path $proofRoot 'oversized.stdout'
$sizeStream=[IO.File]::Open($oversized,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
try{$sizeStream.SetLength(67108865)}finally{$sizeStream.Dispose()}
Reject-Readiness {Read-R09ObserverLog $oversized} '64 MiB bound'
$longLine=Join-Path $proofRoot 'long-line.stdout'
[IO.File]::WriteAllText($longLine,('x'*131073),[Text.UTF8Encoding]::new($false))
Reject-Readiness {Read-R09ObserverLog $longLine} 'physical line length bound'
$manyLines=Join-Path $proofRoot 'many-lines.stdout'
[IO.File]::WriteAllText($manyLines,('x'+"`n")*200001,[Text.UTF8Encoding]::new($false))
Reject-Readiness {Read-R09ObserverLog $manyLines} 'physical line count bound'
$existing=Join-Path $proofRoot 'existing.csv'
[IO.File]::WriteAllText($existing,'preserve me',[Text.UTF8Encoding]::new($false))
Reject-Readiness {& (Join-Path $PSScriptRoot 'Read-R09ReadinessObserver.ps1') -LogPath $fixture -OutputPath $existing} 'existing CLI output'
if([IO.File]::ReadAllText($existing) -cne 'preserve me'){throw 'Existing output was replaced.'}
Write-Host "R09 readiness observer additional controls: total $script:passed; offline controls; no app or qualification."
$link=Join-Path $proofRoot 'linked-scripts'
# Directory junctions require no developer-mode symlink permission on Windows.
New-Item -ItemType Junction -Path $link -Target $PSScriptRoot | Out-Null
try{
    Reject-Readiness {Read-R09ObserverLog (Join-Path $link 'fixtures/r09-readiness-observer-retry.stdout')} 'reparse log ancestor'
    Reject-Readiness {Assert-R09ObserverLocalPath (Join-Path $link 'future.csv')} 'reparse output ancestor'
}finally{[IO.Directory]::Delete($link)}
Write-Host "R09 readiness observer controls complete: $script:passed; no app or qualification."
