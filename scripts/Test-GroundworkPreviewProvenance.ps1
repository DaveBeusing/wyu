# Execute the workflow's actual provenance gates against bounded offline fixtures.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$workflow = [IO.File]::ReadAllLines((Join-Path $repo '.github/workflows/verified-groundwork-consumer.yml'))
if ($workflow.Length -gt 500) { throw 'Workflow exceeds the bounded fixture parser.' }
function Read-RunBlock([string]$name) {
    $start = @((0..($workflow.Length - 1)) | Where-Object { $workflow[$_] -ceq "      - name: $name" })
    if ($start.Count -ne 1) { throw "Expected exactly one step: $name" }
    $index = $start[0] + 1
    while ($index -lt $workflow.Length -and $workflow[$index] -cmatch '^        (if:|id:|env:)') { $index++ }
    if ($workflow[$index] -cne '        run: |') { throw "Expected inline PowerShell: $name" }
    $lines = [Collections.Generic.List[string]]::new()
    for ($index++; $index -lt $workflow.Length; $index++) {
        $line = $workflow[$index]
        if ($line.Length -eq 0) { $lines.Add(''); continue }
        if (-not $line.StartsWith('          ')) { break }
        $lines.Add($line.Substring(10))
    }
    if ($lines.Count -eq 0) { throw "Empty gate: $name" }
    return ($lines -join "`n")
}
$identity = [scriptblock]::Create((Read-RunBlock 'Validate Groundwork CI run identity'))
$metadata = [scriptblock]::Create((Read-RunBlock 'Verify durable Groundwork release metadata'))
$packages = Read-RunBlock 'Verify packages and build from locked restore'
$boundary = [regex]::Matches($packages, '(?m)^\$validation = @\{ BuildOnly = \$true \}$')
if ($boundary.Count -ne 1 -or $packages -notmatch 'Test-VerifiedGroundworkConsumer\.ps1') { throw 'Unrecognized build boundary.' }
$files = [scriptblock]::Create($packages.Substring(0, $boundary[0].Index))
$saved = @{}
$pins = @{}
foreach ($line in $workflow) {
    if ($line -cmatch "^      (GROUNDWORK_[A-Z0-9_]+): '([^']*)'$") { $pins[$Matches[1]] = $Matches[2] }
}
if ($pins.Count -lt 8) { throw 'Workflow pins unavailable.' }
function Assert-InstallerLicensePin([string]$text) {
    $pattern = '(?m)^if \(\(Get-FileHash -LiteralPath \$GroundworkLicense\)\.Hash -cne ''([A-F0-9]{64})''\) \{\r?\n    throw ''Unexpected Groundwork license\.''\r?\n\}\r?$'
    $guards = [regex]::Matches($text, $pattern)
    if ($guards.Count -ne 1 -or $guards[0].Groups[1].Value -cne $pins.GROUNDWORK_LICENSE_SHA256) {
        throw 'Installer must have exactly one strict Groundwork license guard matching the consumer pin.'
    }
}
$builder = [IO.File]::ReadAllText((Join-Path $repo 'scripts/Build-OfflineInstaller.ps1'))
Assert-InstallerLicensePin $builder
$mismatchRejected = $false
try { Assert-InstallerLicensePin ($builder.Replace($pins.GROUNDWORK_LICENSE_SHA256, ('0' * 64))) }
catch { $mismatchRejected = $true }
if (-not $mismatchRejected) { throw 'Installer license drift control was accepted.' }
Write-Host 'PASS: actual installer license guard matches the workflow pin; mismatched control rejected.'
$names = @($pins.Keys) + 'GROUNDWORK_ARTIFACT_DIR'
foreach ($name in $names) { $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$fixtureRoot = Join-Path $tempRoot ('wyu-preview-provenance-' + [Guid]::NewGuid().ToString('N'))
$caseRoot = Join-Path $fixtureRoot 'case'
$script:passed = 0
function Hash([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
function Write-Record {
    $record | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $caseRoot 'archive-record.json') -Encoding utf8
    $env:GROUNDWORK_ARCHIVE_RECORD_SHA256 = Hash (Join-Path $caseRoot 'archive-record.json')
}
function New-Fixture {
    foreach ($name in $pins.Keys) { [Environment]::SetEnvironmentVariable($name, $pins[$name], 'Process') }
    $env:GROUNDWORK_ARTIFACT_DIR = $caseRoot
    Set-Content -LiteralPath (Join-Path $caseRoot 'manifest.json') -Value '{"fixture":"offline provenance"}' -Encoding utf8
    Set-Content -LiteralPath (Join-Path $caseRoot 'LICENSE') -Value 'offline fixture license' -Encoding utf8
    $env:GROUNDWORK_EXPECTED_MANIFEST_SHA256 = Hash (Join-Path $caseRoot 'manifest.json')
    $env:GROUNDWORK_LICENSE_SHA256 = Hash (Join-Path $caseRoot 'LICENSE')
    $script:run = @{ id=$env:GROUNDWORK_RUN_ID; run_attempt=$env:GROUNDWORK_RUN_ATTEMPT; status='completed'; conclusion='success';
        head_sha=$env:GROUNDWORK_EXPECTED_HEAD_SHA; head_branch='master'; event='push'; name='Groundwork Windows CI';
        path='.github/workflows/windows-ci.yml'; repository=@{full_name='DaveBeusing/Groundwork'}; head_repository=@{full_name='DaveBeusing/Groundwork'} }
    $script:record = @{ schemaVersion=1; sourceRepository='DaveBeusing/Groundwork'; producerRunId=$env:GROUNDWORK_RUN_ID;
        producerRunAttempt=$env:GROUNDWORK_RUN_ATTEMPT; producerHeadSha=$env:GROUNDWORK_EXPECTED_HEAD_SHA;
        packagedCommitSha=$env:GROUNDWORK_EXPECTED_HEAD_SHA; packageVersion=$env:GROUNDWORK_EXPECTED_VERSION;
        manifestSha256=$env:GROUNDWORK_EXPECTED_MANIFEST_SHA256; archiveType='pinned-development-package';
        archiveTag=$env:GROUNDWORK_RELEASE_TAG; activation='opt-in-preview-only'; defaultActivation=$false; productionQualified=$false }
    Write-Record
    $assets = @('manifest.json','archive-record.json','LICENSE') | ForEach-Object {
        @{name=$_; state='uploaded'; digest=('sha256:' + (Hash (Join-Path $caseRoot $_)))}
    }
    $assets += @('Audio','Core','Diagnostics','Ecs','Jobs','Persistence','Physics.Bepu','Platform.Windows','Rendering','Rendering.D3D12','Simulation','Voxels') | ForEach-Object {
        @{name="Groundwork.$_.$env:GROUNDWORK_EXPECTED_VERSION.nupkg"; state='uploaded'}
    }
    $script:release = @{draft=$false; prerelease=$true; immutable=$true; tag_name=$env:GROUNDWORK_RELEASE_TAG;
        target_commitish=$env:GROUNDWORK_EXPECTED_HEAD_SHA; assets=@($assets)}
    $script:tag = @{object=@{type='commit'; sha=$env:GROUNDWORK_EXPECTED_HEAD_SHA}}
}
# Local function scope shadows gh only while this script runs; unexpected calls fail closed.
function gh {
    param([string]$verb, [string]$endpoint)
    if ($verb -cne 'api') { throw 'Unexpected network-command shape.' }
    switch -CaseSensitive ($endpoint) {
        "repos/DaveBeusing/Groundwork/actions/runs/$env:GROUNDWORK_RUN_ID/attempts/$env:GROUNDWORK_RUN_ATTEMPT" { return ($run | ConvertTo-Json -Depth 10) }
        "repos/DaveBeusing/Groundwork/releases/tags/$env:GROUNDWORK_RELEASE_TAG" { return ($release | ConvertTo-Json -Depth 10) }
        "repos/DaveBeusing/Groundwork/git/ref/tags/$env:GROUNDWORK_RELEASE_TAG" { return ($tag | ConvertTo-Json -Depth 10) }
        default { throw 'Unexpected API endpoint.' }
    }
}
function Test-Case([string]$name, [scriptblock]$gate, [scriptblock]$mutate, [bool]$accept = $false) {
    New-Fixture
    & $mutate
    $script:LASTEXITCODE = 0
    $failure = $null
    try { & $gate | Out-Null } catch { $failure = $_ }
    if ($accept -and $failure) { throw "Valid fixture failed ($name): $failure" }
    if (-not $accept -and -not $failure) { throw "Invalid fixture accepted: $name" }
    $script:passed++
}
try {
    New-Item -ItemType Directory -Path $caseRoot -Force | Out-Null
    Test-Case 'approved producer' $identity {} $true
    Test-Case 'approved immutable release' $metadata {} $true
    Test-Case 'approved archive record' $files {} $true
    Test-Case 'wrong producer event' $identity { $run.event = 'workflow_dispatch' }
    Test-Case 'wrong producer source' $identity { $run.head_sha = '0000000000000000000000000000000000000000' }
    Test-Case 'wrong producer repository' $identity { $run.head_repository.full_name = 'other/Groundwork' }
    Test-Case 'wrong producer attempt' $identity { $run.run_attempt = ([int]$pins.GROUNDWORK_RUN_ATTEMPT + 1).ToString([Globalization.CultureInfo]::InvariantCulture) }
    Test-Case 'failed producer' $identity { $run.conclusion = 'failure' }
    Test-Case 'pending producer' $identity { $run.status = 'in_progress' }
    Test-Case 'mutable release' $metadata { $release.immutable = $false }
    Test-Case 'missing immutability' $metadata { $release.Remove('immutable') }
    Test-Case 'wrong release target' $metadata { $release.target_commitish = 'master' }
    Test-Case 'wrong release tag' $metadata { $release.tag_name = 'other-tag' }
    Test-Case 'missing asset' $metadata { $release.assets = $release.assets[1..($release.assets.Count - 1)] }
    Test-Case 'duplicate asset' $metadata { $release.assets += $release.assets[0] }
    Test-Case 'wrong asset state' $metadata { $release.assets[0].state = 'new' }
    Test-Case 'missing asset digest' $metadata { $release.assets[0].Remove('digest') }
    Test-Case 'wrong asset digest' $metadata { $release.assets[0].digest = 'sha256:bad' }
    Test-Case 'missing solver package' $metadata {
        $release.assets = @($release.assets | Where-Object { $_.name -cne "Groundwork.Physics.Bepu.$env:GROUNDWORK_EXPECTED_VERSION.nupkg" })
    }
    Test-Case 'duplicate solver package at unchanged count' $metadata {
        $release.assets[-1] = @($release.assets | Where-Object { $_.name -ceq "Groundwork.Physics.Bepu.$env:GROUNDWORK_EXPECTED_VERSION.nupkg" })[0]
    }
    Test-Case 'wrong solver package version' $metadata {
        @($release.assets | Where-Object { $_.name -ceq "Groundwork.Physics.Bepu.$env:GROUNDWORK_EXPECTED_VERSION.nupkg" })[0].name = 'Groundwork.Physics.Bepu.0.1.0-dev.unapproved.nupkg'
    }
    Test-Case 'unknown package at unchanged count' $metadata {
        @($release.assets | Where-Object { $_.name -ceq "Groundwork.Physics.Bepu.$env:GROUNDWORK_EXPECTED_VERSION.nupkg" })[0].name = "Groundwork.Unapproved.$env:GROUNDWORK_EXPECTED_VERSION.nupkg"
    }
    Test-Case 'missing audio package' $metadata {
        $release.assets = @($release.assets | Where-Object { $_.name -cne "Groundwork.Audio.$env:GROUNDWORK_EXPECTED_VERSION.nupkg" })
    }
    Test-Case 'stale audio package at unchanged count' $metadata {
        @($release.assets | Where-Object { $_.name -ceq "Groundwork.Audio.$env:GROUNDWORK_EXPECTED_VERSION.nupkg" })[0].name = 'Groundwork.Audio.0.1.0-dev.unapproved.nupkg'
    }
    Test-Case 'wrong tag object' $metadata { $tag.object.type = 'tag' }
    Test-Case 'wrong tag commit' $metadata { $tag.object.sha = '0000000000000000000000000000000000000000' }
    foreach ($field in 'defaultActivation','productionQualified') {
        foreach ($invalid in 'true','missing','null','string') {
            Test-Case "$field $invalid" $files {
                switch ($invalid) {
                    'true' { $record[$field] = $true }
                    'missing' { $record.Remove($field) }
                    'null' { $record[$field] = $null }
                    'string' { $record[$field] = 'false' }
                }
                Write-Record
            }
        }
    }
    Test-Case 'wrong archive type' $files { $record.archiveType = 'production'; Write-Record }
    Test-Case 'wrong record tag' $files { $record.archiveTag = 'other-tag'; Write-Record }
    Test-Case 'wrong activation' $files { $record.activation = 'default'; Write-Record }
    Test-Case 'wrong record source' $files { $record.packagedCommitSha = 'bad'; Write-Record }
    Test-Case 'malformed record' $files {
        Set-Content -LiteralPath (Join-Path $caseRoot 'archive-record.json') -Value '{malformed' -Encoding utf8
        $env:GROUNDWORK_ARCHIVE_RECORD_SHA256 = Hash (Join-Path $caseRoot 'archive-record.json')
    }
    foreach ($asset in 'manifest.json','archive-record.json','LICENSE') {
        Test-Case "tampered $asset" $files { Add-Content -LiteralPath (Join-Path $caseRoot $asset) -Value 'tampered' }
        Test-Case "missing $asset" $files { Remove-Item -LiteralPath (Join-Path $caseRoot $asset) }
    }
    Write-Host "PASS: $passed offline cases executed the actual workflow provenance gates."
} finally {
    foreach ($name in $names) {
        # PowerShell can coerce a null argument to an empty .NET string, which
        # preserves an empty variable on current runtimes instead of deleting it.
        if ($null -eq $saved[$name]) { Remove-Item -LiteralPath "Env:$name" -ErrorAction SilentlyContinue }
        else { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
    }
    $resolved = [IO.Path]::GetFullPath($fixtureRoot)
    if (-not $resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        (Split-Path $resolved -Leaf) -notmatch '^wyu-preview-provenance-[0-9a-f]{32}$') { throw 'Unsafe fixture cleanup path.' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
