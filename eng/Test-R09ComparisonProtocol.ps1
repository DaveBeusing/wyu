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
foreach ($name in 'r09GpuOwners','r09RendererPhases','r09RecoveryPhases') {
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
function Read-Fixture([string[]]$Lines, [string]$Mode='ConservativeProof', [bool]$Twilight=$false, [hashtable]$Inventory=(New-Inventory)) {
    Read-R09ComparisonEvidence $Lines $Mode $Twilight $Inventory 'Normal' 1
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
Write-Host "PASS: $script:passed actual R09 protocol/environment checks; no native client or installer launched."
