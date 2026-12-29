# WP16 comparison of the per-instance (arm "default") and the packed prop selection on the dense native route with 52,001 visible instances.
# Every run is a new process and measures 2,000 frames after 60 warm-up frames. The order of the two arms alternates per pair.
# The gate is render CPU p99 of at most 500 us for visibility, LOD selection and draw recording together, in every packed run.
# The script writes the summary and then throws when the gate is FAILED.
# -Comparison debug-layer runs the packed selection with and without the D3D12 debug layer. It never evaluates the gate.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('selection', 'debug-layer')][string]$Comparison = 'selection',
    [string]$Assembly = (Join-Path $PSScriptRoot '../artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'),
    [ValidateSet('dense', 'rapid-turn', 'lod-transition')][string[]]$Phases = @('dense', 'rapid-turn', 'lod-transition'),
    [ValidateRange(1, 5)][int]$Pairs = 5,
    [ValidateRange(1, 2000)][int]$Frames = 2000,
    [ValidateSet('hardware', 'warp')][string]$Adapter = 'hardware',
    [string]$MachineLabel = 'local-workstation'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a new output directory.' }
if ($Frames -ne 2000 -and $Phases -contains 'lod-transition') { throw 'The LOD phase needs 2000 frames.' }
$client = (Resolve-Path -LiteralPath $Assembly).Path
$root = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$limit = 500.0; $seed = 20261111; $prefix = 'WP16 DENSE FRAME '
$width, $height = if ($Adapter -eq 'warp') { 960, 540 } else { 1920, 1080 }
# The first arm is the baseline. The debug layer is on unless the arm removes it.
$baseline, $candidate = if ($Comparison -eq 'selection') { 'default', 'packed' } else { 'packed-debug', 'packed-plain' }
# Shorter or incomplete batches only check the harness.
$complete = $Comparison -eq 'selection' -and $Pairs -eq 5 -and $Frames -eq 2000 -and $Adapter -eq 'hardware' -and @($Phases | Select-Object -Unique).Count -eq 3
# Inherited client, engine and runtime settings would change the measured workload.
$settings = [ordered]@{
    WYU_WP15 = 'on'; WYU_PACKAGE_E = 'on'; WYU_PACKAGE_G = 'on'; WYU_WP13_MEASURE = 'on'; WYU_STATIC_PROP_ASSETS = 'cooked'
    WYU_WP16_QUALIFICATION_SEED = "$seed"; WYU_WP16_QUALIFICATION_PROPS = 'on'; WYU_WP16_QUALIFICATION_FRAMES = "$Frames"
    __COMPAT_LAYER = 'HIGHDPIAWARE'
}

function Get-Percentile([double[]]$Values, [double]$Fraction) {
    $sorted = [double[]]$Values.Clone()
    [Array]::Sort($sorted)
    $sorted[[Math]::Max(0, [int][Math]::Ceiling($Fraction * $sorted.Length) - 1)]
}

function Measure-Arm([string]$Phase, [int]$Pair, [string]$Arm) {
    $name = "$Phase-$Pair-$Arm"
    $log = Join-Path $root "$name.log"
    $start = [Diagnostics.ProcessStartInfo]::new('dotnet')
    foreach ($argument in $client, '--wp16-cooked-qualification', $Adapter) { $start.ArgumentList.Add($argument) }
    $start.UseShellExecute = $false; $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    foreach ($key in @($start.Environment.Keys)) {
        if ($key -match '^(WYU|GROUNDWORK|COMPlus|CORECLR)_' -or $key -match '^DOTNET_(?!ROOT)') { [void]$start.Environment.Remove($key) }
    }
    foreach ($entry in $settings.GetEnumerator()) { $start.Environment[$entry.Key] = $entry.Value }
    $start.Environment['WYU_WP16_QUALIFICATION_PHASE'] = $Phase
    # Set in both arms, so that the engine's own default does not matter.
    $start.Environment['GROUNDWORK_WP16_PACKED_SELECTION'] = if ($Arm -eq 'default') { '0' } else { '1' }
    if ($Arm -eq 'packed-plain') { $start.Environment['WYU_WP16_QUALIFICATION_DEBUG_LAYER'] = 'off' }
    $output = [IO.File]::Create($log); $errors = [IO.File]::Create("$log.stderr"); $process = $null
    try {
        $process = [Diagnostics.Process]::Start($start)
        $copies = [Threading.Tasks.Task[]]@($process.StandardOutput.BaseStream.CopyToAsync($output), $process.StandardError.BaseStream.CopyToAsync($errors))
        # The client stops itself after five minutes.
        if (-not $process.WaitForExit(360000)) { throw "$name did not stop. See $log." }
        [Threading.Tasks.Task]::WaitAll($copies)
        $exit = $process.ExitCode
    } finally {
        if ($process) { if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit() }; $process.Dispose() }
        $output.Dispose(); $errors.Dispose()
    }
    if ($exit -ne 0) {
        foreach ($file in $log, "$log.stderr") {
            Get-Content -LiteralPath $file -Tail 12 | ForEach-Object { Write-Host $_.Substring(0, [Math]::Min(1500, $_.Length)) }
        }
        throw "$name failed with exit $exit. See $log."
    }
    Read-Run $name $Phase $Pair $Arm $log
}

