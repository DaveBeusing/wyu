param(
    [string]$Assembly = (Join-Path $PSScriptRoot '../artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'),
    [string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$client = (Resolve-Path -LiteralPath $Assembly).Path
$root = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path ([IO.Path]::GetTempPath()) ('wyu-world-inspector-' + [guid]::NewGuid().ToString('N'))
}
if (Test-Path -LiteralPath $root) { throw 'World inspector proof output must be fresh.' }
New-Item -ItemType Directory -Path $root | Out-Null
$attempts = @()
$fixtures = @()
foreach ($number in 1,2) {
    $runDirectory = Join-Path $root "run-$number"
    $startInfo = [Diagnostics.ProcessStartInfo]::new((Get-Command dotnet).Source)
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.ArgumentList.Add($client)
    $startInfo.ArgumentList.Add('--world-inspector-proof')
    $startInfo.ArgumentList.Add($runDirectory)
    $started = [DateTimeOffset]::UtcNow
    $child = [Diagnostics.Process]::Start($startInfo)
    if ($null -eq $child) { throw 'World inspector proof did not start.' }
    try {
        $stdout = $child.StandardOutput.ReadToEndAsync()
        $stderr = $child.StandardError.ReadToEndAsync()
        $completed = $child.WaitForExit(90000)
        if (!$completed) { $child.Kill($true); $child.WaitForExit() }
        [IO.File]::WriteAllText((Join-Path $root "run-$number.stdout.log"), $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText((Join-Path $root "run-$number.stderr.log"), $stderr.GetAwaiter().GetResult())
        $child.Refresh()
        $attempts += [pscustomobject]@{run=$number;startedUtc=$started;endedUtc=[DateTimeOffset]::UtcNow;completed=$completed;exitCode=$child.ExitCode}
        $attempts | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'attempts.json')
        if (!$completed -or $child.ExitCode -ne 0) {
            Get-Content -LiteralPath (Join-Path $root "run-$number.stdout.log"),(Join-Path $root "run-$number.stderr.log") -Tail 12 | Write-Host
            throw "World inspector proof run $number failed; all evidence retained at $root."
        }
    } finally { $child.Dispose() }
    $fixture = Join-Path $runDirectory 'canonical-fixture.json'
    if (!(Test-Path -LiteralPath $fixture -PathType Leaf)) { throw 'Missing canonical fixture.' }
    $fixtureLength = (Get-Item -LiteralPath $fixture).Length
    if ($fixtureLength -lt 2 -or $fixtureLength -gt 16384) { throw 'Invalid canonical fixture length.' }
    $decoded = [Text.UTF8Encoding]::new($false,$true).GetString([IO.File]::ReadAllBytes($fixture))
    $record = ConvertFrom-Json -InputObject $decoded -AsHashtable -Depth 16
    if ($record -isnot [Collections.IDictionary] -or !$record.Contains('schema') -or
        $record['schema'] -isnot [long] -or $record['schema'] -ne 1) { throw 'Invalid canonical fixture schema.' }
    $fixtures += $fixture
}
$first = [IO.File]::ReadAllBytes($fixtures[0])
$second = [IO.File]::ReadAllBytes($fixtures[1])
$firstHash = (Get-FileHash -LiteralPath $fixtures[0] -Algorithm SHA256).Hash
$secondHash = (Get-FileHash -LiteralPath $fixtures[1] -Algorithm SHA256).Hash
if ([Convert]::ToBase64String($first) -cne [Convert]::ToBase64String($second) -or $firstHash -cne $secondHash) {
    throw 'Fresh-process canonical fixture bytes or hashes differ.'
}
[pscustomobject]@{client=$client;clientSha256=(Get-FileHash -LiteralPath $client -Algorithm SHA256).Hash;fixtureSha256=$firstHash;bytes=$first.Length;runs=2;passed=$true} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $root 'result.json')
Write-Host "PASS: two fresh world-inspector processes exported byte-identical canonical fixtures ($firstHash)."
Write-Host "Evidence retained at $root"
