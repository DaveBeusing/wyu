# Authenticated installed consumer observation, not installer lifecycle qualification.
function Assert-SmokeLocalPath([string]$Path) {
    if (![IO.Path]::IsPathFullyQualified($Path) -or $Path.StartsWith('\\') -or $Path.StartsWith('//')) {
        throw 'Use an absolute local consumer path.'
    }
    for ($item=Get-Item -LiteralPath $Path; $null -ne $item; $item=if($item -is [IO.FileInfo]){$item.Directory}else{$item.Parent}) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse consumer paths are unsupported.' }
    }
}
function Assert-SmokeUniqueJson([System.Text.Json.JsonElement]$Element,[int]$Depth=0) {
    if ($Depth -gt 12) { throw 'Installer manifest JSON depth exceeded.' }
    if ($Element.ValueKind -eq [System.Text.Json.JsonValueKind]::Object) {
        $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($property in $Element.EnumerateObject()) {
            if (!$names.Add($property.Name)) { throw 'Duplicate installer manifest JSON field.' }
            Assert-SmokeUniqueJson $property.Value ($Depth+1)
        }
    } elseif ($Element.ValueKind -eq [System.Text.Json.JsonValueKind]::Array) {
        foreach ($item in $Element.EnumerateArray()) { Assert-SmokeUniqueJson $item ($Depth+1) }
    }
}
function Assert-SmokeOrbitReferenceMode($Manifest) {
    $marker=$Manifest.PSObject.Properties['diagnosticOrbitReference']
    $version=[regex]::Escape($Manifest.wyuVersion)
    $reference=$Manifest.installer -cmatch "^WYU-Orbit-Reference-Unqualified-$version-win-x64\.exe$"
    if ($reference) {
        if ($null -eq $marker -or $marker.Value -isnot [bool] -or !$marker.Value) {
            throw 'Invalid Orbit reference installer mode marker.'
        }
        foreach ($name in 'diagnosticR09Instance','diagnosticCookerQualification','diagnosticModularCraftPrototype') {
            if ($Manifest.PSObject.Properties.Name -ccontains $name) { throw 'Conflicting Orbit reference installer mode marker.' }
        }
    } elseif ($null -ne $marker) { throw 'Orbit reference marker requires its own installer identity.' }
}
function Read-SmokeInstallerManifest([string]$Path,[string]$ExpectedSha256) {
    Assert-SmokeLocalPath $Path
    if ($ExpectedSha256 -cnotmatch '^[A-Fa-f0-9]{64}$') { throw 'An approved installer manifest SHA256 is required.' }
    $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if ($stream.Length -le 0 -or $stream.Length -gt 4MB) { throw 'Installer manifest size is outside bounds.' }
        $bytes=[byte[]]::new([int]$stream.Length); $stream.ReadExactly($bytes,0,$bytes.Length)
    } finally { $stream.Dispose() }
    $sha=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
    if ($sha -cne $ExpectedSha256.ToUpperInvariant()) { throw 'Installer manifest SHA256 mismatch.' }
    $text=[Text.UTF8Encoding]::new($false,$true).GetString($bytes)
    $document=[System.Text.Json.JsonDocument]::Parse($text)
    try { Assert-SmokeUniqueJson $document.RootElement } finally { $document.Dispose() }
    $manifest=$text | ConvertFrom-Json -DateKind String
    $requiredStrings=@('wyuCommit','wyuVersion','groundworkCommit','groundworkVersion','groundworkManifestSha256',
        'sdk','runtime','runtimePackageSha256','target','compilerVersion','compilerSha256','installer','installerSha256')
    $allowed=@('schemaVersion','payload')+$requiredStrings+@('diagnosticR09Instance','diagnosticCookerQualification','diagnosticModularCraftPrototype','diagnosticOrbitReference')
    foreach ($property in $manifest.PSObject.Properties) {
        if ($allowed -cnotcontains $property.Name) { throw 'Unexpected installer manifest field.' }
        if ($property.Name.StartsWith('diagnostic',[StringComparison]::Ordinal) -and $property.Value -isnot [bool]) { throw 'Invalid installer mode marker.' }
    }
    foreach ($name in $requiredStrings) {
        if ($manifest.PSObject.Properties.Name -cnotcontains $name -or $manifest.$name -isnot [string] -or
            $manifest.$name.Length -gt 160) { throw 'Missing or invalid installer manifest string.' }
    }
    if ($manifest.schemaVersion -isnot [long] -or $manifest.schemaVersion -ne 1 -or $manifest.target -cne 'win-x64' -or
        $manifest.wyuVersion -cnotmatch '^\d+\.\d+\.\d+$' -or
        $manifest.wyuCommit -cnotmatch '^[a-fA-F0-9]{40}$' -or $manifest.groundworkCommit -cnotmatch '^[a-fA-F0-9]{40}$' -or
        $manifest.groundworkVersion -cnotmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9][A-Za-z0-9.-]*)?$' -or
        $manifest.groundworkManifestSha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or
        $manifest.sdk -cnotmatch '^\d+\.\d+\.\d+$' -or $manifest.compilerVersion -cnotmatch '^\d+\.\d+\.\d+$' -or
        $manifest.compilerSha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or
        $manifest.runtime -cnotmatch '^\d+\.\d+\.\d+$' -or $manifest.runtimePackageSha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or
        $manifest.installerSha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or
        $manifest.payload -isnot [array] -or $manifest.payload.Count -lt 1 -or $manifest.payload.Count -gt 4096) {
        throw 'Invalid win-x64 installer manifest.'
    }
    Assert-SmokeOrbitReferenceMode $manifest
    [pscustomobject]@{Manifest=$manifest;Sha256=$sha;Path=[IO.Path]::GetFullPath($Path);Bytes=$bytes.Length}
}
function Get-SmokeInstallIdentity($Manifest) {
    Assert-SmokeOrbitReferenceMode $Manifest
    $version=[regex]::Escape($Manifest.wyuVersion)
    switch -Regex -CaseSensitive ($Manifest.installer) {
        "^WYU-Orbit-Reference-Unqualified-$version-win-x64\.exe$" { return '{9D0C49F7-4DB9-4FA0-9DBE-3D53B621EB43}' }
        "^WYU-Alpha-$version-win-x64\.exe$" { return '{E7123057-A9B2-46C8-A611-40C1D5504964}' }
        "^WYU-Twilight-Preview-Unqualified-$version-win-x64\.exe$" { return '{0B385596-53E4-42F5-ACAD-279BFA78D5A1}' }
        "^WYU-R09-$version-win-x64\.exe$" {
            $isolated=$Manifest.PSObject.Properties['diagnosticR09Instance']?.Value
            if ($null -ne $isolated -and $isolated -isnot [bool]) { throw 'Invalid isolated R09 marker.' }
            return $(if ($isolated) {'{2E83075D-201F-4CFB-83F6-B2947F834E63}'} else {'{1546F5A8-74AF-4D69-B06A-BEA3E8433DAE}'})
        }
        "^WYU-Cooker-Qualification-$version-win-x64\.exe$" { return '{40CE197E-95D2-4F91-A3C4-8E00669643AF}' }
        "^WYU-Modular-Craft-Unqualified-$version-win-x64\.exe$" { return '{BFB6C278-3FA5-493D-97C4-802DBBF3E24A}' }
        default { throw 'Unsupported installer identity.' }
    }
}
function Read-SmokeInstallRegistration([string]$Identity,[string]$Directory) {
    $key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\'+$Identity+'_is1'
    $registration=Get-ItemProperty -LiteralPath $key -ErrorAction Stop
    Assert-SmokeInstallRegistration $registration $Identity $Directory
}
function Assert-SmokeInstallRegistration($Registration,[string]$Identity,[string]$Directory) {
    $key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\'+$Identity+'_is1'
    $locations=@($registration.PSObject.Properties | Where-Object Name -In 'InstallLocation','Inno Setup: App Path')
    if (!$locations.Count) { throw 'Installation registration omits its actual application path.' }
    foreach ($location in $locations) {
        if (![string]::Equals([IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([string]$location.Value)),
            $Directory,[StringComparison]::OrdinalIgnoreCase)) { throw 'Installation registration points to another directory.' }
    }
    if ($registration.QuietUninstallString -cnotmatch '^"([^"]+)"(?:\s|$)') { throw 'Invalid registered uninstaller.' }
    $uninstaller=$Matches[1]; Assert-SmokeLocalPath $uninstaller
    if (![string]::Equals([IO.Path]::GetDirectoryName($uninstaller),$Directory,[StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($uninstaller) -cnotmatch '^unins[0-9]{3}\.exe$') { throw 'Registered uninstaller is outside the installed payload.' }
    [pscustomobject]@{Key=$key;Identity=$Identity;Uninstaller=$uninstaller;RegistrationObserved=$true;RegistrationMatchesManifest=$true}
}
function Get-SmokeInstalledFileVersion([string]$Path) {
    [Diagnostics.FileVersionInfo]::GetVersionInfo($Path).ProductVersion
}
function Assert-SmokeInstalledPayload([string]$Directory,$Manifest,[switch]$InventoryOnly,
    [DateTimeOffset]$DeadlineUtc=[DateTimeOffset]::MaxValue) {
    # Same complete inventory policy as Measure-WyuR09 Assert-InstalledPayload; no runtime-file exceptions.
    Assert-SmokeLocalPath $Directory
    $expected=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $Manifest.payload) {
        if ((($entry.PSObject.Properties.Name | Sort-Object) -join ',') -cne 'path,sha256' -or
            $entry.path -isnot [string] -or $entry.sha256 -isnot [string] -or $entry.path.Length -gt 1024) { throw 'Invalid installed file record.' }
        $path=[string]$entry.path
        if ($path -cnotmatch '^[^\\/:]+(?:/[^\\/:]+)*$' -or $path -match '(?:^|/)\.{1,2}(?:/|$)' -or
            $path -match '[\x00-\x1f]' -or $path -match '(?:^|/)[^/]*[. ](?:/|$)' -or
            $entry.sha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or !$expected.TryAdd($path,$entry.sha256)) {
            throw 'Invalid or duplicate installed payload entry.'
        }
    }
    foreach ($required in 'WorldsYetUnseen.Client.exe','WorldsYetUnseen.Client.dll','WorldsYetUnseen.Client.deps.json',
        'WorldsYetUnseen.Client.runtimeconfig.json','Groundwork.Rendering.D3D12.dll','hostfxr.dll','hostpolicy.dll','coreclr.dll') {
        if (!$expected.ContainsKey($required)) { throw "Manifest omits required installed file: $required" }
    }
    $pending=[Collections.Generic.Queue[string]]::new(); $pending.Enqueue($Directory); $items=0
    while ($pending.Count) {
        foreach ($item in Get-ChildItem -LiteralPath $pending.Dequeue() -Force) {
            if ([DateTimeOffset]::UtcNow -ge $DeadlineUtc) { throw 'Installed inventory deadline exceeded.' }
            if (++$items -gt 8192) { throw 'Installed directory inventory exceeds bound.' }
            $path=[IO.Path]::GetRelativePath($Directory,$item.FullName).Replace('\','/')
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected installed reparse point: $path" }
            if ($item.PSIsContainer) { $pending.Enqueue($item.FullName); continue }
            if (!$expected.ContainsKey($path)) {
                if ($path -imatch '^unins[0-9]{3}\.(?:exe|dat|msg)$') { continue }
                throw "Unexpected installed file: $path"
            }
            if (!$InventoryOnly -and (Get-FileHash -LiteralPath $item.FullName).Hash -ine $expected[$path]) { throw "Installed payload hash mismatch: $path" }
            [void]$expected.Remove($path)
        }
    }
    if ($expected.Count) { throw "Missing installed files: $($expected.Keys -join ', ')" }
}
function Read-SmokeInstalledConsumer([string]$Executable,[string]$ManifestPath,[string]$ExpectedSha256) {
    Assert-SmokeLocalPath $Executable
    if ([IO.Path]::GetFileName($Executable) -cne 'WorldsYetUnseen.Client.exe') { throw 'Use the actual installed WYU apphost executable.' }
    $executablePath=(Get-Item -LiteralPath $Executable).FullName
    $directory=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetDirectoryName($executablePath))
    $approved=Read-SmokeInstallerManifest $ManifestPath $ExpectedSha256
    Assert-SmokeInstalledPayload $directory $approved.Manifest
    $registration=Read-SmokeInstallRegistration (Get-SmokeInstallIdentity $approved.Manifest) $directory
    $client=Join-Path $directory 'WorldsYetUnseen.Client.dll'
    $renderer=Join-Path $directory 'Groundwork.Rendering.D3D12.dll'
    $clientVersion=Get-SmokeInstalledFileVersion $client; $rendererVersion=Get-SmokeInstalledFileVersion $renderer
    if ($clientVersion -cne ($approved.Manifest.wyuVersion+'+'+$approved.Manifest.wyuCommit) -or
        $rendererVersion -cne (($approved.Manifest.groundworkVersion -replace '-.*','')+'+'+$approved.Manifest.groundworkCommit)) { throw 'Installed DLL source identities disagree with the approved manifest.' }
    [pscustomobject]@{Kind='REGISTERED_INSTALLED_APPHOST';Executable=$executablePath;Directory=$directory;ClientAssembly=$client;
        ManifestPath=$approved.Path;ManifestSha256=$approved.Sha256;ManifestBytes=$approved.Bytes;ManifestPayload=$approved.Manifest.payload;
        WyuCommit=$approved.Manifest.wyuCommit;WyuVersion=$approved.Manifest.wyuVersion;
        GroundworkCommit=$approved.Manifest.groundworkCommit;GroundworkVersion=$approved.Manifest.groundworkVersion;
        GroundworkManifestSha256=$approved.Manifest.groundworkManifestSha256;
        ExpectedBundledRuntime=$approved.Manifest.runtime;RuntimePackageSha256=$approved.Manifest.runtimePackageSha256;
        ClientInformationalVersion=$clientVersion;RendererInformationalVersion=$rendererVersion;Registration=$registration;
        Observation='Matching per-user registration and authenticated payload; not installer lifecycle or loaded-module proof';InstalledLifecycleQualified=$false;Qualification='BLOCKED'}
}
function Read-SmokeInstalledCaptureMetadata([string]$Path,$Consumer) {
    Assert-SmokeLocalPath $Path
    $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if ($stream.Length -le 0 -or $stream.Length -gt 4MB) { throw 'Capture manifest size is outside bounds.' }
        $bytes=[byte[]]::new([int]$stream.Length);$stream.ReadExactly($bytes,0,$bytes.Length)
    } finally { $stream.Dispose() }
    $text=[Text.UTF8Encoding]::new($false,$true).GetString($bytes)
    $document=[System.Text.Json.JsonDocument]::Parse($text)
    try { Assert-SmokeUniqueJson $document.RootElement } finally { $document.Dispose() }
    $captureManifest=$text | ConvertFrom-Json -DateKind String
    foreach ($name in 'client','renderer','runtime','runtimeVersion','processArchitecture') {
        if ($captureManifest.$name -isnot [string]) { throw 'Invalid actual capture identity type.' }
    }
    if ($captureManifest.schema -cne 'wyu.native-orbit-inventory.v1') { throw 'Invalid actual capture manifest schema.' }
    if ($CaptureManifest.client -cne $Consumer.ClientInformationalVersion -or
        $CaptureManifest.renderer -cne $Consumer.RendererInformationalVersion -or
        $CaptureManifest.runtimeVersion -cne $Consumer.ExpectedBundledRuntime -or
        $CaptureManifest.processArchitecture -cne 'X64') {
        throw 'Actual capture source/runtime identity disagrees with the approved installed consumer.'
    }
    [pscustomobject]@{CaptureManifestSha256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes));CaptureManifestBytes=$bytes.Length;RuntimeVersion=$CaptureManifest.runtimeVersion;Runtime=$CaptureManifest.runtime;
        ProcessArchitecture=$CaptureManifest.processArchitecture;Client=$CaptureManifest.client;Renderer=$CaptureManifest.renderer;
        Observation='Native capture RuntimeInformation/Environment.Version; loaded module paths were not observed';Qualification='BLOCKED'}
}