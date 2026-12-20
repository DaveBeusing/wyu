$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Load actual definitions and the original summary expressions without invoking
# the runner entry point, starting applications, or repeating other test suites.
$tokens=$null; $errors=$null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Measure-WyuR09.ps1'), [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors -join "`n") }
foreach ($definition in $ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.FunctionDefinitionAst]
}) { . ([scriptblock]::Create($definition.Extent.Text)) }
foreach ($name in 'r09GpuOwners','r09OptionalGpuOwners','r09RendererPhases','r09RecoveryPhases') {
    $assignments = @($ast.EndBlock.Statements | Where-Object {
        $_ -is [Management.Automation.Language.AssignmentStatementAst] -and $_.Left.Extent.Text -ceq ('$' + $name)
    })
    if ($assignments.Count -ne 1) { throw "Expected exactly one actual protocol constant: $name" }
    . ([scriptblock]::Create($assignments[0].Extent.Text))
}
$TwilightPressure=$false; $IndependentTextureCopy=$false; $PressureComposition='far-horizon'
$RecoveryMode='AtHandoff'; $DensityIntervalMode='ConservativeProof'; $OrbitMeshes='baseline'
$RequireEarlyColdFallback=$false; $RequireRecoveryColdFallback=$false; $RequireRecoveryMeshRebuild=$false
$r09UploadTraceDecoderPath = Join-Path $PSScriptRoot 'Read-R09UploadLatency.ps1'
$r09UploadTraceDecoderSha256 = (Get-FileHash -LiteralPath $r09UploadTraceDecoderPath).Hash
$fixture = Join-Path $PSScriptRoot 'fixtures/r09-stock-retry-latency.stdout'
if ((Get-FileHash -LiteralPath $fixture).Hash -cne '7C609F054CAA5BFAB2BB96AB72F86E7D94B97A777A4248BCCC6EE60863ACEEF8') {
    throw 'Original Stock Retry latency fixture bytes changed.'
}
$lines = [IO.File]::ReadAllLines($fixture)
$parsed = Read-Measurements $lines 'Retry' 4
$rows = $parsed.Intervals
foreach ($name in 'ceilings','summary') {
    $assignmentName = '$' + $name
    $assignments = @($ast.FindAll({ param($node)
        $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -ceq $assignmentName
    }, $true))
    if ($assignments.Count -ne 1) { throw "Expected exactly one actual summary assignment: $name" }
    . ([scriptblock]::Create($assignments[0].Extent.Text))
}
$failures = @($summary | Where-Object { $_.AboveProposedLimit -gt 0 })
if ($failures.Count -ne 2) { throw 'Original latency summary no longer reports exactly two failing samples.' }
foreach ($expected in @(@{Path='Movement'; Milliseconds=134.6177}, @{Path='FirstEdit'; Milliseconds=72.4709})) {
    $actual = @($failures | Where-Object { $_.Path -ceq $expected.Path -and $_.Phase -ceq 'held-upload-release-to-ready' })
    if ($actual.Count -ne 1 -or $actual[0].ProposedLimitMs -ne 50 -or $actual[0].AboveProposedLimit -ne 1 -or
        $actual[0].Samples -ne 1 -or [Math]::Abs($actual[0].MaxMs - $expected.Milliseconds) -gt 0.0000001) {
        throw "Original $($expected.Path) failure or unchanged 50ms gate was lost."
    }
}
# Old evidence has no new native stamps. Diagnostic opt-in must fail closed;
# never synthesize an apparent trace or retroactively qualify this run.
$rejected=$false
try { Read-Measurements $lines 'Retry' 4 $true | Out-Null } catch { $rejected=$true }
if (!$rejected) { throw 'Historical log without native upload traces was accepted as traced evidence.' }
Write-Host 'PASS: 2 actual historical R09 latency cases; Movement=134.6177ms, FirstEdit=72.4709ms, unchanged limit=50ms; missing diagnostics rejected; no native client launched.'
