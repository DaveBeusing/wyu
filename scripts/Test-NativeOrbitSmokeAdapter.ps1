param([switch]$ChildCustody)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
# Load only actual pure guards from the runner; never launch a process or call a graphics API.
$tokens=$null; $parseErrors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Capture-NativeOrbitSmoke.ps1'),[ref]$tokens,[ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors -join "`n") }
foreach ($name in 'Get-SmokeFullFrameFlags','Get-SmokeChildrenPerArm','Assert-SmokeFullFrameReport','Assert-SmokeVolumeFrameReport','Invoke-SmokeFullFrameVerifier','Get-SmokeArms','Read-SmokeDeadline','Assert-SmokeBudget','Assert-FunctionalCoverage',
    'Get-SmokeWorkerScript','Invoke-BoundedChild','Get-SmokeClientInvocation','Read-SmokeChildReceipt',
    'Get-SmokePackageGSmoke','Assert-SmokeEditedPadMode','Read-SmokeEditedFile','Convert-SmokeEditedJson',
    'Read-SmokeEditedPadEvidence','Assert-SmokeEditedCapture') {
    $definition=$ast.Find({param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name
    },$false)
    if ($null -eq $definition) { throw "Missing actual runner guard $name" }
    . ([scriptblock]::Create($definition.Extent.Text))
}
function Reject([scriptblock]$Action,[string]$Label) {
    $failed=$false
    try { & $Action | Out-Null } catch { $failed=$true }
    if (-not $failed) { throw "Adapter guard accepted $Label" }
}
$legacyFullFlags=Get-SmokeFullFrameFlags $false $false $false $false $false $false
if ($legacyFullFlags.Count -ne 0) { throw 'Default runner unexpectedly enables new timing.' }
Reject { Get-SmokeFullFrameFlags $true $true $false $true $true $false } 'mixed serialized/asynchronous timing'
Reject { Get-SmokeFullFrameFlags $false $false $true $true $true $false } 'reference without timing'
Reject { Get-SmokeFullFrameFlags $true $false $true $false $true $false } 'reference without C selection'
Reject { Get-SmokeFullFrameFlags $true $false $true $true $false $false } 'reference without extent'
Reject { Get-SmokeFullFrameFlags $true $false $true $true $true $true } 'edited route as fixed Orbit reference'
$fullFlags=Get-SmokeFullFrameFlags $true $false $true $true $true $false
if ($fullFlags.WYU_ORBIT_FULL_FRAME_TIMING -cne '1' -or $fullFlags.WYU_ORBIT_FULL_FRAME_REFERENCE -cne 'orbit' -or
    $fullFlags.WYU_SKY_MOVING_CAMERA -cne '1' -or $fullFlags.WYU_SKY_DYNAMIC_INPUTS -cne '1') { throw 'Full-frame reference flags changed.' }
