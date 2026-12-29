$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
# Definitions only: no measurement entry point, process or native engine is invoked.
$tokens=$null; $errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Measure-WyuR09.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw ($errors -join "`n")}
foreach($definition in $ast.EndBlock.Statements | Where-Object {$_ -is [Management.Automation.Language.FunctionDefinitionAst]}){
    . ([scriptblock]::Create($definition.Extent.Text))
}
foreach($name in 'r09GpuOwners','r09OptionalGpuOwners','r09RendererPhases','r09RecoveryPhases'){
    $assignment=@($ast.EndBlock.Statements | Where-Object {$_ -is [Management.Automation.Language.AssignmentStatementAst] -and $_.Left.Extent.Text -ceq ('$'+$name)})
    if($assignment.Count -ne 1){throw "Missing protocol constant: $name"}
    . ([scriptblock]::Create($assignment[0].Extent.Text))
}
$TwilightPressure=$false; $IndependentTextureCopy=$false; $PressureComposition='far-horizon'
$RecoveryMode='AtHandoff'; $DensityIntervalMode='FullSignScan'; $OrbitMeshes='baseline'
$RequireEarlyColdFallback=$false; $RequireRecoveryColdFallback=$false; $RequireRecoveryMeshRebuild=$false
$r09UploadTraceDecoderPath=Join-Path $PSScriptRoot 'Read-R09UploadLatency.ps1'
$r09UploadTraceDecoderSha256=(Get-FileHash -LiteralPath $r09UploadTraceDecoderPath).Hash
$r09PreparationTraceDecoderPath=Join-Path $PSScriptRoot 'Read-R09PreparationLatency.ps1'
$r09PreparationTraceDecoderSha256=(Get-FileHash -LiteralPath $r09PreparationTraceDecoderPath).Hash
$r09ReadinessObserverDecoderPath=Join-Path $PSScriptRoot 'Read-R09ReadinessObserver.ps1'
$r09ReadinessObserverDecoderSha256=(Get-FileHash -LiteralPath $r09ReadinessObserverDecoderPath).Hash
Import-R09ReadinessObserverDecoder $r09ReadinessObserverDecoderPath $r09ReadinessObserverDecoderSha256
$fixture=Join-Path $PSScriptRoot 'fixtures/r09-readiness-observer-retry.stdout'
$log=Read-R09ObserverLog $fixture
if($log.RawSha256 -cne 'E8A8F09F0CBB20CBBB9F3A392C614D470E801813C69CD971A71FE4FDB0D5EB81'){throw 'Observer fixture changed.'}
$lines=$log.Lines
$script:passed=0
function Reject-ObserverProtocol([scriptblock]$Action,[string]$Case,[string]$ExpectedPattern=''){
    $rejected=$false;try{& $Action | Out-Null}catch{
        if($ExpectedPattern -and $_.Exception.Message -cnotmatch $ExpectedPattern){throw "Wrong rejection for ${Case}: $($_.Exception.Message)"}
        $rejected=$true
    }
    if(!$rejected){throw "Protocol accepted $Case"};$script:passed++
}
$parsed=Read-Measurements $lines 'Retry' 0 $true $true $true
$clean=@($lines | Where-Object {!$_.StartsWith('WYU R09 OBSERVER',[StringComparison]::Ordinal)})
$legacy=Read-Measurements $clean 'Retry' 0 $true $true
if($lines.Count-$clean.Count -ne 3 -or $parsed.ReadinessObserverTrace.Count -ne 3 -or
    $parsed.Intervals.Count -ne $legacy.Intervals.Count){throw 'Observer changed original interval inventory.'}
# Every original field and endpoint must be identical, not only the new diagnostics.
foreach($property in $legacy.PSObject.Properties.Name){
    $sort=if($property -ceq 'Intervals'){@('Path','Phase')}else{@('Path','Role','Point','Owner','Qpc','Phase')}
    $left=ConvertTo-Json -InputObject @($legacy.$property | Sort-Object -Property $sort) -Depth 30 -Compress
    $right=ConvertTo-Json -InputObject @($parsed.$property | Sort-Object -Property $sort) -Depth 30 -Compress
    if($left -cne $right){throw "Original protocol changed: $property"}
}
# Use the actual runner's summary expressions to retain all 12 numeric decisions.
$summaryAssignments=$ast.FindAll({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and
    $node.Left.Extent.Text -cin @('$ceilings','$summary')},$true)
