param(
    [Parameter(Mandatory)][string]$InstalledDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$ManifestPath = (Join-Path $PSScriptRoot 'installer-manifest.json'),
    [Parameter(Mandatory)][ValidatePattern('^[0-9A-Fa-f]{64}$')][string]$ExpectedManifestSha256,
    [ValidateRange(1,50)][int]$Samples = 5,
    [ValidateSet('hardware','warp')][string]$Adapter = 'hardware',
    [ValidateSet('baseline','grouped','horizon')][string]$OrbitMeshes = 'baseline',
    [ValidateSet('Normal','Retry')][string[]]$Cohort = @('Normal','Retry'),
    [ValidateSet('Overlap','AtHandoff')][string]$RecoveryMode = 'Overlap',
    [switch]$TwilightPressure,
    [ValidateSet('far-horizon','orbit-combined')][string]$PressureComposition = 'far-horizon',
    [switch]$IndependentTextureCopy,
    [switch]$TerrainShadows,
    [switch]$SunlitReturn,
    [switch]$UploadLatencyTrace,
    [switch]$PreparationTrace,
    [switch]$ReadinessObserverTrace,
    [switch]$DiagnosticR09Installer,
    [switch]$RequireEarlyColdFallback,
    [switch]$RequireRecoveryColdFallback,
    [switch]$RequireRecoveryMeshRebuild,
    [ValidateSet('ConservativeProof','FullSignScan')][string]$DensityIntervalMode = 'ConservativeProof'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$r09UploadTraceDecoderPath = Join-Path $PSScriptRoot 'Read-R09UploadLatency.ps1'
$r09UploadTraceDecoderSha256 = $null
$r09PreparationTraceDecoderPath = Join-Path $PSScriptRoot 'Read-R09PreparationLatency.ps1'
$r09PreparationTraceDecoderSha256 = $null
$r09ReadinessObserverDecoderPath = Join-Path $PSScriptRoot 'Read-R09ReadinessObserver.ps1'
$r09ReadinessObserverDecoderSha256 = $null
if ($PreparationTrace -and !$UploadLatencyTrace) { throw 'Detailed preparation requires upload latency tracing.' }
if ($ReadinessObserverTrace -and !$UploadLatencyTrace) { throw 'Readiness observation requires upload latency tracing.' }
if ($IndependentTextureCopy -and !$TwilightPressure) { throw 'Independent texture copy pressure requires Twilight pressure.' }
if ($PressureComposition -ceq 'orbit-combined' -and (!$TwilightPressure -or !$IndependentTextureCopy)) {
    throw 'Orbit Combined requires both Twilight pressure and an independent native copy.'
}
if ($TerrainShadows -and $TwilightPressure) { throw 'Terrain shadows are measured on the stock route, without Twilight pressure.' }
if ($SunlitReturn -and $TwilightPressure) { throw 'The sunlit return belongs to the stock route, without Twilight pressure.' }
if ($DiagnosticR09Installer -and (!$TwilightPressure -or !$IndependentTextureCopy)) {
    throw 'The R09 diagnostic installer requires both Twilight and independent texture copy pressure.'
}

function Assert-InstalledPayload([string]$Directory, $Manifest) {
    $expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $Manifest.payload) {
        $path = [string]$entry.path
        if ($path -cnotmatch '^[^\\/:]+(?:/[^\\/:]+)*$' -or $path -match '(?:^|/)\.{1,2}(?:/|$)' -or
            $entry.sha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or !$expected.TryAdd($path, $entry.sha256)) {
            throw "Invalid or duplicate payload entry: $path"
        }
    }
    foreach ($required in 'WorldsYetUnseen.Client.exe','hostfxr.dll','hostpolicy.dll','coreclr.dll') {
        if (!$expected.ContainsKey($required)) { throw "Manifest omits required file: $required" }
    }
    foreach ($item in Get-ChildItem -LiteralPath $Directory -Recurse -Force) {
        $path = [IO.Path]::GetRelativePath($Directory, $item.FullName).Replace('\', '/')
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected reparse point: $path" }
        if ($item.PSIsContainer) { continue }
        if (!$expected.ContainsKey($path)) {
            if ($path -imatch '^unins[0-9]{3}\.(?:exe|dat|msg)$') { continue }
            throw "Unexpected installed file: $path"
        }
        if ((Get-FileHash -LiteralPath $item.FullName).Hash -ine $expected[$path]) {
            throw "Installed payload hash mismatch: $path"
        }
        [void]$expected.Remove($path)
    }
    if ($expected.Count) { throw "Missing installed files: $($expected.Keys -join ', ')" }
}

function Clear-R09InheritedSkyProfile([Diagnostics.ProcessStartInfo]$Start) {
    # Only the measurement child's environment is changed. All optional native
    # sky profiles, including future additions, must be absent for declared Direct.
    foreach ($name in @($Start.Environment.Keys)) {
        if ($name.StartsWith('GROUNDWORK_SKY_', [StringComparison]::OrdinalIgnoreCase)) {
            [void]$Start.Environment.Remove($name)
        }
    }
}

function Invoke-Measurement([string]$Executable, [string]$Slot, [string]$Mode, [string]$Log, [string]$Errors) {
    $start = [Diagnostics.ProcessStartInfo]::new($Executable)
    $start.WorkingDirectory = Split-Path -LiteralPath $Executable
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in '--volume-flight-smoke','flight',$Slot,$Adapter) { $start.ArgumentList.Add($argument) }
    foreach ($name in 'WYU_R09_RECOVERY_AT_HANDOFF','WYU_R09_TEST_FORCE_PREFETCH_MISS','WYU_R09_TEST_FORCE_RECOVERY_COLD',
        'WYU_R09_TEST_FORCE_RECOVERY_MESH_REBUILD','WYU_R09_DENSITY_INTERVAL_MODE','WYU_R09_UPLOAD_LATENCY_TRACE','WYU_R09_PREPARATION_TRACE','WYU_R09_OBSERVER_TRACE',
        'WYU_R09_TWILIGHT_PRESSURE','WYU_R09_INDEPENDENT_TEXTURE_COPY','WYU_R09_SUNLIT_RETURN','WYU_PACKAGE_G_MEASURE','WYU_SKY_MEASURE_SMOKE','WYU_SKY_MEASURE_PHASES',
        'WYU_SKY_DIAGNOSTICS','WYU_ORBIT_DEMO_SMOKE','WYU_ORBIT_PBR','WYU_ORBIT_BOULDER','WYU_ORBIT_PBR_MEASURE','WYU_TERRAIN_FILTERING','WYU_SCENE_COLOR','WYU_SCENE_EXPOSURE','WYU_DAWN_SMOKE',
        'WYU_ORBIT_MESHES','WYU_ORBIT_ROUTE_MEASURE','WYU_ORBIT_ROUTE_HOLD_FRAMES',
        'WYU_HOST_RETRY_SMOKE','WYU_WP13_MEASURE','WYU_PACKAGE_G','WYU_PACKAGE_G_SMOKE',
        'WYU_WP16','WYU_WP16_SMOKE','WYU_WP15','WYU_WP15_PROBE','WYU_WP15_FLIP','WYU_PACKAGE_E',
        'WYU_PACKAGE_E_MEASURE','WYU_PACKAGE_E_WALK','WYU_PACKAGE_E_TIMESTAMP_PAIRS',
        'GROUNDWORK_TWILIGHT_PREVIEW','GROUNDWORK_SKY_LOOKUP_PROTOTYPE','GROUNDWORK_SKY_LOOKUP_REUSE_RESOURCES',
        'WYU_SKY_GPU_PASS_BREAKDOWN',
        'DOTNET_STARTUP_HOOKS','DOTNET_ADDITIONAL_DEPS','DOTNET_SHARED_STORE','DOTNET_DIAGNOSTIC_PORTS',
        'CORECLR_ENABLE_PROFILING','CORECLR_PROFILER','CORECLR_PROFILER_PATH','CORECLR_PROFILER_PATH_32','CORECLR_PROFILER_PATH_64',
        'COR_ENABLE_PROFILING','COR_PROFILER','COR_PROFILER_PATH','COR_PROFILER_PATH_32','COR_PROFILER_PATH_64') {
        [void]$start.Environment.Remove($name)
    }
    $start.Environment['WYU_R09_LATENCY'] = '1'
    if ($UploadLatencyTrace) { $start.Environment['WYU_R09_UPLOAD_LATENCY_TRACE'] = '1' }
    if ($PreparationTrace) { $start.Environment['WYU_R09_PREPARATION_TRACE'] = '1' }
    if ($ReadinessObserverTrace) { $start.Environment['WYU_R09_OBSERVER_TRACE'] = '1' }
    $start.Environment['WYU_R09_DENSITY_INTERVAL_MODE'] = $DensityIntervalMode
    $start.Environment['WYU_ORBIT_MESHES'] = $OrbitMeshes.ToLowerInvariant()
    if ($TwilightPressure) {
        Clear-R09InheritedSkyProfile $start
        $start.Environment['WYU_R09_TWILIGHT_PRESSURE'] = $PressureComposition
        $start.Environment['GROUNDWORK_TWILIGHT_PREVIEW'] = '1'
        $start.Environment['WYU_PACKAGE_G'] = 'on'
        $start.Environment['WYU_PACKAGE_E'] = 'on'
        if ($PressureComposition -ceq 'orbit-combined') {
            $start.Environment['WYU_ORBIT_DEMO_SMOKE'] = '1'
            $start.Environment['WYU_ORBIT_PBR'] = 'on'
            $start.Environment['WYU_ORBIT_BOULDER'] = 'on'
            $start.Environment['WYU_WP15'] = 'on'
            $start.Environment['WYU_WP16_SMOKE'] = '1'
        } else {
            $start.Environment['WYU_WP15'] = 'off'
            $start.Environment['WYU_WP16_SMOKE'] = '0'
        }
    }
    if (!$TwilightPressure) { $start.Environment['WYU_WP15'] = if ($TerrainShadows) { 'on' } else { 'off' } }
    if ($SunlitReturn) { $start.Environment['WYU_R09_SUNLIT_RETURN'] = '1' }
    if ($IndependentTextureCopy) { $start.Environment['WYU_R09_INDEPENDENT_TEXTURE_COPY'] = '1' }
    if ($RecoveryMode -eq 'AtHandoff') { $start.Environment['WYU_R09_RECOVERY_AT_HANDOFF'] = '1' }
    if ($Mode -eq 'Retry') { $start.Environment['WYU_HOST_RETRY_SMOKE'] = '1' }
    if ($RequireEarlyColdFallback) { $start.Environment['WYU_R09_TEST_FORCE_PREFETCH_MISS'] = '1' }
    if ($RequireRecoveryColdFallback) { $start.Environment['WYU_R09_TEST_FORCE_RECOVERY_COLD'] = '1' }
    if ($RequireRecoveryMeshRebuild) { $start.Environment['WYU_R09_TEST_FORCE_RECOVERY_MESH_REBUILD'] = '1' }

    $outputStream = [IO.File]::Create($Log)
    try {
        $errorStream = [IO.File]::Create($Errors)
        try {
            $process = [Diagnostics.Process]::Start($start)
            try {
                $streamDeadline = [System.Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(212))
                $outputCopy = $process.StandardOutput.BaseStream.CopyToAsync($outputStream, $streamDeadline.Token)
                $errorCopy = $process.StandardError.BaseStream.CopyToAsync($errorStream, $streamDeadline.Token)
                if (!$process.WaitForExit(200000)) { throw "Measurement timed out. See $Log." }
                if ($process.ExitCode -ne 0) { throw "Measurement exited with code $($process.ExitCode). See $Log and $Errors." }
            } finally {
                try {
                    if (!$process.HasExited) {
                        $process.Kill($true)
                        if (!$process.WaitForExit(5000)) { throw 'Measurement process did not exit after cancellation.' }
                    }
                    $outputCopy.GetAwaiter().GetResult()
                    $errorCopy.GetAwaiter().GetResult()
                } finally {
                    $streamDeadline.Dispose()
                    $process.Dispose()
                }
            }
        } finally { $errorStream.Dispose() }
    } finally { $outputStream.Dispose() }
}

function Assert-WorkerProfile($Intervals, [string]$Path, [string]$Worker, [string[]]$Stages) {
    $outer = $Intervals["$Path/$Worker"]
    $queue = $Intervals["$Path/$Worker-queue"]
    $observation = $Intervals["$Path/$Worker-completion-observation"]
    if ($queue.ToQpc -ne $outer.FromQpc -or $observation.FromQpc -ne $outer.ToQpc) {
        throw "Invalid scheduler timing for $Path/$Worker. Queue and completion observation must meet Execute."
    }
    $previous = $null
    foreach ($stage in $Stages) {
        $interval = $Intervals["$Path/$Worker-$stage"]
        if ($interval.FromQpc -lt $outer.FromQpc -or $interval.ToQpc -gt $outer.ToQpc -or
            ($null -ne $previous -and $interval.FromQpc -ne $previous.ToQpc)) {
            throw "Invalid timing for $Path/$Worker-$stage. Worker stages must be contiguous and within Execute."
        }
        $previous = $interval
    }
}

function Assert-InventoryTiming($Items, $Outer, [long]$Frequency, [string]$Group) {
    $total = $Outer.ToQpc - $Outer.FromQpc
    $remaining = $total
    foreach ($record in $Items.Values) {
        if ($record.ElapsedTicks -gt $remaining) { throw "Item ticks exceed the outer interval for $Group." }
        $remaining -= $record.ElapsedTicks
        $record.Frequency = $Frequency
        $record.ElapsedMilliseconds = [double]$record.ElapsedTicks * 1000.0 / $Frequency
    }
    $total - $remaining
}

