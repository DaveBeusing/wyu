#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$NsysPath,
    [Parameter(Mandatory)][string]$BuildDirectory,
    [Parameter(Mandatory)][string]$BuildManifest,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('far-horizon', 'orbit-combined')][string]$Composition = 'far-horizon',
    [ValidateSet('on', 'off')][string]$Atmosphere = 'on',
    [ValidateRange(10, 90)][int]$Seconds = 90
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (!$IsWindows) { throw 'Reference sky tracing requires Windows and a desktop GPU.' }

$profiler = (Get-Item -LiteralPath $NsysPath).FullName
$signature = Get-AuthenticodeSignature -LiteralPath $profiler
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(^|,\s*)O=NVIDIA Corporation(,|$)') {
    throw 'Nsight Systems must have a valid NVIDIA signature.'
}
$profilerHash = (Get-FileHash -LiteralPath $profiler).Hash
$build = Get-Item -LiteralPath $BuildDirectory -Force
if (!$build.PSIsContainer -or ($build.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Use an ordinary directory containing the published win-x64 payload.'
}
$manifestFile = Get-Item -LiteralPath $BuildManifest
$manifestBytes = [IO.File]::ReadAllBytes($manifestFile.FullName)
$manifest = [Text.Encoding]::UTF8.GetString($manifestBytes).TrimStart([char]0xfeff) | ConvertFrom-Json -AsHashtable
if ($manifest.schemaVersion -ne 1 -or $manifest.target -cne 'win-x64' -or
    $manifest.wyuCommit -notmatch '^[a-f0-9]{40}$' -or $manifest.groundworkCommit -notmatch '^[a-f0-9]{40}$' -or
    $manifest.groundworkManifestSha256 -notmatch '^[a-f0-9]{64}$' -or !$manifest.groundworkVersion) {
    throw 'Use the installer manifest for this published win-x64 payload.'
}

$payload = @{}
foreach ($member in $manifest.payload) {
    $path = [string]$member.path
    if (!$path -or [IO.Path]::IsPathRooted($path) -or $path.Contains(':') -or
        @($path -split '[/\\]' | Where-Object { $_ -in @('', '.', '..') }).Count -or
        $member.sha256 -notmatch '^[a-f0-9]{64}$') { throw "Invalid payload member: $path" }
    $key = $path.Replace('\', '/')
    if ($payload.ContainsKey($key)) { throw "Duplicate payload member: $path" }
    $payload[$key] = [string]$member.sha256
}
$actual = @{}
foreach ($entry in Get-ChildItem -LiteralPath $build.FullName -Recurse -Force) {
    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse payload entry: $($entry.FullName)" }
    if ($entry.PSIsContainer) { continue }
    $path = [IO.Path]::GetRelativePath($build.FullName, $entry.FullName).Replace('\', '/')
    if (!$payload.ContainsKey($path)) { throw "Unlisted payload file: $path" }
    $hash = (Get-FileHash -LiteralPath $entry.FullName).Hash
    if ($hash -ine $payload[$path]) { throw "Payload hash mismatch: $path" }
    $actual[$path] = $hash
}
if ($actual.Count -ne $payload.Count) { throw 'The build is missing manifest payload files.' }
$required = 'WorldsYetUnseen.Client.exe', 'WorldsYetUnseen.Client.dll', 'coreclr.dll', 'hostfxr.dll',
    'hostpolicy.dll', 'Groundwork.Rendering.dll', 'Groundwork.Rendering.D3D12.dll'
foreach ($name in $required) { if (!$actual.ContainsKey($name)) { throw "Missing self-contained build file: $name" } }

$output = [IO.Path]::GetFullPath($OutputDirectory, (Get-Location).ProviderPath)
$buildPrefix = $build.FullName.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if ($output.StartsWith($buildPrefix, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $output)) {
    throw 'Use a fresh output directory outside the build.'
}
$null = New-Item -ItemType Directory -Path $output
$world = Join-Path $output 'world'
$null = New-Item -ItemType Directory -Path $world
[IO.File]::WriteAllText((Join-Path $world 'wyu-volume-smoke.fixture'), '')

$environment = @{
    WYU_SKY_MEASURE_SMOKE = '0'; WYU_PACKAGE_G = $Atmosphere.ToLowerInvariant(); WYU_PACKAGE_G_SMOKE = '1'
    WYU_PACKAGE_E = 'on'; WYU_WP13_MEASURE = 'on'; WYU_WP15 = 'off'; WYU_WP16 = 'off'
    WYU_SKY_MEASURE_COMPOSITION = $Composition.ToLowerInvariant(); WYU_SKY_DIAGNOSTICS = '1'
    WYU_NATIVE_PRESENT_TRACE = '1'; WYU_ORBIT_MESHES = 'baseline'; WYU_SKY_ROUTE_GPU = '1'
    WYU_SKY_DYNAMIC_INPUTS = '1'; WYU_SKY_MOVING_CAMERA = '1'; WYU_PACKAGE_G_MEASURE = 'on'; WYU_SKY_MEASURE_PHASES = '1'
    GROUNDWORK_TWILIGHT_PREVIEW = '1'; GROUNDWORK_SKY_SCATTERING_ATLAS = '1'; GROUNDWORK_SKY_ATLAS_PREFILTER = '1'
    GROUNDWORK_SKY_FUSE_TERRAIN = '1'; GROUNDWORK_SKY_REUSE_BACKGROUND = '1'; GROUNDWORK_SKY_PARALLEL_CHART = '1'
}
if ($Composition -eq 'orbit-combined') {
    $environment.WYU_ORBIT_DEMO_SMOKE = '1'
    $environment.WYU_ORBIT_PBR = $environment.WYU_ORBIT_BOULDER = $environment.WYU_WP15 = $environment.WYU_WP16 = 'on'
    $environment.WYU_WP16_SMOKE = '1'
}

function Invoke-TraceProcess([string[]]$Arguments, [string]$LogName, [int]$TimeoutSeconds) {
    $workerInput = @{
        profiler = $profiler; directory = $build.FullName; output = $output; logName = $LogName; arguments = $Arguments
    } | ConvertTo-Json -Compress
    $inputBase64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($workerInput))
    $worker = @'
$ErrorActionPreference = 'Stop'
$config = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('__TRACE_INPUT__')) | ConvertFrom-Json
$start = [Diagnostics.ProcessStartInfo]::new($config.profiler)
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.WorkingDirectory = $config.directory
$start.RedirectStandardOutput = $start.RedirectStandardError = $true
foreach ($argument in $config.arguments) { $start.ArgumentList.Add($argument) }
$stdout = $stderr = $process = $null
try {
    # Keep console data written before a job timeout even if the worker is terminated.
    $stdout = [IO.FileStream]::new((Join-Path $config.output ($config.logName + '.stdout.log')),
        [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read, 1)
    $stderr = [IO.FileStream]::new((Join-Path $config.output ($config.logName + '.stderr.log')),
        [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read, 1)
    $process = [Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'Could not start Nsight Systems.' }
    $copies = [Threading.Tasks.Task[]]@($process.StandardOutput.BaseStream.CopyToAsync($stdout),
        $process.StandardError.BaseStream.CopyToAsync($stderr))
    $process.WaitForExit()
    if (![Threading.Tasks.Task]::WaitAll($copies, 5000)) { throw 'Nsight Systems console streams did not close.' }
    exit $process.ExitCode
} catch {
    [IO.File]::WriteAllText((Join-Path $config.output ($config.logName + '.worker-error.log')), $_.Exception.Message)
    exit 1
} finally {
    if ($null -ne $process) { $process.Dispose() }
    if ($null -ne $stderr) { $stderr.Dispose() }
    if ($null -ne $stdout) { $stdout.Dispose() }
}
'@
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($worker.Replace('__TRACE_INPUT__', $inputBase64)))
    $childEnvironment = [Collections.Generic.SortedDictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in [Environment]::GetEnvironmentVariables().GetEnumerator()) {
        if ($entry.Key -notmatch '^(WYU_|GROUNDWORK_|DOTNET|CORECLR|COR_|COMPLUS)') {
            $childEnvironment[$entry.Key] = $entry.Value
        }
    }
    foreach ($key in $environment.Keys) { $childEnvironment[$key] = $environment[$key] }
    $environmentBlock = (($childEnvironment.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join "`0") + "`0`0"

    $result.cleanupVerified = $false
    $job = [ReferenceSkyTraceJob]::new()
    try {
        $job.Start((Join-Path $PSHOME 'pwsh.exe'), $encoded, $build.FullName, $environmentBlock)
        if (!$job.WaitForRoot($TimeoutSeconds * 1000)) { throw "Nsight Systems exceeded its $TimeoutSeconds-second process bound." }
        $workerError = Join-Path $output "$LogName.worker-error.log"
        if (Test-Path -LiteralPath $workerError) { throw (Get-Content -LiteralPath $workerError -Raw) }
        if (!$job.IsEmpty()) { throw 'The trace worker exited with live descendants.' }
        $result.cleanupVerified = $true
        return $job.ExitCode
    } finally {
        try {
            if (!$result.cleanupVerified) { $result.cleanupVerified = $job.TerminateAndWait(5000) }
            if (!$result.cleanupVerified) { throw 'The owned trace job did not drain after termination.' }
        } finally { $job.Dispose() }
    }
}

$arguments = @('profile', '--trace=dx12', '--sample=none', '--cpuctxsw=none', '--dx12-gpu-workload=individual',
    "--duration=$Seconds", '--kill=true', '--wait=primary', '--stop-on-exit=true', '--show-output=true', '--export=sqlite',
    "--output=$(Join-Path $output 'game')", (Join-Path $build.FullName 'WorldsYetUnseen.Client.exe'),
    '--volume-flight-smoke', 'flight', $world, 'hardware', '42')
$result = [ordered]@{
    schemaVersion = 1; status = 'STARTED'; qualified = $false; cleanupVerified = $null; exitCode = $null; error = $null
    startedUtc = [DateTime]::UtcNow.ToString('O'); finishedUtc = $null; artifacts = @()
    targetStreams = 'SQLite ProcessStreams. Profiler console logs are not raw client logs.'
}
try {
    if (-not ('ReferenceSkyTraceJob' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'ReferenceSkyTraceJob.cs') }
    if ((Invoke-TraceProcess -Arguments @('--version') -LogName 'version' -TimeoutSeconds 10) -ne 0) {
        throw 'Nsight Systems did not report its version.'
    }
    $version = (Get-Content -LiteralPath (Join-Path $output 'version.stdout.log') -Raw).Trim()
    if (!$version) { throw 'Nsight Systems reported an empty version.' }
    [ordered]@{
        schemaVersion = 1; diagnostic = $true; profiler = $profiler; profilerVersion = $version
        profilerSha256 = $profilerHash; profilerSigner = $signature.SignerCertificate.Subject
        profilerThumbprint = $signature.SignerCertificate.Thumbprint; profilerSignatureStatus = [string]$signature.Status
        buildDirectory = $build.FullName; buildManifest = $manifestFile.FullName
        buildManifestSha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($manifestBytes))
        wyuCommit = $manifest.wyuCommit; groundworkCommit = $manifest.groundworkCommit
        groundworkVersion = $manifest.groundworkVersion; groundworkManifestSha256 = $manifest.groundworkManifestSha256
        payloadSha256 = $actual; composition = $environment.WYU_SKY_MEASURE_COMPOSITION; atmosphere = $environment.WYU_PACKAGE_G
        environment = $environment; arguments = $arguments; durationSeconds = $Seconds; profilerTimeoutSeconds = $Seconds + 60
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'launch.json')
    $result.exitCode = Invoke-TraceProcess -Arguments $arguments -LogName 'profiler' -TimeoutSeconds ($Seconds + 60)
    if ($result.exitCode -ne 0) { throw "Nsight Systems exited with code $($result.exitCode)." }
    foreach ($extension in '.nsys-rep', '.sqlite') {
        $artifact = Get-Item -LiteralPath (Join-Path $output "game$extension") -ErrorAction SilentlyContinue
        if ($null -eq $artifact -or $artifact.Length -le 0) { throw "Nsight Systems did not produce a nonempty $extension artifact." }
    }
    $result.status = 'CAPTURE_ARTIFACTS_RETAINED'
} catch {
    $result.status = 'FAILED_CAPTURE_RETAINED'
    $result.error = $_.Exception.Message
    throw
} finally {
    $result.finishedUtc = [DateTime]::UtcNow.ToString('O')
    $result.artifacts = @(Get-ChildItem -LiteralPath $output -File | Where-Object Extension -In '.nsys-rep', '.sqlite' |
        ForEach-Object { @{ file = $_.Name; length = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash } })
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'process-result.json')
}
Write-Output "Diagnostic trace saved to $output"
