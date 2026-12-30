# Paired GPU cost of the scene color output (off: the previous display route) or of the detailed night sky. Diagnostic evidence, never a qualification.
param(
    [string]$Assembly = (Join-Path $PSScriptRoot '../artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('hardware', 'warp')][string]$Adapter = 'hardware',
    [ValidateRange(1, 20)][int]$Pairs = 5,
    [string]$MachineLabel = 'unspecified',
    [switch]$Smoke,
    # Adds clouds, aurora and ground fog to both arms.
    [switch]$Effects,
    # Compares the previous catalogue sky (off) with the detailed one (on) at night. Both arms use scene color.
    [switch]$NightSky
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($Adapter -ceq 'warp' -and -not $Smoke) { throw 'GPU timing requires the hardware adapter. WARP supports only -Smoke.' }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a fresh evidence directory.' }
$client = (Resolve-Path -LiteralPath $Assembly).Path
$renderer = (Resolve-Path -LiteralPath (Join-Path (Split-Path -Parent $client) 'Groundwork.Rendering.D3D12.dll')).Path
$clientHash = (Get-FileHash -LiteralPath $client).Hash
$rendererHash = (Get-FileHash -LiteralPath $renderer).Hash
$root = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$phases = 'surface', 'ascent', 'orbit'
$count = if ($Smoke) { 8 } else { 400 }
$deadline = 660000
$prefix = 'PACKAGE G MEASURE '
$samples = [Collections.Generic.List[object]]::new()
$memory = [Collections.Generic.List[object]]::new()
$optical = [Collections.Generic.List[object]]::new()
$identities = @{}
$startedUtc = [DateTime]::UtcNow.ToString('O')

function Percentile($Values, [double]$Fraction) {
    $sorted = @($Values | Sort-Object)
    if ($sorted.Count -eq 0) { throw 'No samples.' }
    $sorted[[int][Math]::Ceiling($sorted.Count * $Fraction) - 1]
}

function Invoke-Arm([int]$Pair, [string]$Mode) {
    $key = "$Pair-$Mode"
    $world = (New-Item -ItemType Directory -Path (Join-Path $root "$key-world")).FullName
    New-Item -ItemType File -Path (Join-Path $world 'wyu-volume-smoke.fixture') | Out-Null
    $start = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $client, '--volume-flight-smoke', 'flight', $world, $Adapter, '42') { $start.ArgumentList.Add($argument) }
    # Only the listed options reach the client. Both arms draw the same terrain from the same camera.
    foreach ($name in @($start.Environment.Keys | Where-Object { $_ -match '^(WYU|GROUNDWORK)_' })) { [void]$start.Environment.Remove($name) }
    $options = @{
        GROUNDWORK_TWILIGHT_PREVIEW='1'; WYU_PACKAGE_E='on'; WYU_PACKAGE_G='on'; WYU_WP13_MEASURE='on'; WYU_WP15='off'
        WYU_PACKAGE_G_MEASURE='on'; WYU_SKY_MEASURE_PHASES='1'
    }
    if ($Smoke) { $options['WYU_SKY_MEASURE_SMOKE'] = '1' }
    if ($Effects) { $options['WYU_SKY_MEASURE_EFFECTS'] = '1' }
    if ($NightSky) {
        $options['WYU_NIGHT_SKY'] = '1'
        if ($Mode -ceq 'off') { $options['WYU_NIGHT_SKY_CATALOGUE'] = '1' }
    }
    $sceneColor = $NightSky -or $Mode -ceq 'on'
    $options['WYU_SCENE_COLOR'] = if ($sceneColor) { '1' } else { '0' }
    foreach ($option in $options.GetEnumerator()) { $start.Environment[$option.Key] = $option.Value }

    $process = [Diagnostics.Process]::Start($start)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $exited = $process.WaitForExit($deadline)
        if (-not $exited) {
            $process.Kill($true)
            $process.WaitForExit()
        }
        $text = $stdout.GetAwaiter().GetResult()
        Set-Content -LiteralPath (Join-Path $root "$key.stdout.log") -Value $text -NoNewline
        Set-Content -LiteralPath (Join-Path $root "$key.stderr.log") -Value $stderr.GetAwaiter().GetResult() -NoNewline
        if (-not $exited) { throw "Arm $key exceeded its deadline." }
        $exitCode = $process.ExitCode
    } finally { $process.Dispose() }

    $lines = @($text -split '\r?\n')
    if ($exitCode -ne 0 -or $lines -cnotcontains 'PASS: WYU WP11 exploration, rebase and native shutdown.') {
        throw "Arm $key failed with exit $exitCode. See $root."
    }
    if ($Adapter -ceq 'hardware' -and -not ($lines -match '^D3D12 adapter: .*software=False\.')) {
        throw "Arm $key did not identify a hardware adapter."
    }
    $rows = @($lines | Where-Object { $_.StartsWith($prefix, [StringComparison]::Ordinal) } |
        ForEach-Object { $_.Substring($prefix.Length) | ConvertFrom-Json })
    foreach ($phase in $phases) {
        $window = @($rows | Where-Object { $_.kind -ceq 'phase' -and $_.phase -ceq $phase })
        if ($window.Count -ne 1 -or $window[0].last - $window[0].first + 1 -ne $count) { throw "Arm $key has no complete $phase window." }
        $window = $window[0]
        if (-not $identities.ContainsKey($phase)) { $identities[$phase] = $window.identity }
        if ($identities[$phase] -cne $window.identity) { throw "The $phase camera, clock or terrain changed in arm $key." }

        # The engine reports its own targets, so the arm is proven by native state and not by the requested option.
        $target = @($rows | Where-Object { $_.kind -ceq 'resource' -and $_.phase -ceq $phase -and $_.resourceOwner -ceq 'SceneColor' })
        if ($target.Count -ne 1) { throw 'The renderer does not report the scene color target. Use a package that contains Groundwork #422.' }
        if ([int]$target[0].Live -ne [int]$sceneColor) { throw "Arm $key drew the $phase phase on the wrong output route." }
        $memory.Add([pscustomobject]@{ Pair=$Pair; Mode=$Mode; Phase=$phase; SceneColorBytes=[long]$target[0].LiveBytes })

        if ($NightSky) {
            $catalogue = if ($Mode -ceq 'on') { 'BrightStarsJ2000V3' } else { 'BrightStarsJ2000V1' }
            $sky = @($rows | Where-Object { $_.kind -ceq 'celestial' -and $_.phase -ceq $phase })
            if ($sky.Count -ne 1 -or $sky[0].catalogue -cne $catalogue) { throw "Arm $key drew the wrong night sky in $phase." }
            if ($phase -ceq 'surface' -and -not ($sky[0].starRadiance -gt 0)) { throw "Arm $key shows no stars on the surface." }
        }

        if ($Effects) {
            $state = @($rows | Where-Object { $_.kind -ceq 'optical' -and $_.phase -ceq $phase })
            if ($state.Count -ne 1 -or -not $state[0].effects) { throw "Arm $key did not request the effects in $phase." }
            # The surface shows all three effects. Higher views may leave the supported range.
            if ($phase -ceq 'surface' -and $state[0].status -cne 'ReadyRasterForeground') {
                throw "Arm $key did not draw the effects: $($state[0].status), $($state[0].reason)."
            }
            $other = @($optical | Where-Object { $_.Phase -ceq $phase -and $_.Status -cne $state[0].status })
            if ($other.Count) { throw "The $phase phase draws the effects in only one arm." }
            $optical.Add([pscustomobject]@{ Pair=$Pair; Mode=$Mode; Phase=$phase; Status=$state[0].status; Reason=$state[0].reason })
        }

        $gpu = @($rows | Where-Object { $_.kind -ceq 'gpu' -and $_.phase -ceq $phase -and $_.owner -eq $window.owner })
        if (@($gpu | ForEach-Object sequence | Sort-Object -Unique).Count -ne $count) { throw "Arm $key misses GPU samples in $phase." }
        if (-not $Smoke -and $gpu.Count -ne $count) { throw "Arm $key drew extra frames in $phase." }
        foreach ($row in $gpu) {
            $frame = [double]$row.frameMicroseconds
            if (-not [double]::IsFinite($frame) -or $frame -le 0 -or -not $row.hasSky) { throw "Arm $key has an invalid GPU sample in $phase." }
            $samples.Add([pscustomobject]@{ Pair=$Pair; Mode=$Mode; Phase=$phase; Sequence=[ulong]$row.sequence
                FrameMs=$frame / 1000; SkyMs=[double]$row.skyMicroseconds / 1000 })
        }
    }
    Write-Host "Arm $key passed."
}

