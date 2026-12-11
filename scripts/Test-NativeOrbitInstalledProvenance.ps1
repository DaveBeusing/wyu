param([switch]$PayloadLease)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'Read-NativeOrbitInstalledProvenance.ps1')
$root=Join-Path ([IO.Path]::GetTempPath()) ('wyu-installed-capture-proof-'+[guid]::NewGuid().ToString('N'))
$installed=Join-Path $root 'synthetic installed fixture'
[void][IO.Directory]::CreateDirectory($installed)
# Synthetic bytes only. No installer, registration, runtime or graphics API is invoked.
$names=@('WorldsYetUnseen.Client.exe','WorldsYetUnseen.Client.dll','WorldsYetUnseen.Client.deps.json',
    'WorldsYetUnseen.Client.runtimeconfig.json','Groundwork.Rendering.D3D12.dll','hostfxr.dll','hostpolicy.dll','coreclr.dll')
foreach ($name in $names) { [IO.File]::WriteAllText((Join-Path $installed $name),'synthetic fixture only: '+$name) }
$uninstaller=Join-Path $installed 'unins000.exe';[IO.File]::WriteAllText($uninstaller,'synthetic uninstaller declaration; never executed')
$manifest=[ordered]@{schemaVersion=1;wyuCommit=('a'*40);wyuVersion='0.1.1';groundworkCommit=('b'*40);
    groundworkVersion='0.1.0-dev.48168695620.1';groundworkManifestSha256=('C'*64);sdk='10.0.403';runtime='10.0.14';
    runtimePackageSha256=('D'*64);target='win-x64';compilerVersion='6.7.3';compilerSha256=('E'*64);
    installer='WYU-Alpha-0.1.1-win-x64.exe';installerSha256=('F'*64);
    payload=@($names | ForEach-Object { @{path=$_;sha256=(Get-FileHash -LiteralPath (Join-Path $installed $_)).Hash} })}
