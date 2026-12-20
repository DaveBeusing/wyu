#Requires -Version 7.2
<#
.SYNOPSIS
Runs the installed reference comparisons for Groundwork #211 (R09) and #212 (Orbit) in one unattended pass.

.DESCRIPTION
See docs/qualification/installed-reference-batch.md. The batch only orchestrates the existing, unchanged runners:
Measure-WyuR09.ps1 (FullSignScan versus ConservativeProof in the same installed R09 build, alternating pairs) and
Capture-NativeOrbitSmoke.ps1 (installed Orbit reference A/B/A/C without and with the opt-in normal cone). Every runner
keeps its own checks and limits. A failed step is recorded; later steps run only after confirmed cleanup.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $OutputDirectory,
    [Parameter(Mandatory)][string] $R09InstalledDirectory,
    [Parameter(Mandatory)][string] $R09InstallerManifest,
    [Parameter(Mandatory)][ValidatePattern('^[0-9A-Fa-f]{64}$')][string] $R09InstallerManifestSha256,
    [Parameter(Mandatory)][string] $OrbitExecutable,
    [Parameter(Mandatory)][string] $OrbitInstallerManifest,
    [Parameter(Mandatory)][ValidatePattern('^[0-9A-Fa-f]{64}$')][string] $OrbitInstallerManifestSha256,
    [Parameter(Mandatory)][string] $VerifierAssembly,
    # R09, Orbit; comma-separated also works with pwsh -File.
    [string[]] $Step = @('R09', 'Orbit'),
    [ValidateRange(1, 10)][int] $R09Pairs = 3,
    [ValidateRange(1, 50)][int] $R09Samples = 5,
    [ValidateSet('Overlap', 'AtHandoff')][string] $RecoveryMode = 'AtHandoff',
    [ValidateRange(5, 240)][int] $StepTimeoutMinutes = 45
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (!$IsWindows) { throw 'The installed comparisons need the Windows reference workstation.' }
$Step = @($Step | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if (!$Step.Count) { throw 'Select at least one step.' }
$Step = @($Step | Select-Object -Unique)
foreach ($name in $Step) { if ($name -notin 'R09', 'Orbit') { throw "Unknown step '$name'." } }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw "Use a new output directory: $out" }
$started = [DateTimeOffset]::UtcNow
New-Item -ItemType Directory -Path (Join-Path $out 'logs') -Force | Out-Null
$results = [ordered]@{}
$script:dispatchBlocked = $false

function Write-Step([string] $Text) { Write-Host ("[{0:HH:mm:ss}] {1}" -f [DateTime]::Now, $Text) }