foreach ($pair in 'A-B','A-C') {
    $pairFlags=Get-SmokeFullFrameFlags $true $false $true $false $true $false $pair
    if ($pairFlags.WYU_ORBIT_FULL_FRAME_REFERENCE -cne 'orbit' -or
        $pairFlags.WYU_ORBIT_FULL_FRAME_TIMING -cne '1' -or $pairFlags.WYU_SKY_MOVING_CAMERA -cne '1' -or
        $pairFlags.WYU_SKY_DYNAMIC_INPUTS -cne '1') { throw 'Pair lost its reference population.' }
    $pairArms=@(Get-SmokeArms $false $pair)
    $candidate=if($pair -ceq 'A-B'){'grouped-unculled'}else{'horizon'}
    if ($pairArms.Count -ne 2 -or $pairArms[0].Mode -cne 'baseline' -or $pairArms[0].Groups -ne 2 -or
        $pairArms[1].Mode -cne $candidate -or $pairArms[1].Groups -ne 97) { throw 'Pair selected the wrong arms.' }
    $reversed=@(Get-SmokeArms $false $pair $true)
    if ($reversed.Count -ne 2 -or $reversed[0].Mode -cne $candidate -or $reversed[0].Groups -ne 97 -or
        $reversed[0].Context -cne $pairArms[1].Context -or $reversed[1].Mode -cne 'baseline' -or
        $reversed[1].Groups -ne 2 -or $reversed[1].Context -cne 'Baseline') {
        throw 'Reversing a reference pair changed its modes, contexts or group counts.'
    }
    Reject { Get-SmokeFullFrameFlags $true $false $true $true $true $false $pair } 'pair combined with C-only'
    Reject { Get-SmokeFullFrameFlags $true $false $false $false $true $false $pair } 'pair without reference samples'
    Reject { Get-SmokeFullFrameFlags $false $false $true $false $true $false $pair } 'pair without full timing'
    Reject { Get-SmokeFullFrameFlags $true $false $true $false $false $false $pair } 'pair without reference extent'
    Reject { Get-SmokeFullFrameFlags $true $false $true $false $true $true $pair } 'edited route as reference pair'
    Reject { Get-SmokeArms $true $pair } 'contradictory pair arm selection'
    Reject { Get-SmokeArms $true $pair $true } 'reversed pair combined with C-only'
}
Reject { Get-SmokeArms $false '' $true } 'reversal without an explicit pair'
Reject { Get-SmokeArms $true '' $true } 'reversal of the standalone C cohort'
Reject { Get-SmokeArms $false 'A-D' $true } 'reversal of an unknown pair'
$referencePlan=Get-Content -LiteralPath (Join-Path $PSScriptRoot '../docs/qualification/fixed-orbit-reference/fixture-plan.json') -Raw | ConvertFrom-Json
foreach ($comparison in 'A-B','A-C') {
    foreach ($pairIndex in 1..5) {
        $planned=@($referencePlan.runs | Where-Object { $_.fixture -ceq 'surface' -and $_.seed -eq 42 -and
            $_.comparison -ceq $comparison -and $_.pair -eq $pairIndex })
        $actual=@(Get-SmokeArms $false $comparison ($pairIndex % 2 -eq 0))
        $actualIds=@($actual | ForEach-Object { switch ($_.Mode) { 'baseline' { 'A' } 'grouped-unculled' { 'B' } 'horizon' { 'C' } } })
        if ($planned.Count -ne 2 -or ($planned.arm -join ',') -cne ($actualIds -join ',')) {
            throw 'Native pair order disagrees with the existing five-pair qualification plan.'
        }
    }
}
Reject { Get-SmokeFullFrameFlags $true $false $true $false $true $false 'A-D' } 'unknown pair'
Reject { Get-SmokeArms $false 'A-D' } 'unknown pair arms'
if ($fullFlags.ContainsKey('WYU_SCENE_COLOR')) { throw 'Default scene output was silently changed.' }
foreach ($phase in 'surface','ascent','orbit','return','landing') {
    $phaseFlags=Get-SmokeFullFrameFlags $true $false $false $false $true $false 'A-C' $phase
    if ($phaseFlags.WYU_ORBIT_FULL_FRAME_REFERENCE -cne $phase -or $phaseFlags.WYU_SKY_MOVING_CAMERA -cne '1' -or
        $phaseFlags.WYU_SKY_DYNAMIC_INPUTS -cne '1') { throw 'Single-phase reference selection changed.' }
    Reject { Get-SmokeFullFrameFlags $true $false $true $false $true $false 'A-C' $phase } 'two simultaneous reference phase selections'
    Reject { Get-SmokeFullFrameFlags $false $false $false $false $true $false 'A-C' $phase } 'phase without full-frame timing'
    Reject { Get-SmokeFullFrameFlags $true $false $false $false $false $false 'A-C' $phase } 'phase without reference extent'
    Reject { Get-SmokeFullFrameFlags $true $false $false $false $true $true 'A-C' $phase } 'edited route as reference phase'
}
Reject { Get-SmokeFullFrameFlags $true $false $false $true $true $false '' 'all' } 'unbounded all-phase population'
Reject { Get-SmokeChildrenPerArm $false $true } 'volume verifier without full-frame capture'
if ((Get-SmokeChildrenPerArm $true $true) -ne 4) { throw 'Volume verifier child lost its allowance.' }
Assert-SmokeBudget (Read-SmokeDeadline '' ([DateTimeOffset]::UtcNow)) ([DateTimeOffset]::UtcNow) (2 * (Get-SmokeChildrenPerArm $true $true))
Reject { Assert-SmokeBudget ([DateTimeOffset]::UtcNow.AddSeconds(1799)) ([DateTimeOffset]::UtcNow) 8 } 'missing volume verifier pair reserve'
$volumeReport=[pscustomobject]@{ObservationIntegrity='VALIDATED';CaptureCoverage='COMPLETE';Qualification='UNQUALIFIED';
    PhysicalDisplay='UNAVAILABLE';ObservationScope='volume-camera-host-gpu-present';LostOrFailedReceipts=0;
    Phases=@([pscustomobject]@{Phase='surface';Coverage='COMPLETE';Warmup=256;Measured=2000;Retirement=1});
    Samples=@(1..2000 | ForEach-Object {[pscustomobject]@{Phase='surface';Kind='measured'}})}
Assert-SmokeVolumeFrameReport $volumeReport 'surface'
foreach ($phase in 'ascent','landing') {
    $volumeReport.Phases[0].Phase=$phase
    foreach($sample in $volumeReport.Samples){$sample.Phase=$phase}
    Assert-SmokeVolumeFrameReport $volumeReport $phase
}
$volumeReport.Phases[0].Phase='surface'
foreach($sample in $volumeReport.Samples){$sample.Phase='surface'}
Reject { Assert-SmokeVolumeFrameReport $volumeReport 'orbit' } 'Orbital phase promoted from volume observations'
$volumeReport.Phases[0].Measured=1999
Reject { Assert-SmokeVolumeFrameReport $volumeReport 'surface' } 'partial volume reference denominator'
$volumeReport.Phases[0].Measured=2000; $volumeReport.LostOrFailedReceipts=1
Reject { Assert-SmokeVolumeFrameReport $volumeReport 'surface' } 'lost volume receipt'
$volumeReport.LostOrFailedReceipts=0; $volumeReport.CaptureCoverage='INCOMPLETE'
Reject { Assert-SmokeVolumeFrameReport $volumeReport 'surface' } 'incomplete volume capture'
$volumeReport.CaptureCoverage='COMPLETE'; $volumeReport.Qualification='PASSED'
Reject { Assert-SmokeVolumeFrameReport $volumeReport 'surface' } 'raw volume report promoted to qualification'
if ((Get-SmokeChildrenPerArm $false) -ne 2 -or (Get-SmokeChildrenPerArm $true) -ne 3) { throw 'New verifier child lost its full reserve.' }
Assert-SmokeBudget ([DateTimeOffset]::UtcNow.AddSeconds(680)) ([DateTimeOffset]::UtcNow) (Get-SmokeChildrenPerArm $true)
Assert-SmokeBudget (Read-SmokeDeadline '' ([DateTimeOffset]::UtcNow)) ([DateTimeOffset]::UtcNow) (2 * (Get-SmokeChildrenPerArm $true))
Reject { Assert-SmokeBudget ([DateTimeOffset]::UtcNow.AddSeconds(674)) ([DateTimeOffset]::UtcNow) (Get-SmokeChildrenPerArm $true) } 'insufficient third child reserve'
$fullReport=[pscustomobject]@{ ObservationIntegrity='VALIDATED';Qualification='BLOCKED';PhysicalDisplay='UNAVAILABLE';Scheduling='asynchronous-fence-retirement';
    Phases=@([pscustomobject]@{Phase='orbit';Coverage='COMPLETE';Warmup=256;Measured=2000;Retirement=1});
    Samples=@(1..2000 | ForEach-Object { [pscustomobject]@{Phase='orbit';Kind='measured';ReadbackRecorded=$false} }) }
