$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# Load only function ASTs, never the decoder CLI or a client/measurement runner.
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Read-R09UploadLatency.ps1'), [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors -join "`n") }
foreach ($definition in $ast.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.FunctionDefinitionAst] }) {
    . ([scriptblock]::Create($definition.Extent.Text))
}
function New-UploadTrace([string]$Path) {
    $before = [ordered]@{ Qpc=999; TotalGcPauseTimeSpanTicks=100; Gen0Collections=2; Gen1Collections=1; Gen2Collections=0
        ApproximateAllocatedBytes=1000; ThreadPoolThreads=2; ThreadPoolPending=1; ThreadPoolCompleted=10 }
    $after = [ordered]@{ Qpc=2347; TotalGcPauseTimeSpanTicks=400; Gen0Collections=3; Gen1Collections=1; Gen2Collections=0
        ApproximateAllocatedBytes=2000; ThreadPoolThreads=1; ThreadPoolPending=0; ThreadPoolCompleted=11 }
    return [ordered]@{ Path=$Path; RendererEpoch=42; Generation=7; Frequency=10000
        ReleaseRequested=1000; ReleaseSignalReturned=1002; OwnerResumed=1001; PreparationStarted=1003
        Prepared=1070; ConfirmationRequested=1080; ConfirmationEntered=1090; NativeReadyWritten=1100
        Completed=2400; ServiceComplete=$true; ObservedReady=2346; Before=$before; After=$after }
}
function New-UploadLines($Trace = (New-UploadTrace 'Movement')) {
    foreach ($path in 'Movement','FirstEdit','Recovery') {
        $t = if ($path -ceq 'Movement') { $Trace } else { New-UploadTrace $path }
        "WYU R09 IDENTITY $path 7 11 12 42 100 200"
        "WYU R09 $path held-upload-release-to-ready 1000 2346 10000 0 0"
        'WYU R09 UPLOADTRACE v1 ' + (ConvertTo-Json -InputObject $t -Depth 4 -Compress)
    }
}
$script:passed = 0
function Assert-UploadRejected([scriptblock]$Action, [string]$Case) {
    $rejected = $false
    try { & $Action | Out-Null } catch { $rejected = $true }
    if (!$rejected) { throw "Accepted invalid upload trace: $Case" }
    $script:passed++
}
function Assert-UploadMutationRejected([scriptblock]$Mutation, [string]$Case) {
    $trace = New-UploadTrace 'Movement'
    & $Mutation $trace
    Assert-UploadRejected { Read-R09UploadLatency (New-UploadLines $trace) } $Case
}
$rows = @(Read-R09UploadLatency (New-UploadLines))
if ($rows.Count -ne 3 -or [math]::Abs($rows[0].OriginalTotalMs - 134.6) -gt 0.00001 -or !$rows[0].Above50ms -or
    [math]::Abs($rows[0].ObservationLagMs - 124.6) -gt 0.00001 -or $rows[0].ConfirmMs -ne 1 -or
    $rows[0].OwnerWakeMs -ne 0.1 -or $rows[0].SignalReturnMs -ne 0.2) { throw 'Original 134ms failure or segment semantics changed.' }
# Native ready is at +10ms, with process GC activity; neither GC nor the later
# completion may replace the original +134.6ms observed-ready acceptance interval.
if ($rows[0].AfterTotalGcPauseTimeSpanTicks -ne 400 -or $rows[0].Completed -ne 2400 -or
    $rows[0].PSObject.Properties.Name -contains 'GcAttributedMs') { throw 'Process counter attribution changed.' }
