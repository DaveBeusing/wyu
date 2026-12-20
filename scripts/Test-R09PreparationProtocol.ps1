$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# Actual first native detail attempt is kept byte-exact and remains failed/uncredited.
# These tests parse its full raw protocol offline; they do not launch a client or grant timing acceptance.
$tokens=$null; $errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Measure-WyuR09.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){ throw ($errors -join "`n") }
foreach($definition in $ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.FunctionDefinitionAst]
}) { . ([scriptblock]::Create($definition.Extent.Text)) }
foreach($name in 'r09GpuOwners','r09OptionalGpuOwners','r09RendererPhases','r09RecoveryPhases') {
    $assignment=@($ast.EndBlock.Statements | Where-Object {
        $_ -is [Management.Automation.Language.AssignmentStatementAst] -and $_.Left.Extent.Text -ceq ('$'+$name)
    })
    if($assignment.Count -ne 1){ throw "Missing actual protocol constant: $name" }
    . ([scriptblock]::Create($assignment[0].Extent.Text))
}
$TwilightPressure=$false; $IndependentTextureCopy=$false; $PressureComposition='far-horizon'
$RecoveryMode='AtHandoff'; $DensityIntervalMode='FullSignScan'; $OrbitMeshes='baseline'
$RequireEarlyColdFallback=$false; $RequireRecoveryColdFallback=$false; $RequireRecoveryMeshRebuild=$false
$r09UploadTraceDecoderPath=Join-Path $PSScriptRoot 'Read-R09UploadLatency.ps1'
$r09UploadTraceDecoderSha256=(Get-FileHash -LiteralPath $r09UploadTraceDecoderPath).Hash
$r09PreparationTraceDecoderPath=Join-Path $PSScriptRoot 'Read-R09PreparationLatency.ps1'
$r09PreparationTraceDecoderSha256=(Get-FileHash -LiteralPath $r09PreparationTraceDecoderPath).Hash
$fixture=Join-Path $PSScriptRoot 'fixtures/r09-preparation-retry.stdout'
if((Get-FileHash -LiteralPath $fixture).Hash -cne '4D755F0243B389413E7E5F60EE3D36D515C5A338A3E06F349CC3514A2C3E9EA4'){ throw 'Original preparation fixture changed.' }
$lines=[IO.File]::ReadAllLines($fixture)
$script:passed=0
function Assert-PreparationProtocolRejected([scriptblock]$Action,[string]$Case) {
    $rejected=$false
    try { & $Action | Out-Null } catch { $rejected=$true }
    if(!$rejected){ throw "Protocol accepted invalid detail: $Case" }
    $script:passed++
}
$parsed=Read-Measurements $lines 'Retry' 0 $true $true
if($parsed.Intervals.Count -ne 85 -or $parsed.UploadLatencyTrace.Count -ne 3 -or $parsed.PreparationTrace.Count -ne 3){
    throw 'Full native protocol did not retain all original measurements.'
}
foreach($detail in $parsed.PreparationTrace) {
    $original=@($parsed.Intervals | Where-Object { $_.Path -ceq $detail.Path -and $_.Phase -ceq 'held-upload-release-to-ready' })
    if($original.Count -ne 1 -or [math]::Abs($detail.OriginalTotalMs-$original[0].Milliseconds) -gt .0000001 -or
        $detail.Cohort -cne 'Retry' -or $detail.Run -ne 0 -or !$detail.Warmup){ throw 'Original endpoint or provenance changed.' }
}
$script:passed++
Assert-PreparationProtocolRejected { Read-Measurements $lines 'Retry' 0 } 'default rejects new family'
Assert-PreparationProtocolRejected { Read-Measurements $lines 'Retry' 0 $true } 'v1 opt-in rejects new family'
Assert-PreparationProtocolRejected { Read-Measurements $lines 'Retry' 0 $false $true } 'detail requires original trace'
$noDetails=@($lines | Where-Object { !$_.StartsWith('WYU R09 PREPARATION',[StringComparison]::Ordinal) })
Assert-PreparationProtocolRejected { Read-Measurements $noDetails 'Retry' 0 $true $true } 'missing all detail'
$legacy=Read-Measurements $noDetails 'Retry' 0 $true
if($legacy.Intervals.Count -ne 85 -or $legacy.PSObject.Properties.Name -contains 'PreparationTrace'){ throw 'Legacy parser behavior changed.' }
$script:passed++
$details=@($lines | Where-Object { $_.StartsWith('WYU R09 PREPARATION',[StringComparison]::Ordinal) })
$missing=@($lines | Where-Object { $_ -cne $details[0] })
Assert-PreparationProtocolRejected { Read-Measurements $missing 'Retry' 0 $true $true } 'missing one detail'
Assert-PreparationProtocolRejected { Read-Measurements ($lines+$details[0]) 'Retry' 0 $true $true } 'duplicate detail'
Assert-PreparationProtocolRejected { Read-Measurements ($lines -creplace 'PREPARATION v2','PREPARATION v3') 'Retry' 0 $true $true } 'unknown detail version'
Assert-PreparationProtocolRejected { Read-Measurements ($lines+$details[0].Replace('PREPARATION v2','UNDECLARED v1')) 'Retry' 0 $true $true } 'new opt-in does not admit unknown families'
Assert-PreparationProtocolRejected { Read-Measurements ($lines+$details[0].Substring(0,$details[0].Length-1)) 'Retry' 0 $true $true } 'malformed detail'
$foreign=@($lines | ForEach-Object { if($_ -ceq $details[0]) { $_ -creplace '"RendererEpoch":[0-9]+','"RendererEpoch":999' } else { $_ } })
Assert-PreparationProtocolRejected { Read-Measurements $foreign 'Retry' 0 $true $true } 'foreign detail'
$partial=@($lines | ForEach-Object { if($_ -ceq $details[0]) { $_ -creplace '"Complete":true','"Complete":false' } else { $_ } })
Assert-PreparationProtocolRejected { Read-Measurements $partial 'Retry' 0 $true $true } 'partial detail'
$goodHash=$r09PreparationTraceDecoderSha256
$r09PreparationTraceDecoderSha256='0'*64
Assert-PreparationProtocolRejected { Read-Measurements $lines 'Retry' 0 $true $true } 'decoder digest mismatch'
$r09PreparationTraceDecoderSha256=$goodHash
Write-Host "Detailed R09 full protocol: $script:passed cases passed; 85 original intervals, 3 upload and 3 detail records retained."
