param(
    [string]$Assembly = (Join-Path $PSScriptRoot '../artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'),
    [ValidateSet('42','20261111','18446744073709551615')][string]$Seed = '42'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$client = (Resolve-Path -LiteralPath $Assembly).Path
$fixture = [IO.Directory]::CreateTempSubdirectory('wyu-wp17-').FullName
New-Item -ItemType File -Path (Join-Path $fixture 'wyu-cave-smoke.fixture') | Out-Null
[IO.File]::WriteAllText((Join-Path $fixture 'wyu-connected-seed.fixture'), $Seed)
Write-Host "WP17 fixture: $fixture; seed $Seed"
$landed = $null
$members = $null
$memberLeases = [Collections.Generic.List[IO.FileStream]]::new()
try {
    foreach ($phase in 'v3-init', 'v3-resume', 'v3-landed') {
        $output = @(& dotnet $client --cave-smoke $phase $fixture)
        $exitCode = $LASTEXITCODE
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

} finally {
    foreach ($lease in $memberLeases) { $lease.Dispose() }
}