function Compare-BrickInventory($Publishing, $Private, [long]$Frequency, [string]$Mode, [int]$Sample, [string]$Path) {
    $shared = $sameStride = $sameDensity = $sameMaterial = $samePayload = $samePayloadAndStride = $reused = 0
    $privateSharedTicks = $privateSamePayloadTicks = $privateSamePayloadAndStrideTicks = $publishingSamePayloadTicks = 0L
    foreach ($key in $Publishing.Keys) {
        $published = $Publishing[$key]
        if (!$Private.ContainsKey($key)) {
            if ($published.Reused) { throw "Reused brick $Path/$key is missing from the source." }
            continue
        }
        $shared++
        $overlap = $Private[$key]
        $privateSharedTicks += $overlap.ElapsedTicks
        $strideMatches = $published.RequestedStride -eq $overlap.RequestedStride
        $densityMatches = $published.DensitySha256 -ceq $overlap.DensitySha256
        $materialMatches = $published.MaterialSha256 -ceq $overlap.MaterialSha256
        if ($published.Reused) {
            if (!$densityMatches -or !$materialMatches) { throw "Reused brick $Path/$key differs from the source." }
            $reused++
        }
        if ($strideMatches) { $sameStride++ }
        if ($densityMatches) { $sameDensity++ }
        if ($materialMatches) { $sameMaterial++ }
        if ($densityMatches -and $materialMatches) {
            $samePayload++
            $privateSamePayloadTicks += $overlap.ElapsedTicks
            $publishingSamePayloadTicks += $published.ElapsedTicks
            if ($strideMatches) {
                $samePayloadAndStride++
                $privateSamePayloadAndStrideTicks += $overlap.ElapsedTicks
            }
        }
    }
    [pscustomobject]@{
        Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $Path
        PublishingBricks = $Publishing.Count; PrivateBricks = $Private.Count; SharedKeys = $shared
        ReusedBricks = $reused; RebuiltBricks = $Publishing.Count - $reused
        PublishingOnlyKeys = $Publishing.Count - $shared; PrivateOnlyKeys = $Private.Count - $shared
        SameRequestedStride = $sameStride; SameDensity = $sameDensity; SameMaterial = $sameMaterial
        SamePayload = $samePayload; SamePayloadAndRequestedStride = $samePayloadAndStride
        Frequency = $Frequency; PrivateSharedKeyTicks = $privateSharedTicks
        PrivateSamePayloadTicks = $privateSamePayloadTicks; PublishingSamePayloadTicks = $publishingSamePayloadTicks
        PrivateSamePayloadAndRequestedStrideTicks = $privateSamePayloadAndStrideTicks
        PrivateSharedKeyMilliseconds = [double]$privateSharedTicks * 1000.0 / $Frequency
        PrivateSamePayloadMilliseconds = [double]$privateSamePayloadTicks * 1000.0 / $Frequency
        PublishingSamePayloadMilliseconds = [double]$publishingSamePayloadTicks * 1000.0 / $Frequency
        PrivateSamePayloadAndRequestedStrideMilliseconds = [double]$privateSamePayloadAndStrideTicks * 1000.0 / $Frequency
    }
}

function Compare-MeshInventory($Publishing, $Private, [long]$Frequency, [string]$Mode, [int]$Sample, [string]$Path) {
    $shared = $sameLod = $sameTriangleCount = $sameGeometry = $sameLodAndGeometry = $reused = 0
    $privateSharedTicks = $privateSameGeometryTicks = $privateSameLodAndGeometryTicks = $publishingSameLodAndGeometryTicks = 0L
    foreach ($key in $Publishing.Keys) {
        $published = $Publishing[$key]
        if (!$Private.ContainsKey($key)) {
            if ($published.Reused) { throw "Reused mesh $Path/$key is missing from the source." }
            continue
        }
        $shared++
        $overlap = $Private[$key]
        $privateSharedTicks += $overlap.ElapsedTicks
        $lodMatches = $published.LodMask -eq $overlap.LodMask
        $countMatches = $published.TriangleCount -eq $overlap.TriangleCount
        $geometryMatches = $published.GeometrySha256 -ceq $overlap.GeometrySha256
        if ($published.Reused) {
            if (!$lodMatches -or !$countMatches -or !$geometryMatches) { throw "Reused mesh $Path/$key differs from the source." }
            $reused++
        }
        if ($lodMatches) { $sameLod++ }
        if ($countMatches) { $sameTriangleCount++ }
        if ($countMatches -and $geometryMatches) {
            $sameGeometry++
            $privateSameGeometryTicks += $overlap.ElapsedTicks
            if ($lodMatches) {
                $sameLodAndGeometry++
                $privateSameLodAndGeometryTicks += $overlap.ElapsedTicks
                $publishingSameLodAndGeometryTicks += $published.ElapsedTicks
            }
        }
    }
    [pscustomobject]@{
        Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $Path
        PublishingMeshes = $Publishing.Count; PrivateMeshes = $Private.Count; SharedOrigins = $shared
        ReusedMeshes = $reused; RebuiltMeshes = $Publishing.Count - $reused
        PublishingOnlyOrigins = $Publishing.Count - $shared; PrivateOnlyOrigins = $Private.Count - $shared
        SameLodMask = $sameLod; SameTriangleCount = $sameTriangleCount
        SameGeometry = $sameGeometry; SameLodAndGeometry = $sameLodAndGeometry
        Frequency = $Frequency; PrivateSharedOriginTicks = $privateSharedTicks
        PrivateSameGeometryTicks = $privateSameGeometryTicks
        PrivateSameLodAndGeometryTicks = $privateSameLodAndGeometryTicks
        PublishingSameLodAndGeometryTicks = $publishingSameLodAndGeometryTicks
        PrivateSharedOriginMilliseconds = [double]$privateSharedTicks * 1000.0 / $Frequency
        PrivateSameGeometryMilliseconds = [double]$privateSameGeometryTicks * 1000.0 / $Frequency
        PrivateSameLodAndGeometryMilliseconds = [double]$privateSameLodAndGeometryTicks * 1000.0 / $Frequency
        PublishingSameLodAndGeometryMilliseconds = [double]$publishingSameLodAndGeometryTicks * 1000.0 / $Frequency
    }
}

$r09GpuOwners = @('Presentation','Depth','Terrain','Shadow','Props','Readback','Texture','TextureStaging')
# Explicit engine owners absent in older output; once reported, required at every checkpoint.
$r09OptionalGpuOwners = @('Optical','SceneColor')
$r09RendererPhases = @('far-renderer-stop','ground-renderer-startup','ground-renderer-switch',
    'private-build-renderer-overlap','mask-submit-to-receipt')
$r09RecoveryPhases = @('handoff-to-begin-tick','flight-overlap-window','recovery-no-flight-to-begin-tick') + $r09RendererPhases

function Complete-ResourceSamples($ResourceSamples, $GpuOwners, $Intervals, $Identities, [long]$Frequency) {
    $owners = @($r09GpuOwners) + @($r09OptionalGpuOwners | Where-Object { $optional = "/$_"; @($GpuOwners.Keys | Where-Object { $_.EndsWith($optional, [StringComparison]::Ordinal) }).Count })
    if ($ResourceSamples.Count -ne 7 -or $GpuOwners.Count -ne 7 * $owners.Count) {
        throw 'Expected two resource checkpoints per path and one shutdown checkpoint.'
    }
    foreach ($path in 'Movement','FirstEdit','Recovery','Shutdown') {
        $points = if ($path -ceq 'Shutdown') { @('settled') } else { @('held','native-ready') }
        $pathSamples = foreach ($point in $points) {
            $key = "$path/$point"
            $snapshot = $ResourceSamples[$key]
            if ($null -eq $snapshot -or $snapshot.Frequency -ne $Frequency -or !$snapshot.Epoch -or
                $snapshot.CpuLifetimePeakChargedBytes -lt $snapshot.CpuChargedBytes -or
                !$snapshot.ProcessWorkingSetBytes -or !$snapshot.ProcessPrivateBytes -or
                $snapshot.ProcessLifetimePeakWorkingSetBytes -lt $snapshot.ProcessWorkingSetBytes -or
                $snapshot.GpuLedgerOverflow -or $snapshot.GpuSizeUnknown) {
                throw "Missing or incomplete resource evidence: $key."
            }
            $gpuCount = 0
            foreach ($owner in $owners) {
                $entry = $GpuOwners["$key/$owner"]
                if ($null -eq $entry -or $entry.Live -gt 128 -or $entry.Retained -gt 128 -or
                    ((!$entry.Live) -ne (!$entry.LiveBytes)) -or ((!$entry.Retained) -ne (!$entry.RetainedBytes))) {
                    throw "Missing or invalid GPU allocation evidence: $key/$owner."
                }
                $backing = $entry.LiveBytes + $entry.RetainedBytes
                $snapshot.GpuBackingBytes += $backing
                $gpuCount += $entry.Live + $entry.Retained
                if ($owner -ceq 'Terrain') { $snapshot.GpuTerrainBackingBytes = $backing }
            }
            if ($gpuCount -gt 128) { throw "GPU ledger is out of bounds: $key." }

            if ($point -ceq 'settled') {
                if ($snapshot.Qpc -lt $Intervals['Recovery/setup-to-begin-tick'].ToQpc -or
                    $snapshot.Epoch -ne $Identities['Recovery'].Epoch -or
                    $snapshot.Workers -or $snapshot.Queued -or $snapshot.CpuChargedBytes -or
                    $snapshot.Generations -or $snapshot.Readers -or $snapshot.GpuCustody -or $gpuCount) {
                    throw 'CPU terrain, speculative jobs or native GPU allocations remained after shutdown.'
                }
            } else {
                $bounds = if ($point -ceq 'held') { $Intervals["$path/held-upload"] }
                    else { $Intervals["$path/setup-to-begin-tick"] }
                $earliest = if ($point -ceq 'held') { $bounds.FromQpc }
                    else { $Intervals["$path/upload-to-observed-ready"].ToQpc }
                if ($snapshot.Epoch -ne $Identities[$path].Epoch -or $snapshot.Qpc -lt $earliest -or
                    $snapshot.Qpc -gt $bounds.ToQpc -or $snapshot.Workers -ne 1 -or $snapshot.Queued -ne 1 -or
                    !$snapshot.CpuChargedBytes -or !$snapshot.Generations -or !$snapshot.Readers -or
                    ($point -ceq 'native-ready' -and !$snapshot.GpuTerrainBackingBytes)) {
                    throw "Resource checkpoint did not demonstrate combined pressure: $key."
                }
            }
            $snapshot
        }
        if ($path -cne 'Shutdown') {
            $first = $pathSamples[0]
            [pscustomobject]@{
                Cohort = $first.Cohort; Run = $first.Run; Warmup = $first.Warmup; Path = $path
                RendererEpoch = $first.Epoch; Checkpoints = $pathSamples.Count
                CpuChargedSampleMaxBytes = ($pathSamples | Measure-Object CpuChargedBytes -Maximum).Maximum
                ProcessWorkingSetSampleMaxBytes = ($pathSamples | Measure-Object ProcessWorkingSetBytes -Maximum).Maximum
                ProcessPrivateSampleMaxBytes = ($pathSamples | Measure-Object ProcessPrivateBytes -Maximum).Maximum
                GpuBackingSampleMaxBytes = ($pathSamples | Measure-Object GpuBackingBytes -Maximum).Maximum
                GpuTerrainBackingSampleMaxBytes = ($pathSamples | Measure-Object GpuTerrainBackingBytes -Maximum).Maximum
            }
        }
    }
}

# The shadow maps are created with the first shadowed terrain frame and stay with their renderer.
# Movement and FirstEdit hold presented terrain, so missing maps there mean that shadows never ran.
# The shutdown record counts what the Recovery renderer released, including maps created after its checkpoints.
function Assert-TerrainShadowMemory($GpuOwners, [bool]$RequireReturn=$false) {
    $rows = @($GpuOwners | Where-Object Owner -CEQ 'Shadow')
    foreach ($path in 'Movement','FirstEdit') {
        $held = @($rows | Where-Object { $_.Path -ceq $path -and $_.Point -ceq 'held' })
        if ($held.Count -ne 1 -or $held[0].Live -ne 2 -or !$held[0].LiveBytes) {
            throw "Terrain shadows were not resident during the held upload of $path."
        }
    }
    foreach ($row in $rows) {
        $bytes = [long]$row.LiveBytes + $row.RetainedBytes
        if ($bytes -gt 16MB) { throw "Shadow resources exceed 16 MiB at $($row.Path)/$($row.Point): $bytes bytes." }
    }
    if ($RequireReturn) {
        $settled = @($rows | Where-Object { $_.Path -ceq 'Shutdown' -and $_.Point -ceq 'settled' })
        if ($settled.Count -ne 1 -or $settled[0].Released -ne 2 -or !$settled[0].ReleasedBytes -or
            $settled[0].ReleasedBytes -gt 16MB) {
            throw 'The renderer of the return did not create and release exactly two shadow maps within 16 MiB.'
        }
    }
}