Assert-SmokeFullFrameReport $fullReport $true
$fullReport.Phases[0].Phase='return'
foreach($sample in $fullReport.Samples){$sample.Phase='return'}
Assert-SmokeFullFrameReport $fullReport $true 'return'
$fullReport.Phases[0].Phase='orbit'
foreach($sample in $fullReport.Samples){$sample.Phase='orbit'}
$fullReport.Phases[0].Measured=1999
Reject { Assert-SmokeFullFrameReport $fullReport $true } 'partial reference denominator'
$fullReport.Phases[0].Measured=2000; $fullReport.Samples[0].ReadbackRecorded=$true
Reject { Assert-SmokeFullFrameReport $fullReport $true } 'diagnostic readback in reference'
$fullReport.Samples[0].ReadbackRecorded=$false; $fullReport.Scheduling='serialized-prior-queue-idle'
Reject { Assert-SmokeFullFrameReport $fullReport $true } 'serialized capture promoted to asynchronous'
$originalBounded=${function:Invoke-BoundedChild}
try {
    function Invoke-BoundedChild([string[]]$Arguments,[hashtable]$Flags,[string]$Prefix) {
        [pscustomobject]@{ Arguments=$Arguments;Flags=$Flags;Prefix=$Prefix }
    }
    $dispatch=Invoke-SmokeFullFrameVerifier 'C:\fixture\probe.dll' 'C:\fixture\capture with spaces' 'C:\fixture\proof'
    if ($dispatch.Arguments.Count -ne 3 -or $dispatch.Arguments[0] -cne 'C:\fixture\probe.dll' -or
        $dispatch.Arguments[1] -cne '--full-frame-timing' -or $dispatch.Arguments[2] -cne 'C:\fixture\capture with spaces' -or
        $dispatch.Flags.Count -ne 0 -or $dispatch.Prefix -cne 'C:\fixture\proof') { throw 'Actual full-frame dispatch signature changed.' }
} finally { Set-Item -Path Function:\Invoke-BoundedChild -Value $originalBounded }
$default=@(Get-SmokeArms $false); $selected=@(Get-SmokeArms $true)
if ($default.Count -ne 4 -or ($default.Mode -join ',') -cne 'baseline,grouped-unculled,baseline,horizon' -or
    ($default.Groups -join ',') -cne '2,97,2,97' -or $selected.Count -ne 1 -or
    $selected[0].Context -cne 'Horizon' -or $selected[0].Groups -ne 97) { throw 'Arm selection changed.' }
$sourceEntry=Get-SmokeClientInvocation 'C:\fixture\client.dll' 'C:\fixture\dotnet.exe' '' 'C:\world with spaces' 'hardware'
$installedEntry=Get-SmokeClientInvocation 'C:\fixture\client.dll' 'C:\fixture\dotnet.exe' 'C:\fixture\WorldsYetUnseen.Client.exe' 'C:\world with spaces' 'hardware'
if (($sourceEntry.Arguments -join [char]0) -cne (@('C:\fixture\client.dll','--volume-flight-smoke','flight','C:\world with spaces','hardware','42') -join [char]0) -or
    ($installedEntry.Arguments -join [char]0) -cne (@('--volume-flight-smoke','flight','C:\world with spaces','hardware','42') -join [char]0)) {
    throw 'Default seed argv must remain byte-for-byte unchanged.'
}
foreach ($seedValue in '42','20261111') {
    $seedSource=Get-SmokeClientInvocation 'C:\fixture\client.dll' 'C:\fixture\dotnet.exe' '' 'C:\world with spaces' 'hardware' $seedValue
    $seedInstalled=Get-SmokeClientInvocation 'C:\fixture\client.dll' 'C:\fixture\dotnet.exe' 'C:\fixture\WorldsYetUnseen.Client.exe' 'C:\world with spaces' 'hardware' $seedValue
    if ($seedSource.Arguments.Count -ne 6 -or $seedSource.Arguments[5] -cne $seedValue -or
        $seedInstalled.Arguments.Count -ne 5 -or $seedInstalled.Arguments[4] -cne $seedValue) {
        throw 'Selected protocol seed was not forwarded in both consumer modes.'
    }
}
foreach ($invalidSeed in '0','43','042','20261112','42.0','-1','18446744073709551616') {
    Reject { Get-SmokeClientInvocation 'C:\fixture\client.dll' 'C:\fixture\dotnet.exe' '' 'C:\world' 'hardware' $invalidSeed } 'unsupported protocol seed'
}
if ($sourceEntry.Executable -cne 'C:\fixture\dotnet.exe' -or $sourceEntry.Arguments.Count -ne 6 -or
    $sourceEntry.Arguments[0] -cne 'C:\fixture\client.dll' -or $sourceEntry.Arguments[3] -cne 'C:\world with spaces' -or
    $installedEntry.Executable -cne 'C:\fixture\WorldsYetUnseen.Client.exe' -or $installedEntry.Arguments.Count -ne 5 -or
    $installedEntry.Arguments[0] -cne '--volume-flight-smoke' -or $installedEntry.Arguments[2] -cne 'C:\world with spaces' -or
    $installedEntry.WorkingDirectory -cne 'C:\fixture') { throw 'Source DLL versus direct installed EXE invocation changed.' }
