#Requires -Version 7.2
<#
.SYNOPSIS
Runs the installed reference comparisons for Groundwork #211 (R09) and #212 (Orbit) in one unattended pass.

.DESCRIPTION
See docs/qualification/installed-reference-batch.md. The batch only orchestrates the existing, unchanged runners:
Measure-WyuR09.ps1 (FullSignScan versus ConservativeProof in the same installed R09 build, alternating pairs) and
Capture-NativeOrbitSmoke.ps1 (installed Orbit reference A/B/A/C without and with the opt-in normal cone). Every runner
keeps its own checks and limits. A failed step is recorded and the remaining steps still run.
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
foreach ($name in $Step) { if ($name -notin 'R09', 'Orbit') { throw "Unknown step '$name'." } }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw "Use a new output directory: $out" }
$started = [DateTimeOffset]::UtcNow
New-Item -ItemType Directory -Path (Join-Path $out 'logs') -Force | Out-Null
$results = [ordered]@{}

function Write-Step([string] $Text) { Write-Host ("[{0:HH:mm:ss}] {1}" -f [DateTime]::Now, $Text) }

# Runs one existing runner in its own pwsh process with a hard timeout and a full transcript.
function Invoke-Runner([string] $Name, [string] $Script, [string[]] $Arguments) {
    $log = Join-Path $out "logs/$Name.log"
    $start = [Diagnostics.ProcessStartInfo]::new((Get-Process -Id $PID).Path)
    foreach ($argument in @('-NoProfile', '-File', (Join-Path $PSScriptRoot $Script)) + $Arguments) { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = (Split-Path -Parent $PSScriptRoot)
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true; $start.UseShellExecute = $false
    $watch = [Diagnostics.Stopwatch]::StartNew()
    Write-Step "$Name"
    $process = [Diagnostics.Process]::Start($start)
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    $timedOut = !$process.WaitForExit([int][TimeSpan]::FromMinutes($StepTimeoutMinutes).TotalMilliseconds)
    if ($timedOut) { $process.Kill($true) }
    $process.WaitForExit()
    $exit = if ($timedOut) { 'TIMEOUT' } else { $process.ExitCode }
    [IO.File]::WriteAllText($log, "# $Script $($Arguments -join ' ')`n# exit=$exit seconds=$([Math]::Round($watch.Elapsed.TotalSeconds, 1))`n" +
        $stdout.GetAwaiter().GetResult() + "`n# stderr`n" + $stderr.GetAwaiter().GetResult())
    $status = if ($exit -eq 0) { 'PASSED' } else { 'FAILED' }
    Write-Step "$Name -> $status"
    [ordered]@{ step = $Name; status = $status; exit = "$exit"; minutes = [Math]::Round($watch.Elapsed.TotalMinutes, 1); log = $log }
}

$machine = [ordered]@{
    schema = 'wyu-installed-reference-batch-v1'; started = $started.ToString('o'); steps = $Step
    wyuCommit = (& git -C (Split-Path -Parent $PSScriptRoot) rev-parse HEAD).Trim()
    scriptSha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash
    r09InstallerManifestSha256 = $R09InstallerManifestSha256.ToUpperInvariant(); orbitInstallerManifestSha256 = $OrbitInstallerManifestSha256.ToUpperInvariant()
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
        $results['R09'] = [ordered]@{ issue = 'Groundwork #211'; status = if (@($runs | Where-Object { $_.status -ne 'PASSED' }).Count) { 'FAILED' } else { 'COMPLETED' }
            runs = @($runs); note = 'Compare summary.csv per pair: worker, upload release-to-observed-ready and route intervals. The 50 ms gates are unchanged.' }
    }
    if ('Orbit' -in $Step) {
        # Groundwork #212: installed A/B/A/C; the second capture enables the normal cone only in the Horizon arm.
        # The capture runner requires 225 s per child (four arms, capture plus verification) before it starts; 40 min leaves margin.
        $runs = foreach ($cone in $false, $true) {
            $name = if ($cone) { 'orbit-abac-normal-cone' } else { 'orbit-abac-horizon' }
            $arguments = @('-InstalledExecutable', $OrbitExecutable, '-InstallerManifest', $OrbitInstallerManifest,
                '-ExpectedInstallerManifestSha256', $OrbitInstallerManifestSha256, '-VerifierAssembly', $VerifierAssembly,
                '-OutputDirectory', (Join-Path $out "orbit/$name"), '-Adapter', 'hardware', '-Material', 'vertex', '-RouteTrace',
                '-DeadlineUtc', [DateTimeOffset]::UtcNow.AddMinutes(40).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"))
            if ($cone) { $arguments += '-NormalCone' }
            $run = Invoke-Runner $name 'Capture-NativeOrbitSmoke.ps1' $arguments
            $run['normalCone'] = $cone
            $run
        }
        $results['Orbit'] = [ordered]@{ issue = 'Groundwork #212'; status = if (@($runs | Where-Object { $_.status -ne 'PASSED' }).Count) { 'FAILED' } else { 'COMPLETED' }
            runs = @($runs); note = 'Each capture verifies every native group decision against the source-triangle oracle (back-facing groups included). Compare submitted triangles and route timing of the C arm between the two captures.' }
    }
}
finally {
    $summary = [ordered]@{ schema = 'wyu-installed-reference-batch-summary-v1'; started = $started.ToString('o')
        finished = [DateTimeOffset]::UtcNow.ToString('o'); results = $results
        notRun = 'WP16 installed prop route (#114): needs its own diagnostic-roots configuration; not part of this batch.'
        qualification = 'Collected evidence only; no limit, gate or activation changes.' }
    $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'summary.json') -Encoding utf8
    $manifest = Get-ChildItem -LiteralPath $out -Recurse -File | Where-Object { $_.Name -ne 'sha256-manifest.json' } |
        ForEach-Object { [ordered]@{ path = [IO.Path]::GetRelativePath($out, $_.FullName); sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } }
    @($manifest) | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $out 'sha256-manifest.json') -Encoding utf8
    foreach ($key in $results.Keys) { Write-Host ("{0,-6} {1,-10} {2}" -f $key, $results[$key].status, $results[$key].issue) }
    Write-Step "Summary: $(Join-Path $out 'summary.json')"
}
