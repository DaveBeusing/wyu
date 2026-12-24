# WP18 integrated-frame comparison of live physics against recorded playback.
# sustained: 128 active and 1,024 sleeping rocks. wake: repeated terrain edits wake 128 of 1,024 sleeping rocks.
# coverage: the terrain window leaves 64 sleeping and 64 falling rocks and returns; 896 covered rocks are rechecked.
# protected: terrain edits and window movements while 128 rocks roll, against the approved WP11 limits. Reference terrain only.
# rebase: the sustained load while the rendering origin moves 24 m away or back every 60 frames.
# reference terrain: a fixed level-of-detail map with a 2:1 seam and a wall; the active rocks cross the seam or hit the wall.
# Without installer parameters the runs use a built checkout. With them they use the registered installation, whose files,
# registration, versions and bundled runtime must match the approved installer manifest before and after the runs.
# The script writes the summary and then throws when any verdict is FAILED.
[CmdletBinding(DefaultParameterSetName = 'Checkout')]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory, ParameterSetName = 'Installed')][string]$InstalledExecutable,
    [Parameter(Mandatory, ParameterSetName = 'Installed')][string]$InstallerManifest,
    [Parameter(Mandatory, ParameterSetName = 'Installed')][ValidatePattern('^[0-9A-Fa-f]{64}$')][string]$ExpectedInstallerManifestSha256,
    [Parameter(ParameterSetName = 'Checkout')][string]$Assembly = (Join-Path $PSScriptRoot '../artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'),
    [ValidateRange(1, 20)][int]$Pairs = 5,
    [ValidateRange(1, 10000)][int]$Ticks = $(if ($Scenario -eq 'protected') { 1428 } else { 10000 }),
    [ValidateSet('sustained', 'wake', 'coverage', 'protected', 'rebase')][string]$Scenario = 'sustained',
    [ValidateSet('game', 'reference')][string]$Terrain = 'game',
    [ValidateSet('projected', 'original')][string]$Contact = 'projected',
    [ValidateSet('timer', 'thread', 'spin')][string]$Pacing = 'timer',
    [ValidateSet('hardware', 'warp')][string]$Adapter = 'hardware',
    [string]$MachineLabel = 'local-workstation'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a new output directory.' }