$template=$manifest | ConvertTo-Json -Depth 6
$manifestPath=Join-Path $root 'installer-manifest.json'
function Save-FixtureManifest($Value) {
    [IO.File]::WriteAllText($manifestPath,($Value | ConvertTo-Json -Depth 8))
    (Get-FileHash -LiteralPath $manifestPath).Hash
}
$approved=Save-FixtureManifest $manifest
$script:negativeControls=0
function Reject-InstalledProof([scriptblock]$Action,[string]$Expected) {
    try { & $Action | Out-Null } catch {
        if ($_.Exception.Message -notmatch $Expected) { throw "Unexpected negative-control failure: $($_.Exception.Message)" }
        $script:negativeControls++;return
    }
    throw 'Installed consumer negative control was accepted.'
}
$testRegistration=[pscustomobject]@{InstallLocation=$installed;'Inno Setup: App Path'=$installed;QuietUninstallString='"'+$uninstaller+'" /SILENT'}
$testClientVersion='0.1.1+'+('a'*40);$testRendererVersion='0.1.0+'+('b'*40)
# Model external observations; the production checks consume actual HKCU and FileVersionInfo.
function Read-SmokeInstallRegistration([string]$Identity,[string]$Directory) {
    Assert-SmokeInstallRegistration $testRegistration $Identity $Directory
}
function Get-SmokeInstalledFileVersion([string]$Path) {
    if ([IO.Path]::GetFileName($Path) -ceq 'WorldsYetUnseen.Client.dll') { return $testClientVersion }
    $testRendererVersion
}
$exe=Join-Path $installed 'WorldsYetUnseen.Client.exe'
$result=Read-SmokeInstalledConsumer $exe $manifestPath $approved
if ($result.Executable -cne $exe -or !$result.Registration.RegistrationObserved -or
    !$result.Registration.RegistrationMatchesManifest -or $result.InstalledLifecycleQualified -or $result.Qualification -cne 'BLOCKED') {
    throw 'Synthetic installed provenance positive control failed.'
}
Reject-InstalledProof { Read-SmokeInstallerManifest $manifestPath ('0'*64) } 'SHA256 mismatch'
foreach ($change in @(
    {param($x)$x.schemaVersion='1'}, {param($x)$x.target='linux-x64'}, {param($x)$x.wyuCommit='abbrev'},
    {param($x)$x.groundworkCommit='unknown'}, {param($x)$x.groundworkManifestSha256='bad'},
    {param($x)$x.runtime='future'}, {param($x)$x.runtimePackageSha256='bad'},
    {param($x)$x.payload=@()}, {param($x)$x | Add-Member unexpected 'unapproved'},
    {param($x)$x.target=@('win-x64')}, {param($x)$x.payload[0] | Add-Member extra 'field'}
)) {
    $candidate=$template | ConvertFrom-Json -DateKind String
    & $change $candidate
    $hash=Save-FixtureManifest $candidate
    Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $hash } 'Invalid|Unexpected|Missing'
}
foreach ($badPath in '../escape.dll','/absolute.dll','C:/absolute.dll','x:stream','folder\file.dll','WorldsYetUnseen.Client.exe.','folder /file.dll') {
    $candidate=$template | ConvertFrom-Json -DateKind String
    $candidate.payload[0].path=$badPath;$hash=Save-FixtureManifest $candidate
    Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $hash } 'Invalid.*payload entry'
}
$candidate=$template | ConvertFrom-Json -DateKind String
$candidate.payload+=@{path='worldsyetunseen.client.EXE';sha256=('A'*64)};$hash=Save-FixtureManifest $candidate
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $hash } 'duplicate.*payload entry'
$candidate=$template | ConvertFrom-Json -DateKind String
$candidate.payload=@($candidate.payload | Where-Object path -CNE 'coreclr.dll');$hash=Save-FixtureManifest $candidate
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $hash } 'omits required'
$approved=Save-FixtureManifest $manifest
[IO.File]::WriteAllText($manifestPath,($template.Replace('"schemaVersion": 1','"schemaVersion": 1,"schemaVersion": 1')))
$hash=(Get-FileHash -LiteralPath $manifestPath).Hash
Reject-InstalledProof { Read-SmokeInstallerManifest $manifestPath $hash } 'Duplicate'
$approved=Save-FixtureManifest $manifest
$extra=Join-Path $installed 'unapproved.dll';[IO.File]::WriteAllText($extra,'extra')
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $approved } 'Unexpected installed file'
Remove-Item -LiteralPath $extra
$target=Join-Path $installed 'hostfxr.dll';$old=[IO.File]::ReadAllBytes($target);[IO.File]::WriteAllText($target,'tampered')
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $approved } 'hash mismatch'
[IO.File]::WriteAllBytes($target,$old)
Remove-Item -LiteralPath $target
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $approved } 'Missing installed files'
[IO.File]::WriteAllBytes($target,$old)
$testRegistration.InstallLocation=$root
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $approved } 'another directory'
$testRegistration.InstallLocation=$installed;$testRegistration.QuietUninstallString='"'+(Join-Path $root 'unins000.exe')+'"'
[IO.File]::WriteAllText((Join-Path $root 'unins000.exe'),'synthetic outside uninstaller')
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $approved } 'outside the installed payload'
$testRegistration.QuietUninstallString='"'+$uninstaller+'" /SILENT';$testClientVersion='0.1.1+'+('c'*40)
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $approved } 'source identities'
$testClientVersion='0.1.1+'+('a'*40);$testRendererVersion='0.1.0+'+('c'*40)
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $approved } 'source identities'
$testRendererVersion='0.1.0+'+('b'*40)
Reject-InstalledProof { Assert-SmokeLocalPath '\\server\share\installer-manifest.json' } 'absolute local'
Reject-InstalledProof { Assert-SmokeLocalPath 'relative/installer-manifest.json' } 'absolute local'
$junction=Join-Path $root 'reparse-payload'
New-Item -ItemType Junction -Path $junction -Target $installed | Out-Null
Reject-InstalledProof { Assert-SmokeLocalPath $junction } 'Reparse'
$result=Read-SmokeInstalledConsumer $exe $manifestPath $approved
if (!$result.Registration.RegistrationMatchesManifest) { throw 'Post-negative positive control failed.' }
$capturePath=Join-Path $root 'synthetic-capture-manifest.json'
$capture=[ordered]@{schema='wyu.native-orbit-inventory.v1';client=$testClientVersion;renderer=$testRendererVersion;
    runtime='.NET 10.0.14';runtimeVersion='10.0.14';processArchitecture='X64'}
[IO.File]::WriteAllText($capturePath,($capture | ConvertTo-Json))
$observation=Read-SmokeInstalledCaptureMetadata $capturePath $result
if ($observation.CaptureManifestSha256 -cne (Get-FileHash -LiteralPath $capturePath).Hash -or
    $observation.Qualification -cne 'BLOCKED') { throw 'Synthetic capture identity positive control failed.' }