function Read-Run([string]$Name, [string]$Phase, [int]$Pair, [string]$Arm, [string]$Log) {
    $total = [Collections.Generic.List[double]]::new($Frames); $visibility = [Collections.Generic.List[double]]::new($Frames)
    $lod = [Collections.Generic.List[double]]::new($Frames); $recording = [Collections.Generic.List[double]]::new($Frames)
    $gpu = [Collections.Generic.List[double]]::new($Frames)
    $work = [Text.StringBuilder]::new(); $debugLayer = $null; $allocated = 0L; $allocatingFrames = 0; $retained = 0L; $metadata = 0L
    foreach ($line in [IO.File]::ReadLines($Log)) {
        if ($line -match '^D3D12 debug layer=(True|False); DRED=True\.$') { $debugLayer = $Matches[1] -eq 'True' }
        if (-not $line.StartsWith($prefix, [StringComparison]::Ordinal)) { continue }
        $row = $line.Substring($prefix.Length) | ConvertFrom-Json -AsHashtable
        $m = $row.measurement
        if ($row.frame -ne $total.Count + 1 -or $row.Phase -cne $Phase -or $row.Seed -ne $seed -or -not $row.propsEnabled -or
            $row.submittedAfterCulling -ne 52001 -or $row.width -ne $width -or $row.height -ne $height -or
            $m.Sequence -ne $row.sequence -or $m.DroppedSamples -ne 0 -or $m.Status -notin 0, 'Retired') {
            throw "$Name has an invalid frame after $($total.Count). See $Log."
        }
        $visibility.Add($m.VisibilityCpuMicroseconds); $lod.Add($m.LodCpuMicroseconds); $recording.Add($m.DrawRecordingCpuMicroseconds)
        $total.Add($m.VisibilityCpuMicroseconds + $m.LodCpuMicroseconds + $m.DrawRecordingCpuMicroseconds)
        $gpu.Add($m.PropGpuMicroseconds)
        $allocated += $m.RenderOwnerAllocatedBytes
        if ($m.RenderOwnerAllocatedBytes -ne 0) { $allocatingFrames++ }
        $retained = [Math]::Max($retained, [long]$m.RetainedCpuUpperBoundBytes); $metadata += $row.MetadataBytes
        # Both arms must draw the same instances at the same LOD from the same camera in every frame.
        [void]$work.Append($row.cameraInput.X.ToString('R')).Append('|').Append($row.cameraInput.Y.ToString('R')).Append('|').Append($row.cameraInput.angle).
            Append('|').Append($row.boulderNear).Append('|').Append($row.boulderFar).Append('|').Append($row.Draws).Append('|').Append($row.lodInstanceTransitions).Append("`n")
    }
    if ($total.Count -ne $Frames) { throw "$Name has $($total.Count) instead of $Frames measured frames. See $Log." }
    # The renderer reports its own state, so a run cannot be labelled with a setting that it ignored.
    if ($debugLayer -isnot [bool] -or $debugLayer -ne ($Arm -ne 'packed-plain')) { throw "$Name ran with an unexpected debug layer state. See $Log." }
    # The packed selection chooses the LOD inside the visibility pass and reports no separate LOD time.
    if (((Get-Percentile $lod 1.0) -eq 0) -ne ($Arm -ne 'default')) { throw "$Name ran with an unexpected selection. See $Log." }
    [pscustomobject][ordered]@{
        phase = $Phase; pair = $Pair; arm = $Arm; debugLayer = $debugLayer
        totalP50Us = Get-Percentile $total 0.50; totalP95Us = Get-Percentile $total 0.95; totalP99Us = Get-Percentile $total 0.99
        totalMaxUs = Get-Percentile $total 1.0
        visibilityP50Us = Get-Percentile $visibility 0.50; recordingP50Us = Get-Percentile $recording 0.50
        visibilityP99Us = Get-Percentile $visibility 0.99; lodP99Us = Get-Percentile $lod 0.99; recordingP99Us = Get-Percentile $recording 0.99
        propGpuP99Us = Get-Percentile $gpu 0.99
        allocatedBytes = $allocated; allocatingFrames = $allocatingFrames; retainedCpuBytes = $retained; referenceUploadBytes = $metadata
        workSha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($work.ToString())))
        logSha256 = (Get-FileHash -LiteralPath $Log -Algorithm SHA256).Hash
    }
}

