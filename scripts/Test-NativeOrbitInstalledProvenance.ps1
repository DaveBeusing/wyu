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
# Separate reference mode is a new observed identity, never an admission/qualification waiver.
$referenceIdentity='{9D0C49F7-4DB9-4FA0-9DBE-3D53B621EB43}'
$reference=$template | ConvertFrom-Json -DateKind String
$reference.installer='WYU-Orbit-Reference-Unqualified-0.1.1-win-x64.exe'
$reference | Add-Member diagnosticOrbitReference $true
$referenceHash=Save-FixtureManifest $reference
$referenceResult=Read-SmokeInstalledConsumer $exe $manifestPath $referenceHash
if ((Get-SmokeInstallIdentity $reference) -cne $referenceIdentity -or
    $referenceResult.InstalledLifecycleQualified -or $referenceResult.Qualification -cne 'BLOCKED') {
    throw 'Separate reference identity positive control failed.'
}
foreach ($change in @({param($x)$x.diagnosticOrbitReference=$false},{param($x)$x.diagnosticOrbitReference='true'},
    {param($x)$x.diagnosticOrbitReference=@($true)},{param($x)$x.diagnosticOrbitReference=$null})) {
    $candidate=$reference | ConvertTo-Json -Depth 8 | ConvertFrom-Json -DateKind String
    & $change $candidate
    $hash=Save-FixtureManifest $candidate
    Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $hash } 'Invalid.*mode marker'
}
$candidate=$reference | ConvertTo-Json -Depth 8 | ConvertFrom-Json -DateKind String
$candidate.PSObject.Properties.Remove('diagnosticOrbitReference')
$hash=Save-FixtureManifest $candidate
Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $hash } 'Invalid Orbit reference'
foreach ($name in 'diagnosticR09Instance','diagnosticCookerQualification','diagnosticModularCraftPrototype') {
    $candidate=$reference | ConvertTo-Json -Depth 8 | ConvertFrom-Json -DateKind String
    $candidate | Add-Member $name $false
    $hash=Save-FixtureManifest $candidate
    Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $hash } 'Conflicting Orbit reference'
}
foreach ($name in 'WYU-Alpha-0.1.1-win-x64.exe','WYU-R09-0.1.1-win-x64.exe',
    'WYU-Twilight-Preview-Unqualified-0.1.1-win-x64.exe','WYU-Orbit-Reference-Unqualified-0.1.2-win-x64.exe') {
    $candidate=$reference | ConvertTo-Json -Depth 8 | ConvertFrom-Json -DateKind String
    $candidate.installer=$name
    $hash=Save-FixtureManifest $candidate
    Reject-InstalledProof { Read-SmokeInstalledConsumer $exe $manifestPath $hash } 'requires its own installer identity'
}
# Check the actual compiler input, not a second hand-written installer definition.
$iss=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WyuAlpha.iss')).Replace([string][char]13,'')
$referenceSetup=[regex]::Match($iss,'(?s)\A\[Setup\]\n#if defined\(OrbitReferenceInstaller\)\n(.*?)#elif defined\(ModularCraftInstaller\)')
if (!$referenceSetup.Success) { throw 'Reference setup branch missing.' }
foreach ($line in @('AppId={{9D0C49F7-4DB9-4FA0-9DBE-3D53B621EB43}',
    'AppName=Worlds Yet Unseen Orbit Reference (Unqualified)',
    'DefaultDirName={localappdata}\Programs\Worlds Yet Unseen Orbit Reference','UsePreviousAppDir=no',
    'OutputBaseFilename=WYU-Orbit-Reference-Unqualified-{#AppVersion}-win-x64')) {
    if (@($referenceSetup.Groups[1].Value.Split([char]10) | Where-Object {$_ -ceq $line}).Count -ne 1) {
        throw 'Reference compiler identity contract mismatch.'
    }
}
if ($iss -cnotmatch '(?s)#if defined\(OrbitReferenceInstaller\)\n\[Icons\]\nName: "\{userprograms\}\\Worlds Yet Unseen Orbit Reference \(Unqualified\)"; Filename: "\{app\}\\WorldsYetUnseen.Client.exe"; WorkingDir: "\{app\}"') {
    throw 'Separate reference shortcut contract mismatch.'
}
$builder=Join-Path $PSScriptRoot 'Build-OfflineInstaller.ps1'
$consumer=Join-Path $PSScriptRoot 'Test-VerifiedGroundworkConsumer.ps1'
$builderArgs=@{Compiler='not-used';OutputDirectory='not-used';WorkDirectory='not-used';GroundworkVersion='not-used';
    GroundworkCommit='not-used';GroundworkManifestHash='not-used';GroundworkLicense='not-used';OrbitReference=$true}