$installed = $null
if ($PSCmdlet.ParameterSetName -eq 'Installed') {
    . (Join-Path $PSScriptRoot 'Read-NativeOrbitInstalledProvenance.ps1')
    $installed = Read-SmokeInstalledConsumer $InstalledExecutable $InstallerManifest $ExpectedInstallerManifestSha256
    if ([IO.Path]::GetFullPath($OutputDirectory, (Get-Location).ProviderPath).StartsWith($installed.Directory + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Keep the output outside the installation.'
    }
}
$client = if ($installed) { $installed.ClientAssembly } else { (Resolve-Path -LiteralPath $Assembly).Path }
$root = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$recording = Join-Path $root 'recording.bin'
$culture = [Globalization.CultureInfo]::InvariantCulture
$projected = if ($Contact -eq 'projected') { '1' } else { '0' }
$wake = $Scenario -eq 'wake'
$coverage = $Scenario -eq 'coverage'
$protected = $Scenario -eq 'protected'
$rebase = $Scenario -eq 'rebase'
$reference = $Terrain -eq 'reference'
if ($protected -and -not $reference) { throw 'The protected scenario needs -Terrain reference.' }
$script:mesh = $null; $script:consumerHost = $null
# Every measured wake cycle has 40 ticks. Its first four ticks recheck 32 rocks each.
$cycleTicks = 40; $wakeTicks = 4; $rechecks = 32
# Every coverage period has 900 frames; the first two replace the falling rocks and are not measured.
$periodFrames = 900; $gapFrames = 2; $lostFrame = 12; $restoredFrame = 540; $falling = 64; $uncovered = 128
# A rebase period has 240 frames, also with two unmeasured ones, and moves the origin before frames 30, 90, 150 and 210. The
# warm-up of 256 frames ends inside the second period.
$rebasePeriod = 240; $rebaseEvery = 60; $rebaseAt = 30; $rebaseWarmup = 256
# Owner-approved WP11 limits for the publishing worker, the whole route and the allowed attempts. Both handoffs may take 50 ms.
# Six measured periods of 238 ticks hold two edits and two movements each and alternate between normal and retried admission.
$workLimits = @{ Movement = @{ worker = 1500; route = 3000; attempts = 3 }; FirstEdit = @{ worker = 1550; route = 3250; attempts = 2 } }
$handoffLimit = 50; $workTicks = 1428; $workSamples = 6
$workPhases = @{ 'admission' = 'admission'; 'worker' = 'worker'; 'setup-to-begin-tick' = 'route'; 'held-upload-release-to-ready' = 'upload'; 'authorized-receipt-to-begin-tick' = 'receipt' }
# Inherited client settings such as terrain filtering would change the measured workload.
$names = @('WYU_WP18_GATE', 'WYU_WP18_GATE_RECORDING', 'WYU_WP18_GATE_TICKS', 'WYU_WP18_GATE_SCENARIO', 'WYU_WP18_GATE_TERRAIN', 'WYU_WP18_GATE_PACING', 'WYU_WP18_PROJECTED_CONTACT') + @(Get-ChildItem Env: | Where-Object Name -Like 'WYU_*' | ForEach-Object Name) | Select-Object -Unique
# Runtime and engine settings of the shell must not reach the installed game either.
if ($installed) { $names += @(Get-ChildItem Env: | Where-Object Name -Match '^(DOTNET|COMPlus|CORECLR|COR|GROUNDWORK)_' | ForEach-Object Name) }
$prior = @{}
foreach ($name in $names) { $prior[$name] = [Environment]::GetEnvironmentVariable($name) }

# Shorter runs only check the harness. Another pacing is a diagnostic, because the game does not use it.
# The protected scenario has too few ticks to judge physics and frames again; it judges the terrain work.
$qualified = $Pairs -ge 5 -and $Adapter -eq 'hardware' -and $Pacing -eq 'timer'
$complete = $qualified -and -not $protected -and $Ticks -ge 10000
$workComplete = $qualified -and $protected -and $Ticks -ge $workTicks
function Get-Percentiles([double[]]$Values) {
    [Array]::Sort($Values)
    [ordered]@{
        p50 = $Values[[int][Math]::Ceiling(0.50 * $Values.Length) - 1]
        p95 = $Values[[int][Math]::Ceiling(0.95 * $Values.Length) - 1]
        p99 = $Values[[int][Math]::Ceiling(0.99 * $Values.Length) - 1]
        max = $Values[-1]
    }
}
# The installed client is a Windows application, so its output and exit code need an explicit process.
function Invoke-Installed([string]$Fixture, [string]$Log) {
    $start = [Diagnostics.ProcessStartInfo]::new($installed.Executable)
    $start.WorkingDirectory = $installed.Directory
    $start.UseShellExecute = $false; $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    foreach ($argument in '--loose-body-smoke', $Fixture, $Adapter) { $start.ArgumentList.Add($argument) }
    $output = [IO.File]::Create($Log); $errors = [IO.File]::Create("$Log.stderr"); $process = $null
    try {
        $process = [Diagnostics.Process]::Start($start)
        $copies = [Threading.Tasks.Task[]]@($process.StandardOutput.BaseStream.CopyToAsync($output), $process.StandardError.BaseStream.CopyToAsync($errors))
        # The client stops itself after ten minutes.
        if (-not $process.WaitForExit(660000)) { throw "The installed client did not stop. See $Log." }
        [Threading.Tasks.Task]::WaitAll($copies)
        $process.ExitCode
    } finally {
        if ($process) { if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit() }; $process.Dispose() }
        $output.Dispose(); $errors.Dispose()
    }
}
function Measure-Arm([int]$Pair, [string]$Arm, [int]$Order) {
    $fixture = (New-Item -ItemType Directory -Path (Join-Path $root "$Pair-$Arm-world")).FullName
    New-Item -ItemType File -Path (Join-Path $fixture 'wyu-volume-smoke.fixture') | Out-Null
    $log = Join-Path $root "$Pair-$Arm.log"
    $verified = if ($Arm -eq 'live' -and (Test-Path -LiteralPath $recording)) { 1 } else { 0 }
    $env:WYU_WP18_GATE = $Arm
    if ($installed) { $exit = Invoke-Installed $fixture $log } else { dotnet $client --loose-body-smoke $fixture $Adapter *> $log; $exit = $LASTEXITCODE }
    if ($exit -ne 0) {
        foreach ($file in $log, "$log.stderr") { if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file -Tail 20 | ForEach-Object { Write-Host $_ } } }
        throw "Pair $Pair $Arm failed. See $log."
    }
    $physics = [Collections.Generic.List[double]]::new($Ticks); $work = [Collections.Generic.List[double]]::new($Ticks)
    $interval = [Collections.Generic.List[double]]::new($Ticks)
    $wakePhysics = [Collections.Generic.List[double]]::new(); $wakeWork = [Collections.Generic.List[double]]::new()
    $lossPhysics = [Collections.Generic.List[double]]::new(); $lossWork = [Collections.Generic.List[double]]::new()
    $threads = [Collections.Generic.HashSet[int]]::new(); $probe = [Collections.Generic.List[double]]::new($Ticks)
    $byProcessor = [Collections.Generic.SortedDictionary[int, Collections.Generic.List[double]]]::new()
    $held = 0L; $allocated = 0L; $memory = $null; $allocatedTicks = [Collections.Generic.List[object]]::new(); $sweeps = 0L; $sweepExcess = 0; $sweepRatio = 0.0; $wrongPopulation = 0; $uncommitted = 0; $route = $null; $gc = $null; $runMesh = $null; $paths = $null; $rebases = $null; $runHost = $null
    $rebasePhysics = [Collections.Generic.List[double]]::new(); $rebaseWork = [Collections.Generic.List[double]]::new(); $rebaseFrame = $rebaseWarmup - 1
    $terrainWork = [Collections.Generic.List[object]]::new()
    $active = if ($Arm -eq 'live') { 128 } else { 0 }; $sleeping = if ($Arm -eq 'live') { 1024 } else { 0 }
    # Rocks that are active when a tick starts. Each measured section starts with the rocks that its unmeasured frames prepared.
    $sectionActive = if ($Arm -ne 'live' -or $wake) { 0 } elseif ($coverage) { $falling } else { 128 }
    $activeBefore = $sectionActive
    foreach ($line in [IO.File]::ReadLines($log)) {
        if ($line.StartsWith('WP18 GATE FRAME ', [StringComparison]::Ordinal)) {
            $f = $line.Split(' ')
            if ($f.Length -ne 20 -or [int]$f[3] -ne $work.Count) { throw "Pair $Pair $Arm has a malformed frame: $line" }
            $phase = $work.Count % $cycleTicks
            $physics.Add([double]::Parse($f[4], $culture)); $work.Add([double]::Parse($f[5], $culture)); $interval.Add([double]::Parse($f[6], $culture))
            $processor = [int]$f[15]; [void]$threads.Add([int]$f[16]); $probe.Add([double]::Parse($f[17], $culture))
            if (-not $byProcessor.ContainsKey($processor)) { $byProcessor[$processor] = [Collections.Generic.List[double]]::new() }
            $byProcessor[$processor].Add($work[-1])
            if ([long]$f[7] -ne 0) {
                # The second pause of a background collection returns the rest of the thread's 8 KiB allocation block, which the
                # counter reports as allocated. Without a pause inside the physics step, the bytes have another cause.
                $allocatedTicks.Add([pscustomobject]@{
                    tick = [int]$f[3]; bytes = [long]$f[7]; pauseUs = [double]::Parse($f[18], $culture); collectionsStarted = [int]$f[19]
                    matchesCollectorPause = [double]::Parse($f[18], $culture) -gt 0 -and [long]$f[7] -gt 0 -and [long]$f[7] -lt 8192
                })
            }
            $allocated += [long]$f[7]; $sweeps += [long]$f[10]; $held += [long]$f[11]
            # A tick services its active rocks, the rechecked sleepers and those whose recheck failed. The last ones are held and stay
            # in the wake queue. Each serviced rock may use two sweeps, and sleepers outside the queue none.
            if ($coverage -and ($work.Count - 1) % ($periodFrames - $gapFrames) -eq 0) { $activeBefore = $sectionActive }
            $serviced = $activeBefore + [int]$f[13] + [Math]::Min([int]$f[11], [int]$f[14])
            if ([int]$f[10] -gt 2 * $serviced) { $sweepExcess++ }
            if ($serviced) { $sweepRatio = [Math]::Max($sweepRatio, [int]$f[10] / $serviced) }
            $activeBefore = [int]$f[8]
            if ($coverage) {
                $frame = $work.Count - 1; $frame = $frame % ($periodFrames - $gapFrames) + $gapFrames
                $away = $frame -ge $lostFrame -and $frame -lt $restoredFrame
                if ($away) { $lossPhysics.Add($physics[-1]); $lossWork.Add($work[-1]) }
                elseif ($frame -ge $restoredFrame) { $wakePhysics.Add($physics[-1]); $wakeWork.Add($work[-1]) }
                # Playback has no physics. Live must hold every uncovered rock, and only those, until the terrain returns.
                $heldNow = [int]$f[11]; $debt = [int]$f[14]
                if ([int]$f[8] + [int]$f[9] -ne $sleeping) { $wrongPopulation++ }
                elseif ($Arm -eq 'live' -and ($away ? $heldNow -lt $falling -or $heldNow -gt $uncovered -or $debt -lt $uncovered - $falling : $heldNow -ne 0)) { $wrongPopulation++ }
                elseif ($Arm -eq 'live' -and $frame -eq $restoredFrame - 1 -and ($heldNow -ne $uncovered -or $debt -ne $uncovered - $falling)) { $wrongPopulation++ }
                elseif ($Arm -eq 'live' -and $frame -eq $periodFrames - 1 -and ($debt -ne 0 -or [int]$f[8] -ne 0)) { $wrongPopulation++ }
            }
            elseif (-not $wake) { if ([int]$f[8] -ne $active -or [int]$f[9] -ne $sleeping) { $wrongPopulation++ } }
            else {
                $waking = $phase -lt $wakeTicks
                if ($waking) { $wakePhysics.Add($physics[-1]); $wakeWork.Add($work[-1]) }
                # Playback has no physics. Live must admit 32 rocks in each of the first four ticks and none later.
                $expectedRechecks = if ($waking -and $Arm -eq 'live') { $rechecks } else { 0 }
                $expectedDebt = if ($waking -and $Arm -eq 'live') { $rechecks * ($wakeTicks - 1 - $phase) } else { 0 }
                if ([int]$f[8] + [int]$f[9] -ne $sleeping -or [int]$f[13] -ne $expectedRechecks -or [int]$f[14] -ne $expectedDebt -or
                    $waking -and $Arm -eq 'live' -and [int]$f[8] -ne $rechecks * ($phase + 1)) { $wrongPopulation++ }
            }
            if ($rebase) {
                do { $rebaseFrame++ } while ($rebaseFrame % $rebasePeriod -lt $gapFrames)
                if ($rebaseFrame % $rebaseEvery -eq $rebaseAt) { $rebasePhysics.Add($physics[-1]); $rebaseWork.Add($work[-1]) }
                if ([int]$f[11] -ne 0) { $wrongPopulation++ }
            }
            # The ground stays the same, so no sleeper may be rechecked or wait for it.
            if ($Scenario -in 'sustained', 'rebase' -and ([int]$f[13] -ne 0 -or [int]$f[14] -ne 0)) { $wrongPopulation++ }
            if ($f[12] -ne '1') { $uncommitted++ }
        }
        elseif ($protected -and $line -cmatch '^WP18 GATE WORK (\d+) (Movement|FirstEdit) (Normal|Retry) ([01]) (\d+) (\d+) (\d+) ([0-9.]+)$') {
            $terrainWork.Add([pscustomobject]@{
                frame = [int]$Matches[1]; path = $Matches[2]; cohort = $Matches[3]; warmup = $Matches[4] -eq '1'
                active = [int]$Matches[5]; sleeping = [int]$Matches[6]; held = [int]$Matches[7]; priorPhysicsUs = [double]::Parse($Matches[8], $culture)
                attempts = 0; denials = 0; admissionMs = $null; workerMs = $null; routeMs = $null; uploadMs = $null; receiptMs = $null
            })
        }
        elseif ($protected -and $line -cmatch '^WYU R09 (Movement|FirstEdit) ([a-z-]+) (\d+) (\d+) (\d+) (\d+) (\d+)$' -and $workPhases.ContainsKey($Matches[2])) {
            $name = $workPhases[$Matches[2]] + 'Ms'
            if (-not $terrainWork.Count -or $terrainWork[-1].path -cne $Matches[1] -or $null -ne $terrainWork[-1].$name) { throw "Pair $Pair $Arm has unexpected terrain timing: $line" }
            $terrainWork[-1].$name = 1000 * ([long]$Matches[4] - [long]$Matches[3]) / [long]$Matches[5]
            if ($name -eq 'admissionMs') { $terrainWork[-1].attempts = [int]$Matches[6]; $terrainWork[-1].denials = [int]$Matches[7] }
        }
        elseif ($line.StartsWith('WP18 GATE ROUTE ', [StringComparison]::Ordinal)) { $route = $line }
        elseif ($line.StartsWith('WP18 GATE MESH ', [StringComparison]::Ordinal)) { $runMesh = $line.Substring(15) }
        elseif ($line.StartsWith('WP18 GATE MEMORY ', [StringComparison]::Ordinal)) { $memory = $line.Substring(17) }
        elseif ($line.StartsWith('WP18 GATE PATHS ', [StringComparison]::Ordinal)) { $paths = $line.Substring(16) }
        elseif ($line.StartsWith('WP18 GATE REBASES ', [StringComparison]::Ordinal)) { $rebases = [int]$line.Substring(18) }
        elseif ($line.StartsWith('WP18 GATE HOST ', [StringComparison]::Ordinal)) { $runHost = $line.Substring(15) }
        elseif ($line.StartsWith('WP18 GATE GC ', [StringComparison]::Ordinal)) { $gc = $line.Substring(13) }
    }
    if ($work.Count -ne $Ticks) { throw "Pair $Pair $Arm has $($work.Count) of $Ticks frames." }
    if ($route -cnotmatch "^WP18 GATE ROUTE scenario=$Scenario terrain=$Terrain arm=$Arm projected=$projected verified=$verified ticks=$Ticks frames=\d+ presented=(\d+) skippedUpdates=(\d+)$") {
        throw "Pair $Pair $Arm did not run the requested route: $route"
    }
    $presented = [long]$Matches[1]; $skipped = [int]$Matches[2]
    if (-not $script:consumerHost) { $script:consumerHost = $runHost }
    if (-not $runHost -or $runHost -cne $script:consumerHost) { throw "Pair $Pair $Arm ran another client or runtime: $runHost" }
    # Reported by the running process: the versions it loaded and where its runtime came from.
    if ($installed -and ($runHost -cnotmatch '^client=(\S+) engine=(\S+) runtime=(\S+) core=(.+)$' -or
        $Matches[1] -cne $installed.ClientInformationalVersion -or $Matches[2] -cne $installed.RendererInformationalVersion -or
        $Matches[3] -cne $installed.ExpectedBundledRuntime -or [IO.Path]::GetDirectoryName($Matches[4]) -ine $installed.Directory)) {
        throw "Pair $Pair $Arm did not run the installed client with its bundled runtime: $runHost"
    }
    if ($wrongPopulation -or $uncommitted -or $skipped) {
        throw "Pair $Pair $Arm lost its workload: $wrongPopulation frames without the scheduled rocks, $uncommitted uncommitted, $skipped without visible rocks."
    }
    if (($complete -or $workComplete) -and -not $presented) { throw "Pair $Pair $Arm presented no frame." }
    if ($rebase -and ($null -eq $rebases -or $rebases -ne $rebasePhysics.Count)) { throw "Pair $Pair $Arm moved the origin $rebases times instead of $($rebasePhysics.Count)." }
    if ($reference) {
        if (-not $script:mesh) { $script:mesh = $runMesh }
        if (-not $runMesh -or $runMesh -cne $script:mesh) { throw "Pair $Pair $Arm used another reference mesh: $runMesh" }
        # Short runs end before every rock arrives; a complete run must cross the seam both ways and reach the wall.
        if ($Arm -eq 'live' -and ($paths -cnotmatch '^toCoarse=(\d+) toFine=(\d+) .* wallTicks=(\d+) ' -or
            ($complete -and $Scenario -in 'sustained', 'rebase' -or $workComplete) -and 0 -in [long]$Matches[1], [long]$Matches[2], [long]$Matches[3])) {
            throw "Pair $Pair $Arm did not use the seam and the wall: $paths"
        }
    }
    foreach ($item in $terrainWork) {
        # Only a full set of rolling and sleeping rocks counts as saturated. Normal admission needs one attempt, a retry exactly two.
        $expected = if ($item.cohort -eq 'Retry') { 2 } else { 1 }
        if ($item.active -ne $active -or $item.sleeping -ne $sleeping -or $item.attempts -ne $expected -or $item.denials -ne $expected - 1 -or
            $null -in $item.admissionMs, $item.workerMs, $item.routeMs, $item.uploadMs, $item.receiptMs) {
            throw "Pair $Pair $Arm has incomplete terrain work: $($item | ConvertTo-Json -Compress)"
        }
    }
    $samples = @($terrainWork | Where-Object { -not $_.warmup })
    if ($workComplete) {
        foreach ($name in $workLimits.Keys) { foreach ($cohort in 'Normal', 'Retry') {
            if (@($samples | Where-Object { $_.path -ceq $name -and $_.cohort -ceq $cohort }).Count -lt $workSamples) { throw "Pair $Pair $Arm has too few $cohort $name samples." }
        } }
    }
    if ($memory -cnotmatch '^peak=(\d+) limit=(\d+) ') { throw "Pair $Pair $Arm has no memory bound: $memory" }
    $memoryWithin = [long]$Matches[1] -le 8MB
    Write-Host "Collected pair $Pair of $Pairs, $Arm."
    $result = [ordered]@{
        pair = $Pair; arm = $Arm; order = $Order; verifiedAgainstRecording = [bool]$verified
        physicsUs = Get-Percentiles $physics.ToArray(); hostWorkUs = Get-Percentiles $work.ToArray(); frameIntervalUs = Get-Percentiles $interval.ToArray()
        sweeps = $sweeps; sweepExcessTicks = $sweepExcess; maximumSweepsPerServicedRock = $sweepRatio; heldBodyTicks = $held; physicsAllocatedBytes = $allocated; allocatedTicks = $allocatedTicks.ToArray(); memoryBound = $memory; memoryWithin = $memoryWithin; presentedFrames = $presented; collections = $gc
        # Information only: threads that ran ticks, a fixed core-bound loop after each tick, and host work per logical processor.
        tickThreads = $threads.Count; clockProbeUs = Get-Percentiles $probe.ToArray()
        processors = @(foreach ($entry in $byProcessor.GetEnumerator()) { [pscustomobject]@{ processor = $entry.Key; ticks = $entry.Value.Count; hostWorkUs = Get-Percentiles $entry.Value.ToArray() } })
    }
    if ($paths) { $result.activePaths = $paths }
    if ($protected) { $result.terrainWork = $samples }
    # Information only: the first tick after each move of the origin. The limits apply to all ticks together.
    if ($rebasePhysics.Count) { $result.rebases = $rebases; $result.rebasePhysicsUs = Get-Percentiles $rebasePhysics.ToArray(); $result.rebaseHostWorkUs = Get-Percentiles $rebaseWork.ToArray() }
    if ($wakePhysics.Count) { $result.wakeTicks = $wakePhysics.Count; $result.wakePhysicsUs = Get-Percentiles $wakePhysics.ToArray(); $result.wakeHostWorkUs = Get-Percentiles $wakeWork.ToArray() }
    if ($lossPhysics.Count) { $result.lossTicks = $lossPhysics.Count; $result.lossPhysicsUs = Get-Percentiles $lossPhysics.ToArray(); $result.lossHostWorkUs = Get-Percentiles $lossWork.ToArray() }
    [pscustomobject]$result
}
function Get-Change([double]$Live, [double]$Playback) { 100 * ($Live / $Playback - 1) }