$command=Get-Command (Join-Path $PSScriptRoot 'Capture-NativeOrbitSmoke.ps1')
$seedSet=@($command.Parameters['Seed'].Attributes | Where-Object { $_ -is [Management.Automation.ValidateSetAttribute] })
if ($seedSet.Count -ne 1 -or ($seedSet[0].ValidValues -join ',') -cne '42,20261111') { throw 'Public capture seed restriction changed.' }
$sourceSet=@($command.ParameterSets | Where-Object Name -CEQ 'Source')
$installedSet=@($command.ParameterSets | Where-Object Name -CEQ 'Installed')
if ($sourceSet.Count -ne 1 -or $installedSet.Count -ne 1 -or
    !@($sourceSet[0].Parameters | Where-Object { $_.Name -ceq 'Assembly' -and $_.IsMandatory }).Count -or
    @($sourceSet[0].Parameters | Where-Object Name -CEQ 'InstalledExecutable').Count -or
    @($installedSet[0].Parameters | Where-Object Name -CEQ 'Assembly').Count) { throw 'Entry-point parameter sets are not disjoint.' }
if (!@($sourceSet[0].Parameters | Where-Object Name -CEQ 'RawGpuTiming').Count -or
    @($installedSet[0].Parameters | Where-Object Name -CEQ 'RawGpuTiming').Count) {
    throw 'Raw GPU timing must remain a new source-cohort diagnostic.'
}
foreach ($name in 'InstalledExecutable','InstallerManifest','ExpectedInstallerManifestSha256') {
    if (!@($installedSet[0].Parameters | Where-Object { $_.Name -ceq $name -and $_.IsMandatory }).Count) {
        throw 'Installed entry point omitted a required provenance input.'
    }
}
& (Join-Path $PSScriptRoot 'Test-NativeOrbitInstalledProvenance.ps1') -PayloadLease:$ChildCustody
$now=[DateTimeOffset]::Parse('2026-12-10T09:00:00Z')
if ((Read-SmokeDeadline '2026-12-10T09:20:00Z' $now) -ne $now.AddMinutes(20) -or
    (Read-SmokeDeadline '' $now) -ne $now.AddMinutes(31)) { throw 'Absolute UTC deadline changed.' }
foreach ($value in '2026-12-10T09:20:00','2026-12-10T09:20:00+01:00','tomorrow','2026-99-10T09:20:00Z') {
    Reject { Read-SmokeDeadline $value $now } 'non-UTC or malformed deadline'
}
Assert-SmokeBudget ($now.AddSeconds(225)) $now
Assert-SmokeBudget ($now.AddSeconds(450)) $now 2
Reject { Assert-SmokeBudget ($now.AddMilliseconds(224999)) $now } 'insufficient single child reserve'
Reject { Assert-SmokeBudget ($now.AddSeconds(449)) $now 2 } 'insufficient second child reserve'
Reject { Assert-SmokeBudget ($now.AddHours(-1)) $now } 'expired deadline'

$root=Join-Path ([IO.Path]::GetTempPath()) ('wyu-native-adapter-proof-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$pidReceipt=Join-Path $root 'child-pid.json'
[IO.File]::WriteAllText($pidReceipt,'{"ProcessId":123}')
if ((Read-SmokeChildReceipt $pidReceipt) -ne 123) { throw 'Positive child PID receipt rejected.' }
[IO.File]::WriteAllText($pidReceipt,'{"ProcessId":2147483647}')
if ((Read-SmokeChildReceipt $pidReceipt) -ne [int]::MaxValue) { throw 'Int32 child PID boundary rejected.' }
foreach ($bad in '{"ProcessId":0}','{"ProcessId":-1}','{"ProcessId":"123"}','{"ProcessId":true}',
    '{"ProcessId":1.0}','{"ProcessId":1e0}','{"ProcessId":2147483648}',
    '{"ProcessId":123,"ProcessId":123}','{"ProcessId":123,"extra":0}','{"processId":123}',
    '{}','[]','null','{"ProcessId":') {
    [IO.File]::WriteAllText($pidReceipt,$bad)
    Reject { Read-SmokeChildReceipt $pidReceipt } 'invalid or ambiguous child PID receipt'
}
[IO.File]::WriteAllBytes($pidReceipt,[byte[]]@(255,254,0))
Reject { Read-SmokeChildReceipt $pidReceipt } 'invalid UTF8 child PID receipt'
[IO.File]::WriteAllText($pidReceipt,(' '*1025))
Reject { Read-SmokeChildReceipt $pidReceipt } 'oversized child PID receipt'
Remove-Item -LiteralPath $pidReceipt
Reject { Read-SmokeChildReceipt $pidReceipt } 'missing child PID receipt'
Write-Host 'PASS: child PID receipt presence/int32/type/duplicate/size/UTF8 guards; no process launched.'
# Keep all synthetic evidence for inspection. This is not a verifier-valid live capture.
@{pages=@(@{name='native-orbit-0000.jsonl'})} | ConvertTo-Json -Depth 6 |
    Set-Content -LiteralPath (Join-Path $root 'manifest.json') -Encoding utf8
function Write-ProofContext([object]$SeedValue=42,[bool]$IncludeSeed=$true) {
    $descriptor=@{};if ($IncludeSeed) { $descriptor.Seed=$SeedValue }
    @{contexts=@(@{sha256='synthetic';sidecar=@{mode='Horizon';authoritativeAtSubmit=$true;descriptor=$descriptor}})} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'contexts.json') -Encoding utf8
}
Write-ProofContext
$report=[pscustomobject]@{NativeFrames=2;OracleKnownFrames=2;SuccessfulPresentCalls=2;ObservedOracleMismatches=0;
    Qualification='BLOCKED';RuntimeImplementation226='NO-GO'}