# Versioned process/worker receipts are audited separately from Groundwork's
# native role validator. This function never substitutes a second role policy.
function Read-R09ComparisonEvidence([string[]]$Lines, [string]$ExpectedDensityMode,
    [bool]$RequireRetention, [hashtable]$BricksByGroup, [string]$Mode, [int]$Sample,
    [string[]]$ExpectedClassificationGroups) {
    # Caller derives this set from source/reuse roles that Read-Measurements has
    # already validated, never from received classification records.
    $expected = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($group in $ExpectedClassificationGroups) {
        if ($group -cnotmatch '^(Movement|FirstEdit|Recovery)/(publishing|private)$' -or !$expected.Add($group)) {
            throw 'Invalid or duplicate expected classification group.'
        }
    }
    foreach ($required in @('Movement/publishing','FirstEdit/publishing','Recovery/publishing','Recovery/private')) {
        if (!$expected.Contains($required)) { throw "Missing mandatory expected classification group $required." }
    }
    if ($expected.Count -lt 4 -or $expected.Count -gt 6) { throw 'Invalid expected classification group count.' }
    if ($ExpectedDensityMode -cnotin @('ConservativeProof','FullSignScan')) { throw 'Unknown requested density mode.' }
    $densityModes = [Collections.Generic.List[string]]::new()
    $classification = @{}
    $retention = [Collections.Generic.List[object]]::new()
    foreach ($line in $Lines) {
        if ($line.StartsWith('WYU R09 DENSITYMODE', [StringComparison]::Ordinal)) {
            if ($line -cnotmatch '^WYU R09 DENSITYMODE v1 (ConservativeProof|FullSignScan)$') {
                throw "Invalid density-mode receipt: $line"
            }
            $densityModes.Add($Matches[1])
        } elseif ($line.StartsWith('WYU R09 CLASSIFICATION', [StringComparison]::Ordinal)) {
            if ($line -cnotmatch '^WYU R09 CLASSIFICATION v1 (Movement|FirstEdit|Recovery) (publishing|private) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+)$') {
                throw "Invalid classification receipt: $line"
            }
            $path, $role = $Matches[1], $Matches[2]
            $proof, $scan, $surfaceFree, $generated = 3..6 | ForEach-Object { [int]$Matches[$_] }
            $key = "$path/$role"
            if ($classification.ContainsKey($key) -or [long]$proof + $scan -ne $generated -or
                $surfaceFree -gt $generated -or ($ExpectedDensityMode -ceq 'FullSignScan' -and $proof -ne 0)) {
                throw "Invalid or duplicate classification denominator: $line"
            }
            $classification[$key] = [pscustomobject]@{
                Cohort=$Mode; Run=$Sample; Warmup=($Sample -eq 0); Path=$path; Role=$role
                DensityIntervalMode=$ExpectedDensityMode; IntervalProvenBricks=$proof
                FullSignScanBricks=$scan; SurfaceFreeBricks=$surfaceFree; NewlyGeneratedBricks=$generated
            }
        } elseif ($line.StartsWith('WYU R09 RETENTION', [StringComparison]::Ordinal)) {
            if ($line -cnotmatch '^WYU R09 RETENTION v1 (\{.*\})$') { throw 'Invalid retention receipt version or body.' }
            $receipt = $Matches[1] | ConvertFrom-Json
            $sessionId = [guid]::Empty
            $snapshotId = [guid]::Empty
            if ($receipt.valid -isnot [bool] -or !$receipt.valid -or
                $receipt.phase -cnotin @('ActiveSessionHandoff','SessionEnded') -or
                ![guid]::TryParse([string]$receipt.knownSessionIdentity, [ref]$sessionId) -or $sessionId -eq [guid]::Empty -or
                ![guid]::TryParse([string]$receipt.DirectRetention.SessionIdentity, [ref]$snapshotId) -or $snapshotId -ne $sessionId -or
                $receipt.DirectRetention.Complete -isnot [bool] -or !$receipt.DirectRetention.Complete -or
                $receipt.DirectRetention.DirectOnly -isnot [bool] -or !$receipt.DirectRetention.DirectOnly -or
                $receipt.DirectRetention.SessionActive -isnot [bool] -or
                $receipt.DirectRetention.SessionActive -ne ($receipt.phase -ceq 'ActiveSessionHandoff') -or
                ($receipt.nativeChildCount -isnot [int] -and $receipt.nativeChildCount -isnot [long]) -or
                $receipt.nativeChildCount -lt 0 -or $receipt.nativeChildCount -gt [int]::MaxValue -or
                ($receipt.previewCount -isnot [int] -and $receipt.previewCount -isnot [long]) -or
                $receipt.previewCount -lt 0 -or $receipt.previewCount -gt [int]::MaxValue -or $receipt.queue -isnot [bool]) {
                throw 'Invalid successful native retention receipt.'
            }
            if ($receipt.phase -ceq 'SessionEnded' -and
                ($receipt.nativeChildCount -ne 0 -or $receipt.previewCount -ne 0 -or $receipt.queue)) {
                throw 'Terminal native retention receipt is not settled.'
            }
            $retention.Add([pscustomobject]@{
                Cohort=$Mode; Run=$Sample; Warmup=($Sample -eq 0); Ordinal=$retention.Count
                Phase=$receipt.phase; KnownSessionIdentity=$sessionId.ToString('D'); Valid=$receipt.valid
                NativeChildCount=$receipt.nativeChildCount; PreviewCount=$receipt.previewCount; Queue=$receipt.queue
                SnapshotJson=($receipt.DirectRetention | ConvertTo-Json -Depth 12 -Compress)
                ReceiptJson=($receipt | ConvertTo-Json -Depth 14 -Compress)
            })
        }
    }
    if ($densityModes.Count -ne 1 -or $densityModes[0] -cne $ExpectedDensityMode) {
        throw 'Missing, duplicate or wrong effective density-mode receipt.'
    }
    foreach ($key in $expected) {
        if (!$classification.ContainsKey($key) -or !$BricksByGroup.ContainsKey($key)) {
            throw "Missing density classification/inventory group $key."
        }
        $newBricks = @($BricksByGroup[$key].Values | Where-Object { !$_.Reused }).Count
        if ($classification[$key].NewlyGeneratedBricks -ne $newBricks) {
            throw "Classification does not match the actual newly generated inventory for $key."
        }
    }
    if ($classification.Count -ne $expected.Count -or
        @($classification.Keys | Where-Object { !$expected.Contains($_) }).Count -ne 0) {
        throw 'Classification groups do not match the validated offered roles.'
    }
    if ($RequireRetention) {
        # The unchanged R09 route has near->far and far->near handoffs, then shutdown.
        if ($retention.Count -ne 3 -or $retention[0].Phase -cne 'ActiveSessionHandoff' -or
            $retention[1].Phase -cne 'ActiveSessionHandoff' -or $retention[2].Phase -cne 'SessionEnded' -or
            @($retention.KnownSessionIdentity | Select-Object -Unique).Count -ne 1) {
            throw 'R09 did not retain both correlated active handoffs and the final ended-session receipt.'
        }
    } elseif ($retention.Count -ne 0) { throw 'Stock R09 unexpectedly reported Direct Twilight retention.' }
    [pscustomobject]@{ Classification=$classification.Values; Retention=$retention.ToArray() }
}

function Import-R09ReadinessObserverDecoder([string]$Path,[string]$ExpectedSha256) {
    if ($ExpectedSha256 -cnotmatch '^[A-Fa-f0-9]{64}$') { throw 'Readiness observer decoder digest is required.' }
    if (![IO.Path]::IsPathFullyQualified($Path) -or $Path.StartsWith('\\')) { throw 'Use an absolute local readiness decoder.' }
    for ($item=Get-Item -LiteralPath $Path; $null -ne $item;
        $item=if($item -is [IO.FileInfo]){$item.Directory}else{$item.Parent}) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Readiness decoder rejects reparse paths.' }
    }
    $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if ($stream.Length -gt 1048576) { throw 'Readiness decoder source exceeds limit.' }
        $bytes=[byte[]]::new([int]$stream.Length); $stream.ReadExactly($bytes,0,$bytes.Length)
    } finally { $stream.Dispose() }
    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -ine $ExpectedSha256) { throw 'Readiness observer decoder digest mismatch.' }
    $tokens=$null; $errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseInput([Text.UTF8Encoding]::new($false,$true).GetString($bytes),[ref]$tokens,[ref]$errors)
    if ($errors.Count) { throw 'Invalid readiness observer decoder syntax.' }
    $definitions=@($ast.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.FunctionDefinitionAst] })
    $expected='Assert-R09ObserverFields,Assert-R09ObserverInteger,Assert-R09ObserverLocalPath,Convert-R09ObserverValue,Import-R09ObserverUploadReader,Read-R09ObserverLog,Read-R09ReadinessObserver'
    if (($definitions.Name | Sort-Object) -join ',' -cne $expected) { throw 'Unexpected readiness observer definitions.' }
    foreach ($definition in $definitions) {
        . ([scriptblock]::Create($definition.Extent.Text.Replace('function '+$definition.Name,'function script:'+$definition.Name)))
    }
}