foreach ($mode in 'R09Measurement','IsolatedR09','TwilightPreview','CookerQualification','ModularCraftPrototype') {
    $case=@{}+$builderArgs;$case[$mode]=$true
    Reject-InstalledProof { & $builder @case } '^Specify one installer mode\.$'
}
$consumerArgs=@{ArtifactDirectory='not-used';ExpectedManifestSha256=('A'*64);ExpectedSourceCommit=('b'*40);
    ExpectedVersion='0.1.0-dev.synthetic';InstallerCompiler='not-used';InstallerOutputDirectory='not-used';OrbitReferenceInstaller=$true}
foreach ($mode in 'R09MeasurementInstaller','IsolatedR09Installer','TwilightPreviewInstaller','CookerQualificationInstaller','ModularCraftInstaller') {
    $case=@{}+$consumerArgs;$case[$mode]=$true
    Reject-InstalledProof { & $consumer @case } '^Specify one installer mode\.$'
}
Reject-InstalledProof { & $consumer -ArtifactDirectory 'not-used' -ExpectedManifestSha256 ('A'*64) -ExpectedSourceCommit ('b'*40) -ExpectedVersion '0.1.0-dev.synthetic' -OrbitReferenceInstaller } '^The Orbit reference installer requires'
if (![IO.File]::ReadAllText($consumer).Contains('-OrbitReference:$OrbitReferenceInstaller') -or
    ![IO.File]::ReadAllText($builder).Contains("'/DOrbitReferenceInstaller=1'") -or
    ![IO.File]::ReadAllText($builder).Contains('$manifest.diagnosticOrbitReference = $true')) {
    throw 'Reference mode compiler/manifest forwarding contract mismatch.'
}
$approved=Save-FixtureManifest $manifest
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
# R7 installed-entry negative controls use data-only payloads. An accidental
# source fallback resolves to an invalid DLL in this copied script namespace.
$r7Scope=Join-Path $root 'r7-negative-integration'
$r7Scripts=Join-Path $r7Scope 'scripts'
$r7Payload=Join-Path $r7Scope 'payload'
$r7Fallback=Join-Path $r7Scope 'artifacts/bin/WorldsYetUnseen.Client/release'
foreach ($directory in $r7Scripts,$r7Payload,$r7Fallback) { [void][IO.Directory]::CreateDirectory($directory) }
foreach ($name in 'Test-ConnectedRelief.ps1','Read-NativeOrbitInstalledProvenance.ps1','NativeOrbitPayloadLease.cs') {
    [IO.File]::Copy((Join-Path $PSScriptRoot $name),(Join-Path $r7Scripts $name))
}
[IO.File]::WriteAllText((Join-Path $r7Fallback 'WorldsYetUnseen.Client.dll'),'invalid DLL, never a WYU executable')
foreach ($name in $names) { [IO.File]::WriteAllText((Join-Path $r7Payload $name),'synthetic fixture only: '+$name) }
$r7Manifest=Join-Path $r7Scope 'installer-manifest.json'
[IO.File]::WriteAllText($r7Manifest,'{"schemaVersion":1}')
function Reject-R7InstalledRoute([string]$Hash,[string]$Expected) {
    $shellName=if($IsWindows){'pwsh.exe'}else{'pwsh'}
    $start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME $shellName))
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    foreach ($argument in @('-NoLogo','-NoProfile','-NonInteractive','-File',
        (Join-Path $r7Scripts 'Test-ConnectedRelief.ps1'),'-InstalledExecutable',
        (Join-Path $r7Payload 'WorldsYetUnseen.Client.exe'),'-InstallerManifest',$r7Manifest,
        '-ExpectedInstallerManifestSha256',$Hash)) { $start.ArgumentList.Add($argument) }
    $process=[Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'R7 negative-control process did not start.' }
    try {
        $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit(15000)) { $process.Kill($true);throw 'R7 rejection exceeded its bound.' }
        if (![Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($stdout,$stderr),2000)) {
            throw 'R7 rejection pipes did not settle.'
        }
        $errorText=$stderr.GetAwaiter().GetResult()
        if ($process.ExitCode -eq 0 -or $errorText -notmatch $Expected -or
            $stdout.GetAwaiter().GetResult() -match 'WP17 fixture:|WP12 descent|PASS: WYU') {
            throw ("R7 installed rejection failed: expected '$Expected'; exit=$($process.ExitCode); stderr=$errorText; stdout=$($stdout.GetAwaiter().GetResult())")
        }
        $script:negativeControls++
    } finally {
        if (!$process.HasExited) { $process.Kill($true);[void]$process.WaitForExit(5000) }
        $process.Dispose()
    }
}
Reject-R7InstalledRoute ('0'*64) 'Installer manifest SHA256 mismatch'
Reject-R7InstalledRoute (Get-FileHash -LiteralPath $r7Manifest).Hash 'Missing or invalid installer manifest string'
[IO.File]::WriteAllText($r7Manifest,$template)
[IO.File]::WriteAllText((Join-Path $r7Payload 'WorldsYetUnseen.Client.dll'),'tampered synthetic payload')
Reject-R7InstalledRoute (Get-FileHash -LiteralPath $r7Manifest).Hash 'Installed payload hash mismatch'
# Import only the path guard, never the main script or any route.
$r7Tokens=$null;$r7Errors=$null
$r7Ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $r7Scripts 'Test-ConnectedRelief.ps1'),[ref]$r7Tokens,[ref]$r7Errors)
if($r7Errors.Count){throw 'R7 source does not parse.'}
$r7Launcher=@($r7Ast.FindAll({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst] -and
    $node.Name -ceq 'Invoke-ConnectedInstalledClient'},$true))
