param(
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$WorkDirectory,
    [Parameter(Mandatory)][string]$GroundworkVersion,
    [Parameter(Mandatory)][string]$GroundworkCommit,
    [Parameter(Mandatory)][string]$GroundworkManifestHash,
    [Parameter(Mandatory)][string]$GroundworkLicense,
    [switch]$R09Measurement,
    [switch]$IsolatedR09,
    [switch]$TwilightPreview,
    [switch]$CookerQualification,
    [switch]$ModularCraftPrototype,
    [switch]$OrbitReference
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($OrbitReference -and ($R09Measurement -or $IsolatedR09 -or $TwilightPreview -or $CookerQualification -or $ModularCraftPrototype)) { throw 'Specify one installer mode.' }
if ($ModularCraftPrototype -and ($R09Measurement -or $IsolatedR09 -or $TwilightPreview -or $CookerQualification)) { throw 'Specify one installer mode.' }
if ($CookerQualification -and ($R09Measurement -or $TwilightPreview)) { throw 'Specify one installer mode.' }
if ($R09Measurement -and $TwilightPreview) { throw 'Specify one installer mode.' }
if ($IsolatedR09 -and !$R09Measurement) { throw 'An isolated R09 instance requires the R09 measurement installer.' }

# Called by the verified consumer while its validated feed and fresh cache are active.
if (!$env:GROUNDWORK_NUGET_FEED -or !$env:NUGET_PACKAGES) { throw 'Use the verified consumer gate to build the installer.' }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new installer output directory.' }
$dirty = git status --porcelain
if ($LASTEXITCODE -or $dirty) { throw 'Installer provenance requires a clean WYU checkout.' }
$commit = git rev-parse HEAD
if ($LASTEXITCODE) { throw 'Cannot determine WYU commit.' }
$sdk = dotnet --version
if ($LASTEXITCODE -or $sdk -cne '10.0.403') { throw "Installer build requires .NET SDK 10.0.403. Found $sdk." }
$compilerFile = Get-Item -LiteralPath $Compiler
$compilerHash = (Get-FileHash -LiteralPath $compilerFile.FullName).Hash
if ($compilerHash -cne '0A8757031B33777E4C9CBFFEE40F11A5062B36D25CBE144C1DB73B6102B80AD7') {
    throw 'Use ISCC.exe from the reviewed Inno Setup 6.7.3 distribution.'
}

$project = 'src/WorldsYetUnseen.Client/WorldsYetUnseen.Client.csproj'
$version = dotnet msbuild $project -nologo -getProperty:Version
if ($LASTEXITCODE -or $version -notmatch '^\d+\.\d+\.\d+$') { throw 'Cannot determine the WYU installer version.' }
$payload = Join-Path $WorkDirectory 'installer-payload'
$dotnetArtifacts = Join-Path $WorkDirectory 'installer-dotnet'
$options = @('-r', 'win-x64', '-p:SelfContained=true', '-p:WyuInstallerBuild=true', "-p:ArtifactsPath=$dotnetArtifacts")
dotnet restore $project --configfile NuGet.Config --locked-mode @options
if ($LASTEXITCODE) { throw 'Installer locked restore failed.' }
# The lock file does not list the compiler that writes the shipped machine code.
$precompilers = @(Get-ChildItem -Path (Join-Path $env:NUGET_PACKAGES 'microsoft.netcore.app.crossgen2.win-x64/*/*.nupkg') -File)
if ($precompilers.Count -ne 1 -or (Get-FileHash -LiteralPath $precompilers[0].FullName).Hash -cne 'B1CC7B225EC1B9FDECEC02BF28A0A1774F0CAAFCF32075E09268AF430CD853E6') {
    throw 'Installer build requires the reviewed Crossgen2 10.0.14 package.'
}
dotnet publish $project -c Release --no-restore -o $payload @options
if ($LASTEXITCODE) { throw 'Installer publish failed.' }

foreach ($name in 'WorldsYetUnseen.Client.exe','hostfxr.dll','hostpolicy.dll','coreclr.dll') {
    if (!(Test-Path -LiteralPath (Join-Path $payload $name) -PathType Leaf)) { throw "Self-contained payload is missing $name." }
}
$deps = Get-Content -LiteralPath (Join-Path $payload 'WorldsYetUnseen.Client.deps.json') -Raw | ConvertFrom-Json
$runtime = @($deps.libraries.PSObject.Properties.Name | Where-Object { $_ -like 'runtimepack.Microsoft.NETCore.App.Runtime.win-x64/*' })
if ($runtime.Count -ne 1 -or $runtime[0] -cne 'runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.14') {
    throw 'Installer build requires the reviewed .NET 10.0.14 runtime.'
}
$engines = @($deps.libraries.PSObject.Properties.Name | Where-Object { $_ -like 'Groundwork.*/*' })
$expectedEngineIds = @('Audio','Core','Diagnostics','Ecs','Jobs','Persistence','Physics.Bepu','Platform.Windows',
    'Rendering','Rendering.D3D12','Simulation','Voxels') | ForEach-Object { "Groundwork.$_/$GroundworkVersion" }
if ($engines.Count -ne $expectedEngineIds.Count -or @($expectedEngineIds | Where-Object { $_ -cnotin $engines }).Count) {
    throw 'Published Groundwork versions do not match the verified package pin.'
}
$runtimePackage = Join-Path $env:NUGET_PACKAGES 'microsoft.netcore.app.runtime.win-x64/10.0.14'
$runtimeHash = (Get-FileHash -LiteralPath (Join-Path $runtimePackage 'microsoft.netcore.app.runtime.win-x64.10.0.14.nupkg')).Hash
if ($runtimeHash -cne 'A3EA61B4A2DA6D28E562DD1CDACF80EB4DD6B9727B0A2B47F9D6ABA90DBBCB1F') { throw 'Unexpected runtime package.' }
if ((Get-FileHash -LiteralPath $GroundworkLicense).Hash -cne 'B1D2870F1A00E4D7F56576E5F0870CBA109E041F8AF66866CF5B499478E654E7') {
    throw 'Unexpected Groundwork license.'
}
$licenses = Join-Path $payload 'licenses'
New-Item -ItemType Directory -Path $licenses | Out-Null
Copy-Item -LiteralPath $GroundworkLicense -Destination (Join-Path $licenses 'Groundwork.txt')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'licenses/TerraFX.txt') -Destination $licenses
# Ship the license and provenance from the exact verified engine archive, not mutable expanded files.
$solverArchive = Join-Path $env:NUGET_PACKAGES "groundwork.physics.bepu/$GroundworkVersion/groundwork.physics.bepu.$GroundworkVersion.nupkg"
if ((Get-FileHash -LiteralPath $solverArchive -Algorithm SHA256).Hash -cne '1BCC667BA12596D87D5EA194AE541E8CDEEBF29804A6B547880903A6EE190F0A') {
    throw 'Unexpected Groundwork solver package for installer notices.'
}
$solverZip = [IO.Compression.ZipFile]::OpenRead($solverArchive)
try {
    foreach ($name in 'Bepu.LICENSE.txt','Bepu.PROVENANCE.txt') {
        $entry = $solverZip.GetEntry("licenses/$name")
        if ($null -eq $entry) { throw "Verified solver package lacks $name" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $licenses $name))
    }
} finally { $solverZip.Dispose() }
Copy-Item -LiteralPath (Join-Path $runtimePackage 'LICENSE.TXT') -Destination (Join-Path $licenses 'dotnet.txt')
Copy-Item -LiteralPath (Join-Path $runtimePackage 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $licenses 'dotnet-third-party-notices.txt')

