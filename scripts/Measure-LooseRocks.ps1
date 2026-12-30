# Compares original and projected WP18 contact in the scripted 32-rock route. Diagnostic only; it applies no gate.
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Assembly = (Join-Path $PSScriptRoot '../artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'),
    [ValidateRange(1, 20)][int]$Pairs = 5,
    [ValidateSet('hardware', 'warp')][string]$Adapter = 'hardware'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$client = (Resolve-Path -LiteralPath $Assembly).Path
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a new output directory.' }
$root = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$culture = [Globalization.CultureInfo]::InvariantCulture
$frames = 2000
$prior = $env:WYU_WP18_MEASURE, $env:WYU_WP18_PROJECTED_CONTACT, $env:WYU_WP18_BODY_CONTACTS

function Get-Percentiles([double[]]$Values) {
    [Array]::Sort($Values)
    [ordered]@{
        p50 = $Values[[int][Math]::Ceiling(0.50 * $Values.Length) - 1]
        p95 = $Values[[int][Math]::Ceiling(0.95 * $Values.Length) - 1]
        p99 = $Values[[int][Math]::Ceiling(0.99 * $Values.Length) - 1]
    }
}
function Measure-Arm([int]$Pair, [string]$Arm) {
    $fixture = (New-Item -ItemType Directory -Path (Join-Path $root "$Pair-$Arm-world")).FullName
    New-Item -ItemType File -Path (Join-Path $fixture 'wyu-volume-smoke.fixture') | Out-Null
    $log = Join-Path $root "$Pair-$Arm.log"
    $env:WYU_WP18_PROJECTED_CONTACT = if ($Arm -eq 'projected') { '1' } else { '0' }
    dotnet $client --loose-body-smoke $fixture $Adapter *> $log
    if ($LASTEXITCODE -ne 0) { throw "Pair $Pair $Arm failed. See $log." }
    $lines = Get-Content -LiteralPath $log
    $selected = if ($Arm -eq 'projected') { 1 } else { 0 }
    if (@($lines | Where-Object { $_.StartsWith("WP18 ROUTE projected=$selected rocks=32 ", [StringComparison]::Ordinal) }).Count -ne 1) {
        throw "Pair $Pair $Arm did not run the requested contact path."
    }
    $rows = @(foreach ($line in $lines) {
        if ($line -cmatch '^WP18 FRAME (\d+) ([0-9.]+) ([0-9.]+) (\d+) (\d+) (\d+) (\d+) ([01])$') {
            [pscustomobject]@{ Index = [int]$Matches[1]; Physics = [double]::Parse($Matches[2], $culture)
                Frame = [double]::Parse($Matches[3], $culture); Allocated = [long]$Matches[4]; Active = [int]$Matches[5]
                Held = [int]$Matches[7]; Committed = [int]$Matches[8] }
        }
    })
    if ($rows.Count -ne $frames -or $rows[0].Index -ne 0 -or $rows[-1].Index -ne $frames - 1) { throw "Pair $Pair $Arm has missing frames." }
    [pscustomobject]@{
        pair = $Pair; arm = $Arm
        physicsUs = Get-Percentiles $rows.Physics
        frameUs = Get-Percentiles $rows.Frame
        meanActive = ($rows.Active | Measure-Object -Average).Average
        heldBodyTicks = ($rows.Held | Measure-Object -Sum).Sum
        uncommittedFrames = @($rows | Where-Object Committed -EQ 0).Count
        allocatedBytes = ($rows.Allocated | Measure-Object -Sum).Sum
    }
}

try {
    $env:WYU_WP18_MEASURE = '1'
    # The original contact has no contacts between rocks, so both arms run without them.
    $env:WYU_WP18_BODY_CONTACTS = '0'
    $runs = @(for ($pair = 1; $pair -le $Pairs; $pair++) {
        $order = if ($pair % 2) { 'original', 'projected' } else { 'projected', 'original' }
        foreach ($arm in $order) { Measure-Arm $pair $arm }
    })
} finally {
    $env:WYU_WP18_MEASURE, $env:WYU_WP18_PROJECTED_CONTACT, $env:WYU_WP18_BODY_CONTACTS = $prior
}
[ordered]@{
    schema = 'wyu.wp18-loose-rocks.v1'; adapter = $Adapter; pairs = $Pairs; framesPerRun = $frames
    clientSha256 = (Get-FileHash -LiteralPath $client -Algorithm SHA256).Hash
    qualification = 'diagnostic; 32 rocks, no recorded playback arm, no WP18 gate evaluated'
    runs = $runs
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'summary.json') -Encoding utf8NoBOM
$runs | Format-Table pair, arm, meanActive, heldBodyTicks, allocatedBytes,
    @{ Name = 'physics p95'; Expression = { $_.physicsUs.p95 } }, @{ Name = 'physics p99'; Expression = { $_.physicsUs.p99 } },
    @{ Name = 'frame p95'; Expression = { $_.frameUs.p95 } }, @{ Name = 'frame p99'; Expression = { $_.frameUs.p99 } }
Write-Host "Evidence: $root"