function Write-ProofRows([int]$SecondWidth=1920,[object]$SecondHeight=1080,[object]$SecondPid=123) {
    @(@{schema='wyu.native-orbit-frame.v1';contextSha256='synthetic';native=@{GroupCount=97;
        Width=1920;Height=1080;ProcessId=123;HorizonAdmitted=$true}},
      @{schema='wyu.native-orbit-frame.v1';contextSha256='synthetic';native=@{GroupCount=97;
        Width=$SecondWidth;Height=$SecondHeight;ProcessId=$SecondPid;HorizonAdmitted=$true}}) |
        ForEach-Object { $_ | ConvertTo-Json -Depth 5 -Compress } |
        Set-Content -LiteralPath (Join-Path $root 'native-orbit-0000.jsonl') -Encoding utf8
}
Write-ProofRows
$coverage=Assert-FunctionalCoverage $report $root 'Horizon' 97 $true
if (-not $coverage.EveryNativeRowReferenceExtentVerified -or $coverage.NativeFrames -ne 2) { throw 'Reference extent evidence missing.' }
if ($coverage.VerifiedSeed -ne 42) { throw 'Default actual-context seed evidence missing.' }
foreach ($seedValue in 42,20261111) {
    Write-ProofContext $seedValue
    $seedCoverage=Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 $seedValue
    if ($seedCoverage.VerifiedSeed -ne $seedValue) { throw 'Actual-context seed evidence missing.' }
}
Write-ProofContext 20261111
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 42 } 'actual context from a different seed cohort'
foreach ($badSeed in '42',42.0,$true,-1) {
    Write-ProofContext $badSeed
    Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 42 } 'non-integer or negative actual context seed'
}
Write-ProofContext 42 $false
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 42 } 'missing actual context seed'
Write-ProofContext
Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 | Out-Null
Write-ProofRows 1920 1080 321
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 } 'second row wrong process identity'
Write-ProofRows 1920 1080 '123'
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 } 'string process identity'
Write-ProofRows 944 501
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true } 'second row wrong extent'
# Default mode retains original dimension behavior rather than asserting an invented reference extent.
Assert-FunctionalCoverage $report $root 'Horizon' 97 $false | Out-Null
Write-ProofRows 1920 '1080'
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true } 'string extent masquerading as integer'
Write-ProofRows
$report.NativeFrames=3
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true } 'missing native row'
Write-Host "PASS: native adapter arm/deadline/reserve/every-row extent guards; synthetic evidence $root"
# Edited mode remains opt-in and uses the existing installed helper's actual
# path/strict-duplicate guards. Synthetic files below are not verifier-valid
# captures and never establish real certificate or installer authority.
$installedAst=[Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Read-NativeOrbitInstalledProvenance.ps1'),[ref]$tokens,[ref]$parseErrors)
if ($parseErrors.Count) { throw 'Installed helper parse failed.' }
foreach ($name in 'Assert-SmokeLocalPath','Assert-SmokeUniqueJson') {
    $definition=$installedAst.Find({param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name
    },$false)
    if ($null -eq $definition) { throw 'Missing actual installed helper guard.' }
    . ([scriptblock]::Create($definition.Extent.Text))
}
if ((Get-SmokePackageGSmoke $false) -cne '1' -or (Get-SmokePackageGSmoke $true) -cne '0' -or
    $command.Parameters['EditedPadRoute'].ParameterType -ne [Management.Automation.SwitchParameter]) {
    throw 'Edited route changed the default sky route or is not an explicit switch.'
}
$editedConsumer=[pscustomobject]@{
    Kind='REGISTERED_INSTALLED_APPHOST';WyuCommit='c6dbd132d7c2badf91ca7ea9a53da4e12e0005a6'
    GroundworkCommit='4580b3dc700a95f2574326a352e9c7f3cd17a8b3'
    GroundworkVersion='0.1.0-dev.48168695620.1';ExpectedBundledRuntime='10.0.14'
    GroundworkManifestSha256='BA924F836A17289BFD4C582035D75562070825459259C3B225A17052DF310348'
    ManifestSha256='63CDFD9E57368831677F027A54C8441974DB7276A8C490AE969C82554BD3C6D9'
}
Assert-SmokeEditedPadMode $true $true $true 'vertex' $editedConsumer
Reject { Assert-SmokeEditedPadMode $true $true $true 'vertex' $editedConsumer '20261111' } 'second seed cannot borrow historical edited-pad admission'
Reject { Assert-SmokeEditedPadMode $false $true $true 'vertex' $editedConsumer } 'edited source DLL mode'
Reject { Assert-SmokeEditedPadMode $true $false $true 'vertex' $editedConsumer } 'edited full A/B/A/C mode'
Reject { Assert-SmokeEditedPadMode $true $true $false 'vertex' $editedConsumer } 'edited non-reference extent'
Reject { Assert-SmokeEditedPadMode $true $true $true 'pbr' $editedConsumer } 'edited PBR mode'
foreach ($field in @($editedConsumer.PSObject.Properties.Name)) {
    $saved=$editedConsumer.$field
    $editedConsumer.$field='unrelated'
    Reject { Assert-SmokeEditedPadMode $true $true $true 'vertex' $editedConsumer } "wrong edited consumer $field"
    $editedConsumer.$field=$saved
}
$editedRoot=Join-Path $root 'edited-synthetic'
New-Item -ItemType Directory -Path $editedRoot | Out-Null
$editedLog=Join-Path $editedRoot 'client.stdout'
function Write-EditedProofLog([string]$Fault='') {
    $overlay='b'*64
    $lines=@('WP11 FLIGHT PAD before=4100 edited=4100.5 revision=2',
        "WP11 FLIGHT launch tick=0 revision=2 overlay=$overlay p=16,4100,16 v=0,0,0 drift=0",
        "WP11 LANDED generation=2 tick=80 revision=2 overlay=$overlay craft=16,4100,16 player=16,4101,16",
        'PASS: WYU WP11 exploration, rebase and native shutdown.')
    switch ($Fault) {
        'small' { $lines[0]=$lines[0].Replace('4100.5','4100.499') }
        'nonfinite' { $lines[0]=$lines[0].Replace('4100.5','1e999') }
        'revision' { $lines[1]=$lines[1].Replace('revision=2','revision=3') }
        'overlay' { $lines[2]=$lines[2].Replace($overlay,('c'*64)) }
        'digest' { $lines[1]=$lines[1].Replace($overlay,('g'*64)) }
        'duplicate' { $lines=@($lines[0])+$lines }
        'reordered' { $lines=@($lines[1],$lines[0],$lines[2],$lines[3]) }
        'missing' { $lines=$lines[0..2] }
        'generation' { $lines[2]=$lines[2].Replace('generation=2','generation=3') }
        'revision-overflow' { $lines[0]=$lines[0].Replace('revision=2','revision=18446744073709551616') }
        'bad-prefix' { $lines[0]+=' extra=1' }
    }
    [IO.File]::WriteAllText($editedLog,($lines -join "`n")+"`n")
}
Write-EditedProofLog
$editedEvidence=Read-SmokeEditedPadEvidence $editedLog
if ($editedEvidence.DisplacementMeters -ne 0.5 -or $editedEvidence.TerrainRevision -ne 2 -or
    $editedEvidence.Qualification -cne 'BLOCKED') { throw 'Edited boundary observation rejected.' }
foreach ($fault in 'small','nonfinite','revision','overlay','digest','duplicate','reordered','missing','generation','revision-overflow','bad-prefix') {
    Write-EditedProofLog $fault
    Reject { Read-SmokeEditedPadEvidence $editedLog } "edited log $fault"
}
Write-EditedProofLog
$editedReport=[pscustomobject]@{Integrity='VERIFIED';Qualification='BLOCKED';RuntimeImplementation226='NO-GO';
    NativeFrames=2;OracleKnownFrames=2;OracleUnknownFrames=0;OracleMismatchCount=0;ObservedOracleMismatches=0;
    UniquePresentCandidates=2;VerifiedPresentCalls=2;SuccessfulPresentCalls=2;AmbiguousPresentFrames=0;MissingPresentFrames=0}
function Write-EditedCaptureProof([string]$Fault='') {
    $descriptor=[ordered]@{WorldId='ce907392-c397-479a-aae5-0cb19c1bcaa6';Seed=42}
    $terrain=[ordered]@{Generation=2;TerrainRevision=2;View=[ordered]@{RendererEpoch=1;View=3}}
    $coreTerrain=$terrain
    if ($Fault -ceq 'source-epoch') {
        $coreTerrain=($terrain | ConvertTo-Json -Depth 10 | ConvertFrom-Json -DateKind String)
        $coreTerrain.View.RendererEpoch=9
    }
    $sidecar=[ordered]@{schema='wyu.orbit-proof-context.v1';descriptor=$descriptor;source=$terrain;currentAtSubmit=$terrain;
        destinationEpoch=2;profile='OpaqueVertexTerrain';mode='Horizon';
        core=[ordered]@{Descriptor=$descriptor;Terrain=$coreTerrain;OverlaySha256=('b'*64)};
        authoritativeAtSubmit=$true;renderedOuterRadius=4200}
    switch ($Fault) {
        'context-revision' { $terrain.TerrainRevision=3 }
        'context-overlay' { $sidecar.core.OverlaySha256='c'*64 }
        'authority' { $sidecar.authoritativeAtSubmit=$false }
    }
    $sidecarText=$sidecar | ConvertTo-Json -Depth 20 -Compress
    $contextHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($sidecarText)))
    $entries=@([ordered]@{sha256=$contextHash;sidecar=$sidecar})
    if ($Fault -ceq 'context-digest') { $entries[0].sha256='E'*64 }
    if ($Fault -ceq 'duplicate-context') { $entries+=$entries[0] }
    if ($Fault -ceq 'unused-context') {
        $other=($sidecarText | ConvertFrom-Json -DateKind String)
        $other.renderedOuterRadius=4201
        $otherText=$other | ConvertTo-Json -Depth 20 -Compress
        $otherHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($otherText)))
        $entries+=[ordered]@{sha256=$otherHash;sidecar=$other}
    }
    $contextsText=[ordered]@{schema='wyu.orbit-proof-contexts.v1';contexts=$entries} | ConvertTo-Json -Depth 24 -Compress
    if ($Fault -ceq 'duplicate-json-field') { $contextsText=$contextsText.Replace('"mode":"Horizon"','"mode":"Horizon","mode":"Horizon"') }
    [IO.File]::WriteAllText((Join-Path $editedRoot 'contexts.json'),$contextsText)
    $rows=@(foreach ($sequence in 1,2) {
        [ordered]@{schema='wyu.native-orbit-frame.v1';contextSha256=$contextHash;publicFrameMatches=$true;positionsMatch=$true;
            oracle=[ordered]@{Known=$true;Mismatches=0};native=[ordered]@{ProcessId=123;GroupCount=97;Width=1920;Height=1080;
                OwnerLifetime=2;SwapChainLifetime=2;Sequence=$sequence;QueueFence=$sequence;HorizonAdmitted=$true}}
    })
    switch ($Fault) {
        'row-pid' { $rows[1].native.ProcessId=321 }
        'row-extent' { $rows[1].native.Width=944 }
        'row-string-extent' { $rows[1].native.Width='1920' }
        'row-group' { $rows[1].native.GroupCount=2 }
        'row-context' { $rows[1].contextSha256='F'*64 }
        'row-unknown' { $rows[1].oracle.Known=$false }
        'row-mismatch' { $rows[1].oracle.Mismatches=1 }
        'row-unadmitted' { $rows[1].native.HorizonAdmitted=$false }
        'row-duplicate' { $rows[1]=$rows[0] }
    }
    $pageText=(($rows | ForEach-Object { $_ | ConvertTo-Json -Depth 15 -Compress }) -join "`n")+"`n"
    $bytes=[Text.Encoding]::UTF8.GetBytes($pageText)
    [IO.File]::WriteAllBytes((Join-Path $editedRoot 'native-orbit-0000.jsonl'),$bytes)
    $pageHash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
    if ($Fault -ceq 'page-hash') { $pageHash='A'*64 }
    [ordered]@{schema='wyu.native-orbit-inventory.v1';pages=@([ordered]@{
        name='native-orbit-0000.jsonl';bytes=$bytes.Length;rows=2;sha256=$pageHash})} |
        ConvertTo-Json -Depth 10 -Compress | Set-Content -LiteralPath (Join-Path $editedRoot 'manifest.json') -Encoding utf8
}
Write-EditedCaptureProof
$editedCoverage=Assert-SmokeEditedCapture $editedReport $editedRoot $editedEvidence 123
if ($editedCoverage.NativeFrames -ne 2 -or $editedCoverage.SourceRendererEpoch -ne 1 -or
    $editedCoverage.DestinationRendererEpoch -ne 2 -or !$editedCoverage.AllNativeFramesCurrentEditedRevision) {
    throw 'Edited hash-bound current C observation missing.'
}
foreach ($fault in 'context-revision','context-overlay','source-epoch','authority','context-digest','duplicate-context',
    'unused-context','duplicate-json-field','row-pid','row-extent','row-string-extent','row-group','row-context',
    'row-unknown','row-mismatch','row-unadmitted','row-duplicate','page-hash') {
    Write-EditedCaptureProof $fault
    Reject { Assert-SmokeEditedCapture $editedReport $editedRoot $editedEvidence 123 } "edited capture $fault"
}
Write-EditedCaptureProof
foreach ($field in 'OracleKnownFrames','OracleUnknownFrames','OracleMismatchCount','ObservedOracleMismatches',
    'UniquePresentCandidates','VerifiedPresentCalls','SuccessfulPresentCalls','AmbiguousPresentFrames','MissingPresentFrames') {
    $saved=$editedReport.$field
    $editedReport.$field=$saved+1
    Reject { Assert-SmokeEditedCapture $editedReport $editedRoot $editedEvidence 123 } "edited verifier $field"
    $editedReport.$field=$saved
}
Reject { Assert-SmokeEditedCapture $editedReport $editedRoot $editedEvidence 0 } 'edited missing owned PID'
Write-Host 'PASS: default-off edited route mode/cohort/log-chain/current-context/full-Known/unique-Present controls; synthetic only.'
if ($ChildCustody) {
    $isInstalled=$false
    # Explicit bounded process regression; no client/native/GPU work. Uses the real wrapper,
    # with a PowerShell parent that exits while a descendant retains its inherited stdout pipe.
    $dotnet=$workerHost=Join-Path $PSHOME 'pwsh.exe'
    $jobSource=Join-Path $PSScriptRoot 'ReferenceSkyTraceJob.cs'
    $absoluteDeadline=[DateTimeOffset]::UtcNow.AddMinutes(4)
    function Assert-Payload { } # Synthetic launcher fixture, not evidence of a frozen live client.
    $descendantReceipt=Join-Path $root 'descendant.pid'
    $descendant="[IO.File]::WriteAllText('$($descendantReceipt.Replace("'","''"))',[string]`$PID); Start-Sleep -Seconds 30"
    $descendantEncoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($descendant))
    $parent=@'
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'pwsh.exe'))
$start.UseShellExecute=$false; $start.CreateNoWindow=$true
foreach ($argument in @('-NoProfile','-NonInteractive','-EncodedCommand','__DESCENDANT__')) { $start.ArgumentList.Add($argument) }
$child=[Diagnostics.Process]::Start($start)
$until=[DateTime]::UtcNow.AddSeconds(3)
while (-not (Test-Path -LiteralPath '__RECEIPT__') -and [DateTime]::UtcNow -lt $until) { Start-Sleep -Milliseconds 20 }
if (-not (Test-Path -LiteralPath '__RECEIPT__')) { exit 2 }
$child.Dispose()
exit 0
'@
    $parent=$parent.Replace('__DESCENDANT__',$descendantEncoded).Replace('__RECEIPT__',$descendantReceipt.Replace("'","''"))
    $parentEncoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($parent))
    $prefix=Join-Path $root 'parent-exits-pipe-holder'
    $clock=[Diagnostics.Stopwatch]::StartNew(); $failure=$null
    try { Invoke-BoundedChild @('-NoProfile','-NonInteractive','-EncodedCommand',$parentEncoded) @{} $prefix | Out-Null }
    catch { $failure=$_.Exception.Message }
    $receipt=Get-Content -LiteralPath ($prefix+'.process.json') -Raw | ConvertFrom-Json
    if ($null -eq $failure -or -not $receipt.CleanupVerified -or $receipt.CleanupFailed -or
        $receipt.ProcessId -le 0 -or $clock.Elapsed.TotalSeconds -gt 20 -or
        -not (Test-Path -LiteralPath $descendantReceipt)) { throw "Owned job pipe-holder regression failed: $failure" }
    $descendantId=[int](Get-Content -LiteralPath $descendantReceipt -Raw)
    $survivor=$null
    try { $survivor=[Diagnostics.Process]::GetProcessById($descendantId) }
    catch [ArgumentException] { }
    if ($null -ne $survivor) {
        try { if (-not $survivor.WaitForExit(1000)) { throw 'Owned pipe-holder descendant survived verified job cleanup.' } }
        finally { $survivor.Dispose() }
    }
    Write-Host 'PASS: parent exit with inherited-pipe descendant fails closed and terminates the owned job.'
    # Exercise the actual direct-executable overload with literal argv and working directory.
    # The executable is PowerShell as a non-GPU fixture, never an installed-consumer proof.
    $argvScript=Join-Path $root 'direct-executable-argv.ps1'
    $argvReceipt=Join-Path $root 'direct-executable-argv.json'
    [IO.File]::WriteAllText($argvScript,'param([string]$World,[string]$Value); [IO.File]::WriteAllText($env:WYU_CAPTURE_ARGV_PROOF,(@{world=$World;value=$Value;directory=[Environment]::CurrentDirectory} | ConvertTo-Json))')
    $literal='literal " $() ` & ;'
    $direct=Invoke-BoundedChild @('-NoProfile','-NonInteractive','-File',$argvScript,'world with spaces',$literal) @{
        WYU_CAPTURE_ARGV_PROOF=$argvReceipt
    } (Join-Path $root 'direct-executable') $workerHost $root
    $argv=Get-Content -LiteralPath $argvReceipt -Raw | ConvertFrom-Json -DateKind String
    if ($direct.Executable -cne $workerHost -or $argv.world -cne 'world with spaces' -or $argv.value -cne $literal -or
        ![string]::Equals($argv.directory,$root,[StringComparison]::OrdinalIgnoreCase) -or !$direct.CleanupVerified) {
        throw 'Direct executable argv/working-directory forwarding failed.'
    }
    Write-Host 'PASS: real owned direct-executable argv/working-directory forwarding; synthetic consumer only.'
    # A worker exit0/empty job is insufficient without an actual child PID receipt.
    $savedWorker=(Get-Item Function:Get-SmokeWorkerScript).ScriptBlock
    function Get-SmokeWorkerScript {
        return '$config=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(''__SMOKE_INPUT__'')) | ConvertFrom-Json -DateKind String; [IO.File]::Create($config.stdout).Dispose(); [IO.File]::Create($config.stderr).Dispose(); exit 0'
    }
    $absoluteDeadline=[DateTimeOffset]::UtcNow.AddMinutes(4)
    $missingPrefix=Join-Path $root 'worker-without-child-receipt'
    $missingFailure=$null
    try { Invoke-BoundedChild @() @{} $missingPrefix | Out-Null }
    catch { $missingFailure=$_.Exception.Message }
    finally { Set-Item Function:Get-SmokeWorkerScript -Value $savedWorker }
    $missing=Get-Content -LiteralPath ($missingPrefix+'.process.json') -Raw | ConvertFrom-Json -DateKind String
    if ($null -eq $missingFailure -or $missing.ChildReceiptValid -or $missing.ProcessId -ne 0 -or
        !$missing.CleanupVerified -or $missing.ExitCode -ne 0) { throw 'Worker exit without a child PID receipt was not rejected cleanly.' }
    Write-Host 'PASS: successful empty worker without child PID evidence fails the actual wrapper closed.'
}