New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$compilerArguments = @("/DAppVersion=$version", "/DPayloadDirectory=$payload", "/DInstallerOutput=$OutputDirectory")
if ($OrbitReference) { $compilerArguments += '/DOrbitReferenceInstaller=1' }
if ($R09Measurement) { $compilerArguments += '/DR09Installer=1' }
if ($IsolatedR09) { $compilerArguments += '/DIsolatedR09Installer=1' }
if ($TwilightPreview) { $compilerArguments += '/DTwilightPreviewInstaller=1' }
if ($CookerQualification) { $compilerArguments += '/DCookerQualificationInstaller=1' }
if ($ModularCraftPrototype) { $compilerArguments += '/DModularCraftInstaller=1' }
$compilerArguments += (Join-Path $PSScriptRoot 'WyuAlpha.iss')
& $compilerFile.FullName @compilerArguments
if ($LASTEXITCODE) { throw 'Inno Setup compilation failed.' }
$name = if ($OrbitReference) { "WYU-Orbit-Reference-Unqualified-$version-win-x64.exe" } elseif ($ModularCraftPrototype) { "WYU-Modular-Craft-Unqualified-$version-win-x64.exe" }
    elseif ($CookerQualification) { "WYU-Cooker-Qualification-$version-win-x64.exe" }
    elseif ($TwilightPreview) { "WYU-Twilight-Preview-Unqualified-$version-win-x64.exe" }
    elseif ($R09Measurement) { "WYU-R09-$version-win-x64.exe" }
    else { "WYU-Alpha-$version-win-x64.exe" }
$installer = Join-Path $OutputDirectory $name
$files = @(Get-ChildItem -LiteralPath $payload -Recurse -File | Sort-Object FullName | ForEach-Object {
    [ordered]@{
        path = [IO.Path]::GetRelativePath($payload, $_.FullName).Replace('\', '/')
        sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash
    }
})
$manifest = [ordered]@{
    schemaVersion = 1
    wyuCommit = $commit
    wyuVersion = $version
    groundworkCommit = $GroundworkCommit
    groundworkVersion = $GroundworkVersion
    groundworkManifestSha256 = $GroundworkManifestHash
    sdk = $sdk
    runtime = ($runtime[0] -split '/')[1]
    runtimePackageSha256 = $runtimeHash
    target = 'win-x64'
    compilerVersion = '6.7.3'
    compilerSha256 = $compilerHash
    installer = $name
    installerSha256 = (Get-FileHash -LiteralPath $installer).Hash
    payload = $files
}
if ($OrbitReference) { $manifest.diagnosticOrbitReference = $true }
if ($IsolatedR09) { $manifest.diagnosticR09Instance = $true }
if ($CookerQualification) { $manifest.diagnosticCookerQualification = $true }
if ($ModularCraftPrototype) { $manifest.diagnosticModularCraftPrototype = $true }
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'installer-manifest.json')
Write-Host "PASS: Built offline installer $installer"
