param(
    [string]$Assembly = (Join-Path $PSScriptRoot '../artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll'),
    [switch]$Native,
    [string]$OutputDirectory,
    [string]$ReuseSaveFixture
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$client = (Resolve-Path -LiteralPath $Assembly).Path
if (!$Native) {
    & dotnet $client --action-feedback-contract-proof
    if ($LASTEXITCODE -ne 0) { throw 'Action feedback contract proof failed.' }
    return
}
if (!$OutputDirectory) { throw 'Native proofs require a fresh OutputDirectory.' }
$root = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $root) { throw 'Native feedback output must be fresh.' }
New-Item -ItemType Directory -Path $root | Out-Null
$payload = @(Get-ChildItem -LiteralPath (Split-Path $client) -Filter '*.dll' -File | ForEach-Object {
    [pscustomobject]@{ name=$_.Name; bytes=$_.Length; sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
})
[pscustomobject]@{ utc=[DateTimeOffset]::UtcNow; client=$client; payload=$payload } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $root 'payload.json')
$windowDeadline = [DateTimeOffset]::UtcNow.AddMinutes(10)
$attempts = @()
function Invoke-Proof([string]$Name, [string[]]$ProofArguments) {
    $stdout = Join-Path $root "$Name.stdout.log"
    $stderr = Join-Path $root "$Name.stderr.log"
    $start = [DateTimeOffset]::UtcNow
    $quoted = @('"' + $client + '"') + @($ProofArguments | ForEach-Object { '"' + $_ + '"' })
    $remaining = [int][Math]::Min(170000, ($windowDeadline - [DateTimeOffset]::UtcNow).TotalMilliseconds)
    if ($remaining -le 0) { throw 'Native test window expired; no further child started.' }
    # Native smoke shutdown verifies a real visible top-level game window.
    $windowStyle = if ($ProofArguments[0] -eq '--action-feedback-contract-proof') { 'Hidden' } else { 'Normal' }
    $process = Start-Process -FilePath (Get-Command dotnet).Source -ArgumentList $quoted -PassThru -WindowStyle $windowStyle -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    $complete = $process.WaitForExit($remaining)
    if (!$complete) { $process.Kill($true); $process.WaitForExit() }
    $process.Refresh()
    $script:attempts += [pscustomobject]@{ name=$Name; startUtc=$start; endUtc=[DateTimeOffset]::UtcNow; complete=$complete; exitCode=$process.ExitCode; arguments=$ProofArguments }
    $script:attempts | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $root 'attempts.json')
    if (!$complete -or $process.ExitCode -ne 0) {
        Get-Content -LiteralPath $stderr -Tail 15 | Write-Host
        throw "Feedback proof $Name failed or timed out; original logs retained."
    }
    Write-Host "PASS: $Name (exit 0; logs retained)."
}
Invoke-Proof 'contract' @('--action-feedback-contract-proof')
if ($ReuseSaveFixture) {
    $save = (Resolve-Path -LiteralPath $ReuseSaveFixture).Path
    if (!(Test-Path -LiteralPath (Join-Path $save 'wyu-volume-smoke.fixture') -PathType Leaf) -or
        !(Test-Path -LiteralPath (Join-Path $save 'v2') -PathType Container)) {
        throw 'Reuse requires an existing isolated volume-save fixture.'
    }
    # This records reuse, not a new save-proof pass. Assess the retained source logs.
    $members = @(Get-ChildItem -LiteralPath (Join-Path $save 'v2') -File -Recurse | ForEach-Object {
        [pscustomobject]@{ relative=[IO.Path]::GetRelativePath($save,$_.FullName); bytes=$_.Length; sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
    })
    [pscustomobject]@{ fixture=$save; members=$members; status='REUSED: inspect original save proof logs' } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $root 'reused-save.json')
} else {
    $save = Join-Path $root 'save'
    New-Item -ItemType Directory -Path $save | Out-Null
    New-Item -ItemType File -Path (Join-Path $save 'wyu-volume-smoke.fixture') | Out-Null
    Invoke-Proof 'save-init' @('--volume-save-smoke','init',$save)
    Invoke-Proof 'save-feedback' @('--volume-save-smoke','feedback',$save)
}
foreach ($mode in @('aim','outcomes')) {
    $edit = Join-Path $root $mode
    New-Item -ItemType Directory -Path $edit | Out-Null
    New-Item -ItemType File -Path (Join-Path $edit 'wyu-planet-playtest.fixture') | Out-Null
    New-Item -ItemType File -Path (Join-Path $edit 'wyu-terrain-edit-feedback.fixture') | Out-Null
    # Existing edit proofs continue one committed fixture; marker files alone are insufficient.
    $testWorlds = Join-Path $edit 'test-worlds'
    New-Item -ItemType Directory -Path $testWorlds | Out-Null
    Copy-Item -LiteralPath (Join-Path $save 'v2') -Destination $testWorlds -Recurse
    $proofArguments = @('--terrain-edit-feedback-proof',$edit)
    if ($mode -eq 'outcomes') { $proofArguments += 'outcomes' }
    Invoke-Proof "edit-$mode" $proofArguments
}
Write-Host 'PASS: requested native feedback proofs completed; inspect attempts and any reused-save record for evidence scope.'