for ($pair = 1; $pair -le $Pairs; $pair++) {
    foreach ($mode in $(if ($pair % 2) { 'off', 'on' } else { 'on', 'off' })) { Invoke-Arm $pair $mode }
}
if ((Get-FileHash -LiteralPath $client).Hash -cne $clientHash -or (Get-FileHash -LiteralPath $renderer).Hash -cne $rendererHash) {
    throw 'Measured assemblies changed during the run.'
}

$samples | Export-Csv -LiteralPath (Join-Path $root 'samples.csv') -NoTypeInformation
$summary = @(foreach ($phase in $phases) {
    foreach ($pair in 0..$Pairs) {
        $rows = @($samples | Where-Object { $_.Phase -ceq $phase -and ($pair -eq 0 -or $_.Pair -eq $pair) })
        $off = @($rows | Where-Object Mode -CEQ 'off' | ForEach-Object FrameMs)
        $on = @($rows | Where-Object Mode -CEQ 'on' | ForEach-Object FrameMs)
        $result = [ordered]@{ Phase=$phase; Pair=$(if ($pair) { "$pair" } else { 'all' }); SamplesPerArm=$on.Count }
        foreach ($point in @(@('P50', 0.50), @('P95', 0.95), @('P99', 0.99))) {
            $before = Percentile $off $point[1]
            $after = Percentile $on $point[1]
            $result["Off$($point[0])Ms"] = [Math]::Round($before, 4)
            $result["On$($point[0])Ms"] = [Math]::Round($after, 4)
            $result["Delta$($point[0])Ms"] = [Math]::Round($after - $before, 4)
        }
        [pscustomobject]$result
    }
})
$summary | Export-Csv -LiteralPath (Join-Path $root 'summary.csv') -NoTypeInformation
$adapters = try { @(Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion) } catch { @() }
[ordered]@{
    Schema=1; Verdict='NOT RUN'; Note='Diagnostic comparison without limits. It does not qualify a default change.'
    MachineLabel=$MachineLabel; Adapter=$Adapter; Adapters=$adapters; OS=[Environment]::OSVersion.VersionString
    Smoke=[bool]$Smoke; Effects=[bool]$Effects; NightSky=[bool]$NightSky; Pairs=$Pairs; SamplesPerPhasePerArm=$count; Seed=42
    ClientSha256=$clientHash; RendererSha256=$rendererHash; StartedUtc=$startedUtc; FinishedUtc=[DateTime]::UtcNow.ToString('O')
    GpuInterval='Clear through the last draw pass, including the scene output pass. Uploads and Present are excluded.'
    Baseline=$(if ($NightSky) { 'Scene color output at night with the previous catalogue sky.' } else { 'Previous display output with the direct sky shaders in both arms.' })
    PhaseIdentities=$identities; SceneColorMemory=$memory; OpticalStatus=$optical; Summary=$summary
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'summary.json')
$summary | Where-Object Pair -CEQ 'all' |
    Format-Table Phase, SamplesPerArm, OffP50Ms, OnP50Ms, OffP95Ms, OnP95Ms, DeltaP95Ms -AutoSize | Out-String -Width 160 | Write-Host
Write-Host "Evidence: $root"