function Read-Measurements([string[]]$Lines, [string]$Mode, [int]$Sample, [bool]$RequireUploadTrace=$false,
    [bool]$RequirePreparationTrace=$false, [bool]$RequireReadinessObserverTrace=$false) {
    if ($RequirePreparationTrace -and !$RequireUploadTrace) { throw 'Detailed preparation requires original upload traces.' }
    if ($RequireReadinessObserverTrace -and !$RequireUploadTrace) { throw 'Readiness observation requires original upload traces.' }
    $readinessObserverRows = @()
    $preparationTraceRows = @()
    $uploadTraceRows = @()
    if ($RequireUploadTrace) {
        # Load the actual bounded decoder's function definitions, never its CLI.
        $helper = Get-Item -LiteralPath $r09UploadTraceDecoderPath
        if ($helper.PSIsContainer -or ($helper.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $helper.Length -gt 1048576) {
            throw 'Invalid upload trace decoder source.'
        }
        # Hash and parse the same bounded byte buffer. A later source replacement
        # must not silently change the decoder named by the evidence digest.
        $helperStream = [IO.File]::Open($helper.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
        try {
            if ($helperStream.Length -gt 1048576) { throw 'Upload trace decoder source exceeds limit.' }
            $helperBytes = [byte[]]::new([int]$helperStream.Length)
            $helperStream.ReadExactly($helperBytes, 0, $helperBytes.Length)
        } finally { $helperStream.Dispose() }
        $helperDigest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($helperBytes))
        if ($r09UploadTraceDecoderSha256 -isnot [string] -or $r09UploadTraceDecoderSha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or
            $helperDigest -ine $r09UploadTraceDecoderSha256) { throw 'Upload trace decoder source digest mismatch.' }
        $helperText = [Text.UTF8Encoding]::new($false,$true).GetString($helperBytes)
        $helperTokens=$null; $helperErrors=$null
        $helperAst = [Management.Automation.Language.Parser]::ParseInput($helperText, [ref]$helperTokens, [ref]$helperErrors)
        if ($helperErrors.Count) { throw 'Invalid upload trace decoder syntax.' }
        $definitions = @($helperAst.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.FunctionDefinitionAst] })
        if (($definitions.Name | Sort-Object) -join ',' -cne 'Assert-R09TraceFields,Assert-R09TraceLong,Convert-R09TraceObject,Read-R09UploadLatency') {
            throw 'Unexpected upload trace decoder definitions.'
        }
        foreach ($definition in $definitions) { . ([scriptblock]::Create($definition.Extent.Text)) }
        # Validate all trace paths against original identity/interval rows before
        # accepting this one additional record family in the legacy parser.
        $uploadTraceRows = @(Read-R09UploadLatency $Lines)
        foreach ($record in $uploadTraceRows) {
            $record | Add-Member -NotePropertyName Cohort -NotePropertyValue $Mode
            $record | Add-Member -NotePropertyName Run -NotePropertyValue $Sample
            $record | Add-Member -NotePropertyName Warmup -NotePropertyValue ($Sample -eq 0)
        }
    }
    if ($RequirePreparationTrace) {
        $helper = Get-Item -LiteralPath $r09PreparationTraceDecoderPath
        if ($helper.PSIsContainer -or ($helper.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $helper.Length -gt 1048576) {
            throw 'Invalid preparation trace decoder source.'
        }
        $helperStream = [IO.File]::Open($helper.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
        try {
            if ($helperStream.Length -gt 1048576) { throw 'Preparation trace decoder source exceeds limit.' }
            $helperBytes = [byte[]]::new([int]$helperStream.Length)
            $helperStream.ReadExactly($helperBytes, 0, $helperBytes.Length)
        } finally { $helperStream.Dispose() }
        $helperDigest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($helperBytes))
        if ($r09PreparationTraceDecoderSha256 -isnot [string] -or $r09PreparationTraceDecoderSha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or
            $helperDigest -ine $r09PreparationTraceDecoderSha256) { throw 'Preparation trace decoder source digest mismatch.' }
        $helperText = [Text.UTF8Encoding]::new($false,$true).GetString($helperBytes)
        $helperTokens=$null; $helperErrors=$null
        $helperAst = [Management.Automation.Language.Parser]::ParseInput($helperText, [ref]$helperTokens, [ref]$helperErrors)
        if ($helperErrors.Count) { throw 'Invalid preparation trace decoder syntax.' }
        $definitions = @($helperAst.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.FunctionDefinitionAst] })
        if (($definitions.Name | Sort-Object) -join ',' -cne 'Import-R09OriginalReader,Read-R09PreparationLatency') {
            throw 'Unexpected preparation trace decoder definitions.'
        }
        # Original functions above are already bound to the exact pinned v1 bytes.
        # Never invoke the detail helper's disk-reading import or either decoder CLI.
        $definition = @($definitions | Where-Object Name -CEQ 'Read-R09PreparationLatency')[0]
        . ([scriptblock]::Create($definition.Extent.Text))
        $preparationTraceRows = @(Read-R09PreparationLatency $Lines)
        foreach ($record in $preparationTraceRows) {
            $record | Add-Member -NotePropertyName Cohort -NotePropertyValue $Mode
            $record | Add-Member -NotePropertyName Run -NotePropertyValue $Sample
            $record | Add-Member -NotePropertyName Warmup -NotePropertyValue ($Sample -eq 0)
        }
    }
    $paths = @('Movement','FirstEdit','Recovery')
    $roles = @('publishing','private')
    $workerStages = @('overlay','bricks','plan','mesh','evidence','handoff')
    $brickStages = @('reservation','allocation','density','material','shared-vertices','publish','residual')
    $phases = @('worker','worker-queue','worker-completion-observation','admission','held-upload',
        'upload-to-observed-ready','held-upload-release-to-ready','submit-to-observed-present',
        'observed-present-to-begin-tick','authorized-receipt-to-begin-tick','setup-to-begin-tick')
    $phases += @($workerStages | ForEach-Object { "worker-$_" })
    $privatePhases = @('prebuild-worker','prebuild-worker-queue','prebuild-worker-completion-observation')
    $privatePhases += @($workerStages | ForEach-Object { "prebuild-worker-$_" })
    $expectedClassificationGroups = [Collections.Generic.List[string]]::new()
    if ($RequireReadinessObserverTrace) {
        Import-R09ReadinessObserverDecoder $r09ReadinessObserverDecoderPath $r09ReadinessObserverDecoderSha256
        # All three strict observer records must correlate before the original parser can skip them.
        $readinessObserverRows = @(Read-R09ReadinessObserver $Lines)
        foreach ($record in $readinessObserverRows) {
            $record | Add-Member -NotePropertyName Cohort -NotePropertyValue $Mode
            $record | Add-Member -NotePropertyName Run -NotePropertyValue $Sample
            $record | Add-Member -NotePropertyName Warmup -NotePropertyValue ($Sample -eq 0)
        }
    }
    $intervals = @{}
    $identities = @{}
    $twilightDraws = @{}
    $textureCopies = @{}
    $recoveryCopy = $null
    $boulderDraw = $null
    $recoveryCpu = $null
    $pressure = @{}
    $resourceSamples = @{}
    $gpuOwners = @{}
    $reuse = @{}
    $recoveryBrickSource = $null
    $recoveryMeshPlanReused = $null
    $early = @{}
    $brickTimings = @{}
    $bricksByGroup = @{}
    $meshesByGroup = @{}
    foreach ($path in $paths) {
        foreach ($role in $roles) {
            $bricksByGroup["$path/$role"] = @{}
            $meshesByGroup["$path/$role"] = @{}
        }
    }
    $frequency = 0L
    foreach ($line in $Lines) {
        if ($RequireUploadTrace -and $line -cmatch '^WYU R09 UPLOADTRACE v1 \{.*\}$') { continue }
        if ($RequirePreparationTrace -and $line -cmatch '^WYU R09 PREPARATION v2 \{.*\}$') { continue }
        if ($RequireReadinessObserverTrace -and $line -cmatch '^WYU R09 OBSERVER v1 \{.*\}$') { continue }
        if ($line -cmatch '^WYU R09 IDENTITY (Movement|FirstEdit|Recovery) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+)$') {
            $path = $Matches[1]
            $generation, $frame, $view, $epoch, $accepted, $opened = 2..7 | ForEach-Object { [uint64]$Matches[$_] }
            if ($identities.ContainsKey($path) -or !$generation -or !$frame -or !$view -or !$epoch -or
                !$accepted -or $opened -le $accepted) { throw "Invalid or duplicate identity: $line" }
            $identities[$path] = [pscustomobject]@{
                Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $path
                Generation = $generation; Frame = $frame; View = $view; Epoch = $epoch
                AcceptedTick = $accepted; OpenedTick = $opened
            }
        } elseif ($line -cmatch '^WYU R09 PRESSURE (Movement|FirstEdit|Recovery) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+)$') {
            $path = $Matches[1]
            $cpu, $native, $upload, $retirement = 2..5 | ForEach-Object { [uint64]$Matches[$_] }
            if ($pressure.ContainsKey($path) -or !$cpu) { throw "Invalid or duplicate pressure record: $line" }
            $pressure[$path] = [pscustomobject]@{
                Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $path
                CpuPeakBytes = $cpu; NativePeakBytes = $native; UploadPeakBytes = $upload; RetirementPeakBytes = $retirement
            }
        } elseif ($line -cmatch '^WYU R09 RESOURCE (Movement|FirstEdit|Recovery|Shutdown) (held|native-ready|settled) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([01]) ([01]) ([0-9]+)$') {
            $path, $point = $Matches[1], $Matches[2]
            $key = "$path/$point"
            if ($resourceSamples.ContainsKey($key) -or (($path -ceq 'Shutdown') -ne ($point -ceq 'settled'))) {
                throw "Invalid or duplicate resource checkpoint: $line"
            }
            $resourceSamples[$key] = [pscustomobject]@{
                Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $path; Point = $point
                Qpc = [long]$Matches[3]; Frequency = [long]$Matches[4]; Epoch = [uint64]$Matches[5]
                Workers = [int]$Matches[6]; Queued = [int]$Matches[7]
                CpuChargedBytes = [long]$Matches[8]; CpuLifetimePeakChargedBytes = [long]$Matches[9]
                Generations = [int]$Matches[10]; Readers = [int]$Matches[11]
                ProcessWorkingSetBytes = [long]$Matches[12]; ProcessPrivateBytes = [long]$Matches[13]
                ProcessLifetimePeakWorkingSetBytes = [long]$Matches[14]
                GpuLedgerOverflow = ($Matches[15] -ceq '1'); GpuSizeUnknown = ($Matches[16] -ceq '1')
                GpuCustody = [int]$Matches[17]; GpuBackingBytes = 0L; GpuTerrainBackingBytes = 0L
            }
        } elseif ($line -cmatch '^WYU R09 GPU (Movement|FirstEdit|Recovery|Shutdown) (held|native-ready|settled) ([A-Za-z]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+)$') {
            $path, $point, $owner = $Matches[1], $Matches[2], $Matches[3]
            $key = "$path/$point/$owner"
            if ($gpuOwners.ContainsKey($key) -or ($r09GpuOwners + $r09OptionalGpuOwners) -cnotcontains $owner -or
                (($path -ceq 'Shutdown') -ne ($point -ceq 'settled'))) {
                throw "Invalid or duplicate GPU owner record: $line"
            }
            $gpuOwners[$key] = [pscustomobject]@{
                Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $path; Point = $point
                Owner = $owner; Live = [int]$Matches[4]; LiveBytes = [long]$Matches[5]
                Retained = [int]$Matches[6]; RetainedBytes = [long]$Matches[7]
                Released = [uint64]$Matches[8]; ReleasedBytes = [uint64]$Matches[9]
            }
        } elseif ($line -cmatch '^WYU R09 EARLY (Movement|FirstEdit) (Ready|Pending|Rejected|Unavailable) ([0-9]+) ([0-9]+) ([0-9]+)$') {
            $path, $status = $Matches[1], $Matches[2]
            $attempt, $cut = [long]$Matches[3], [long]$Matches[4]
            $generation = [uint64]$Matches[5]
            if ($early.ContainsKey($path) -or !$cut -or $cut -lt $attempt -or
                (!$attempt -and ($status -cne 'Unavailable' -or $generation)) -or
                ($status -cin @('Ready','Pending') -and !$generation) -or
                ($status -ceq 'Rejected' -and $generation)) {
                throw "Invalid or duplicate early prebuild record: $line"
            }
            $early[$path] = [pscustomobject]@{ Status = $status; AttemptQpc = $attempt; CutQpc = $cut; Generation = $generation }
        } elseif ($line -cmatch '^WYU R09 REUSE (Movement|FirstEdit|Recovery) ([0-9]+) ([0-9]+) ([0-9]+)$') {
            $path = $Matches[1]
            $producer, $consumer, $source = 2..4 | ForEach-Object { [uint64]$Matches[$_] }
            if ($reuse.ContainsKey($path) -or !$consumer -or $producer -eq $consumer -or
                ($source -and $source -ne $producer)) { throw "Invalid or duplicate reuse record: $line" }
            $reuse[$path] = [pscustomobject]@{
                Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $path
                PrivateGeneration = $producer; PublishingGeneration = $consumer; ReuseSourceGeneration = $source
                EarlyStatus = ''; EarlyAttemptQpc = $null; EarlyCutQpc = $null; EarlyAdmittedGeneration = $null
                EarlyLeadMilliseconds = $null; ReadyBeforeCutMilliseconds = $null; ColdFallback = !$source
                ReusedBricks = 0; RebuiltBricks = 0; ReusedMeshes = 0; RebuiltMeshes = 0
                PrivateBrickSourceGeneration = $null; ReusedPrivateBricks = $null; RebuiltPrivateBricks = $null
                ReusedPrivateMeshPlan = $null; ReusedPrivateMeshes = $null; RebuiltPrivateMeshes = $null
            }
        } elseif ($line -cmatch '^WYU R09 RECOVERYBRICKS ([0-9]+)$') {
            if ($null -ne $recoveryBrickSource) { throw "Duplicate Recovery brick source: $line" }
            $recoveryBrickSource = [uint64]$Matches[1]
        } elseif ($line -cmatch '^WYU R09 RECOVERYMESH ([01])$') {
            if ($null -ne $recoveryMeshPlanReused) { throw "Duplicate Recovery mesh plan evidence: $line" }
            $recoveryMeshPlanReused = $Matches[1] -ceq '1'
        } elseif ($line -cmatch '^WYU R09 BRICKTIMING (Movement|FirstEdit|Recovery) (publishing|private) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+)$') {
            $group = "$($Matches[1])/$($Matches[2])"
            if ($brickTimings.ContainsKey($group)) { throw "Duplicate brick timing: $line" }
            $brickTimings[$group] = @(3..8 | ForEach-Object { [long]$Matches[$_] })
        } elseif ($line -cmatch '^WYU R09 BRICK (Movement|FirstEdit|Recovery) (publishing|private) (-?[0-9]+) (-?[0-9]+) (-?[0-9]+) ([12]) ([a-f0-9]{64}) ([a-f0-9]{64}) ([0-9]+) ([01])$') {
            $path, $role = $Matches[1], $Matches[2]
            $x, $y, $z = 3..5 | ForEach-Object { [long]$Matches[$_] }
            $key = "$x,$y,$z"
            $group = $bricksByGroup["$path/$role"]
            $reused = $Matches[10] -ceq '1'
            if ($group.Count -ge 512 -or $group.ContainsKey($key) -or
                ($role -ceq 'private' -and $reused -and $path -cne 'Recovery')) {
                throw "Invalid or duplicate brick: $line"
            }
            $group[$key] = [pscustomobject]@{
                Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $path; Role = $role
                BrickX = $x; BrickY = $y; BrickZ = $z; RequestedStride = [int]$Matches[6]
                DensitySha256 = $Matches[7]; MaterialSha256 = $Matches[8]
                Reused = $reused
                ElapsedTicks = [long]$Matches[9]; Frequency = 0L; ElapsedMilliseconds = 0.0
            }
        } elseif ($line -cmatch '^WYU R09 MESH (Movement|FirstEdit|Recovery) (publishing|private) (-?[0-9]+) (-?[0-9]+) (-?[0-9]+) ([0-9]+) ([0-9]+) ([a-f0-9]{64}) ([0-9]+) ([01])$') {
            $path, $role = $Matches[1], $Matches[2]
            $x, $y, $z = 3..5 | ForEach-Object { [long]$Matches[$_] }
            $key = "$x,$y,$z"
            $group = $meshesByGroup["$path/$role"]
            $reused = $Matches[10] -ceq '1'
            if ($group.Count -ge 64 -or $group.ContainsKey($key) -or
                ($role -ceq 'private' -and $reused -and $path -cne 'Recovery')) {
                throw "Invalid or duplicate mesh: $line"
            }
            $group[$key] = [pscustomobject]@{
                Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $path; Role = $role
                OriginX = $x; OriginY = $y; OriginZ = $z; LodMask = [byte]$Matches[6]
                TriangleCount = [int]$Matches[7]; GeometrySha256 = $Matches[8]
                Reused = $reused
                ElapsedTicks = [long]$Matches[9]; Frequency = 0L; ElapsedMilliseconds = 0.0
            }
        } elseif ($line -cmatch '^WYU R09 (Movement|FirstEdit|Recovery) ([a-z-]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+)$') {
            $path = $Matches[1]
            $phase = $Matches[2]
            $from, $to, $qpc = 3..5 | ForEach-Object { [long]$Matches[$_] }
            $attempts, $denials = 6..7 | ForEach-Object { [int]$Matches[$_] }
            $key = "$path/$phase"
            $expectedAttempts = if ($phase -ne 'admission') { 0 } elseif ($Mode -eq 'Retry') { 2 } else { 1 }
            if ($intervals.ContainsKey($key) -or !$from -or $to -lt $from -or !$qpc -or
                ($frequency -and $qpc -ne $frequency) -or $attempts -ne $expectedAttempts -or
                $denials -ne [Math]::Max(0, $expectedAttempts - 1) -or
                ($phases -cnotcontains $phase -and $privatePhases -cnotcontains $phase -and
                    !($path -ceq 'Recovery' -and $r09RecoveryPhases -ccontains $phase))) {
                throw "Invalid or duplicate interval: $line"
            }
            $frequency = $qpc
            $scope = switch -CaseSensitive ($key) {
                'Recovery/setup-to-begin-tick' {
                    if ($RecoveryMode -eq 'AtHandoff') { 'without-flight-overlap' } else { 'includes-in-flight-overlap' }
                }
                'Recovery/recovery-no-flight-to-begin-tick' { 'without-flight-overlap' }
                'Recovery/flight-overlap-window' { 'flight-before-handoff' }
                'Recovery/handoff-to-begin-tick' { 'return-handoff' }
                'Recovery/far-renderer-stop' { 'renderer-handoff' }
                'Recovery/ground-renderer-startup' { 'renderer-handoff' }
                'Recovery/ground-renderer-switch' { 'renderer-handoff' }
                'Recovery/private-build-renderer-overlap' { 'concurrent-private-build-and-renderer' }
                'Recovery/mask-submit-to-receipt' { 'first-ground-mask' }
            }
            $intervals[$key] = [pscustomobject]@{
                Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $path; Phase = $phase; MeasurementScope = $scope
                FromQpc = $from; ToQpc = $to; Frequency = $qpc; Milliseconds = (($to - $from) * 1000.0 / $qpc)
                Attempts = $attempts; Denials = $denials
            }
        } elseif ($line -cmatch '^WYU R09 RECOVERYCPU ((?:[0-9]+ ){8}[0-9]+)$') {
            if (!$IndependentTextureCopy -or $null -ne $recoveryCpu) {
                throw 'Unexpected or duplicate Recovery pressure at the consuming BeginTick.'
            }
            $original,$consuming,$running,$queued,$workers,$queue,$observed,$released,$settled =
                $Matches[1].Split(' ') | ForEach-Object { [uint64]$_ }
            if (!$original -or $consuming -le $original -or !$running -or $queued -le $running -or
                $workers -ne 1 -or $queue -ne 1 -or !$observed -or $released -lt $observed -or $settled -le $released) {
                throw 'Invalid Recovery speculative job identity or settlement timing at the consuming BeginTick.'
            }
            $recoveryCpu = [pscustomobject]@{
                AdmissionTick=$original; ConsumingTick=$consuming; RunningJob=$running; QueuedJob=$queued
                RunningWorkers=$workers; QueuedWorkers=$queue; ObservedQpc=$observed; ReleasedQpc=$released; SettledQpc=$settled
            }
        } elseif ($line -cmatch '^WYU R09 RECOVERYCOPY (\{.*\})$') {
            if (!$IndependentTextureCopy -or $null -ne $recoveryCopy) {
                throw 'Unexpected or duplicate independent Far Horizon Recovery copy.'
            }
            $recoveryCopy = $Matches[1] | ConvertFrom-Json
        } elseif ($line -cmatch '^WYU R09 TEXTURECOPY (Movement|FirstEdit) ((?:[0-9]+ ){15}[0-9]+)$') {
            $path = $Matches[1]
            if (!$IndependentTextureCopy -or $textureCopies.ContainsKey($path)) {
                throw "Unexpected or duplicate independent texture copy for $path."
            }
            $epoch,$ticket,$fence,$queued,$submitted,$started,$finished,$released,$mask,$presentFence,$presented,
                $retired,$heldFence,$retiredFence,$textureBytes,$stagingBytes = $Matches[2].Split(' ') | ForEach-Object { [uint64]$_ }
            if (!$epoch -or !$ticket -or !$fence -or !$queued -or !$mask -or $queued -gt $submitted -or
                $submitted -gt $started -or $started -ge $finished -or $finished -gt $released -or $released -gt $presented -or
                $presented -gt $retired -or $heldFence -ge $fence -or $presentFence -le $fence -or
                $retiredFence -lt $presentFence -or $textureBytes -lt 2MB -or $stagingBytes -lt 2MB) {
                throw "Invalid native copy fence, retained bytes, or pressure interval for $path."
            }
            $textureCopies[$path] = [pscustomobject]@{
                Cohort=$Mode; Run=$Sample; Warmup=($Sample -eq 0); Path=$path; Epoch=$epoch; Ticket=$ticket; CopyFence=$fence
                WaitQueuedQpc=$queued; SubmittedQpc=$submitted; WorkerStartQpc=$started; WorkerEndQpc=$finished
                ReleasedQpc=$released; MaskSequence=$mask; MaskDrawFence=$null; MaskPresentFence=$presentFence; MaskPresentedQpc=$presented
                RetiredObservationQpc=$retired; HeldCompletedFence=$heldFence; RetiredCompletedFence=$retiredFence
                TextureRetainedBytes=$textureBytes; StagingRetainedBytes=$stagingBytes; OverlapMs=$null; ReleaseToRetiredMs=$null
            }
        } elseif ($line -cmatch '^WYU R09 TWILIGHT (Movement|FirstEdit|Recovery) (far-horizon|orbit-combined) (wyu\.far-horizon\.atmosphere\.v2) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) (2)$') {
            $path = $Matches[1]
            $epoch,$mask,$drawFence,$presentFence,$resourceUses = 4..8 | ForEach-Object { [uint64]$Matches[$_] }
            if (!$TwilightPressure -or $Matches[2] -cne $PressureComposition -or
                $twilightDraws.ContainsKey($path) -or !$epoch -or !$mask -or
                !$drawFence -or $drawFence -ge $presentFence) {
                throw "Invalid native Direct Twilight draw for $path."
            }
            $twilightDraws[$path] = [pscustomobject]@{
                Composition=$Matches[2]; Profile=$Matches[3]; Epoch=$epoch; MaskSequence=$mask
                DrawFence=$drawFence; PresentFence=$presentFence; SkyResourceUses=$resourceUses
            }
        } elseif ($line -cmatch '^WYU R09 ORBITMATERIALS (near|far) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-2]) ([01])$') {
            if ($PressureComposition -cne 'orbit-combined' -or [uint64]$Matches[2] -eq 0 -or
                [uint64]$Matches[3] -eq 0 -or [uint64]$Matches[3] -ge [uint64]$Matches[4] -or
                [uint64]$Matches[5] -lt 10 -or ($Matches[1] -ceq 'far' -and $Matches[7] -ne '0')) {
                throw 'Invalid retired Orbit production terrain/material frame evidence.'
            }
        } elseif ($line -cmatch '^WYU R09 BOULDER boulder_01 landed-stock-los ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) ([0-9]+) (2) (2) ([01]) ([0-9]+) ([0-9]+) ([0-9]+) ([A-F0-9]{64}) (1[0-2]) ([0-2]) maps-resident$') {
            $epoch,$frame,$draw,$present,$completed,$model,$material,$lod,$indices,$draws,$instances =
                1..11 | ForEach-Object { [uint64]$Matches[$_] }
            $digest = $Matches[12]
            $terrainUses = [uint64]$Matches[13]
            $observedShadowMaps = [uint64]$Matches[14]
            $expected = if ($lod -eq 0) {
                @{ Indices=7488; Sha256='C44605FCE6FAD2F71C8096763AD6222FE40F82E31AEB23EDF88210D185B8F948' }
            } else {
                @{ Indices=1488; Sha256='AB9C68D6097C319B8BA103C6F20BDEA9766D06D6AD169CE6450F1528A4033192' }
            }
            if ($PressureComposition -cne 'orbit-combined' -or $null -ne $boulderDraw -or !$epoch -or !$frame -or
                !$draw -or $draw -ge $present -or $present -gt $completed -or
                $indices -ne $expected.Indices -or $digest -cne $expected.Sha256 -or !$draws -or $draws -gt $instances -or
                $terrainUses -lt (10 + $observedShadowMaps)) {
                throw 'Invalid retired Orbit Boulder indexed draw evidence.'
            }
            $boulderDraw = [pscustomobject]@{
                Cohort=$Mode; Run=$Sample; Warmup=$Sample -eq 0; Asset='boulder_01'; Checkpoint='landed-stock-los'; Epoch=$epoch; Frame=$frame
                DrawFence=$draw; PresentFence=$present; CompletedFence=$completed
                Model=$model; Material=$material; Lod=$lod; IndicesPerInstance=$indices; Draws=$draws; Instances=$instances
                MeshSha256=$digest; TerrainResourceUses=$terrainUses; ObservedShadowMaps=$observedShadowMaps; MapsResident=$true
            }
        } elseif ($line -cmatch '^WYU R09 (DENSITYMODE|CLASSIFICATION|RETENTION)(?: |$)') {
            # Validated below by Read-R09ComparisonEvidence after inventories are
            # complete. Only these exact families bypass the legacy parser.
        } elseif ($line.StartsWith('WYU R09 ', [StringComparison]::Ordinal)) {
            throw "Malformed R09 record: $line"
        }
    }
    $brickRows = [Collections.Generic.List[object]]::new()
    $meshRows = [Collections.Generic.List[object]]::new()
    $brickTimingRows = [Collections.Generic.List[object]]::new()
    $brickOverlap = [Collections.Generic.List[object]]::new()
    $meshOverlap = [Collections.Generic.List[object]]::new()
    if ($PressureComposition -ceq 'orbit-combined') {
        $materialLines = @($Lines -cmatch '^WYU R09 ORBITMATERIALS ')
        $nearMaterials = @($materialLines -cmatch '^WYU R09 ORBITMATERIALS near ')
        $farMaterials = @($materialLines -cmatch '^WYU R09 ORBITMATERIALS far ')
        if ($nearMaterials.Count -ne 2 -or $farMaterials.Count -ne 1) {
            throw 'Missing exact native Orbit terrain predecessors for Movement, FirstEdit or Recovery.'
        }
        $recoveryIdentity = $identities['Recovery']
        $recoveryMask = $twilightDraws['Recovery']
        if ($null -eq $boulderDraw -or $null -eq $recoveryIdentity -or $null -eq $recoveryMask -or
            $boulderDraw.Epoch -ne $recoveryIdentity.Epoch -or $boulderDraw.Epoch -ne $recoveryMask.Epoch -or
            $boulderDraw.Frame -le $recoveryIdentity.Frame -or $boulderDraw.PresentFence -le $recoveryMask.PresentFence) {
            throw 'Missing a retired native draw of the installed Orbit Boulder after Recovery on the same near renderer.'
        }
    }
    $generations = [Collections.Generic.HashSet[uint64]]::new()
    foreach ($identity in $identities.Values) {
        if ($TwilightPressure -and $twilightDraws[$identity.Path]?.Epoch -ne $identity.Epoch) {
            throw "Missing native Direct Twilight draw for $($identity.Path) in renderer epoch $($identity.Epoch)."
        }
        if (!$generations.Add($identity.Generation)) { throw "Duplicate publishing generation: $($identity.Generation)" }
    }
    foreach ($path in $paths) {
        foreach ($phase in $phases) {
            if (!$intervals.ContainsKey("$path/$phase")) { throw "Missing interval: $path/$phase" }
        }
        if (!$identities.ContainsKey($path)) { throw "Missing identity: $path" }
        if (!$pressure.ContainsKey($path)) { throw "Missing pressure: $path" }
        Assert-WorkerProfile $intervals $path 'worker' $workerStages
        $hold = $intervals["$path/held-upload"]
        $publishingQueue = $intervals["$path/worker-queue"]
        $publishingObserved = $intervals["$path/worker-completion-observation"]
        $admission = $intervals["$path/admission"]
        $route = $intervals["$path/setup-to-begin-tick"]
        $upload = $intervals["$path/upload-to-observed-ready"]
        $release = $intervals["$path/held-upload-release-to-ready"]
        if ($admission.FromQpc -lt $route.FromQpc -or $admission.ToQpc -gt $publishingQueue.FromQpc -or
            $publishingObserved.ToQpc -gt $upload.FromQpc -or
            $upload.ToQpc -gt $route.ToQpc -or
            $hold.FromQpc -lt $upload.FromQpc -or $hold.ToQpc -ne $release.FromQpc -or
            $release.ToQpc -ne $upload.ToQpc) {
            throw "Invalid admission, publishing or upload ordering for $path."
        }
        if ($IndependentTextureCopy -and $path -cne 'Recovery') {
            $copy = $textureCopies[$path]
            $twilight = $twilightDraws[$path]
            $worker = $intervals["$path/worker"]
            if (!$copy -or $copy.Epoch -ne $identities[$path].Epoch -or $copy.MaskSequence -ge $identities[$path].Frame -or
                $copy.WaitQueuedQpc -lt $route.FromQpc -or $copy.WorkerStartQpc -ne $worker.FromQpc -or
                $copy.WorkerEndQpc -ne $worker.ToQpc -or $copy.RetiredObservationQpc -gt $upload.FromQpc) {
                throw "Missing or mismatched independent native texture copy for $path."
            }
            if ($copy.MaskSequence -ne $twilight.MaskSequence -or $copy.MaskPresentFence -ne $twilight.PresentFence -or
                $copy.CopyFence -ge $twilight.DrawFence) {
                throw "Independent native texture copy does not precede the identified Direct Twilight mask for $path."
            }
            $copy.MaskDrawFence = $twilight.DrawFence
            $copy.OverlapMs = 1000.0 * ($copy.WorkerEndQpc - $copy.WorkerStartQpc) / $frequency
            $copy.ReleaseToRetiredMs = 1000.0 * ($copy.RetiredObservationQpc - $copy.ReleasedQpc) / $frequency
        }
        $transfer = $reuse[$path]
        if ($null -eq $transfer -or $transfer.PublishingGeneration -ne $identities[$path].Generation) {
            throw "Missing reuse source or wrong publishing generation for $path."
        }
        $hasPrivate = $transfer.PrivateGeneration -ne 0
        foreach ($phase in $privatePhases) {
            if ($intervals.ContainsKey("$path/$phase") -ne $hasPrivate) {
                throw "Private profile does not match the offered source for $path/$phase."
            }
        }
        if ($hasPrivate) {
            Assert-WorkerProfile $intervals $path 'prebuild-worker' $workerStages
            $prebuildQueue = $intervals["$path/prebuild-worker-queue"]
            $prebuildObserved = $intervals["$path/prebuild-worker-completion-observation"]
        } elseif ($bricksByGroup["$path/private"].Count -or $meshesByGroup["$path/private"].Count -or
            $brickTimings.ContainsKey("$path/private")) {
            throw "Private inventory has no offered source for $path."
        }
        if ($path -ceq 'Recovery') {
            if (!$hasPrivate -or !$generations.Add($transfer.PrivateGeneration) -or
                $prebuildQueue.FromQpc -lt $admission.ToQpc -or
                $prebuildObserved.ToQpc -gt $publishingQueue.FromQpc) {
                throw 'Recovery requires a synchronous private profile before publishing.'
            }
            $transfer.EarlyStatus = 'Synchronous'
            $privateBricks = $bricksByGroup['Recovery/private']
            $seeded = @($privateBricks.Values | Where-Object Reused).Count
            if ($null -eq $recoveryBrickSource -or
                $recoveryBrickSource -ge $transfer.PublishingGeneration -or
                ($seeded -and !$recoveryBrickSource) -or
                ($RequireRecoveryColdFallback -and ($recoveryBrickSource -or $seeded))) {
                throw 'Invalid Recovery private brick source or fallback evidence.'
            }
            $transfer.PrivateBrickSourceGeneration = $recoveryBrickSource
            $transfer.ReusedPrivateBricks = $seeded
            $transfer.RebuiltPrivateBricks = $privateBricks.Count - $seeded
            $privateMeshes = $meshesByGroup['Recovery/private']
            $meshHits = @($privateMeshes.Values | Where-Object Reused).Count
            if ($null -eq $recoveryMeshPlanReused -or
                ($recoveryMeshPlanReused -and (!$recoveryBrickSource -or $seeded -ne $privateBricks.Count -or
                    $meshHits -ne $privateMeshes.Count)) -or
                (!$recoveryMeshPlanReused -and $meshHits) -or
                (($RequireRecoveryMeshRebuild -or $RequireRecoveryColdFallback) -and $recoveryMeshPlanReused)) {
                throw 'Invalid Recovery private mesh evidence.'
            }
            $transfer.ReusedPrivateMeshPlan = $recoveryMeshPlanReused
            $transfer.ReusedPrivateMeshes = $meshHits
            $transfer.RebuiltPrivateMeshes = $privateMeshes.Count - $meshHits
        } else {
            $decision = $early[$path]
            if ($null -eq $decision -or $decision.AttemptQpc -gt $route.FromQpc -or
                $decision.CutQpc -lt $admission.ToQpc -or $decision.CutQpc -gt $publishingQueue.FromQpc -or
                ($decision.Generation -and ($decision.Generation -ge $transfer.PublishingGeneration -or
                    !$generations.Add($decision.Generation))) -or
                (($decision.Status -ceq 'Ready') -ne $hasPrivate) -or
                ($hasPrivate -and ($transfer.PrivateGeneration -ne $decision.Generation -or
                    $prebuildQueue.FromQpc -lt $decision.AttemptQpc -or $prebuildQueue.FromQpc -gt $route.FromQpc -or
                    $prebuildObserved.ToQpc -gt $route.FromQpc))) {
                throw "Invalid early prebuild ordering or source identity for $path."
            }
            $transfer.EarlyStatus = $decision.Status
            $transfer.EarlyAttemptQpc = $decision.AttemptQpc
            $transfer.EarlyCutQpc = $decision.CutQpc
            $transfer.EarlyAdmittedGeneration = $decision.Generation
            if ($decision.AttemptQpc) {
                $transfer.EarlyLeadMilliseconds = (($route.FromQpc - $decision.AttemptQpc) * 1000.0 / $frequency)
            }
            if ($hasPrivate) {
                $transfer.ReadyBeforeCutMilliseconds = (($decision.CutQpc - $prebuildObserved.ToQpc) * 1000.0 / $frequency)
            }
        }
        $measuredRoles = if ($hasPrivate) { $roles } else { @('publishing') }
        foreach ($role in $measuredRoles) {
            $group = "$path/$role"
            $expectedClassificationGroups.Add($group)
            $bricks = $bricksByGroup[$group]
            $meshes = $meshesByGroup[$group]
            if (!$meshes.Count -or $meshes.Count * 8 -ne $bricks.Count) {
                throw "Invalid inventory for $group. Each mesh must account for eight bricks."
            }
            if (!$brickTimings.ContainsKey($group)) { throw "Missing brick timing for $group." }
            $worker = if ($role -eq 'publishing') { 'worker' } else { 'prebuild-worker' }
            $outerBricks = $intervals["$path/$worker-bricks"]
            $brickItemTicks = Assert-InventoryTiming $bricks $outerBricks $frequency "$group/bricks"
            $null = Assert-InventoryTiming $meshes $intervals["$path/$worker-mesh"] $frequency "$group/meshes"
            $total = $outerBricks.ToQpc - $outerBricks.FromQpc
            $remaining = $brickItemTicks
            $stageTicks = $brickTimings[$group]
            foreach ($ticks in $stageTicks) {
                if ($ticks -gt $remaining) { throw "Brick stage ticks exceed the measured brick item total for $group." }
                $remaining -= $ticks
            }
            $stageTicks = $stageTicks + @($total - $brickItemTicks + $remaining)
            for ($index = 0; $index -lt $brickStages.Count; $index++) {
                $ticks = $stageTicks[$index]
                $brickTimingRows.Add([pscustomobject]@{
                    Cohort = $Mode; Run = $Sample; Warmup = ($Sample -eq 0); Path = $path; Role = $role
                    Phase = $brickStages[$index]; Ticks = $ticks; TotalBrickTicks = $total; Frequency = $frequency
                    Milliseconds = ([double]$ticks * 1000.0 / $frequency)
                })
            }
            foreach ($record in $bricks.Values) { $brickRows.Add($record) }
            foreach ($record in $meshes.Values) { $meshRows.Add($record) }
        }
        $brickMatch = Compare-BrickInventory $bricksByGroup["$path/publishing"] $bricksByGroup["$path/private"] $frequency $Mode $Sample $path
        $meshMatch = Compare-MeshInventory $meshesByGroup["$path/publishing"] $meshesByGroup["$path/private"] $frequency $Mode $Sample $path
        if (($brickMatch.ReusedBricks -or $meshMatch.ReusedMeshes) -and !$transfer.ReuseSourceGeneration) {
            throw "Reused entries have no source generation for $path."
        }
        $transfer.ReusedBricks = $brickMatch.ReusedBricks
        $transfer.RebuiltBricks = $brickMatch.RebuiltBricks
        $transfer.ReusedMeshes = $meshMatch.ReusedMeshes
        $transfer.RebuiltMeshes = $meshMatch.RebuiltMeshes
        $brickOverlap.Add($brickMatch)
        $meshOverlap.Add($meshMatch)
    }
    $route = $intervals['Recovery/setup-to-begin-tick']
    $handoff = $intervals['Recovery/handoff-to-begin-tick']
    $overlap = $intervals['Recovery/flight-overlap-window']
    $noFlight = $intervals['Recovery/recovery-no-flight-to-begin-tick']
    if ($null -eq $handoff -or $handoff.ToQpc -ne $route.ToQpc) { throw 'Invalid Recovery handoff endpoint.' }
    if ($RecoveryMode -eq 'AtHandoff') {
        if ($null -eq $noFlight -or $null -ne $overlap -or $noFlight.FromQpc -ne $route.FromQpc -or
            $noFlight.ToQpc -ne $route.ToQpc -or $handoff.FromQpc -ne $route.FromQpc -or
            $intervals['Recovery/admission'].FromQpc -ne $route.FromQpc) {
            throw 'Recovery without flight must start at handoff and include admission through the consuming tick.'
        }
    } elseif ($null -eq $overlap -or $null -ne $noFlight -or $overlap.FromQpc -ne $route.FromQpc -or
        $overlap.ToQpc -ne $handoff.FromQpc -or $overlap.ToQpc -le $overlap.FromQpc) {
        throw 'Recovery with flight must report the observed preload-to-handoff window separately.'
    }
    foreach ($phase in $r09RendererPhases) {
        if (!$intervals.ContainsKey("Recovery/$phase")) { throw "Missing interval: Recovery/$phase" }
    }
    $farStop = $intervals['Recovery/far-renderer-stop']
    $groundStartup = $intervals['Recovery/ground-renderer-startup']
    $rendererSwitch = $intervals['Recovery/ground-renderer-switch']
    $rendererOverlap = $intervals['Recovery/private-build-renderer-overlap']
    $groundMask = $intervals['Recovery/mask-submit-to-receipt']
    $privateBuild = $intervals['Recovery/prebuild-worker']
    if ($rendererSwitch.FromQpc -lt $handoff.FromQpc -or $rendererSwitch.FromQpc -ne $farStop.FromQpc -or
        $farStop.ToQpc -gt $groundStartup.FromQpc -or $groundStartup.ToQpc -ne $rendererSwitch.ToQpc -or
        $rendererSwitch.ToQpc -gt $groundMask.FromQpc -or
        $groundMask.ToQpc -gt $intervals['Recovery/upload-to-observed-ready'].FromQpc) {
        throw 'Invalid Recovery renderer switch or ground mask ordering.'
    }
    $overlapStart = [Math]::Max($rendererSwitch.FromQpc, $privateBuild.FromQpc)
    $overlapEnd = [Math]::Min($rendererSwitch.ToQpc, $privateBuild.ToQpc)
    if ($overlapEnd -le $overlapStart) {
        $overlapStart = $rendererSwitch.FromQpc
        $overlapEnd = $overlapStart
    }
    if ($rendererOverlap.FromQpc -ne $overlapStart -or $rendererOverlap.ToQpc -ne $overlapEnd) {
        throw 'Recovery renderer overlap does not match the private worker and renderer switch intervals.'
    }
    if ($IndependentTextureCopy) {
        $movementCopy = $textureCopies['Movement']
        $editCopy = $textureCopies['FirstEdit']
        if ($editCopy.Epoch -ne $movementCopy.Epoch -or $editCopy.Ticket -le $movementCopy.Ticket -or
            $editCopy.HeldCompletedFence -lt $movementCopy.RetiredCompletedFence -or
            $editCopy.WaitQueuedQpc -le $movementCopy.RetiredObservationQpc) {
            throw 'FirstEdit must use a distinct native texture copy in the same renderer epoch after Movement retires.'
        }
        if ($null -eq $recoveryCopy) { throw 'Missing independent Far Horizon Recovery copy.' }
        if ($null -eq $recoveryCpu -or $recoveryCpu.ConsumingTick -ne $identities['Recovery'].OpenedTick -or
            $recoveryCpu.ObservedQpc -lt $intervals['Recovery/setup-to-begin-tick'].ToQpc -or
            $null -eq $resourceSamples['Shutdown/settled'] -or $recoveryCpu.SettledQpc -gt $resourceSamples['Shutdown/settled'].Qpc) {
            throw 'Missing or mismatched Recovery speculative pressure through the consuming BeginTick.'
        }
        $far = $recoveryCopy.Far
        $orbitMaterial = $null
        if ($PressureComposition -ceq 'orbit-combined') {
            $orbitMaterial = $far.OrbitMaterial
            if ($null -eq $orbitMaterial) { throw 'Missing held native Orbit Recovery material predecessor.' }
            foreach ($field in 'Epoch','Frame','DrawFence','PresentFence','CopyFence','ResourceUses') {
                if (($orbitMaterial.$field -isnot [int] -and $orbitMaterial.$field -isnot [long]) -or
                    $orbitMaterial.$field -le 0) {
                    throw "Invalid held Orbit Recovery material field $field."
                }
            }
            if ($orbitMaterial.Epoch -ne $far.FarEpoch -or $orbitMaterial.Frame -ne $far.FarFrame -or
                $orbitMaterial.DrawFence -ge $orbitMaterial.PresentFence -or
                $orbitMaterial.PresentFence -ne $far.FarPresentFence -or $orbitMaterial.CopyFence -ne $far.CopyFence -or
                $orbitMaterial.ResourceUses -lt 10) {
                throw 'Held native Orbit material predecessor does not match the Recovery copy.'
            }
        }
        foreach ($field in 'FarEpoch','FarFrame','FarPresentFence','FarPresentQpc','Ticket','CopyFence','WaitQueuedQpc',
            'SubmittedQpc','WorkerStartQpc','WorkerEndQpc','ReleasedQpc','RetiredObservationQpc','HeldCompletedFence',
            'RetiredCompletedFence','TextureRetainedBytes','StagingRetainedBytes') {
            if (($far.$field -isnot [int] -and $far.$field -isnot [long]) -or $far.$field -le 0) {
                throw "Invalid native Far Horizon Recovery field $field."
            }
        }
        foreach ($field in 'NearEpoch','NearMask','NearDrawFence','NearPresentFence','NearPresentQpc') {
            if (($recoveryCopy.$field -isnot [int] -and $recoveryCopy.$field -isnot [long]) -or $recoveryCopy.$field -le 0) {
                throw "Invalid new near Recovery field $field."
            }
        }
        $farStop = $intervals['Recovery/far-renderer-stop']
        $worker = $intervals['Recovery/worker']
        $privateWorker = $intervals['Recovery/prebuild-worker']
        $nearMask = $intervals['Recovery/mask-submit-to-receipt']
        $nearProof = $twilightDraws['Recovery']
        if ($far.FarEpoch -ne ($editCopy.Epoch + 1) -or $recoveryCopy.NearEpoch -ne ($far.FarEpoch + 1) -or
            $far.FarPresentFence -gt $far.HeldCompletedFence -or $far.HeldCompletedFence -ge $far.CopyFence -or
            $far.RetiredCompletedFence -lt $far.CopyFence -or $far.TextureRetainedBytes -lt 2MB -or $far.StagingRetainedBytes -lt 2MB -or
            $far.FarPresentQpc -gt $far.WaitQueuedQpc -or $privateWorker.ToQpc -gt $far.WaitQueuedQpc -or
            $far.WaitQueuedQpc -gt $far.SubmittedQpc -or $far.SubmittedQpc -gt $far.WorkerStartQpc -or
            $far.WorkerStartQpc -ne $worker.FromQpc -or $far.WorkerEndQpc -ne $worker.ToQpc -or
            $far.WorkerEndQpc -gt $far.ReleasedQpc -or $far.ReleasedQpc -gt $far.RetiredObservationQpc -or
            $far.RetiredObservationQpc -gt $farStop.FromQpc -or $far.FarFrame -ge $recoveryCopy.NearMask -or
            $recoveryCopy.NearEpoch -ne $nearProof.Epoch -or $recoveryCopy.NearMask -ne $nearProof.MaskSequence -or
            $recoveryCopy.NearDrawFence -ne $nearProof.DrawFence -or $recoveryCopy.NearPresentFence -ne $nearProof.PresentFence -or
            $recoveryCopy.NearPresentQpc -lt $nearMask.FromQpc -or $recoveryCopy.NearPresentQpc -gt $nearMask.ToQpc) {
            throw 'Far Horizon copy retirement, protected Recovery worker, and distinct near mask are not causally associated.'
        }
        $recoveryCopy = [pscustomobject]([ordered]@{
            Cohort=$Mode; Run=$Sample; Warmup=($Sample -eq 0); Schedule=$RecoveryMode
            FarEpoch=$far.FarEpoch; FarFrame=$far.FarFrame; FarPresentFence=$far.FarPresentFence; FarPresentQpc=$far.FarPresentQpc
            OrbitFarTerrainDrawFence=if ($orbitMaterial) { $orbitMaterial.DrawFence }
            OrbitFarTerrainResourceUses=if ($orbitMaterial) { $orbitMaterial.ResourceUses }
            Ticket=$far.Ticket; CopyFence=$far.CopyFence; WaitQueuedQpc=$far.WaitQueuedQpc; SubmittedQpc=$far.SubmittedQpc
            WorkerStartQpc=$far.WorkerStartQpc; WorkerEndQpc=$far.WorkerEndQpc; ReleasedQpc=$far.ReleasedQpc
            RetiredObservationQpc=$far.RetiredObservationQpc; HeldCompletedFence=$far.HeldCompletedFence
            RetiredCompletedFence=$far.RetiredCompletedFence; TextureRetainedBytes=$far.TextureRetainedBytes
            StagingRetainedBytes=$far.StagingRetainedBytes; FarStopStartedQpc=$farStop.FromQpc
            NearEpoch=$recoveryCopy.NearEpoch; NearMask=$recoveryCopy.NearMask; NearDrawFence=$recoveryCopy.NearDrawFence
            NearPresentFence=$recoveryCopy.NearPresentFence; NearPresentQpc=$recoveryCopy.NearPresentQpc
            SpeculativeAdmissionTick=$recoveryCpu.AdmissionTick; ConsumingTick=$recoveryCpu.ConsumingTick
            RunningJob=$recoveryCpu.RunningJob; QueuedJob=$recoveryCpu.QueuedJob
            SpeculativeWorkersAtConsume=$recoveryCpu.RunningWorkers; SpeculativeQueuedAtConsume=$recoveryCpu.QueuedWorkers
            SpeculativeObservedQpc=$recoveryCpu.ObservedQpc; SpeculativeReleasedQpc=$recoveryCpu.ReleasedQpc
            SpeculativeSettledQpc=$recoveryCpu.SettledQpc
            OverlapMs=1000.0 * ($far.WorkerEndQpc - $far.WorkerStartQpc) / $frequency
            ReleaseToRetiredMs=1000.0 * ($far.RetiredObservationQpc - $far.ReleasedQpc) / $frequency
        })
    }
    $comparison = Read-R09ComparisonEvidence $Lines $DensityIntervalMode ([bool]$TwilightPressure) $bricksByGroup $Mode $Sample ($expectedClassificationGroups.ToArray())
    $resourcePeaks = @(Complete-ResourceSamples $resourceSamples $gpuOwners $intervals $identities $frequency)
    $result = [pscustomobject]@{
        Intervals = $intervals.Values; Identities = $identities.Values; Pressure = $pressure.Values; Frequency = $frequency
        Bricks = $brickRows; Meshes = $meshRows; BrickTimings = $brickTimingRows
        BrickOverlap = $brickOverlap; MeshOverlap = $meshOverlap; Reuse = $reuse.Values
        ResourceSamples = $resourceSamples.Values; GpuOwners = $gpuOwners.Values; ResourcePeaks = $resourcePeaks
        Classification = $comparison.Classification; Retention = $comparison.Retention
        TextureCopies = $textureCopies.Values
        RecoveryCopy = $recoveryCopy
        BoulderDraw = $boulderDraw
    }
    if ($RequireUploadTrace) { $result | Add-Member -NotePropertyName UploadLatencyTrace -NotePropertyValue $uploadTraceRows }
    if ($RequirePreparationTrace) { $result | Add-Member -NotePropertyName PreparationTrace -NotePropertyValue $preparationTraceRows }
    if ($RequireReadinessObserverTrace) { $result | Add-Member -NotePropertyName ReadinessObserverTrace -NotePropertyValue $readinessObserverRows }
    $result
}