if($summaryAssignments.Count -ne 2){throw 'Expected actual ceilings and summary assignments.'}
$decisions=@()
foreach($candidate in $legacy,$parsed){
    $rows=@($candidate.Intervals | ForEach-Object {$copy=$_.PSObject.Copy();$copy.Warmup=$false;$copy})
    foreach($assignment in $summaryAssignments){. ([scriptblock]::Create($assignment.Extent.Text))}
    $numeric=@($summary | Where-Object {$null -ne $_.ProposedLimitMs} | Sort-Object Cohort,Path,Phase)
    if($numeric.Count -ne 12){throw 'Expected all 12 unchanged numeric decisions.'}
    $decisions+=ConvertTo-Json -InputObject $numeric -Depth 8 -Compress
}
if($decisions[0] -cne $decisions[1]){throw 'Observer changed numeric acceptance.'};$script:passed++
foreach($record in $parsed.ReadinessObserverTrace){
    if(!$record.Instrumented -or !$record.Warmup -or $record.Run -ne 0 -or $record.Cohort -cne 'Retry' -or
        $record.Qualification -cne 'BLOCKED' -or $record.HistoricalFailuresResolved){throw 'Observer scope/provenance changed.'}
}
$script:passed++
# The full parse above has validated all three preparation/upload records. Strip
# only preparation records to prove observer requires upload, not preparation.
$withoutPreparation=@($lines | Where-Object {$_ -cnotmatch '^WYU R09 PREPARATION v2 \{.*\}$'})
if($parsed.PreparationTrace.Count -ne 3 -or $lines.Count-$withoutPreparation.Count -ne 3){throw 'Expected three validated preparation records.'}
$uploadObserver=Read-Measurements $withoutPreparation 'Retry' 0 $true $false $true
if($uploadObserver.ReadinessObserverTrace.Count -ne 3 -or $uploadObserver.PSObject.Properties.Name -contains 'PreparationTrace'){
    throw 'Upload plus observer unexpectedly requires preparation.'
}
$script:passed++
$observerOnly=@($withoutPreparation | Where-Object {$_ -cnotmatch '^WYU R09 UPLOADTRACE v1 \{.*\}$'})
if($parsed.UploadLatencyTrace.Count -ne 3 -or $withoutPreparation.Count-$observerOnly.Count -ne 3){throw 'Expected three validated upload records.'}
Reject-ObserverProtocol {Read-Measurements $observerOnly 'Retry' 0} 'default observer family' '^Malformed R09 record: WYU R09 OBSERVER'
Reject-ObserverProtocol {Read-Measurements $withoutPreparation 'Retry' 0 $true} 'upload-only observer family' '^Malformed R09 record: WYU R09 OBSERVER'
Reject-ObserverProtocol {Read-Measurements $withoutPreparation 'Retry' 0 $false $false $true} 'observer without upload' '^Readiness observation requires original upload traces\.$'
Reject-ObserverProtocol {Read-Measurements $clean 'Retry' 0 $true $true $true} 'missing observers' '^Expected exactly three readiness observer paths\.$'
$first=@($lines | Where-Object {$_.StartsWith('WYU R09 OBSERVER',[StringComparison]::Ordinal)})[0]
Reject-ObserverProtocol {Read-Measurements ($lines+$first) 'Retry' 0 $true $true $true} 'duplicate observer' '^Invalid or duplicate observer path\.$'
Reject-ObserverProtocol {Read-Measurements ($lines -creplace 'OBSERVER v1','OBSERVER v2') 'Retry' 0 $true $true $true} 'future observer' '^Unsupported readiness observer record\.$'
Reject-ObserverProtocol {Read-Measurements ($lines+'WYU R09 FUTURE v1 {}') 'Retry' 0 $true $true $true} 'foreign family' '^Malformed R09 record: WYU R09 FUTURE'
$goodHash=$r09ReadinessObserverDecoderSha256
$r09ReadinessObserverDecoderSha256='0'*64
Reject-ObserverProtocol {Read-Measurements $lines 'Retry' 0 $true $true $true} 'source hash mismatch' '^Readiness observer decoder digest mismatch\.$'
$r09ReadinessObserverDecoderSha256=$goodHash
Reject-ObserverProtocol {Import-R09ReadinessObserverDecoder 'relative.ps1' $goodHash} 'relative helper'
Reject-ObserverProtocol {Import-R09ReadinessObserverDecoder '\\server\share\helper.ps1' $goodHash} 'UNC helper'
# Explicit child opt-in and inherited scrubbing are inspected in the actual launcher AST.
$invoke=@($ast.EndBlock.Statements | Where-Object {$_ -is [Management.Automation.Language.FunctionDefinitionAst] -and $_.Name -ceq 'Invoke-Measurement'})[0].Extent.Text
if($invoke -cnotmatch "'WYU_R09_OBSERVER_TRACE'" -or $invoke -cnotmatch 'if \(\$ReadinessObserverTrace\) \{ \$start.Environment\[''WYU_R09_OBSERVER_TRACE''\] = ''1'' \}'){
    throw 'Observer child opt-in/scrubbing missing.'
}
# Newer engines also report the Optical owner. Accepted only when present at every checkpoint; other names stay rejected.
$optical=@(foreach($line in $lines){$line
    if($line -cmatch '^WYU R09 GPU (\S+) (\S+) TextureStaging '){"WYU R09 GPU $($Matches[1]) $($Matches[2]) Optical 0 0 0 0 0 0"}})