if($r7Launcher.Count -ne 1){throw 'Expected one installed process launcher.'}
. ([scriptblock]::Create($r7Launcher[0].Extent.Text))
$r7Shell=Join-Path $PSHOME $(if($IsWindows){'pwsh.exe'}else{'pwsh'})
function Invoke-R7ProcessStub([string]$Body,[string]$Name) {
    $encoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Body))
    Invoke-ConnectedInstalledClient $r7Shell @('-NoLogo','-NoProfile','-NonInteractive','-EncodedCommand',$encoded) (Join-Path $r7Scope $Name)
}
& {
    $LASTEXITCODE=237
    $success=Invoke-R7ProcessStub "[Console]::Out.WriteLine('native stdout ü'); exit 0" 'success with spaces'
    $failure=Invoke-R7ProcessStub "[Console]::OpenStandardOutput().Write([byte[]]@(239,187,191),0,3); [Console]::Out.WriteLine('before failure'); [Console]::Error.Write('native stderr ü'); exit 17" 'exit failure'
    if($LASTEXITCODE -ne 237 -or $success.ExitCode -ne 0 -or $success.Error.Length -ne 0 -or
        $success.Output.Count -ne 1 -or $success.Output[0] -cne 'native stdout ü' -or
        $failure.ExitCode -ne 17 -or $failure.Output[0] -cne 'before failure' -or $failure.Error -cne 'native stderr ü') {
        throw ('Installed process result mismatch: '+(@{LastExitCode=$LASTEXITCODE;Success=$success;Failure=$failure}|ConvertTo-Json -Depth 4 -Compress))
    }
    Write-Host "PASS: installed stub reader codepages stdout=$($success.OutputCodePage), stderr=$($failure.ErrorCodePage); exact Unicode, BOM and exit0/17 retained."
}
foreach($channel in 'stdout','stderr') {
    $body=if($channel -ceq 'stdout'){"[Console]::Out.Write('x' * (8MB + 1)); exit 0"}else{"[Console]::Error.Write('x' * (1MB + 1)); exit 0"}
    Reject-InstalledProof { Invoke-R7ProcessStub $body ('overflow-'+$channel) } 'Installed client output exceeded its bound'
    foreach($suffix in '.native.stdout','.native.stderr') {
        $stream=[IO.File]::Open((Join-Path $r7Scope ('overflow-'+$channel+$suffix)),[IO.FileMode]::Open,[IO.FileAccess]::Write,[IO.FileShare]::None)
        $stream.Dispose()
    }
}
Write-Host 'PASS: installed process exit/stdout/stderr ignore stale LASTEXITCODE; bounded streams and released handles; PowerShell stubs only.'
$r7Guard=@($r7Ast.FindAll({param($node)$node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq 'Assert-ConnectedFixtureRoot'},$true))
if($r7Guard.Count -ne 1){throw 'Expected one R7 fixture guard.'}
$r7GuardCalls=@($r7Ast.FindAll({param($node)$node -is [Management.Automation.Language.CommandAst] -and
    $node.GetCommandName() -ceq 'Assert-ConnectedFixtureRoot'},$true) | Sort-Object { $_.Extent.StartOffset })
