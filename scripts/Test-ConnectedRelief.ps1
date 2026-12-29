[CmdletBinding(DefaultParameterSetName='Source')]
param(
    [Parameter(ParameterSetName='Source')][string]$Assembly = (Join-Path $PSScriptRoot '../artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'),
    [Parameter(Mandatory,ParameterSetName='Installed')][string]$InstalledExecutable,
    [Parameter(Mandatory,ParameterSetName='Installed')][string]$InstallerManifest,
    [Parameter(Mandatory,ParameterSetName='Installed')][ValidatePattern('^[0-9A-Fa-f]{64}$')][string]$ExpectedInstallerManifestSha256,
    [ValidateSet('42','20261111','18446744073709551615')][string]$Seed = '42'
)

function Assert-ConnectedFixtureRoot([string]$TemporaryRoot, [string]$InstallationRoot) {
    $temporary = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($TemporaryRoot))
    $installation = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($InstallationRoot))
    Assert-SmokeLocalPath $temporary
    Assert-SmokeLocalPath $installation
    if ($temporary.Equals($installation, [StringComparison]::OrdinalIgnoreCase) -or
        $temporary.StartsWith($installation + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Keep route fixtures outside the installed payload.'
    }
}

function Invoke-ConnectedInstalledClient([string]$Executable, [string[]]$Arguments, [string]$Prefix) {
    # GUI apphosts do not reliably populate PowerShell's LASTEXITCODE or inherited console pipes.
    # The existing outer owned job retains the complete 210-second seed deadline.
    $start = [Diagnostics.ProcessStartInfo]::new($Executable)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    if ($IsWindows) {
        # A headless Windows child uses the configured OEM page, even when its parent reader uses UTF-8.
        $oemPage = [int][Microsoft.Win32.Registry]::GetValue(
            'HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Nls\CodePage', 'OEMCP', 0)
        if ($oemPage -le 0) { throw 'Cannot determine the native Windows output codepage.' }
        $start.StandardOutputEncoding = [Text.Encoding]::GetEncoding($oemPage)
        $start.StandardErrorEncoding = $start.StandardOutputEncoding
    }
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = $null; $stdout = $null; $stderr = $null; $copies = $null
    $stdoutEncoding = $null; $stderrEncoding = $null
    $exitCode = $null
    $failures = [Collections.Generic.List[Exception]]::new()
    try {
        $stdout = [IO.FileStream]::new($Prefix + '.native.stdout', [IO.FileMode]::CreateNew,
            [IO.FileAccess]::Write, [IO.FileShare]::Read, 1)
        $stderr = [IO.FileStream]::new($Prefix + '.native.stderr', [IO.FileMode]::CreateNew,
            [IO.FileAccess]::Write, [IO.FileShare]::Read, 1)
        $process = [Diagnostics.Process]::Start($start)
        if ($null -eq $process) { throw 'Installed client did not start.' }
        $stdoutEncoding = $process.StandardOutput.CurrentEncoding
        $stderrEncoding = $process.StandardError.CurrentEncoding
        $copies = [Threading.Tasks.Task[]]@($process.StandardOutput.BaseStream.CopyToAsync($stdout),
            $process.StandardError.BaseStream.CopyToAsync($stderr))
        while (!$process.WaitForExit(100)) {
            if ($stdout.Length -gt 8MB -or $stderr.Length -gt 1MB) { throw 'Installed client output exceeded its bound.' }
        }
        if (![Threading.Tasks.Task]::WaitAll($copies, 5000)) { throw 'Installed client output pipes did not settle.' }
        foreach ($copy in $copies) { [void]$copy.GetAwaiter().GetResult() }
        if ($stdout.Length -gt 8MB -or $stderr.Length -gt 1MB) { throw 'Installed client output exceeded its bound.' }
        $exitCode = $process.ExitCode
    } catch { $failures.Add($_.Exception) }
    finally {
        if ($null -ne $process) {
            try {
                if (!$process.HasExited) {
                    $process.Kill($true)
                    if (!$process.WaitForExit(5000)) { throw 'Installed client did not stop during cleanup.' }
                }
            } catch { $failures.Add($_.Exception) }
        }
        if ($null -ne $copies) {
            try {
                if (![Threading.Tasks.Task]::WaitAll($copies, 5000)) { throw 'Installed client cleanup pipes did not settle.' }
                foreach ($copy in $copies) { [void]$copy.GetAwaiter().GetResult() }
            } catch { $failures.Add($_.Exception) }
        }
        foreach ($resource in @($process, $stdout, $stderr)) {
            if ($null -ne $resource) {
                try { $resource.Dispose() } catch { $failures.Add($_.Exception) }
            }
        }
    }
    if ($failures.Count -eq 1) { throw $failures[0] }
    if ($failures.Count -gt 1) { throw [AggregateException]::new('Installed client and cleanup failed.', $failures.ToArray()) }
    [pscustomobject]@{ExitCode=$exitCode; Output=[IO.File]::ReadAllLines($Prefix + '.native.stdout', $stdoutEncoding);
        Error=[IO.File]::ReadAllText($Prefix + '.native.stderr', $stderrEncoding);
        OutputCodePage=$stdoutEncoding.CodePage; ErrorCodePage=$stderrEncoding.CodePage}
}

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$isInstalled = $PSCmdlet.ParameterSetName -ceq 'Installed'
$consumer = $null
$payloadLease = $null
if ($isInstalled) {
    . (Join-Path $PSScriptRoot 'Read-NativeOrbitInstalledProvenance.ps1')
    $consumer = Read-SmokeInstalledConsumer $InstalledExecutable $InstallerManifest $ExpectedInstallerManifestSha256
    $client = $consumer.ClientAssembly
    Assert-ConnectedFixtureRoot ([IO.Path]::GetTempPath()) $consumer.Directory
} else {
    $client = (Resolve-Path -LiteralPath $Assembly).Path
}
$fixture = [IO.Directory]::CreateTempSubdirectory('wyu-wp17-').FullName
if ($isInstalled) { Assert-ConnectedFixtureRoot $fixture $consumer.Directory }
New-Item -ItemType File -Path (Join-Path $fixture 'wyu-cave-smoke.fixture') | Out-Null
[IO.File]::WriteAllText((Join-Path $fixture 'wyu-connected-seed.fixture'), $Seed)
Write-Host "WP17 fixture: $fixture; seed $Seed"
$landed = $null
$members = $null
$memberLeases = [Collections.Generic.List[IO.FileStream]]::new()
$failures = [Collections.Generic.List[Exception]]::new()
try {
    if ($isInstalled) {
        if ($fixture.StartsWith($consumer.Directory + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Keep route fixtures outside the installed payload.'
        }
        if ('NativeOrbitPayloadLease' -as [type]) { throw 'Use a fresh PowerShell process for an installed route.' }
        Add-Type -Path (Join-Path $PSScriptRoot 'NativeOrbitPayloadLease.cs')
        $paths = [string[]]@($consumer.ManifestPayload | ForEach-Object { Join-Path $consumer.Directory $_.path })
        $expected = [string[]]@($consumer.ManifestPayload | ForEach-Object sha256)
        $payloadLease = [NativeOrbitPayloadLease]::Acquire($consumer.Directory, $paths, $expected)
        # Revalidate registration, complete inventory and source identities under the leases.
        $consumer = Read-SmokeInstalledConsumer $InstalledExecutable $InstallerManifest $ExpectedInstallerManifestSha256
        $consumer | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $fixture 'installed-consumer.json') -Encoding utf8
    }
    foreach ($phase in 'v3-init', 'v3-resume', 'v3-landed') {
        if ($isInstalled) {
            [void](Read-SmokeInstalledConsumer $InstalledExecutable $InstallerManifest $ExpectedInstallerManifestSha256)
            $result = Invoke-ConnectedInstalledClient $consumer.Executable @('--cave-smoke', $phase, $fixture) (Join-Path $fixture $phase)
            $output = @($result.Output)
            $exitCode = $result.ExitCode
            if ($result.Error.Length) {
                [Console]::Error.Write($result.Error)
                throw "Installed client wrote stderr in $phase (exit $exitCode)."
            }
        } else {
            $output = @(& dotnet $client --cave-smoke $phase $fixture)
            $exitCode = $LASTEXITCODE
        }
        $output | Write-Host
        $output | Set-Content -LiteralPath (Join-Path $fixture "$phase.log")
        if ($exitCode -ne 0 -or ($phase -eq 'v3-resume' -and @($output | Where-Object { $_ -cmatch '^WP17 mesh profile ' }).Count -ne 3) -or
            $output -cnotcontains 'PASS: WYU WP12 cave route and native shutdown.') {
            throw "WP17 failed in $phase (exit $exitCode)."
        }
        if ($phase -eq 'v3-resume' -and $output -cnotcontains 'PASS: WP17 V3 orbit and return retained cave edits and ore.') {
            throw 'WP17 orbit return was not verified.'
        }
        if ($phase -eq 'v3-resume') {
            $witness = @($output | Where-Object { $_ -cmatch '^WP17 landing saved: ' })
            if ($witness.Count -ne 1) { throw 'Expected one saved landing witness.' }
            $landed = $witness[0].Substring('WP17 landing saved: '.Length)
            $files = @(Get-ChildItem -LiteralPath (Join-Path $fixture 'v2') -Recurse -File |
                Where-Object { $_.Name -in 'volume.a','volume.b' })
            foreach ($file in $files) {
                $memberLeases.Add([IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read))
            }
            $members = @(Get-ChildItem -LiteralPath (Join-Path $fixture 'v2') -Recurse -File |
                Where-Object { $_.Name -in 'volume.a','volume.b' } | Sort-Object FullName |
                ForEach-Object { "$($_.FullName):$((Get-FileHash -LiteralPath $_.FullName).Hash)" })
            if (!$members.Count) { throw 'No committed landing checkpoint member.' }
        }
        if ($phase -eq 'v3-landed') {
            $witness = @($output | Where-Object { $_ -cmatch '^WP17 landing continued: ' })
            if ($witness.Count -ne 1 -or $witness[0].Substring('WP17 landing continued: '.Length) -cne $landed) {
                throw 'Landing Continue changed identity, pose, resources, overlay, density or material contacts.'
            }
            $after = @(Get-ChildItem -LiteralPath (Join-Path $fixture 'v2') -Recurse -File |
                Where-Object { $_.Name -in 'volume.a','volume.b' } | Sort-Object FullName |
                ForEach-Object { "$($_.FullName):$((Get-FileHash -LiteralPath $_.FullName).Hash)" })
            if (($members -join "`n") -cne ($after -join "`n")) { throw 'Landing Continue rewrote a committed member.' }
        }
    }
} catch {
    $failures.Add($_.Exception)
} finally {
    if ($null -ne $payloadLease) {
        try {
            Assert-SmokeInstalledPayload $consumer.Directory ([pscustomobject]@{payload=$consumer.ManifestPayload}) -InventoryOnly
            [void](Read-SmokeInstalledConsumer $InstalledExecutable $InstallerManifest $ExpectedInstallerManifestSha256)
        } catch { $failures.Add($_.Exception) }
    }
    foreach ($lease in $memberLeases) {
        try { $lease.Dispose() } catch { $failures.Add($_.Exception) }
    }
    if ($null -ne $payloadLease) {
        try { $payloadLease.Dispose() } catch { $failures.Add($_.Exception) }
    }
}
if ($failures.Count -eq 1) { throw $failures[0] }
if ($failures.Count -gt 1) { throw [AggregateException]::new('Route and installed cleanup failures.', $failures.ToArray()) }
