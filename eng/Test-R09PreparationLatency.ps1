$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Read-R09PreparationLatency.ps1'), [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors -join "`n") }
foreach ($definition in $ast.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.FunctionDefinitionAst] }) {
    . ([scriptblock]::Create($definition.Extent.Text))
}
Import-R09OriginalReader $PSScriptRoot
function New-Original([string]$Path) {
    $end = switch ($Path) { 'Movement' { 11346177 }; 'FirstEdit' { 10724709 }; 'Recovery' { 10120000 } }
    $before = [ordered]@{ Qpc=9999999; TotalGcPauseTimeSpanTicks=0; Gen0Collections=0; Gen1Collections=0; Gen2Collections=0
        ApproximateAllocatedBytes=1000; ThreadPoolThreads=2; ThreadPoolPending=0; ThreadPoolCompleted=10 }
    $after = [ordered]@{}; foreach ($key in $before.Keys) { $after[$key]=$before[$key] }; $after.Qpc=$end+1
    return [ordered]@{ Path=$Path; RendererEpoch=42; Generation=7; Frequency=10000000
        ReleaseRequested=10000000; ReleaseSignalReturned=10000010; OwnerResumed=10000020; PreparationStarted=10000030
        Prepared=10070000; ConfirmationRequested=10080000; ConfirmationEntered=10090000; NativeReadyWritten=10100000
        Completed=10100001; ServiceComplete=$true; ObservedReady=$end; Before=$before; After=$after }
}
function New-Preparation([string]$Path) {
    return [ordered]@{ Path=$Path; RendererEpoch=42; Generation=7; Frequency=10000000
        PreparationStarted=10000030; LayoutCompleted=10000100; AllocationQueryStarted=10000110; AllocationQueryCompleted=10000200
        ResourceCreationStarted=10000210; ResourceCreationCompleted=10020000; MappingStarted=10020010; MappingCompleted=10025000
        PackingCompleted=10060000; UnmappingCompleted=10065000; Empty=$false; Complete=$true; Valid=$true }
}
function New-Lines($Detail = (New-Preparation 'Movement'), $Original = (New-Original 'Movement')) {
    foreach ($path in 'Movement','FirstEdit','Recovery') {
        $o = if ($path -ceq 'Movement') { $Original } else { New-Original $path }
        $d = if ($path -ceq 'Movement') { $Detail } else { New-Preparation $path }
        "WYU R09 IDENTITY $path 7 11 12 42 100 200"
        "WYU R09 $path held-upload-release-to-ready $($o.ReleaseRequested) $($o.ObservedReady) 10000000 0 0"
        'WYU R09 UPLOADTRACE v1 ' + (ConvertTo-Json -InputObject $o -Depth 4 -Compress)
        'WYU R09 PREPARATION v2 ' + (ConvertTo-Json -InputObject $d -Depth 4 -Compress)
    }
}
$script:passed = 0
function Assert-Rejected([scriptblock]$Action, [string]$Case) {
    $rejected=$false
    try { & $Action | Out-Null } catch { $rejected=$true }
    if (!$rejected) { throw "Accepted invalid detail: $Case" }
    $script:passed++
}
function Assert-MutationRejected([scriptblock]$Mutation, [string]$Case) {
    $detail=New-Preparation 'Movement'; & $Mutation $detail
    Assert-Rejected { Read-R09PreparationLatency (New-Lines $detail) } $Case
}
$rows = @(Read-R09PreparationLatency (New-Lines))
if ($rows.Count -ne 3 -or [math]::Abs($rows[0].OriginalTotalMs - 134.6177) -gt .0000001 -or
    [math]::Abs($rows[1].OriginalTotalMs - 72.4709) -gt .0000001 -or !$rows[0].Above50ms -or !$rows[1].Above50ms -or
    $rows[2].Above50ms -or $rows[0].NativePreparationTicks -ne 69970) { throw 'Original failures or ticks changed.' }
$script:passed++
$stamps=@('PreparationStarted','LayoutCompleted','AllocationQueryStarted','AllocationQueryCompleted','ResourceCreationStarted',
    'ResourceCreationCompleted','MappingStarted','MappingCompleted','PackingCompleted','UnmappingCompleted')
$segments=@('Layout','AllocationQueryDispatch','AllocationQuery','ResourceCreationDispatch','ResourceCreation',
    'MappingDispatch','Mapping','Packing','Unmapping')