$r7Creates=@($r7Ast.FindAll({param($node)$node -is [Management.Automation.Language.InvokeMemberExpressionAst] -and
    $node.Member.Extent.Text -ceq 'CreateTempSubdirectory'},$true))
if($r7GuardCalls.Count -lt 2 -or $r7Creates.Count -ne 1 -or
    $r7GuardCalls[0].Extent.StartOffset -ge $r7Creates[0].Extent.StartOffset) {
    throw 'R7 must validate the configured temporary root before creating a fixture.'
}
. ([scriptblock]::Create($r7Guard[0].Extent.Text))
Reject-InstalledProof { Assert-ConnectedFixtureRoot $r7Payload $r7Payload } 'Keep route fixtures outside'
$r7Inside=Join-Path $r7Payload 'existing-temp';[void][IO.Directory]::CreateDirectory($r7Inside)
Reject-InstalledProof { Assert-ConnectedFixtureRoot $r7Inside $r7Payload } 'Keep route fixtures outside'
Assert-ConnectedFixtureRoot $r7Fallback $r7Payload
# Execute the actual finalization block with inert observations to retain an
# original route failure, a final verification failure and a cleanup failure.
$r7Finalizers=@($r7Ast.FindAll({param($node)$node -is [Management.Automation.Language.TryStatementAst] -and
    $null -ne $node.Finally -and $node.Finally.Extent.Text.Contains('$payloadLease.Dispose()')},$true))
if($r7Finalizers.Count -ne 1){throw 'Expected one R7 finalizer.'}
$r7FinalText=$r7Finalizers[0].Finally.Extent.Text.Trim()
$r7FinalBlock=[scriptblock]::Create($r7FinalText.Substring(1,$r7FinalText.Length-2))
foreach ($r7Stage in 'inventory','source') {
    & {
        $events=[Collections.Generic.List[string]]::new()
        $failures=[Collections.Generic.List[Exception]]::new()
        $failures.Add([InvalidOperationException]::new('original route fixture failure'))
        $consumer=[pscustomobject]@{Directory='inert';ManifestPayload=@()}
        [object]$payloadLease=[pscustomobject]@{Events=$events}
        $payloadLease | Add-Member ScriptMethod Dispose { $this.Events.Add('payload') }
        $member=[pscustomobject]@{Events=$events}
        $member | Add-Member ScriptMethod Dispose { $this.Events.Add('member');throw 'member fixture failure' }
        $memberLeases=@($member)
        function Assert-SmokeInstalledPayload($Directory,$Manifest,[switch]$InventoryOnly) {
            if ($r7Stage -ceq 'inventory') { throw 'final inventory fixture failure' }
        }
        function Read-SmokeInstalledConsumer($Executable,$ManifestPath,$ExpectedSha256) { throw 'final source fixture failure' }
        $InstalledExecutable='inert';$InstallerManifest='inert';$ExpectedInstallerManifestSha256='inert'
        . $r7FinalBlock
        if ($failures.Count -ne 3 -or $failures[0].Message -cne 'original route fixture failure' -or
            $failures[1].Message -notmatch ('final '+$r7Stage+' fixture failure') -or
            $failures[2].Message -notmatch 'member fixture failure' -or
            ($events -join ',') -cne 'member,payload') {
            throw 'R7 finalization lost a failure or skipped payload release.'
        }
    }
    $script:negativeControls++
}
Write-Host 'PASS: R7 rejects unapproved hash, malformed manifest, tampered payload and installed temp roots before a route.'
Write-Host "PASS: synthetic installed consumer guards ($negativeControls negative controls); no installer lifecycle, registry write or runtime qualification. Evidence $root"
