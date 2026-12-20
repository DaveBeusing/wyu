# Offline controls only: parse actual function extents; no runner/client/native process is started.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$runner = Join-Path $PSScriptRoot 'Measure-InstalledReferenceBatch.ps1'
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
foreach ($name in 'Complete-RunnerProcess','Get-RunnerStepStatus','Get-BatchExitCode','Get-OrbitArguments','Invoke-Runner') {
    $functions = @($ast.FindAll({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst]}, $true) | Where-Object Name -EQ $name)
    if ($functions.Count -ne 1) { throw "Expected one actual function: $name" }
    . ([scriptblock]::Create($functions[0].Extent.Text))
}
function Require([bool]$Value, [string]$Message) { if (!$Value) { throw $Message } }
function Fake-Process([bool]$Exited, [bool]$KillThrows = $false) {
    $value = [pscustomobject]@{Exited=$Exited; KillThrows=$KillThrows; Kills=0; WaitMilliseconds=0}
    $value | Add-Member ScriptMethod Kill {param($tree) $this.Kills++; if (!$tree) { throw 'Tree cleanup required.' }; if ($this.KillThrows) { throw 'Injected kill failure.' }}
    $value | Add-Member ScriptMethod WaitForExit {param($milliseconds) $this.WaitMilliseconds=$milliseconds; return $this.Exited}
    return $value
}
$completed = [Threading.Tasks.Task]::CompletedTask
$process = Fake-Process $true
$result = Complete-RunnerProcess $process $false @($completed,$completed)
Require ($result.cleanupConfirmed -and $process.Kills -eq 0 -and $process.WaitMilliseconds -eq 5000) 'Normal settlement changed.'
$process = Fake-Process $true
$result = Complete-RunnerProcess $process $true @($completed,$completed)
Require ($result.cleanupConfirmed -and $process.Kills -eq 1) 'Timeout did not clean the owned tree.'
$process = Fake-Process $false $true
$result = Complete-RunnerProcess $process $true @($completed,$completed)
Require (!$result.cleanupConfirmed -and !$result.processExited -and $result.failure) 'Unsettled kill failure was accepted.'
$result = Complete-RunnerProcess (Fake-Process $true $true) $true @($completed,$completed)
Require (!$result.cleanupConfirmed -and $result.failure) 'Kill failure was hidden by a later exited observation.'
$pending = [Threading.Tasks.TaskCompletionSource[bool]]::new()
try {
    $result = Complete-RunnerProcess (Fake-Process $true) $false @($completed,$pending.Task)
    Require (!$result.cleanupConfirmed -and !$result.drainCompleted) 'Pending output drain was accepted.'
} finally { $pending.TrySetCanceled() | Out-Null }
$faulted = [Threading.Tasks.Task]::FromException([InvalidOperationException]::new('Injected drain failure.'))
$result = Complete-RunnerProcess (Fake-Process $true) $false @($completed,$faulted)
Require (!$result.cleanupConfirmed -and $result.failure) 'Faulted drain was accepted.'
Require ((Get-RunnerStepStatus @(@{status='PASSED'},@{status='PASSED'}) 2) -ceq 'COMPLETED') 'Complete step rejected.'
Require ((Get-RunnerStepStatus @(@{status='PASSED'}) 2) -ceq 'INCOMPLETE') 'Missing run accepted.'
Require ((Get-RunnerStepStatus @(@{status='PASSED'},@{status='INCOMPLETE'}) 2) -ceq 'INCOMPLETE') 'Cleanup uncertainty accepted.'
Require ((Get-RunnerStepStatus @(@{status='FAILED'},@{status='PASSED'}) 2) -ceq 'FAILED') 'Failed run accepted.'
$recorded = [ordered]@{R09=@{status='COMPLETED'}; Orbit=@{status='COMPLETED'}}
Require ((Get-BatchExitCode @('R09','Orbit') $recorded) -eq 0) 'Complete batch failed.'
$recorded.Orbit.status='FAILED'
Require ((Get-BatchExitCode @('R09','Orbit') $recorded) -eq 1) 'Failed batch returned success.'
$recorded.Remove('Orbit')
Require ((Get-BatchExitCode @('R09','Orbit') $recorded) -eq 1) 'Missing selected step returned success.'
$OrbitExecutable='fixture.exe'; $OrbitInstallerManifest='fixture.json'; $OrbitInstallerManifestSha256='0'*64; $VerifierAssembly='fixture.dll'
foreach ($cone in $false,$true) {
    $values = @(Get-OrbitArguments 'fixture-output' $cone)
    Require (@($values | Where-Object { $_ -ceq '-ReferenceExtent' }).Count -eq 1) 'Reference extent was not forwarded exactly once.'
    Require (($values -ccontains '-NormalCone') -eq $cone) 'Normal-cone arm selection changed.'
}
$out = Join-Path ([IO.Path]::GetTempPath()) ('wyu-batch-no-dispatch-' + [guid]::NewGuid().ToString('N'))
$script:dispatchBlocked=$true
$result = Invoke-Runner 'must-not-start' 'nonexistent.ps1' @()
Require ($result.status -ceq 'INCOMPLETE' -and $result.exit -ceq 'NOT_RUN' -and !(Test-Path -LiteralPath $out)) 'Uncertain cleanup did not prevent dispatch.'
Write-Output 'PASSED: installed batch offline extent, aggregate status, bounded settlement and dispatch-stop controls; no application launched.'
