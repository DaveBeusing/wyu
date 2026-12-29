$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Execute the actual parser and child-environment helper without invoking the
# measurement entry point, loading the native engine, or starting the client.
$tokens = $null
$errors = $null
$script = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Measure-WyuR09.ps1'), [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors -join "`n") }
# Load definitions only: never evaluate the runner's measurement entry point.
foreach ($definition in $script.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.FunctionDefinitionAst]
}) {
    . ([scriptblock]::Create($definition.Extent.Text))
}
# Reuse the runner's exact protocol constants rather than mirroring their values.
foreach ($name in 'r09GpuOwners','r09OptionalGpuOwners','r09RendererPhases','r09RecoveryPhases') {
    $assignment = @($script.EndBlock.Statements | Where-Object {
        $_ -is [Management.Automation.Language.AssignmentStatementAst] -and
        $_.Left.Extent.Text -ceq ('$' + $name)
    })
    if ($assignment.Count -ne 1) { throw "Missing actual protocol constant $name." }
    . ([scriptblock]::Create($assignment[0].Extent.Text))
}
$script:passed = 0
function Assert-Rejected([scriptblock]$Action, [string]$Case) {
    $rejected = $false
    try { & $Action | Out-Null } catch { $rejected = $true }
    if (!$rejected) { throw "Protocol accepted negative case: $Case" }
    $script:passed++
}
function New-Inventory {
    $groups = @{}
    foreach ($path in @('Movement','FirstEdit','Recovery')) {
        foreach ($role in @('publishing','private')) {
            $groups["$path/$role"] = @{
                fresh=[pscustomobject]@{ Reused=$false }
                reused=[pscustomobject]@{ Reused=$true }
            }
        }
    }
    return $groups
}
function New-ClassificationLines([string]$Mode) {
    $lines = [Collections.Generic.List[string]]::new()
    $lines.Add("WYU R09 DENSITYMODE v1 $Mode")
    $counts = if ($Mode -ceq 'FullSignScan') { '0 1 1 1' } else { '1 0 1 1' }
    foreach ($path in @('Movement','FirstEdit','Recovery')) {
        foreach ($role in @('publishing','private')) {
            $lines.Add("WYU R09 CLASSIFICATION v1 $path $role $counts")
        }
    }
    return $lines.ToArray()
}
$session = '5d3c776c-eb28-49ed-8db0-96fa61680351'
function New-RetentionLine([string]$Phase, [string]$Session=$session) {
    $active = $Phase -ceq 'ActiveSessionHandoff'
    $objects = if ($active) { @(
        @{ Identity=1; Kind=0; Roles=5 }, @{ Identity=2; Kind=1; Roles=2 },
        @{ Identity=3; Kind=1; Roles=8 }, @{ Identity=5; Kind=2; Roles=16 }
    ) } else { @() }
    $snapshot = @{
        SessionIdentity=$Session; SessionActive=$active; PreparedVariants=if ($active) { 3 } else { 0 }
        Complete=$true; DirectOnly=$true; ExpectedObjects=$objects; ObservedObjects=$objects
    }
    $receipt = @{
        phase=$Phase; knownSessionIdentity=$Session; valid=$true
        nativeChildCount=if ($active) { 4 } else { 0 }; previewCount=if ($active) { 3 } else { 0 }
        queue=$active; DirectRetention=$snapshot
    }
    return 'WYU R09 RETENTION v1 ' + ($receipt | ConvertTo-Json -Depth 12 -Compress)
}
function Read-Fixture([string[]]$Lines, [string]$Mode='ConservativeProof', [bool]$Twilight=$false,
    [hashtable]$Inventory=(New-Inventory), [string[]]$ExpectedGroups=@(
        'Movement/publishing','Movement/private','FirstEdit/publishing','FirstEdit/private','Recovery/publishing','Recovery/private')) {
    Read-R09ComparisonEvidence $Lines $Mode $Twilight $Inventory 'Normal' 1 $ExpectedGroups
}
foreach ($mode in @('ConservativeProof','FullSignScan')) {
    $lines = @(New-ClassificationLines $mode)
    $read = Read-Fixture $lines $mode
    if (@($read.Classification).Count -ne 6 -or @($read.Retention).Count -ne 0) { throw 'Valid stock classification fixture failed.' }
    $script:passed++
    $twilight = $lines + @((New-RetentionLine 'ActiveSessionHandoff'), (New-RetentionLine 'ActiveSessionHandoff'), (New-RetentionLine 'SessionEnded'))
    $read = Read-Fixture $twilight $mode $true
    if (@($read.Retention).Count -ne 3 -or $read.Retention[2].Phase -cne 'SessionEnded') { throw 'Valid direct lifecycle fixture failed.' }
    $script:passed++
}
$good = @(New-ClassificationLines 'ConservativeProof')
$receipts = @((New-RetentionLine 'ActiveSessionHandoff'), (New-RetentionLine 'ActiveSessionHandoff'), (New-RetentionLine 'SessionEnded'))
Assert-Rejected { Read-Fixture $good 'unrecognized' } 'unknown requested mode'
Assert-Rejected { Read-Fixture $good[1..6] } 'missing mode receipt'
Assert-Rejected { Read-Fixture ($good + $good[0]) } 'duplicate mode receipt'
Assert-Rejected { Read-Fixture ($good -creplace 'DENSITYMODE v1', 'DENSITYMODE v2') } 'wrong mode version'
Assert-Rejected { Read-Fixture ($good -creplace 'DENSITYMODE v1 ConservativeProof', 'DENSITYMODE v1 FullSignScan') } 'wrong effective arm'
Assert-Rejected { Read-Fixture $good[0..5] } 'missing classification group'
Assert-Rejected { Read-Fixture ($good + $good[1]) } 'duplicate classification group'
Assert-Rejected { Read-Fixture ($good -creplace 'CLASSIFICATION v1', 'CLASSIFICATION v2') } 'wrong classification version'
Assert-Rejected { Read-Fixture ($good -creplace '1 0 1 1$', '1 1 1 1') } 'proof/scan denominator mismatch'
Assert-Rejected { Read-Fixture ($good -creplace '1 0 1 1$', '1 0 2 1') } 'surface-free exceeds generated'
Assert-Rejected { Read-Fixture ($good -creplace '1 0 1 1$', '2147483648 0 1 1') } 'numeric overflow'
Assert-Rejected { Read-Fixture $good 'FullSignScan' } 'proof claim in full-scan arm'
$wrongInventory = New-Inventory
$wrongInventory['Movement/publishing'].fresh.Reused = $true
Assert-Rejected { Read-Fixture $good 'ConservativeProof' $false $wrongInventory } 'actual new-brick denominator mismatch'
Assert-Rejected { Read-Fixture $good 'ConservativeProof' $true } 'missing retention receipts'
Assert-Rejected { Read-Fixture ($good + $receipts) } 'unexpected Direct receipts in stock profile'
Assert-Rejected { Read-Fixture ($good + $receipts[0..1]) 'ConservativeProof' $true } 'missing terminal receipt'
Assert-Rejected { Read-Fixture ($good + $receipts + $receipts[2]) 'ConservativeProof' $true } 'duplicate terminal receipt'
Assert-Rejected { Read-Fixture ($good + $receipts[2] + $receipts[0..1]) 'ConservativeProof' $true } 'terminal receipt before handoff'
Assert-Rejected { Read-Fixture ($good + ($receipts -creplace 'RETENTION v1', 'RETENTION v2')) 'ConservativeProof' $true } 'wrong retention version'
Assert-Rejected { Read-Fixture ($good + ($receipts -creplace '"valid":true', '"valid":false')) 'ConservativeProof' $true } 'failed native validation'
Assert-Rejected { Read-Fixture ($good + ($receipts -creplace '"Complete":true', '"Complete":false')) 'ConservativeProof' $true } 'incomplete native snapshot'
Assert-Rejected { Read-Fixture ($good + ($receipts -creplace '"DirectOnly":true', '"DirectOnly":false')) 'ConservativeProof' $true } 'wrong rendering profile'
$foreign = @($receipts)
$foreign[1] = New-RetentionLine 'ActiveSessionHandoff' '9fba7232-3d37-449e-8d08-6837bdd02cc5'
Assert-Rejected { Read-Fixture ($good + $foreign) 'ConservativeProof' $true } 'cross-session handoff'
$terminalNotZero = @($receipts)
$terminalNotZero[2] = $terminalNotZero[2] -creplace '"nativeChildCount":0', '"nativeChildCount":1'
Assert-Rejected { Read-Fixture ($good + $terminalNotZero) 'ConservativeProof' $true } 'nonzero terminal native resources'
$stale = @($receipts)
$stale[2] = $stale[2] -creplace '"SessionActive":false', '"SessionActive":true'
Assert-Rejected { Read-Fixture ($good + $stale) 'ConservativeProof' $true } 'stale active snapshot at session end'
$child = [Diagnostics.ProcessStartInfo]::new('unused')
$globalBefore = [Environment]::GetEnvironmentVariable('GROUNDWORK_SKY_SCATTERING_ATLAS', 'Process')
foreach ($name in @('GROUNDWORK_SKY_SCATTERING_ATLAS','GROUNDWORK_SKY_LOOKUP_PROTOTYPE','GROUNDWORK_SKY_FUSE_TERRAIN','GROUNDWORK_SKY_FUTURE_PROFILE','groundwork_sky_scattering_atlas','Groundwork_Sky_Lookup_Prototype')) {
    # Reinsertion preserves each supplied spelling in Windows' case-insensitive dictionary.
    [void]$child.Environment.Remove($name)
    $child.Environment[$name] = '1'
}
$child.Environment['WYU_R09_LATENCY'] = '1'
Clear-R09InheritedSkyProfile $child
if (@($child.Environment.Keys | Where-Object { $_.StartsWith('GROUNDWORK_SKY_', [StringComparison]::OrdinalIgnoreCase) }).Count -ne 0 -or
    $child.Environment['WYU_R09_LATENCY'] -cne '1' -or
    [Environment]::GetEnvironmentVariable('GROUNDWORK_SKY_SCATTERING_ATLAS', 'Process') -cne $globalBefore) {
    throw 'Child Direct-profile sanitization changed global state or retained a profile override.'
}
$script:passed++
# Authentic stdout from the first installed Far-Horizon control attempt: native
# CLI passed, but the original runner failed. This fixture does not relabel that
# historical attempt as passed. This invokes the full
# parser, including its legacy generic-record gate and inventory/resource gates.
$TwilightPressure = $true
$IndependentTextureCopy = $true
$PressureComposition = 'far-horizon'
$RecoveryMode = 'Overlap'
$DensityIntervalMode = 'FullSignScan'
$OrbitMeshes = 'baseline'
$RequireEarlyColdFallback = $false
$RequireRecoveryColdFallback = $false
$RequireRecoveryMeshRebuild = $false
$fixturePath = Join-Path $PSScriptRoot 'fixtures/r09-direct-retention-control.stdout'
if ((Get-FileHash -LiteralPath $fixturePath -Algorithm SHA256).Hash -cne
    'EE0361A4B00810C8CFC177A9D800CB1EE39E0237EB0A20C652B4D44C67057D01') {
    throw 'Authentic installed stdout fixture bytes changed.'
}
$raw = [IO.File]::ReadAllLines($fixturePath)
$full = Read-Measurements $raw 'Normal' 0
$r09UploadTraceDecoderPath = Join-Path $PSScriptRoot 'Read-R09UploadLatency.ps1'
$r09UploadTraceDecoderSha256 = (Get-FileHash -LiteralPath $r09UploadTraceDecoderPath).Hash
if ($full.PSObject.Properties.Name -contains 'UploadLatencyTrace') { throw 'Legacy parser result schema changed.' }
# Append diagnostics to the authentic immutable installed log, using its actual
# path identities and original release/observed-ready endpoints.
$traceLines = @(
    foreach ($path in 'Movement','FirstEdit','Recovery') {
        $identity = @($full.Identities | Where-Object Path -CEQ $path)[0]
        $interval = @($raw -cmatch ("^WYU R09 $path held-upload-release-to-ready "))[0].Split(' ')
        $release=[long]$interval[4]; $observed=[long]$interval[5]; $clock=[long]$interval[6]
        $before = [ordered]@{ Qpc=$release; TotalGcPauseTimeSpanTicks=0; Gen0Collections=0; Gen1Collections=0; Gen2Collections=0
            ApproximateAllocatedBytes=0; ThreadPoolThreads=1; ThreadPoolPending=0; ThreadPoolCompleted=0 }
        $after = [ordered]@{ Qpc=$observed; TotalGcPauseTimeSpanTicks=0; Gen0Collections=0; Gen1Collections=0; Gen2Collections=0
            ApproximateAllocatedBytes=0; ThreadPoolThreads=1; ThreadPoolPending=0; ThreadPoolCompleted=0 }
        $trace = [ordered]@{ Path=$path; RendererEpoch=$identity.Epoch; Generation=$identity.Generation; Frequency=$clock
            ReleaseRequested=$release; ReleaseSignalReturned=$release; OwnerResumed=$release; PreparationStarted=$release
            Prepared=$release; ConfirmationRequested=$release; ConfirmationEntered=$release; NativeReadyWritten=$release
            Completed=0; ServiceComplete=$false; ObservedReady=$observed; Before=$before; After=$after }
        'WYU R09 UPLOADTRACE v1 ' + ($trace | ConvertTo-Json -Depth 4 -Compress)
    }
)
$tracedRaw = @($raw) + $traceLines
$tracedFull = Read-Measurements $tracedRaw 'Normal' 0 $true
$expectedDecoderDigest = $r09UploadTraceDecoderSha256
try {
    $r09UploadTraceDecoderSha256 = '0' * 64
    Assert-Rejected { Read-Measurements $tracedRaw 'Normal' 0 $true } 'full parser unexpected decoder source digest'
} finally { $r09UploadTraceDecoderSha256 = $expectedDecoderDigest }
if (@($tracedFull.UploadLatencyTrace).Count -ne 3 -or
    @($tracedFull.UploadLatencyTrace | Where-Object { $_.Cohort -cne 'Normal' -or $_.Run -ne 0 -or !$_.Warmup }).Count -ne 0 -or
    @($tracedFull.Intervals).Count -ne @($full.Intervals).Count) { throw 'Full opt-in trace integration changed original measurements.' }