$out = [IO.Path]::GetFullPath($OutputDirectory)
if ($ReadinessObserverTrace) {
    # Validate the new diagnostic output path before any directory/file creation.
    $sourceObserverPath=Join-Path $PSScriptRoot 'Read-R09ReadinessObserver.ps1'
    $sourceObserverInfo=Get-Item -LiteralPath $sourceObserverPath
    if ($sourceObserverInfo.PSIsContainer -or $sourceObserverInfo.Length -gt 1048576) { throw 'Invalid readiness decoder source.' }
    Import-R09ReadinessObserverDecoder $sourceObserverPath (Get-FileHash -LiteralPath $sourceObserverPath).Hash
    Assert-R09ObserverLocalPath $OutputDirectory
}
if ((Test-Path -LiteralPath $out) -or (Test-Path -LiteralPath "$out.zip")) { throw 'Choose a new evidence output directory.' }
$installed = Get-Item -LiteralPath $InstalledDirectory
if (!$installed.PSIsContainer -or ($installed.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Use a regular installed WYU directory.'
}
$installRoot = $installed.FullName
$installPrefix = [IO.Path]::TrimEndingDirectorySeparator($installRoot) + [IO.Path]::DirectorySeparatorChar
if ($out.StartsWith($installPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Store evidence outside the install directory.' }
[void][IO.Directory]::CreateDirectory($out)

$previousCulture = [Globalization.CultureInfo]::CurrentCulture
[Globalization.CultureInfo]::CurrentCulture = [Globalization.CultureInfo]::InvariantCulture
$rows = [Collections.Generic.List[object]]::new()
$identities = [Collections.Generic.List[object]]::new()
$pressure = [Collections.Generic.List[object]]::new()
$resourceSampleRows = [Collections.Generic.List[object]]::new()
$gpuOwnerRows = [Collections.Generic.List[object]]::new()
$resourcePeakRows = [Collections.Generic.List[object]]::new()
$bricks = [Collections.Generic.List[object]]::new()
$meshes = [Collections.Generic.List[object]]::new()
$brickTimings = [Collections.Generic.List[object]]::new()
$brickOverlap = [Collections.Generic.List[object]]::new()
$meshOverlap = [Collections.Generic.List[object]]::new()
$reuseRows = [Collections.Generic.List[object]]::new()
$textureCopyRows = [Collections.Generic.List[object]]::new()
$recoveryCopyRows = [Collections.Generic.List[object]]::new()
$boulderDrawRows = [Collections.Generic.List[object]]::new()
$classificationRows = [Collections.Generic.List[object]]::new()
$retentionRows = [Collections.Generic.List[object]]::new()
$uploadLatencyRows = [Collections.Generic.List[object]]::new()
$preparationTraceRows = [Collections.Generic.List[object]]::new()
$readinessObserverRows = [Collections.Generic.List[object]]::new()
$work = $null
try {
    $manifestFile = (Get-Item -LiteralPath $ManifestPath).FullName
    $archivedManifest = Join-Path $out 'installer-manifest.json'
    Copy-Item -LiteralPath $manifestFile -Destination $archivedManifest
    $manifestHash = (Get-FileHash -LiteralPath $archivedManifest).Hash
    $inputPaths = @($archivedManifest,$PSCommandPath)
    if ($UploadLatencyTrace) {
        $helperSource = Join-Path $PSScriptRoot 'Read-R09UploadLatency.ps1'
        $r09UploadTraceDecoderPath = Join-Path $out 'Read-R09UploadLatency.ps1'
        Copy-Item -LiteralPath $helperSource -Destination $r09UploadTraceDecoderPath
        $r09UploadTraceDecoderSha256 = (Get-FileHash -LiteralPath $r09UploadTraceDecoderPath).Hash
        $inputPaths += $r09UploadTraceDecoderPath
    }
    if ($PreparationTrace) {
        $helperSource = Join-Path $PSScriptRoot 'Read-R09PreparationLatency.ps1'
        $r09PreparationTraceDecoderPath = Join-Path $out 'Read-R09PreparationLatency.ps1'
        Copy-Item -LiteralPath $helperSource -Destination $r09PreparationTraceDecoderPath
        $r09PreparationTraceDecoderSha256 = (Get-FileHash -LiteralPath $r09PreparationTraceDecoderPath).Hash
        $inputPaths += $r09PreparationTraceDecoderPath
    }
    if ($ReadinessObserverTrace) {
        $helperSource = Join-Path $PSScriptRoot 'Read-R09ReadinessObserver.ps1'
        $r09ReadinessObserverDecoderPath = Join-Path $out 'Read-R09ReadinessObserver.ps1'
        Assert-R09ObserverLocalPath $helperSource
        Assert-R09ObserverLocalPath $r09ReadinessObserverDecoderPath
        $observerSourceStream=[IO.File]::Open($helperSource,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
        try {
            if ($observerSourceStream.Length -gt 1048576) { throw 'Readiness decoder source exceeds limit.' }
            $observerSourceBytes=[byte[]]::new([int]$observerSourceStream.Length)
            $observerSourceStream.ReadExactly($observerSourceBytes,0,$observerSourceBytes.Length)
        } finally { $observerSourceStream.Dispose() }
        $observerCopyStream=[IO.File]::Open($r09ReadinessObserverDecoderPath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
        try { $observerCopyStream.Write($observerSourceBytes,0,$observerSourceBytes.Length) } finally { $observerCopyStream.Dispose() }
        $r09ReadinessObserverDecoderSha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($observerSourceBytes))
        $inputPaths += $r09ReadinessObserverDecoderPath
        Import-R09ReadinessObserverDecoder $r09ReadinessObserverDecoderPath $r09ReadinessObserverDecoderSha256
    }
    Get-FileHash -LiteralPath $inputPaths |
        Select-Object @{n='File';e={Split-Path $_.Path -Leaf}},Hash |
        Export-Csv -LiteralPath (Join-Path $out 'input-hashes.csv') -NoTypeInformation
    if ($manifestHash -ine $ExpectedManifestSha256) { throw 'Unexpected installer manifest digest.' }
    $manifest = Get-Content -LiteralPath $archivedManifest -Raw | ConvertFrom-Json
    if ($manifest.schemaVersion -ne 1 -or $manifest.target -cne 'win-x64' -or
        $manifest.wyuVersion -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+$' -or
        $manifest.wyuCommit -cnotmatch '^[A-Fa-f0-9]{40}$' -or $manifest.groundworkCommit -cnotmatch '^[A-Fa-f0-9]{40}$' -or
        $manifest.groundworkManifestSha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or
        $manifest.installerSha256 -cnotmatch '^[A-Fa-f0-9]{64}$') { throw 'Unexpected win-x64 installer manifest.' }
    if ($DiagnosticR09Installer) {
        $isolated = $manifest.PSObject.Properties['diagnosticR09Instance']?.Value
        if ($manifest.installer -cnotmatch '^WYU-R09-\d+\.\d+\.\d+-win-x64\.exe$' -or
            $isolated -isnot [bool] -or !$isolated) {
            throw 'The local R09 diagnostic run requires the verified isolated R09 installer.'
        }
    }
    if ($TwilightPressure -and !$DiagnosticR09Installer -and
        $manifest.installer -cnotmatch '^WYU-Twilight-Preview-Unqualified-\d+\.\d+\.\d+-win-x64\.exe$') {
        throw 'Twilight pressure requires the verified Twilight Preview installer.'
    }
    Assert-InstalledPayload $installRoot $manifest
    $exe = Join-Path $installRoot 'WorldsYetUnseen.Client.exe'
    $meta = [ordered]@{
        Schema = 'wyu-r09-installed-flight-v12'; UTC = [DateTime]::UtcNow.ToString('o')
        OS = [Environment]::OSVersion.VersionString; LogicalProcessors = [Environment]::ProcessorCount
        Adapter = $Adapter; Cohorts = $Cohort; SamplesPerCohort = $Samples; WarmupsPerCohort = 1
        DensityIntervalMode = $DensityIntervalMode
        UploadLatencyTrace = [bool]$UploadLatencyTrace
        UploadLatencyDecoderSha256 = $r09UploadTraceDecoderSha256
        PreparationTrace = [bool]$PreparationTrace
        PreparationDecoderSha256 = $r09PreparationTraceDecoderSha256
        ReadinessObserverTrace = [bool]$ReadinessObserverTrace
        ReadinessObserverDecoderSha256 = $r09ReadinessObserverDecoderSha256
        ReadinessObserverScope = if ($ReadinessObserverTrace) { 'INSTRUMENTED_POLL_DIAGNOSTIC_ONLY; no historical, GPU, display or production qualification' }
        ReadinessObserverInstrumented = [bool]$ReadinessObserverTrace
        ComparisonArm = if ($DensityIntervalMode -ceq 'FullSignScan') { 'control' } else { 'candidate' }
        OrbitMeshes = $OrbitMeshes.ToLowerInvariant()
        OrbitMeshEvidence = if ($OrbitMeshes -ne 'baseline') { 'Exact first orbital renderer Present receipt in each child log' }
        TwilightPressure = [bool]$TwilightPressure
        RenderingProfile = if ($TwilightPressure) { 'Direct' } else { 'Stock' }
        DirectProfileEnvironmentSanitized = [bool]$TwilightPressure
        PressureComposition = if ($TwilightPressure) { $PressureComposition }
        TerrainShadows = [bool]$TerrainShadows
        SunlitReturn = [bool]$SunlitReturn
        IndependentGpuCopyPressure = [bool]$IndependentTextureCopy
        IndependentGpuCopyPaths = if ($IndependentTextureCopy) { @('Movement','FirstEdit','Recovery') } else { @() }
        RecoveryNativeCopySchedule = if ($IndependentTextureCopy) { 'Early or boundary trigger; protected execution and far copy retirement finish before further work on the far queue' }
        DiagnosticR09Installer = [bool]$DiagnosticR09Installer
        VerifiedIsolatedR09Instance = [bool]$DiagnosticR09Installer
        InstallerEvidence = if ($DiagnosticR09Installer) { 'Local R09 diagnostic only' }
            elseif ($TwilightPressure) { 'Unqualified Twilight Preview' } else { 'Installed R09 fixture' }
        RecoveryMode = $RecoveryMode
        EarlyPrefetchMode = if ($RequireEarlyColdFallback) { 'forced-pending' } else { 'natural' }
        RecoveryBrickMode = if ($RequireRecoveryColdFallback) { 'forced-cold' } else { 'published-bricks' }
        RecoveryMeshMode = if ($RequireRecoveryMeshRebuild -or $RequireRecoveryColdFallback) {
            'forced-mesh-rebuild'
        } else { 'published-terrain' }
        WyuCommit = $manifest.wyuCommit; GroundworkCommit = $manifest.groundworkCommit
        GroundworkVersion = $manifest.groundworkVersion; GroundworkManifestSha256 = $manifest.groundworkManifestSha256
        InstallerSha256 = $manifest.installerSha256; InstallerManifestSha256 = $manifestHash
        Runtime = $manifest.runtime; SDK = $manifest.sdk
    }
    try {
        $meta.Processor = @(Get-CimInstance Win32_Processor | Select-Object Name,NumberOfCores,NumberOfLogicalProcessors)
        $meta.MemoryBytes = (Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory
        $meta.Video = @(Get-CimInstance Win32_VideoController | Select-Object Name,DriverVersion)
    } catch { $meta.InventoryError = $_.Exception.Message }
    $meta | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'machine.json')

    $temp = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).ProviderPath
    $work = Join-Path $temp ('wyu-r09-slots-' + [guid]::NewGuid().ToString('N'))
    if (Test-Path -LiteralPath $work) { throw 'Measurement slot directory already exists.' }
    [void][IO.Directory]::CreateDirectory($work)
    foreach ($mode in ($Cohort | Select-Object -Unique)) {
        for ($sample = 0; $sample -le $Samples; $sample++) {
            $label = "$mode-$sample"
            $slot = Join-Path $work $label
            [void][IO.Directory]::CreateDirectory($slot)
            [IO.File]::WriteAllText((Join-Path $slot 'wyu-volume-smoke.fixture'), '')
            $log = Join-Path $out "$label.stdout"
            $errors = Join-Path $out "$label.stderr"
            Invoke-Measurement $exe $slot $mode $log $errors
            # Observer transport validates strict UTF-8 and physical lines before boundaries are lost.
            # The ordinary path retains its existing read and acceptance behavior.
            $lines = if ($ReadinessObserverTrace) { (Read-R09ObserverLog $log).Lines } else { @(Get-Content -LiteralPath $log) }
            if ($OrbitMeshes -ne 'baseline') {
                $expectedHorizon = if ($OrbitMeshes -eq 'horizon') { '1' } else { '0' }
                $expectedTextured = if ($TwilightPressure -and $PressureComposition -eq 'orbit-combined') { '1' } else { '0' }
                $pattern = '^R09 ORBIT MESH receipt mode={0} groups=97 horizon={1} textured={2} sequence=[1-9][0-9]* epoch=[1-9][0-9]*$' -f
                    $OrbitMeshes.ToLowerInvariant(), $expectedHorizon, $expectedTextured
                $receipts = @($lines -cmatch '^R09 ORBIT MESH receipt ')
                if ($receipts.Count -ne 1 -or $receipts[0] -cnotmatch $pattern) {
                    throw "The installed orbital renderer did not present the requested $OrbitMeshes mesh mode. See $log."
                }
            }
            $finalReport = $lines -cmatch '^D3D12 live-object report:' | Select-Object -Last 1
            $retainedSuffix = if ($TwilightPressure) { '; retained preview objects=0' } else { '' }
            $settledPattern = 'errors=0, corruption=0, discarded=0, HRESULT=0x00000000, live child objects=0, retained session queue=False' + $retainedSuffix + '\.$'
            if ((Get-Item -LiteralPath $errors).Length -or !($lines -cmatch '^WP11 LANDED generation=2 ') -or
                $lines -cnotcontains 'PASS: WYU WP11 exploration, rebase and native shutdown.' -or
                $finalReport -cnotmatch $settledPattern -or
                ($mode -eq 'Retry' -and $lines -cnotcontains 'WP11 HOST RETRY SETTLED terrain=0 readers=0 generations=0')) {
                throw "$label did not demonstrate landing and clean settlement. See $log and $errors."
            }
            $run = Read-Measurements $lines $mode $sample ([bool]$UploadLatencyTrace) ([bool]$PreparationTrace) ([bool]$ReadinessObserverTrace)
            if ($SunlitReturn -and @($lines -ceq 'WP15 SUNLIT RETURN tick=17000').Count -ne 1) {
                throw "$label did not run the sunlit return. The installed client may not support it. See $log."
            }
            if ($TerrainShadows) { Assert-TerrainShadowMemory $run.GpuOwners ([bool]$SunlitReturn) }
            if ($UploadLatencyTrace) { foreach ($record in $run.UploadLatencyTrace) { $uploadLatencyRows.Add($record) } }
            if ($PreparationTrace) { foreach ($record in $run.PreparationTrace) { $preparationTraceRows.Add($record) } }
            if ($ReadinessObserverTrace) { foreach ($record in $run.ReadinessObserverTrace) { $readinessObserverRows.Add($record) } }
            if ($RequireEarlyColdFallback) {
                foreach ($decision in $run.Reuse | Where-Object Path -In @('Movement','FirstEdit')) {
                    if ($decision.EarlyStatus -cne 'Pending' -or !$decision.ColdFallback) {
                        throw "$label did not demonstrate forced pending fallback for $($decision.Path)."
                    }
                }
            }
            if ($rows.Count -gt 0 -and $run.Frequency -ne $rows[0].Frequency) {
                throw "$label used a different QPC frequency. See $log."
            }
            foreach ($record in $run.Classification) { $classificationRows.Add($record) }
            foreach ($record in $run.Retention) { $retentionRows.Add($record) }
            foreach ($record in $run.Intervals) { $rows.Add($record) }
            foreach ($record in $run.Identities) { $identities.Add($record) }
            foreach ($record in $run.Pressure) { $pressure.Add($record) }
            foreach ($record in $run.ResourceSamples) { $resourceSampleRows.Add($record) }
            foreach ($record in $run.GpuOwners) { $gpuOwnerRows.Add($record) }
            $resourcePeakRows.AddRange($run.ResourcePeaks)
            $bricks.AddRange($run.Bricks)
            $meshes.AddRange($run.Meshes)
            $brickTimings.AddRange($run.BrickTimings)
            $brickOverlap.AddRange($run.BrickOverlap)
            $meshOverlap.AddRange($run.MeshOverlap)
            foreach ($record in $run.Reuse) { $reuseRows.Add($record) }
            foreach ($record in $run.TextureCopies) { $textureCopyRows.Add($record) }
            if ($run.RecoveryCopy) { $recoveryCopyRows.Add($run.RecoveryCopy) }
            if ($run.BoulderDraw) { $boulderDrawRows.Add($run.BoulderDraw) }
            Write-Host "$label passed."
        }
    }

    $ceilings = @{ Movement = @(1500,3000); FirstEdit = @(1550,3250); Recovery = @(2000,4000) }
    $summary = $rows | Where-Object { !$_.Warmup } | Group-Object Cohort,Path,Phase | ForEach-Object {
        $g = $_.Group[0]
        $values = @($_.Group.Milliseconds | Sort-Object)
        $n = $values.Count
        $limit = switch ($g.Phase) {
            'worker' { $ceilings[$g.Path][0] }
            'setup-to-begin-tick' { if ($g.Path -ne 'Recovery') { $ceilings[$g.Path][1] } }
            'recovery-no-flight-to-begin-tick' { $ceilings.Recovery[1] }
            'held-upload-release-to-ready' { 50 }
            'authorized-receipt-to-begin-tick' { 50 }
        }
        [pscustomobject]@{
            Cohort = $g.Cohort; Path = $g.Path; Phase = $g.Phase; MeasurementScope = $g.MeasurementScope; Samples = $n
            P50Ms = $values[[int][Math]::Ceiling($n * 0.50) - 1]
            P95Ms = $values[[int][Math]::Ceiling($n * 0.95) - 1]
            P99Ms = $values[[int][Math]::Ceiling($n * 0.99) - 1]
            MaxMs = $values[-1]; ProposedLimitMs = $limit
            AboveProposedLimit = if ($null -ne $limit) { @($values | Where-Object { $_ -gt $limit }).Count }
        }
    }
    $summary | Sort-Object Cohort,Path,Phase | Export-Csv -LiteralPath (Join-Path $out 'summary.csv') -NoTypeInformation
} catch {
    $_ | Out-String | Set-Content -LiteralPath (Join-Path $out 'run-error.txt')
    throw
} finally {
    try {
        if ($UploadLatencyTrace -and ((Get-FileHash -LiteralPath $r09UploadTraceDecoderPath).Hash -ine $r09UploadTraceDecoderSha256)) {
            throw 'Archived upload trace decoder changed during measurement.'
        }
        if ($PreparationTrace -and ((Get-FileHash -LiteralPath $r09PreparationTraceDecoderPath).Hash -ine $r09PreparationTraceDecoderSha256)) {
            throw 'Archived preparation trace decoder changed during measurement.'
        }
        if ($ReadinessObserverTrace -and ((Get-FileHash -LiteralPath $r09ReadinessObserverDecoderPath).Hash -ine $r09ReadinessObserverDecoderSha256)) {
            throw 'Archived readiness observer decoder changed during measurement.'
        }
        $rows | Sort-Object Cohort,Run,Path,Phase | Export-Csv -LiteralPath (Join-Path $out 'observations.csv') -NoTypeInformation
        $identities | Sort-Object Cohort,Run,Path | Export-Csv -LiteralPath (Join-Path $out 'identities.csv') -NoTypeInformation
        $pressure | Sort-Object Cohort,Run,Path | Export-Csv -LiteralPath (Join-Path $out 'pressure.csv') -NoTypeInformation
        $resourceSampleRows | Sort-Object Cohort,Run,Qpc | Export-Csv -LiteralPath (Join-Path $out 'resource-samples.csv') -NoTypeInformation
        $gpuOwnerRows | Sort-Object Cohort,Run,Path,Point,Owner | Export-Csv -LiteralPath (Join-Path $out 'gpu-owners.csv') -NoTypeInformation
        $resourcePeakRows | Sort-Object Cohort,Run,Path | Export-Csv -LiteralPath (Join-Path $out 'combined-peaks.csv') -NoTypeInformation
        $bricks | Sort-Object Cohort,Run,Path,Role,BrickX,BrickY,BrickZ | Export-Csv -LiteralPath (Join-Path $out 'brick-inventory.csv') -NoTypeInformation
        $meshes | Sort-Object Cohort,Run,Path,Role,OriginX,OriginY,OriginZ | Export-Csv -LiteralPath (Join-Path $out 'mesh-inventory.csv') -NoTypeInformation
        $brickTimings | Sort-Object Cohort,Run,Path,Role,Phase | Export-Csv -LiteralPath (Join-Path $out 'brick-timings.csv') -NoTypeInformation
        $brickOverlap | Sort-Object Cohort,Run,Path | Export-Csv -LiteralPath (Join-Path $out 'brick-overlap.csv') -NoTypeInformation
        $meshOverlap | Sort-Object Cohort,Run,Path | Export-Csv -LiteralPath (Join-Path $out 'mesh-overlap.csv') -NoTypeInformation
        $reuseRows | Sort-Object Cohort,Run,Path | Export-Csv -LiteralPath (Join-Path $out 'reuse.csv') -NoTypeInformation
        if ($IndependentTextureCopy) {
            $textureCopyRows | Sort-Object Cohort,Run,Path | Export-Csv -LiteralPath (Join-Path $out 'independent-texture-copy.csv') -NoTypeInformation
            $recoveryCopyRows | Sort-Object Cohort,Run | Export-Csv -LiteralPath (Join-Path $out 'recovery-independent-texture-copy.csv') -NoTypeInformation
        }
        if ($PressureComposition -ceq 'orbit-combined') {
            $boulderDrawRows | Sort-Object Cohort,Run | Export-Csv -LiteralPath (Join-Path $out 'orbit-boulder-draws.csv') -NoTypeInformation
        }
        $classificationRows | Sort-Object Cohort,Run,Path,Role | Export-Csv -LiteralPath (Join-Path $out 'classification.csv') -NoTypeInformation
        $retentionRows | Sort-Object Cohort,Run,Ordinal | Export-Csv -LiteralPath (Join-Path $out 'retention.csv') -NoTypeInformation
        if ($UploadLatencyTrace) {
            $uploadLatencyRows | Sort-Object Cohort,Run,Path | Export-Csv -LiteralPath (Join-Path $out 'upload-latency.csv') -NoTypeInformation
        }
        if ($PreparationTrace) {
            $preparationTraceRows | Sort-Object Cohort,Run,Path | Export-Csv -LiteralPath (Join-Path $out 'preparation-trace.csv') -NoTypeInformation
        }
        if ($ReadinessObserverTrace) {
            $observerOutput=Join-Path $out 'readiness-observer.csv'
            Assert-R09ObserverLocalPath $observerOutput
            $observerStream=[IO.File]::Open($observerOutput,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
            try {
                $observerWriter=[IO.StreamWriter]::new($observerStream,[Text.UTF8Encoding]::new($false))
                try {
                    foreach ($csvLine in @($readinessObserverRows | Sort-Object Cohort,Run,Path | ConvertTo-Csv -NoTypeInformation)) {
                        $observerWriter.WriteLine($csvLine)
                    }
                } finally { $observerWriter.Dispose() }
            } finally { $observerStream.Dispose() }
        }
        $evidence = Get-ChildItem -LiteralPath $out -File
        Compress-Archive -LiteralPath $evidence.FullName -DestinationPath "$out.zip"
        Write-Host "Evidence: $out.zip"
    } finally {
        [Globalization.CultureInfo]::CurrentCulture = $previousCulture
        if ($work -and (Test-Path -LiteralPath $work)) {
            $slotRoot = Get-Item -LiteralPath $work
            if (($slotRoot.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Split-Path -Parent $slotRoot.FullName) -ine [IO.Path]::TrimEndingDirectorySeparator($temp)) {
                throw 'Refusing to remove an unexpected measurement slot directory.'
            }
            Remove-Item -LiteralPath $slotRoot.FullName -Recurse -Force
        }
    }
}