try {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, [NullString]::Value) }
    $env:WYU_WP18_GATE_RECORDING = $recording
    $env:WYU_WP18_GATE_TICKS = $Ticks.ToString($culture)
    $env:WYU_WP18_PROJECTED_CONTACT = $projected
    $env:WYU_WP18_GATE_SCENARIO = $Scenario
    $env:WYU_WP18_GATE_TERRAIN = $Terrain
    $env:WYU_WP18_GATE_PACING = $Pacing
    # Pair 1 records, so it must start live. Later pairs alternate and every live run must reproduce the recording.
    $runs = @(for ($pair = 1; $pair -le $Pairs; $pair++) {
        $order = if ($pair % 2) { 'live', 'playback' } else { 'playback', 'live' }
        Measure-Arm $pair $order[0] 1
        Measure-Arm $pair $order[1] 2
    })
} finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $prior[$name] ?? [NullString]::Value) }
}
if ($installed) { [void](Read-SmokeInstalledConsumer $InstalledExecutable $InstallerManifest $ExpectedInstallerManifestSha256) }
$comparison = @(for ($pair = 1; $pair -le $Pairs; $pair++) {
    $live = $runs | Where-Object { $_.pair -eq $pair -and $_.arm -eq 'live' }
    $playback = $runs | Where-Object { $_.pair -eq $pair -and $_.arm -eq 'playback' }
    $row = [ordered]@{
        pair = $pair; physicsP95Us = $live.physicsUs.p95; physicsP99Us = $live.physicsUs.p99
        hostWorkP95AddedUs = $live.hostWorkUs.p95 - $playback.hostWorkUs.p95
        hostWorkP99AddedUs = $live.hostWorkUs.p99 - $playback.hostWorkUs.p99
        intervalP95Percent = Get-Change $live.frameIntervalUs.p95 $playback.frameIntervalUs.p95
        intervalP99Percent = Get-Change $live.frameIntervalUs.p99 $playback.frameIntervalUs.p99
    }
    $row.physicsWithin = $row.physicsP95Us -le 1000 -and $row.physicsP99Us -le 2000
    $row.hostWorkWithin = $row.hostWorkP95AddedUs -le 1000 -and $row.hostWorkP99AddedUs -le 2000
    $row.allocationWithin = $live.physicsAllocatedBytes -eq 0 -and -not $live.allocatedTicks.Count
    $row.sweepsWithin = $live.sweepExcessTicks -eq 0
    # A held rock costs almost nothing, so timing alone cannot pass while rocks stand still.
    $row.motionWithin = $coverage -or $live.heldBodyTicks -eq 0
    # Short coverage runs can end before the terrain returns; only complete runs get a verdict.
    if ($live.PSObject.Properties['wakeTicks']) {
        $row.wakePhysicsP95Us = $live.wakePhysicsUs.p95; $row.wakePhysicsP99Us = $live.wakePhysicsUs.p99
        $row.wakeHostWorkP95AddedUs = $live.wakeHostWorkUs.p95 - $playback.wakeHostWorkUs.p95
        $row.wakeHostWorkP99AddedUs = $live.wakeHostWorkUs.p99 - $playback.wakeHostWorkUs.p99
        $row.wakeWithin = $row.wakePhysicsP99Us -le 2000
    }
    if ($live.PSObject.Properties['lossTicks']) {
        $row.lossPhysicsP95Us = $live.lossPhysicsUs.p95; $row.lossPhysicsP99Us = $live.lossPhysicsUs.p99
        $row.lossHostWorkP95AddedUs = $live.lossHostWorkUs.p95 - $playback.lossHostWorkUs.p95
        $row.lossHostWorkP99AddedUs = $live.lossHostWorkUs.p99 - $playback.lossHostWorkUs.p99
        $row.lossWithin = $row.lossPhysicsP95Us -le 1000 -and $row.lossPhysicsP99Us -le 2000
    }
    [pscustomobject]$row
})
# Every single sample must stay within the WP11 limits. Playback shows the same work without physics, for information only.
$workSummary = @(if ($protected) {
    foreach ($name in 'Movement', 'FirstEdit') { foreach ($cohort in 'Normal', 'Retry') { foreach ($arm in 'live', 'playback') {
        $items = @($runs | Where-Object { $_.arm -eq $arm } | ForEach-Object { $_.terrainWork } | Where-Object { $_.path -ceq $name -and $_.cohort -ceq $cohort })
        if (-not $items.Count) { continue }
        $limit = $workLimits[$name]
        $row = [ordered]@{ path = $name; cohort = $cohort; arm = $arm; samples = $items.Count }
        foreach ($phase in 'worker', 'route', 'upload', 'receipt') {
            $values = Get-Percentiles ([double[]]@($items | ForEach-Object { $_."${phase}Ms" }))
            $row["${phase}P50Ms"] = $values.p50; $row["${phase}MaxMs"] = $values.max
        }
        $row.within = -not @($items | Where-Object {
            $_.workerMs -ge $limit.worker -or $_.routeMs -gt $limit.route -or $_.attempts -gt $limit.attempts -or
            $_.uploadMs -gt $handoffLimit -or $_.receiptMs -gt $handoffLimit }).Count
        [pscustomobject]$row
    } } }
})
$workVerdict = { param($Name) if (-not $workComplete) { 'NOT RUN' } elseif (@($workSummary | Where-Object { $_.path -ceq $Name -and $_.arm -eq 'live' -and -not $_.within }).Count) { 'FAILED' } else { 'PASSED' } }
# Every pair must stay within the approved limits.
$verdict = { param($Name, $Judged = $complete) if (-not $Judged) { 'NOT RUN' } elseif (@($comparison | Where-Object { -not $_.$Name }).Count) { 'FAILED' } else { 'PASSED' } }
$summary = [ordered]@{
    schema = 'wyu.wp18-frame-gate.v12'; scenario = $Scenario; pacing = $Pacing; terrain = $Terrain; referenceMesh = $script:mesh; machineLabel = $MachineLabel; adapter = $Adapter; contact = $Contact
    pairs = $Pairs; ticksPerRun = $Ticks; activeRocks = if ($wake) { 0 } elseif ($coverage) { $falling } else { 128 }; sleepingRocks = if ($coverage) { 1024 - $falling } else { 1024 }; uncoveredRocks = if ($coverage) { $uncovered } else { 0 }; wokenRocksPerEdit = if ($wake) { 128 } else { 0 }
    consumer = if ($installed) { 'installed' } else { 'checkout' }; consumerHost = $script:consumerHost
    installation = if ($installed) { $installed | Select-Object Executable, ManifestSha256, WyuCommit, WyuVersion, GroundworkCommit, GroundworkVersion, GroundworkManifestSha256, ExpectedBundledRuntime, RuntimePackageSha256 }
    clientSha256 = (Get-FileHash -LiteralPath $client -Algorithm SHA256).Hash
    recordingSha256 = (Get-FileHash -LiteralPath $recording -Algorithm SHA256).Hash
    overall = $null; physicsStep = & $verdict 'physicsWithin'; integratedCpuFrame = & $verdict 'hostWorkWithin'
    wakeProcessing = if ($wake -or $coverage) { & $verdict 'wakeWithin' } else { 'NOT RUN' }
    uninterruptedMotion = if ($coverage) { 'NOT RUN' } else { & $verdict 'motionWithin' ($complete -or $workComplete) }
    physicsAllocation = & $verdict 'allocationWithin' ($complete -or $workComplete); contactSweeps = & $verdict 'sweepsWithin' ($complete -or $workComplete)
    unavailableCoverage = if ($coverage) { & $verdict 'lossWithin' } else { 'NOT RUN' }
    protectedMovement = & $workVerdict 'Movement'; protectedEdit = & $workVerdict 'FirstEdit'
    memoryPeak = if (@($runs | Where-Object { -not $_.memoryWithin }).Count) { 'FAILED' } elseif ($complete -or $workComplete) { 'PASSED' } else { 'NOT RUN' }
    limits = 'Additional CPU memory at most 8 MiB, as an upper bound from admission limits. Physics p95 <= 1 ms and p99 <= 2 ms. CPU frame (host work per tick) at most 1 ms above playback at p95 and 2 ms at p99, in every pair. Physics in the four ticks after an edit, or in all ticks after coverage returns, p99 <= 2 ms. Physics without coverage p95 <= 1 ms and p99 <= 2 ms. No held body tick while the terrain is covered. No allocated byte in any live physics step. At most two contact sweeps per serviced rock and tick. Every protected movement: worker < 1500 ms, route <= 3000 ms, at most 3 attempts. Every protected edit: worker < 1550 ms, route <= 3250 ms, at most 2 attempts. Both: upload release to native ready and authorized receipt to consuming tick <= 50 ms each. The frame interval is informational.'
    scope = if ($protected) { 'Protected movement and edit work between two ticks with 128 rolling rocks on the reference collision mesh only. No verdict on physics or frame times.' }
        elseif ($rebase) { "Sustained load with moves of the rendering origin between two ticks, on the $Terrain terrain only. No edit wakes, coverage loss or protected work." }
        elseif ($reference) { "Scenario $Scenario on the reference collision mesh only. No other scenario or protected work." }
        elseif ($wake) { 'Repeated terrain edits on the game terrain only. No sustained load, coverage loss, reference collision mesh or protected work.' }
        elseif ($coverage) { 'Lost and restored coverage on the game terrain only, in regions whose level of detail stays the same. No sustained load, edit wakes, reference collision mesh or protected work.' }
        else { 'Sustained load on the game terrain only. No edit wakes, coverage loss, reference collision mesh or protected work.' }
    terrainWork = $workSummary; comparison = $comparison; runs = $runs
}
# A verdict that a scenario cannot give stays NOT RUN and does not change the overall one.
$verdicts = foreach ($name in 'physicsStep', 'integratedCpuFrame', 'wakeProcessing', 'uninterruptedMotion', 'physicsAllocation', 'contactSweeps', 'unavailableCoverage', 'protectedMovement', 'protectedEdit', 'memoryPeak') { $summary.$name }
$summary.overall = if ('FAILED' -in $verdicts) { 'FAILED' } elseif ($complete -or $workComplete) { 'PASSED' } else { 'NOT RUN' }
$summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'summary.json') -Encoding utf8NoBOM
$comparison | Format-Table pair, physicsP95Us, physicsP99Us, hostWorkP95AddedUs, hostWorkP99AddedUs, intervalP95Percent, intervalP99Percent
if ($coverage) { $comparison | Format-Table pair, lossPhysicsP95Us, lossPhysicsP99Us, lossHostWorkP95AddedUs, lossHostWorkP99AddedUs }
if ($wake -or $coverage) { $comparison | Format-Table pair, wakePhysicsP95Us, wakePhysicsP99Us, wakeHostWorkP95AddedUs, wakeHostWorkP99AddedUs }
if ($protected) { $workSummary | Format-Table path, cohort, arm, samples, workerP50Ms, workerMaxMs, routeP50Ms, routeMaxMs, uploadMaxMs, receiptMaxMs, within }
Write-Host "Overall: $($summary.overall). Physics step: $($summary.physicsStep). Integrated CPU frame: $($summary.integratedCpuFrame). Wake processing: $($summary.wakeProcessing). Unavailable coverage: $($summary.unavailableCoverage). Uninterrupted motion: $($summary.uninterruptedMotion). Physics allocation: $($summary.physicsAllocation). Contact sweeps: $($summary.contactSweeps). Protected movement: $($summary.protectedMovement). Protected edit: $($summary.protectedEdit). Memory peak: $($summary.memoryPeak)."
Write-Host "Evidence: $root"
if ($summary.overall -eq 'FAILED') { throw "The gate FAILED. See $(Join-Path $root 'summary.json')." }