# Delaying one stage moves its ending and every following boundary, preserving all other durations.
for ($stage=0; $stage -lt $segments.Count; $stage++) {
    $detail=New-Preparation 'Movement'; $original=New-Original 'Movement'
    for ($i=$stage+1; $i -lt $stamps.Count; $i++) { $detail[$stamps[$i]] += 5000 }
    foreach ($name in 'Prepared','ConfirmationRequested','ConfirmationEntered','NativeReadyWritten','Completed') { $original[$name] += 5000 }
    $changed=@(Read-R09PreparationLatency (New-Lines $detail $original))[0]
    for ($i=0; $i -lt $segments.Count; $i++) {
        $name=$segments[$i]+'Ticks'; $expected=$rows[0].$name + $(if ($i -eq $stage) { 5000 } else { 0 })
        if ($changed.$name -ne $expected) { throw "Delay misattributed: $($segments[$stage]) / $name" }
    }
    if ($changed.NativePreparationTicks -ne 74970 -or $changed.OriginalTotalMs -ne $rows[0].OriginalTotalMs) { throw 'Changed original endpoint.' }
    $script:passed++
}
$detail=New-Preparation 'Movement'; $detail.Empty=$true
foreach ($name in $stamps[2..9]) { $detail[$name]=0 }
$empty=@(Read-R09PreparationLatency (New-Lines $detail))[0]
if (!$empty.Empty -or $empty.PSObject.Properties.Name -contains 'MappingTicks' -or
    $empty.LayoutTicks+$empty.PreparedMetadataTicks -ne $empty.NativePreparationTicks) { throw 'Empty native work invented.' }
$script:passed++
foreach ($field in 'RendererEpoch','Generation','Frequency','PreparationStarted') {
    $name=$field
    Assert-MutationRejected { param($d) $d[$name]++ } "foreign $field"
}
foreach ($field in 'Complete','Valid') {
    $name=$field
    Assert-MutationRejected { param($d) $d[$name]=$false } "invalid $field"
}
foreach ($field in $stamps[1..9]) {
    $name=$field
    Assert-MutationRejected { param($d) $d[$name]=9999999 } "out of order $field"
}
Assert-MutationRejected { param($d) $d.Empty=$true } 'nonempty native stamps in empty path'
Assert-MutationRejected { param($d) $d.Path='Foreign' } 'foreign path'
Assert-MutationRejected { param($d) $d.Complete=1 } 'nonbool disposition'
Assert-MutationRejected { param($d) $d.MappingStarted='10020010' } 'string stamp'
Assert-MutationRejected { param($d) $d.MappingStarted=10020010.5 } 'fractional stamp'
Assert-MutationRejected { param($d) $d.MappingStarted=[uint64]::MaxValue } 'overflow stamp'
Assert-MutationRejected { param($d) $d.Remove('MappingStarted') } 'missing stage'
Assert-MutationRejected { param($d) $d.Add('Unknown',1) } 'extra stage'
$lines=@(New-Lines)
Assert-Rejected { Read-R09PreparationLatency ($lines + $lines[3]) } 'duplicate detail'
Assert-Rejected { Read-R09PreparationLatency ($lines | Where-Object { $_ -cnotmatch '^WYU R09 PREPARATION v2.*"Path":"Movement"' }) } 'missing detail'
Assert-Rejected { Read-R09PreparationLatency ($lines -creplace 'PREPARATION v2','PREPARATION v3') } 'unsupported version'
Assert-Rejected { Read-R09PreparationLatency ($lines -creplace '"MappingStarted":10020010','"MappingStarted":1.002001e7') } 'exponential stamp'
Assert-Rejected { Read-R09PreparationLatency ($lines -creplace '"Empty":false','"Empty":false,"Empty":false') } 'duplicate JSON field'
Assert-Rejected { Read-R09PreparationLatency ($lines + ('x' * 131073)) } 'line bound'
# The unchanged v1 reader can still inspect the same original evidence independently.
$legacy=@(Read-R09UploadLatency $lines)
if ($legacy[0].OriginalTotalMs -ne $rows[0].OriginalTotalMs -or $legacy[1].Above50ms -ne $rows[1].Above50ms) { throw 'V1 preservation failed.' }
$script:passed++
Write-Host "Detailed R09 preparation decoder: $script:passed deterministic cases passed."