# Fixed teardown bounds; no child execution allowance or native runner gate is increased.
function Complete-RunnerProcess($Process, [bool] $TimedOut, [Threading.Tasks.Task[]] $Copies) {
    $failure = $null; $exited = $false; $drained = $false
    try { if ($TimedOut) { $Process.Kill($true) } }
    catch { $failure = $_.Exception.Message }
    try { $exited = $Process.WaitForExit(5000) }
    catch { $failure = $_.Exception.Message }
    try { $drained = [Threading.Tasks.Task]::WaitAll($Copies, 2000) }
    catch { $failure = $_.Exception.Message }
    [ordered]@{ processExited = $exited; drainCompleted = $drained; cleanupConfirmed = ($exited -and $drained -and !$failure); failure = $failure }
}
function Get-RunnerStepStatus($Runs, [int] $Expected) {
    if (@($Runs).Count -ne $Expected -or @($Runs | Where-Object status -EQ 'INCOMPLETE').Count) { return 'INCOMPLETE' }
    if (@($Runs | Where-Object status -NE 'PASSED').Count) { return 'FAILED' }
    return 'COMPLETED'
}
function Get-BatchExitCode([string[]] $Selected, $Recorded) {
    foreach ($name in $Selected) {
        if (!$Recorded.Contains($name) -or $Recorded[$name].status -cne 'COMPLETED') { return 1 }
    }
    return 0
}
function Get-OrbitArguments([string] $Destination, [bool] $Cone) {
    $values = @('-InstalledExecutable', $OrbitExecutable, '-InstallerManifest', $OrbitInstallerManifest,
        '-ExpectedInstallerManifestSha256', $OrbitInstallerManifestSha256, '-VerifierAssembly', $VerifierAssembly,
        '-OutputDirectory', $Destination, '-Adapter', 'hardware', '-Material', 'vertex', '-RouteTrace', '-ReferenceExtent',
        '-DeadlineUtc', [DateTimeOffset]::UtcNow.AddMinutes(40).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"))
    if ($Cone) { $values += '-NormalCone' }
    return $values
}

# Raw pipes stream to files from launch, retaining partial output even if teardown is incomplete.
function Invoke-Runner([string] $Name, [string] $Script, [string[]] $Arguments) {
    $log = Join-Path $out "logs/$Name.log"
    if ($script:dispatchBlocked) {
        return [ordered]@{ step=$Name; status='INCOMPLETE'; exit='NOT_RUN'; minutes=0; log=$null; cleanupConfirmed=$false; failure='Earlier runner cleanup is uncertain; dispatch stopped.' }
    }
    $start = [Diagnostics.ProcessStartInfo]::new((Get-Process -Id $PID).Path)
    foreach ($argument in @('-NoProfile', '-File', (Join-Path $PSScriptRoot $Script)) + $Arguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = (Split-Path -Parent $PSScriptRoot)
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true; $start.UseShellExecute = $false
    $watch = [Diagnostics.Stopwatch]::StartNew(); Write-Step $Name
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $cancel = [Threading.CancellationTokenSource]::new()
    $output = $null; $errors = $null; $copies = @(); $launched = $false; $timedOut = $false
    $exit = 'START_FAILED'; $failure = $null
    $settlement = [ordered]@{ processExited=$true; drainCompleted=$true; cleanupConfirmed=$true; failure=$null }
    try {
        $output = [IO.File]::Open((Join-Path $out "logs/$Name.stdout"), 'CreateNew', 'Write', 'Read')
        $errors = [IO.File]::Open((Join-Path $out "logs/$Name.stderr"), 'CreateNew', 'Write', 'Read')
        $launched = $process.Start()
        if (!$launched) { throw 'Runner failed to start.' }
        $copies += $process.StandardOutput.BaseStream.CopyToAsync($output, $cancel.Token)
        $copies += $process.StandardError.BaseStream.CopyToAsync($errors, $cancel.Token)
        $timedOut = !$process.WaitForExit([int][TimeSpan]::FromMinutes($StepTimeoutMinutes).TotalMilliseconds)
        $exit = if ($timedOut) { 'TIMEOUT' } else { [string]$process.ExitCode }
    } catch { $failure = $_.Exception.Message }
    finally {
        if ($launched) {
            # Exceptions before observing exit also require cancellation of the owned process tree.
            $settlement = Complete-RunnerProcess $process ($timedOut -or $null -ne $failure) ([Threading.Tasks.Task[]]$copies)
            if (!$settlement.cleanupConfirmed) {
                $script:dispatchBlocked = $true
                try { $cancel.Cancel() } catch { $settlement.failure = $_.Exception.Message }
                foreach ($reader in @($process.StandardOutput, $process.StandardError)) {
                    try { $reader.Dispose() } catch { $settlement.failure = $_.Exception.Message }
                }
                try { [void][Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]$copies, 1000) } catch { }
            }
        }
        foreach ($owned in @($output, $errors, $cancel, $process)) {
            if ($null -eq $owned) { continue }
            try { $owned.Dispose() }
            catch { $settlement.cleanupConfirmed = $false; $settlement.failure = $_.Exception.Message; $script:dispatchBlocked = $true }
        }
    }
    $status = if (!$settlement.cleanupConfirmed) { 'INCOMPLETE' } elseif ($exit -ceq '0' -and !$failure) { 'PASSED' } else { 'FAILED' }
    $record = [ordered]@{ step=$Name; status=$status; exit=$exit; minutes=[Math]::Round($watch.Elapsed.TotalMinutes,1); log=$log
        stdout=(Join-Path $out "logs/$Name.stdout"); stderr=(Join-Path $out "logs/$Name.stderr")
        cleanupConfirmed=$settlement.cleanupConfirmed; processExited=$settlement.processExited; drainCompleted=$settlement.drainCompleted
        failure=$failure; cleanupFailure=$settlement.failure; timedOut=$timedOut }
    $record | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $log -Encoding utf8
    Write-Step "$Name -> $status"
    return $record
}

$machine = [ordered]@{
    schema = 'wyu-installed-reference-batch-v1'; started = $started.ToString('o'); steps = $Step
    wyuCommit = (& git -C (Split-Path -Parent $PSScriptRoot) rev-parse HEAD).Trim()
    scriptSha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
    r09InstallerManifestSha256 = $R09InstallerManifestSha256.ToUpperInvariant(); orbitInstallerManifestSha256 = $OrbitInstallerManifestSha256.ToUpperInvariant()
    orbitReferenceExtent = $true; orbitWidth = 1920; orbitHeight = 1080
    r09Pairs = $R09Pairs; r09Samples = $R09Samples; recoveryMode = $RecoveryMode
    cpu = @(Get-CimInstance Win32_Processor | ForEach-Object { $_.Name.Trim() })
    gpus = @(Get-CimInstance Win32_VideoController | ForEach-Object { [ordered]@{ name = $_.Name; driver = $_.DriverVersion } })
    powerScheme = (& powercfg /getactivescheme) -join ' '
}
$machine | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'machine.json') -Encoding utf8