foreach ($traceRow in $tracedFull.UploadLatencyTrace) {
    $originalRow = @($full.Intervals | Where-Object { $_.Path -ceq $traceRow.Path -and $_.Phase -ceq 'held-upload-release-to-ready' })[0]
    if ([Math]::Abs($traceRow.OriginalTotalMs - $originalRow.Milliseconds) -gt 0.000001) { throw 'Trace replaced original gate timing.' }
}
$script:passed++
Assert-Rejected { Read-Measurements $tracedRaw 'Normal' 0 } 'full parser unexpected opt-out upload trace'
Assert-Rejected { Read-Measurements $raw 'Normal' 0 $true } 'full parser required upload traces missing'
Assert-Rejected { Read-Measurements (@($raw) + $traceLines[0..1]) 'Normal' 0 $true } 'full parser one upload trace missing'
Assert-Rejected { Read-Measurements ($tracedRaw -creplace '"RendererEpoch":[0-9]+','"RendererEpoch":999999') 'Normal' 0 $true } 'full parser trace foreign epoch'
Assert-Rejected { Read-Measurements ($tracedRaw -creplace 'UPLOADTRACE v1','UPLOADTRACE v2') 'Normal' 0 $true } 'full parser unsupported upload version'
Assert-Rejected { Read-Measurements ($tracedRaw + 'WYU R09 UPLOADTRACE_EXTRA v1 {}') 'Normal' 0 $true } 'full parser unknown upload prefix'
if (@($full.Classification).Count -ne 6 -or @($full.Retention).Count -ne 3 -or
    (@($full.Retention.Phase) -join ',') -cne 'ActiveSessionHandoff,ActiveSessionHandoff,SessionEnded' -or
    @($full.Classification | Where-Object { $_.IntervalProvenBricks -ne 0 }).Count -ne 0 -or
    $full.Retention[2].NativeChildCount -ne 0 -or $full.Retention[2].PreviewCount -ne 0 -or $full.Retention[2].Queue) {
    throw 'Full installed-log parser lost classifications, active handoffs or final zero settlement.'
}
# Preserve the actual identity witness: the second owner adds the Base pipeline
# (role bit 2), while retaining the first owner's Sunlit pipeline (role bit 8).
# This is fixture evidence, not a second implementation of native validation.
$first = $full.Retention[0].SnapshotJson | ConvertFrom-Json
$second = $full.Retention[1].SnapshotJson | ConvertFrom-Json
$sunlit = @($first.ObservedObjects | Where-Object { $_.Kind -eq 1 -and ($_.Roles -band 8) -ne 0 })
$baseAdded = @($second.ObservedObjects | Where-Object {
    $_.Kind -eq 1 -and ($_.Roles -band 2) -ne 0 -and $_.Identity -notin $first.ObservedObjects.Identity
})
if ($baseAdded.Count -ne 1 -or
    $sunlit.Count -ne 1 -or $sunlit[0].Identity -notin $second.ObservedObjects.Identity -or
    $baseAdded[0].Identity -notin $second.ExpectedObjects.Identity) {
    throw 'Authentic handoff fixture no longer identifies the added Base pipeline.'
}
$script:passed++
Assert-Rejected { Read-Measurements ($raw -creplace 'DENSITYMODE v1', 'DENSITYMODE v2') 'Normal' 0 } 'full parser wrong mode version'
Assert-Rejected { Read-Measurements ($raw -creplace 'CLASSIFICATION v1', 'CLASSIFICATION v2') 'Normal' 0 } 'full parser wrong classification version'
Assert-Rejected { Read-Measurements ($raw -creplace 'RETENTION v1', 'RETENTION v2') 'Normal' 0 } 'full parser wrong retention version'
Assert-Rejected { Read-Measurements @($raw | Where-Object { $_ -cnotmatch '^WYU R09 DENSITYMODE ' }) 'Normal' 0 } 'full parser missing mode receipt'
Assert-Rejected { Read-Measurements @($raw | Where-Object { $_ -cnotmatch '^WYU R09 CLASSIFICATION v1 Movement publishing ' }) 'Normal' 0 } 'full parser missing classification'
Assert-Rejected { Read-Measurements @($raw | Where-Object { $_ -cnotmatch '^WYU R09 RETENTION v1 .*"phase":"SessionEnded"' }) 'Normal' 0 } 'full parser missing final retention receipt'
Assert-Rejected { Read-Measurements ($raw + 'WYU R09 UNKNOWN v1 data') 'Normal' 0 } 'full parser unknown record family'
Assert-Rejected { Read-Measurements ($raw + 'WYU R09 DENSITYMODE_EXTRA v1 FullSignScan') 'Normal' 0 } 'full parser unknown family prefix'
# Authentic forced-pending Stock stdout: the held early producers were never
# offered, so Movement/FirstEdit have no private profile, inventory or classification.
# Comparison-mode projections below are synthetic tests of the same validated roles.
$forcedPath = Join-Path $PSScriptRoot 'fixtures/r09-forced-early-stock-control.stdout'
if ((Get-FileHash -LiteralPath $forcedPath -Algorithm SHA256).Hash -cne
    '320B98EBAEB52EBE12646777BE7CE6F4B7EC8EF4355B961888D0D4DF18725C8B') {
    throw 'Authentic forced-early stdout fixture bytes changed.'
}
$forced = [IO.File]::ReadAllLines($forcedPath)
function Read-ForcedFixture([string[]]$Lines, [string]$ExpectedMode='FullSignScan') {
    $TwilightPressure = $false
    $IndependentTextureCopy = $false
    $PressureComposition = 'far-horizon'
    $RecoveryMode = 'Overlap'
    $DensityIntervalMode = $ExpectedMode
    $OrbitMeshes = 'baseline'
    $RequireEarlyColdFallback = $true
    $RequireRecoveryColdFallback = $false
    $RequireRecoveryMeshRebuild = $false
    Read-Measurements $Lines 'Normal' 0
}
foreach ($mode in @('FullSignScan','ConservativeProof')) {
    $inputLines = if ($mode -ceq 'FullSignScan') { $forced } else {
        $forced -creplace 'DENSITYMODE v1 FullSignScan$', 'DENSITYMODE v1 ConservativeProof'
    }
    $read = Read-ForcedFixture $inputLines $mode
    $actual = @($read.Classification | ForEach-Object { "$($_.Path)/$($_.Role)" } | Sort-Object)
    if (($actual -join ',') -cne 'FirstEdit/publishing,Movement/publishing,Recovery/private,Recovery/publishing' -or
        @($read.Retention).Count -ne 0 -or @($read.Classification | Where-Object DensityIntervalMode -CNE $mode).Count -ne 0 -or
        @($read.Reuse | Where-Object { $_.Path -cin @('Movement','FirstEdit') -and $_.PrivateGeneration -ne 0 }).Count -ne 0) {
        throw 'Forced-pending full parser did not preserve the exact four validated classification groups.'
    }
    $script:passed++
}
foreach ($group in @('Movement publishing','FirstEdit publishing','Recovery publishing','Recovery private')) {
    Assert-Rejected { Read-ForcedFixture @($forced | Where-Object { $_ -cnotmatch "^WYU R09 CLASSIFICATION v1 $group " }) } "forced missing required $group"
}
foreach ($path in @('Movement','FirstEdit')) {
    Assert-Rejected { Read-ForcedFixture ($forced + "WYU R09 CLASSIFICATION v1 $path private 0 0 0 0") } "phantom nonoffered $path/private classification"
}
$privateBrick = @($forced -cmatch '^WYU R09 BRICK Recovery private ')[0] -creplace 'BRICK Recovery private', 'BRICK Movement private'
$privateMesh = @($forced -cmatch '^WYU R09 MESH Recovery private ')[0] -creplace 'MESH Recovery private', 'MESH Movement private'
$privateTiming = @($forced -cmatch '^WYU R09 BRICKTIMING Recovery private ')[0] -creplace 'BRICKTIMING Recovery private', 'BRICKTIMING Movement private'
$privatePhase = @($forced -cmatch '^WYU R09 Recovery prebuild-worker ')[0] -creplace 'Recovery prebuild-worker', 'Movement prebuild-worker'
Assert-Rejected { Read-ForcedFixture ($forced + $privateBrick) } 'Pending producer with private brick'
Assert-Rejected { Read-ForcedFixture ($forced + $privateMesh) } 'Pending producer with private mesh'
Assert-Rejected { Read-ForcedFixture ($forced + $privateTiming) } 'Pending producer with private timing'
Assert-Rejected { Read-ForcedFixture ($forced + $privatePhase) } 'Pending producer with private profile'
Assert-Rejected { Read-ForcedFixture @($forced | Where-Object { $_ -cnotmatch '^WYU R09 EARLY Movement ' }) } 'forced missing EARLY'
Assert-Rejected { Read-ForcedFixture ($forced -creplace '^WYU R09 EARLY Movement Pending ', 'WYU R09 EARLY Movement Ready ') } 'Ready without offered private producer'
Assert-Rejected { Read-ForcedFixture ($forced -creplace '^(WYU R09 EARLY Movement Pending) ([0-9]+) ([0-9]+) ([0-9]+)$', '$1 $3 $2 $4') } 'forced wrong EARLY ordering'
Assert-Rejected { Read-ForcedFixture ($forced -creplace '^WYU R09 CLASSIFICATION v1 Movement publishing 0 64 48 64$', 'WYU R09 CLASSIFICATION v1 Movement publishing 0 63 48 64') } 'forced proof scan denominator mismatch'
Assert-Rejected { Read-ForcedFixture ($forced -creplace '^WYU R09 CLASSIFICATION v1 Movement publishing 0 64 48 64$', 'WYU R09 CLASSIFICATION v1 Movement publishing 0 63 48 63') } 'forced actual fresh denominator mismatch'
Assert-Rejected { Read-ForcedFixture ($forced -creplace '^WYU R09 CLASSIFICATION v1 Movement publishing 0 64 48 64$', 'WYU R09 CLASSIFICATION v1 Movement publishing -1 65 48 64') } 'forced negative classification count'
Assert-Rejected { Read-ForcedFixture $forced 'ConservativeProof' } 'forced wrong effective density mode'
# Ready/offered producers in the original full fixture still require private evidence.
Assert-Rejected { Read-Measurements @($raw | Where-Object { $_ -cnotmatch '^WYU R09 CLASSIFICATION v1 Movement private ' }) 'Normal' 0 } 'Ready source missing private classification'
Assert-Rejected { Read-Measurements @($raw | Where-Object { $_ -cnotmatch '^WYU R09 Movement prebuild-worker' }) 'Normal' 0 } 'Ready source missing private profile'
Assert-Rejected { Read-Measurements @($raw | Where-Object { $_ -cnotmatch '^WYU R09 BRICK Movement private ' }) 'Normal' 0 } 'Ready source missing private inventory'
# The authentic stock log ran without terrain shadows, so the shadow gate must reject it.
Assert-Rejected { Assert-TerrainShadowMemory $full.GpuOwners } 'stock route without shadow maps'
function New-ShadowOwners([int]$Live=2, [long]$Retained=0, [int]$Returned=0) {
    foreach ($path in 'Movement','FirstEdit') {
        [pscustomobject]@{ Path=$path; Point='held'; Owner='Shadow'; Live=$Live; LiveBytes=$Live * 4MB; RetainedBytes=$Retained }
    }
    # Recovery starts a fresh near renderer that has not presented terrain yet.
    [pscustomobject]@{ Path='Recovery'; Point='held'; Owner='Shadow'; Live=0; LiveBytes=0; RetainedBytes=0 }
    [pscustomobject]@{ Path='Shutdown'; Point='settled'; Owner='Shadow'; Live=0; LiveBytes=0; RetainedBytes=0
        Released=$Returned; ReleasedBytes=$Returned * 4MB }
}
Assert-TerrainShadowMemory @(New-ShadowOwners)
Assert-TerrainShadowMemory @(New-ShadowOwners 2 8MB)
Assert-TerrainShadowMemory @(New-ShadowOwners 2 0 2) $true
$script:passed += 3
Assert-Rejected { Assert-TerrainShadowMemory @(New-ShadowOwners) $true } 'return at night without shadow maps'
Assert-Rejected { Assert-TerrainShadowMemory @(New-ShadowOwners 2 0 1) $true } 'only one shadow map on the return'
Assert-Rejected { Assert-TerrainShadowMemory @(New-ShadowOwners 2 0 2 | Where-Object Path -CNE 'Shutdown') $true } 'missing return shadow evidence'
Assert-Rejected { Assert-TerrainShadowMemory @(New-ShadowOwners 1) } 'only one resident shadow map'
Assert-Rejected { Assert-TerrainShadowMemory @(New-ShadowOwners 2 (8MB + 1)) } 'shadow memory above 16 MiB'
Assert-Rejected { Assert-TerrainShadowMemory @(New-ShadowOwners | Where-Object Path -CNE 'FirstEdit') } 'missing FirstEdit shadow evidence'
# The explicit helper contract also accepts the intermediate five-group case.
$fiveGroups = @('Movement/publishing','Movement/private','FirstEdit/publishing','Recovery/publishing','Recovery/private')
$fiveLines = @(New-ClassificationLines 'ConservativeProof') | Where-Object { $_ -cnotmatch '^WYU R09 CLASSIFICATION v1 FirstEdit private ' }
$read = Read-Fixture $fiveLines 'ConservativeProof' $false (New-Inventory) $fiveGroups
if (@($read.Classification).Count -ne 5) { throw 'Explicit five-group helper contract failed.' }
$script:passed++
Assert-Rejected { Read-Fixture $good 'ConservativeProof' $false (New-Inventory) ($fiveGroups + $fiveGroups[0]) } 'duplicate expected group'
Assert-Rejected { Read-Fixture $good 'ConservativeProof' $false (New-Inventory) @('Movement/publishing','FirstEdit/publishing','Recovery/publishing','Movement/private') } 'expected set missing mandatory Recovery private'

Write-Host "PASS: $script:passed actual R09 protocol/environment checks; no native client or installer launched."

# Diagnose the upload endpoint without changing the existing R09 gates.
& (Join-Path $PSScriptRoot 'Test-R09UploadLatency.ps1')