$script:passed++
$trace = New-UploadTrace 'Movement'; $trace.ServiceComplete=$false; $trace.Completed=0
$pending = @(Read-R09UploadLatency (New-UploadLines $trace))
if ($pending[0].ServiceComplete -or !$pending[0].Above50ms) { throw 'Postlock race changed ready timing.' }
$script:passed++
foreach ($field in 'OwnerResumed','PreparationStarted','Prepared','ConfirmationRequested','ConfirmationEntered','NativeReadyWritten') {
    $badField = $field
    Assert-UploadMutationRejected { param($t) $t[$badField]=999 } "out of order $field"
}
Assert-UploadMutationRejected { param($t) $t.ReleaseSignalReturned=2347 } 'signal return outside bracket'
Assert-UploadMutationRejected { param($t) $t.ReleaseSignalReturned=999 } 'signal before release'
Assert-UploadMutationRejected { param($t) $t.Before.Qpc=1001 } 'before bracket'
Assert-UploadMutationRejected { param($t) $t.After.Qpc=2345 } 'after bracket'
Assert-UploadMutationRejected { param($t) $t.Completed=1099 } 'completion before native ready'
Assert-UploadMutationRejected { param($t) $t.NativeReadyWritten=2347 } 'native ready after observed ready'
Assert-UploadMutationRejected { param($t) $t.ServiceComplete=$false } 'incomplete nonzero completion'
Assert-UploadMutationRejected { param($t) $t.ServiceComplete=1 } 'nonbool completion'
Assert-UploadMutationRejected { param($t) $t.RendererEpoch=43 } 'foreign epoch'
Assert-UploadMutationRejected { param($t) $t.Generation=8 } 'foreign generation'
Assert-UploadMutationRejected { param($t) $t.Frequency=10001 } 'foreign clock'
Assert-UploadMutationRejected { param($t) $t.ObservedReady=2345 } 'echo replaces original total'
Assert-UploadMutationRejected { param($t) $t.Path='Foreign' } 'foreign path'
Assert-UploadMutationRejected { param($t) $t.Prepared='1070' } 'string stamp'
Assert-UploadMutationRejected { param($t) $t.Prepared=1070.5 } 'fractional stamp'
Assert-UploadMutationRejected { param($t) $t.Before.Gen0Collections=-1 } 'negative counter'
Assert-UploadMutationRejected { param($t) $t.Before.Gen0Collections=2147483648L } 'GC counter overflow'
Assert-UploadMutationRejected { param($t) $t.Before.Qpc=[uint64]::MaxValue } 'QPC overflow'
foreach ($field in 'TotalGcPauseTimeSpanTicks','Gen0Collections','Gen1Collections','Gen2Collections','ApproximateAllocatedBytes','ThreadPoolCompleted') {
    $badField = $field
    Assert-UploadMutationRejected { param($t) $t.After[$badField]=0; $t.Before[$badField]=1 } "cumulative regression $field"
}
Assert-UploadMutationRejected { param($t) $t.Remove('Before') } 'missing counters'
Assert-UploadMutationRejected { param($t) $t.Add('Extra',1) } 'extra field'
$lines = @(New-UploadLines)
Assert-UploadRejected { Read-R09UploadLatency ($lines + $lines[2]) } 'duplicate trace'
Assert-UploadRejected { Read-R09UploadLatency ($lines + $lines[0]) } 'duplicate identity'
Assert-UploadRejected { Read-R09UploadLatency ($lines + $lines[1]) } 'duplicate original'
Assert-UploadRejected { Read-R09UploadLatency $lines[0..7] } 'missing path'
Assert-UploadRejected { Read-R09UploadLatency ($lines -creplace 'UPLOADTRACE v1','UPLOADTRACE v2') } 'unsupported version'
Assert-UploadRejected { Read-R09UploadLatency ($lines -creplace '"Path":"Movement"','"Path":"Movement","Path":"Movement"') } 'duplicate JSON field'
Assert-UploadRejected { Read-R09UploadLatency ($lines -creplace '"Prepared":1070','"Prepared":1.070e3') } 'exponential number'
Assert-UploadRejected { Read-R09UploadLatency ($lines + 'WYU R09 IDENTITY Foreign 7 11 12 42 100 200') } 'foreign original identity'
Write-Host "R09 upload latency decoder: $script:passed deterministic cases passed."