$runs = [Collections.Generic.List[object]]::new()
foreach ($phase in $Phases) {
    for ($pair = 1; $pair -le $Pairs; $pair++) {
        $arms = if ($pair % 2) { $baseline, $candidate } else { $candidate, $baseline }
        $result = @{}
        foreach ($arm in $arms) {
            $result[$arm] = Measure-Arm $phase $pair $arm
            $runs.Add($result[$arm])
            Write-Host ('{0} pair {1} {2}: p50 {3:F0} us, p99 {4:F0} us' -f $phase, $pair, $arm, $result[$arm].totalP50Us, $result[$arm].totalP99Us)
        }
        if ($result[$baseline].workSha256 -cne $result[$candidate].workSha256) { throw "$phase pair $pair did not draw the same work in both arms." }
    }
}

$phaseResults = @(foreach ($phase in $Phases) {
    $first = @($runs | Where-Object { $_.phase -eq $phase -and $_.arm -eq $baseline })
    $second = @($runs | Where-Object { $_.phase -eq $phase -and $_.arm -eq $candidate })
    $row = [ordered]@{ phase = $phase; baseline = $baseline; candidate = $candidate }
    foreach ($metric in 'totalP50Us', 'totalP99Us', 'visibilityP50Us', 'recordingP50Us') {
        $row["baseline.$metric"] = Get-Percentile $first.$metric 0.5; $row["candidate.$metric"] = Get-Percentile $second.$metric 0.5
    }
    $row.candidateWorstP99Us = Get-Percentile $second.totalP99Us 1.0
    $row.candidateAllocatedBytes = ($second | Measure-Object allocatedBytes -Sum).Sum
    $row.withinLimit = @($second | Where-Object totalP99Us -GT $limit).Count -eq 0
    [pscustomobject]$row
})
$gate = if (-not $complete) { 'NOT RUN' } elseif (@($phaseResults | Where-Object { -not $_.withinLimit }).Count) { 'FAILED' } else { 'PASSED' }
[ordered]@{
    schemaVersion = 2; comparison = $Comparison; machine = $MachineLabel; adapter = $Adapter; clientSha256 = (Get-FileHash -LiteralPath $client -Algorithm SHA256).Hash
    engineSha256 = (Get-FileHash -LiteralPath (Join-Path (Split-Path $client) 'Groundwork.Rendering.D3D12.dll') -Algorithm SHA256).Hash
    pairs = $Pairs; frames = $Frames; limitUs = $limit; cpuGate = $gate; phases = $phaseResults; runs = $runs
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $root 'summary.json') -Encoding utf8NoBOM
foreach ($result in $phaseResults) {
    Write-Host ('{0}: {1} p50/p99 {2:F0}/{3:F0} us, {4} p50/p99 {5:F0}/{6:F0} us, slowest {4} run {7:F0} us, {4} allocations {8} bytes' -f
        $result.phase, $baseline, $result.'baseline.totalP50Us', $result.'baseline.totalP99Us', $candidate, $result.'candidate.totalP50Us',
        $result.'candidate.totalP99Us', $result.candidateWorstP99Us, $result.candidateAllocatedBytes)
}
Write-Host "Prop CPU gate (p99 <= $limit us in every packed run): $gate"
if ($gate -eq 'FAILED') { throw 'The prop CPU gate FAILED.' }