foreach ($change in @({param($x)$x.runtimeVersion='10.0.15'}, {param($x)$x.client='0.1.1+unknown'},
    {param($x)$x.runtimeVersion=@('10.0.14')}, {param($x)$x.processArchitecture='Arm64'})) {
    $candidate=($capture | ConvertTo-Json) | ConvertFrom-Json -DateKind String
    & $change $candidate
    [IO.File]::WriteAllText($capturePath,($candidate | ConvertTo-Json))
    Reject-InstalledProof { Read-SmokeInstalledCaptureMetadata $capturePath $result } 'Actual capture|Invalid actual'
}
if ($PayloadLease) {
    # Explicit Windows filesystem-handle test. Never loads or executes fixture payload bytes.
    $leaseSource=Join-Path $PSScriptRoot 'NativeOrbitPayloadLease.cs'
    $stream=[IO.File]::Open($leaseSource,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if ($stream.Length -le 0 -or $stream.Length -gt 1MB) { throw 'Lease test source bound exceeded.' }
        $sourceBytes=[byte[]]::new([int]$stream.Length);$stream.ReadExactly($sourceBytes,0,$sourceBytes.Length)
    } finally { $stream.Dispose() }
    $leaseSourceSha=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($sourceBytes))
    if ('NativeOrbitPayloadLease' -as [type]) { throw 'Run payload lease controls in a fresh PowerShell process.' }
    Add-Type -TypeDefinition ([Text.UTF8Encoding]::new($false,$true).GetString($sourceBytes))
    $nested=Join-Path $installed 'nested'
    [void][IO.Directory]::CreateDirectory($nested)
    $nestedFile=Join-Path $nested 'runtime.dll';[IO.File]::WriteAllText($nestedFile,'synthetic nested payload')
    $leaseManifest=$template | ConvertFrom-Json -DateKind String
    $leaseManifest.payload+=[pscustomobject]@{path='nested/runtime.dll';sha256=(Get-FileHash -LiteralPath $nestedFile).Hash}
    $paths=[string[]]@($leaseManifest.payload | ForEach-Object {Join-Path $installed $_.path})
    $expected=[string[]]@($leaseManifest.payload | ForEach-Object sha256)
    $lease=[NativeOrbitPayloadLease]::Acquire($installed,$paths,$expected)
    $target=Join-Path $installed 'WorldsYetUnseen.Client.exe';$original=[IO.File]::ReadAllBytes($target)
    try {
        if ($lease.FileCount -ne 9 -or $lease.DirectoryCount -lt 3 -or $lease.Released) { throw 'Payload lease did not retain bounded handles.' }
        Reject-InstalledProof { [IO.File]::WriteAllText($target,'replacement') } '.'
        Reject-InstalledProof { [IO.File]::Move($target,$target+'.renamed') } '.'
        Reject-InstalledProof { [IO.Directory]::Move($nested,$nested+'-moved') } '.'
        Reject-InstalledProof { [IO.Directory]::Move($installed,$installed+'-moved') } '.'
        Reject-InstalledProof { [IO.Directory]::Move($root,$root+'-moved') } '.'
        $replacement=Join-Path $root 'replacement.exe';[IO.File]::WriteAllText($replacement,'replacement')
        Reject-InstalledProof { [IO.File]::Move($replacement,$target,$true) } '.'
        # Unrelated directory-content writes are permitted and COMPLETE post-cleanup inventory rejects them.
        $extra=Join-Path $installed 'new-unlisted-file.txt';[IO.File]::WriteAllText($extra,'unrelated write permitted')
        Reject-InstalledProof { Assert-SmokeInstalledPayload $installed $leaseManifest -InventoryOnly } 'Unexpected installed file'
        Remove-Item -LiteralPath $extra
        Assert-SmokeInstalledPayload $installed $leaseManifest -InventoryOnly
        Assert-SmokeInstalledPayload $installed $leaseManifest
    } finally { $lease.Dispose() }
    if (!$lease.Released) { throw 'Payload lease handles were not released.' }
    [IO.File]::WriteAllBytes($target,$original)
    [IO.Directory]::Move($nested,$nested+'-moved');[IO.Directory]::Move($nested+'-moved',$nested)
    $wrong=[string[]]$expected.Clone();$wrong[0]='0'*64
    Reject-InstalledProof { [NativeOrbitPayloadLease]::Acquire($installed,$paths,$wrong) } '.'
    # Failed acquisition must release file and ancestor directory handles as well.
    [IO.File]::WriteAllBytes($target,$original)
    [IO.Directory]::Move($nested,$nested+'-moved');[IO.Directory]::Move($nested+'-moved',$nested)
    $writer=[IO.File]::Open($target,[IO.FileMode]::Open,[IO.FileAccess]::Write,[IO.FileShare]::ReadWrite)
    try { Reject-InstalledProof { [NativeOrbitPayloadLease]::Acquire($installed,$paths,$expected) } '.' }
    finally { $writer.Dispose() }
    [IO.File]::WriteAllBytes($target,$original)
    Write-Host "PASS: installed payload write/replace/path-rename exclusion, unrelated-write/inventory control and released failure handles; synthetic files only; source $leaseSourceSha"
}
Write-Host "PASS: synthetic installed consumer guards ($negativeControls negative controls); no installer lifecycle, registry write or runtime qualification. Evidence $root"