try {
    if ('R09' -in $Step) {
        # Groundwork #211: same installed binary, only the density interval mode differs. Odd pairs start with the control.
        $runs = for ($pair = 1; $pair -le $R09Pairs; $pair++) {
            $order = if ($pair % 2 -eq 1) { 'FullSignScan', 'ConservativeProof' } else { 'ConservativeProof', 'FullSignScan' }
            foreach ($mode in $order) {
                $run = Invoke-Runner "r09-pair-$pair-$mode" 'Measure-WyuR09.ps1' @(
                    '-InstalledDirectory', $R09InstalledDirectory, '-ManifestPath', $R09InstallerManifest,
                    '-ExpectedManifestSha256', $R09InstallerManifestSha256, '-OutputDirectory', (Join-Path $out "r09/pair-$pair-$mode"),
                    '-Samples', $R09Samples, '-Adapter', 'hardware', '-RecoveryMode', $RecoveryMode,
                    '-UploadLatencyTrace', '-DensityIntervalMode', $mode)
                $run['pair'] = $pair; $run['densityIntervalMode'] = $mode
                $run
            }
        }
        $results['R09'] = [ordered]@{ issue = 'Groundwork #211'; status = (Get-RunnerStepStatus $runs ($R09Pairs * 2))
            runs = @($runs); note = 'Compare summary.csv per pair: worker, upload release-to-observed-ready and route intervals. The 50 ms gates are unchanged.' }
    }
    if ('Orbit' -in $Step) {
        # Groundwork #212: installed A/B/A/C; the second capture enables the normal cone only in the Horizon arm.
        # The capture runner requires 225 s per child (four arms, capture plus verification) before it starts; 40 min leaves margin.
        $runs = foreach ($cone in $false, $true) {
            $name = if ($cone) { 'orbit-abac-normal-cone' } else { 'orbit-abac-horizon' }
            $arguments = @(Get-OrbitArguments (Join-Path $out "orbit/$name") $cone)
            $run = Invoke-Runner $name 'Capture-NativeOrbitSmoke.ps1' $arguments
            $run['normalCone'] = $cone; $run['referenceExtent'] = $true; $run['width'] = 1920; $run['height'] = 1080
            $run
        }
        $results['Orbit'] = [ordered]@{ issue = 'Groundwork #212'; status = (Get-RunnerStepStatus $runs 2)
            runs = @($runs); note = 'Each capture verifies every native group decision against the source-triangle oracle (back-facing groups included). Compare submitted triangles and route timing of the C arm between the two captures.' }
    }
}
finally {
    $summary = [ordered]@{ schema = 'wyu-installed-reference-batch-summary-v1'; started = $started.ToString('o')
        finished = [DateTimeOffset]::UtcNow.ToString('o'); results = $results
        exitCode = (Get-BatchExitCode $Step $results); dispatchBlocked = $script:dispatchBlocked
        cleanupBoundsMilliseconds = @{ processExit=5000; drain=2000; cancellationDrain=1000 }
        notRun = 'WP16 installed prop route (#114): needs its own diagnostic-roots configuration; not part of this batch.'
        qualification = 'Collected evidence only; no limit, gate or activation changes.' }
    $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'summary.json') -Encoding utf8
    $manifest = Get-ChildItem -LiteralPath $out -Recurse -File | Where-Object { $_.Name -ne 'sha256-manifest.json' } |
        ForEach-Object { [ordered]@{ path = [IO.Path]::GetRelativePath($out, $_.FullName); sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } }
    @($manifest) | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $out 'sha256-manifest.json') -Encoding utf8
    foreach ($key in $results.Keys) { Write-Host ("{0,-6} {1,-10} {2}" -f $key, $results[$key].status, $results[$key].issue) }
    Write-Step "Summary: $(Join-Path $out 'summary.json')"
}

exit (Get-BatchExitCode $Step $results)