if(($optical.Count-$lines.Count) -ne 7){throw 'Expected one Optical record per checkpoint.'}
$withOptical=Read-Measurements $optical 'Retry' 0 $true $true $true
if($withOptical.Intervals.Count -ne $parsed.Intervals.Count){throw 'Optical owner changed the interval inventory.'};$script:passed++
$partial=@($optical | Where-Object {$_ -cne 'WYU R09 GPU Recovery held Optical 0 0 0 0 0 0'})
Reject-ObserverProtocol {Read-Measurements $partial 'Retry' 0 $true $true $true} 'Optical missing at one checkpoint'
$unknown=@($optical | ForEach-Object {$_ -creplace ' Optical ',' Unknown '})
Reject-ObserverProtocol {Read-Measurements $unknown 'Retry' 0 $true $true $true} 'unknown GPU owner' 'Invalid or duplicate GPU owner record'
# SceneColor is emitted by the existing engine alongside Optical, including zero allocations.
$sceneColor=@(foreach($line in $optical){$line
    if($line -cmatch '^WYU R09 GPU (\S+) (\S+) TextureStaging '){"WYU R09 GPU $($Matches[1]) $($Matches[2]) SceneColor 0 0 0 0 0 0"}})
if(($sceneColor.Count-$optical.Count) -ne 7){throw 'Expected one SceneColor record per checkpoint.'}
$withSceneColor=Read-Measurements $sceneColor 'Retry' 0 $true $true $true
# Zero-valued optional ownership must leave every existing field and decision identical.
foreach($property in $withOptical.PSObject.Properties.Name){
    $sort=if($property -ceq 'Intervals'){@('Path','Phase')}else{@('Path','Role','Point','Owner','Qpc','Phase')}
    $expected=@($withOptical.$property)
    $actual=@($withSceneColor.$property)
    if($property -ceq 'GpuOwners'){$actual=@($actual | Where-Object Owner -CNE 'SceneColor')}
    if((ConvertTo-Json -InputObject @($expected | Sort-Object -Property $sort) -Depth 30 -Compress) -cne
        (ConvertTo-Json -InputObject @($actual | Sort-Object -Property $sort) -Depth 30 -Compress)){
        throw "SceneColor changed existing protocol fields: $property"
    }
}
$rows=@($withSceneColor.Intervals | ForEach-Object {$copy=$_.PSObject.Copy();$copy.Warmup=$false;$copy})
foreach($assignment in $summaryAssignments){. ([scriptblock]::Create($assignment.Extent.Text))}
$numeric=@($summary | Where-Object {$null -ne $_.ProposedLimitMs} | Sort-Object Cohort,Path,Phase)
if($numeric.Count -ne 12 -or (ConvertTo-Json -InputObject $numeric -Depth 8 -Compress) -cne $decisions[0]){
    throw 'SceneColor changed the twelve numeric decisions.'
}
$script:passed++
$partialSceneColor=@($sceneColor | Where-Object {$_ -cne 'WYU R09 GPU Recovery held SceneColor 0 0 0 0 0 0'})
Reject-ObserverProtocol {Read-Measurements $partialSceneColor 'Retry' 0 $true $true $true} 'SceneColor missing at one checkpoint' '^Expected two resource checkpoints per path and one shutdown checkpoint\.$'
Reject-ObserverProtocol {Read-Measurements ($sceneColor+'WYU R09 GPU Movement held SceneColor 0 0 0 0 0 0') 'Retry' 0 $true $true $true} 'duplicate SceneColor owner' 'Invalid or duplicate GPU owner record'
$unknownSceneColor=@($sceneColor | ForEach-Object {$_ -creplace ' SceneColor ',' Unknown '})
Reject-ObserverProtocol {Read-Measurements $unknownSceneColor 'Retry' 0 $true $true $true} 'unknown owner replacing SceneColor' 'Invalid or duplicate GPU owner record'
Write-Host "R09 readiness observer protocol: $script:passed cases passed; unchanged original fields and 12 numeric decisions. Diagnostic only."
$largeHelper=Join-Path ([IO.Path]::GetTempPath()) ('r09-observer-large-helper-'+[guid]::NewGuid().ToString('N')+'.ps1')
$largeStream=[IO.File]::Open($largeHelper,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
try{$largeStream.SetLength(1048577)}finally{$largeStream.Dispose()}
try{Reject-ObserverProtocol {Import-R09ReadinessObserverDecoder $largeHelper (Get-FileHash -LiteralPath $largeHelper).Hash} 'helper byte bound'}
finally{[IO.File]::Delete($largeHelper)}
Write-Host "R09 readiness observer protocol complete: $script:passed; no app or qualification."
