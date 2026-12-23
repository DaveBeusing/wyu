param(
    [string]$Assembly = (Join-Path $PSScriptRoot '../artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'),
    [ValidateSet('warp', 'hardware')][string]$Adapter = 'hardware',
    [ValidateSet('far-horizon', 'orbit-combined')][string]$Composition = 'far-horizon',
    [string]$OutputDirectory,
    [switch]$SunlightOff,
    [switch]$InstalledPreview
)
$ErrorActionPreference = 'Stop'
$client = (Resolve-Path -LiteralPath $Assembly).Path
$names = 'GROUNDWORK_TWILIGHT_PREVIEW', 'GROUNDWORK_SKY_LOOKUP_PROTOTYPE', 'GROUNDWORK_SKY_LOOKUP_REUSE_RESOURCES',
    'WYU_DAWN_SMOKE', 'WYU_DAWN_CAPTURE_DIR', 'WYU_PACKAGE_E', 'WYU_PACKAGE_G', 'WYU_WP15',
    'WYU_WP16_SMOKE', 'WYU_ORBIT_DEMO_SMOKE', 'WYU_ORBIT_PBR', 'WYU_ORBIT_BOULDER', 'WYU_ORBIT_PBR_MEASURE', 'WYU_TERRAIN_FILTERING',
    'WYU_SCENE_COLOR', 'WYU_SCENE_EXPOSURE'
$prior = @{}
foreach ($name in $names) { $prior[$name] = [Environment]::GetEnvironmentVariable($name) }
try {
    $env:GROUNDWORK_TWILIGHT_PREVIEW = if ($InstalledPreview) { $null } else { '1' }
    $env:GROUNDWORK_SKY_LOOKUP_PROTOTYPE = $null
    $env:GROUNDWORK_SKY_LOOKUP_REUSE_RESOURCES = $null
    $env:WYU_DAWN_SMOKE, $env:WYU_PACKAGE_E, $env:WYU_PACKAGE_G = '1', 'on', 'on'
    $env:WYU_WP15 = if ($SunlightOff) { 'off' } else { 'on' }
    $env:WYU_WP16_SMOKE = '0'
    $env:WYU_ORBIT_DEMO_SMOKE = if ($Composition -eq 'orbit-combined') { '1' } else { $null }
    $env:WYU_ORBIT_PBR, $env:WYU_ORBIT_BOULDER, $env:WYU_ORBIT_PBR_MEASURE, $env:WYU_TERRAIN_FILTERING = 'on', 'on', $null, $null
    $env:WYU_SCENE_COLOR, $env:WYU_SCENE_EXPOSURE = $null, $null
    $env:WYU_DAWN_CAPTURE_DIR = if ($OutputDirectory) {
        (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
    } else { $null }
    if ($InstalledPreview) {
        $start = [Diagnostics.ProcessStartInfo]::new($client)
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $start.CreateNoWindow = $true
        foreach ($argument in '--twilight-preview','--volume-smoke','42',$Adapter) {
            $start.ArgumentList.Add($argument)
        }
        $process = [Diagnostics.Process]::Start($start)
        try {
            $stdout = $process.StandardOutput.ReadToEndAsync()
            $stderr = $process.StandardError.ReadToEndAsync()
            if (!$process.WaitForExit(210000)) { throw 'Installed Twilight renderer smoke timed out.' }
            $lines = $stdout.GetAwaiter().GetResult() -split '\r?\n'
            $errors = $stderr.GetAwaiter().GetResult()
            if ($errors) { Write-Host $errors }
            $code = $process.ExitCode
        } finally {
            if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
            $process.Dispose()
        }
    } else {
        $lines = @(& dotnet $client --volume-smoke 42 $Adapter)
        $code = $LASTEXITCODE
    }
    $lines | Write-Host
    if ($code -ne 0 -or $lines -cnotcontains 'PASS: WYU animated sunrise/sunset with unchanged clock and terrain publication.' -or
        $lines -cnotcontains 'PASS: WYU WP11 exploration, rebase and native shutdown.') {
        throw 'Twilight route failed.'
    }
    foreach ($phase in 'sunrise','sunset') {
        $frames = @($lines | Where-Object { $_ -cmatch '^TWILIGHT FRAME ' } |
            ForEach-Object { $_.Substring(15) | ConvertFrom-Json } | Where-Object phase -ceq $phase)
        if ($frames.Count -ne 7) { throw "Missing $phase checkpoints." }
        if (@($frames | Where-Object { $_.composition -cne $Composition }).Count -ne 0) {
            throw "Unexpected composition for $phase."
        }
        if ($Composition -ceq 'orbit-combined' -and
            ($frames[0].propInstances -lt 1 -or
                @($frames | Where-Object { $_.propInstances -ne $frames[0].propInstances }).Count -ne 0)) {
            throw "Orbit prop instances must be present and stable throughout $phase."
        }
        if ($OutputDirectory) {
            foreach ($frame in $frames) {
                $path = Join-Path $OutputDirectory ('{0}-{1:D3}.bmp' -f $phase, [int]$frame.frame)
                $stream = [IO.File]::OpenRead($path)
                try {
                    $header = [byte[]]::new(26)
                    $stream.ReadExactly($header)
                } finally { $stream.Dispose() }
                if ($header[0] -ne 0x42 -or $header[1] -ne 0x4d -or
                    [BitConverter]::ToInt32($header, 18) -ne $frame.captureWidth -or
                    [Math]::Abs([BitConverter]::ToInt32($header, 22)) -ne $frame.captureHeight -or
                    $frame.captureRegion -cne 'full-physical-client' -or
                    $frame.renderWidth -lt 1 -or $frame.renderHeight -lt 1) {
                    throw 'Capture metadata does not match the physical BMP bounds.'
                }
            }
        }
    }
} finally {
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $prior[$name]) }
}
Write-Host "PASS: dynamic dawn/dusk route on $Adapter ($Composition)."
