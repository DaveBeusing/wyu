[CmdletBinding(DefaultParameterSetName='Source')]
param(
    [Parameter(Mandatory,ParameterSetName='Source')][string]$Assembly,
    [Parameter(Mandatory,ParameterSetName='Installed')][string]$InstalledExecutable,
    [Parameter(Mandatory,ParameterSetName='Installed')][string]$InstallerManifest,
    [Parameter(Mandatory,ParameterSetName='Installed')][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedInstallerManifestSha256,
    [Parameter(Mandatory)][string]$VerifierAssembly,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('hardware','warp')][string]$Adapter = 'hardware',
    [ValidateSet('vertex','pbr')][string]$Material = 'vertex',
    [ValidateSet('42','20261111')][string]$Seed = '42',
    [switch]$RootSelectC,
    [switch]$ReferenceExtent,
    [switch]$RouteTrace,
    [Parameter(ParameterSetName='Source')][switch]$RawGpuTiming,
    [switch]$FullFrameTiming,
    [switch]$ReferenceOrbitSamples,
    [ValidateSet('surface','ascent','orbit','return','landing')][string]$ReferencePhase,
    [ValidateSet('A-B','A-C')][string]$ReferencePair,
    [switch]$ReverseReferencePair,
    [switch]$EditedPadRoute,
    # Opt-in normal-cone rejection in the Horizon arm (Groundwork #212); the other arms are unchanged.
    [switch]$NormalCone,
    [string]$DeadlineUtc
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
function Get-SmokeFullFrameFlags([bool]$Full,[bool]$Raw,[bool]$Reference,[bool]$SelectedC,[bool]$Extent,[bool]$Edited,[string]$Pair='',[string]$Phase='') {
    if ($Full -and $Raw) { throw 'Asynchronous full-frame and serialized legacy timing are separate cohorts.' }
    if ($Phase -and ($Reference -or $Phase -cnotin @('surface','ascent','orbit','return','landing'))) {
        throw 'Select exactly one reference phase, or the legacy ReferenceOrbitSamples option.'
    }
    $referenceRequested=$Reference -or [bool]$Phase
    if ($Pair -and ($Pair -cnotin @('A-B','A-C') -or !$referenceRequested -or $SelectedC)) {
        throw 'ReferencePair requires reference Orbit samples and excludes C-only selection.'
    }
    if ($referenceRequested -and (!$Full -or (!$SelectedC -and !$Pair) -or !$Extent -or $Edited)) {
        throw 'Reference Orbit samples require full-frame timing, explicit C-only or reference-pair selection and reference extent, without edited-pad mode.'
    }
    $flags=@{}
    if ($Full) { $flags.WYU_ORBIT_FULL_FRAME_TIMING='1' }
    if ($referenceRequested) {
        $flags.WYU_ORBIT_FULL_FRAME_REFERENCE=if($Reference){'orbit'}else{$Phase}
        $flags.WYU_SKY_MOVING_CAMERA='1'
        $flags.WYU_SKY_DYNAMIC_INPUTS='1'
    }
    return $flags
}
function Get-SmokeChildrenPerArm([bool]$Full,[bool]$Volume=$false) {
    if ($Volume -and !$Full) { throw 'A volume verifier requires full-frame capture.' }
    if ($Full) { return 3 + [int]$Volume }; return 2
}
function Assert-SmokeFullFrameReport($Report,[bool]$Reference,[string]$Phase='orbit') {
    if ($Report.ObservationIntegrity -cne 'VALIDATED' -or $Report.Qualification -cne 'BLOCKED' -or
        $Report.PhysicalDisplay -cne 'UNAVAILABLE' -or $Report.Scheduling -cne 'asynchronous-fence-retirement') {
        throw 'Full-frame raw observation integrity or qualification declaration failed.'
    }
    if ($Reference) {
        $orbit=@($Report.Phases | Where-Object Phase -CEQ $Phase)
        $samples=@($Report.Samples | Where-Object { $_.Phase -ceq $Phase -and $_.Kind -ceq 'measured' })
        if ($orbit.Count -ne 1 -or $orbit[0].Coverage -cne 'COMPLETE' -or $orbit[0].Warmup -ne 256 -or
            $orbit[0].Measured -ne 2000 -or $orbit[0].Retirement -ne 1 -or $samples.Count -ne 2000 -or
            @($samples | Where-Object ReadbackRecorded -NE $false).Count) {
            throw 'Orbit reference requires all 256/2000/1 rows and no diagnostic readback; partial-population timing receives no credit.'
        }
    }
}
function Assert-SmokeVolumeFrameReport($Report,[string]$Phase) {
    if ($Phase -cnotin @('surface','ascent','landing') -or $Report.ObservationIntegrity -cne 'VALIDATED' -or
        $Report.CaptureCoverage -cne 'COMPLETE' -or $Report.Qualification -cne 'UNQUALIFIED' -or
        $Report.PhysicalDisplay -cne 'UNAVAILABLE' -or $Report.ObservationScope -cne 'volume-camera-host-gpu-present' -or
        $Report.LostOrFailedReceipts -ne 0) { throw 'Volume reference raw observation integrity or scope failed.' }
    $phases=@($Report.Phases | Where-Object Phase -CEQ $Phase)
    $samples=@($Report.Samples | Where-Object { $_.Phase -ceq $Phase -and $_.Kind -ceq 'measured' })
    if ($phases.Count -ne 1 -or $phases[0].Coverage -cne 'COMPLETE' -or $phases[0].Warmup -ne 256 -or
        $phases[0].Measured -ne 2000 -or $phases[0].Retirement -ne 1 -or $samples.Count -ne 2000) {
        throw 'Volume reference requires the complete 256/2000/1 population; partial phases receive no credit.'
    }
}
function Invoke-SmokeFullFrameVerifier([string]$Verifier,[string]$Capture,[string]$Prefix) {
    Invoke-BoundedChild @($Verifier,'--full-frame-timing',$Capture) @{} $Prefix
}
function Get-SmokeArms([bool]$SelectC,[string]$Pair='',[bool]$Reverse=$false) {
    if ($Reverse -and !$Pair) { throw 'ReverseReferencePair requires an explicit reference pair.' }
    if ($Pair) {
        if ($SelectC -or $Pair -cnotin @('A-B','A-C')) { throw 'Invalid reference-pair arm selection.' }
        $candidate=if($Pair -ceq 'A-B') { @{Mode='grouped-unculled';Context='GroupedUnculled';Groups=97} }
            else { @{Mode='horizon';Context='Horizon';Groups=97} }
        $baseline=@{Mode='baseline';Context='Baseline';Groups=2}
        if ($Reverse) { return @($candidate,$baseline) }
        return @($baseline,$candidate)
    }
    if ($SelectC) { return @{Mode='horizon';Context='Horizon';Groups=97} }
    return @(@{Mode='baseline';Context='Baseline';Groups=2},@{Mode='grouped-unculled';Context='GroupedUnculled';Groups=97},
        @{Mode='baseline';Context='Baseline';Groups=2},@{Mode='horizon';Context='Horizon';Groups=97})
}
function Read-SmokeDeadline([string]$Value,[DateTimeOffset]$Now) {
    if ([string]::IsNullOrEmpty($Value)) { return $Now.AddMinutes(31) }
    if ($Value -cnotmatch '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?Z$') {
        throw 'DeadlineUtc must be an absolute ISO UTC timestamp ending in Z.'
    }
    return [DateTimeOffset]::Parse($Value,[Globalization.CultureInfo]::InvariantCulture)
}
function Assert-SmokeBudget([DateTimeOffset]$Deadline,[DateTimeOffset]$Now,[int]$Children=1) {
    # Each child retains the original full 210s allowance, plus 15s owned teardown reserve.
    if ($Children -lt 1 -or ($Deadline-$Now).TotalMilliseconds -lt (225000L*$Children)) {
        throw 'Insufficient UTC deadline budget for full child allowance and owned cleanup reserve.'
    }
}
function Read-SmokeToolSource([string]$Path) {
    $item=Get-Item -LiteralPath $Path
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid capture helper source.' }
    $stream=[IO.File]::Open($item.FullName,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if ($stream.Length -le 0 -or $stream.Length -gt 1MB) { throw 'Capture helper source size is outside bounds.' }
        $bytes=[byte[]]::new([int]$stream.Length);$stream.ReadExactly($bytes,0,$bytes.Length)
    } finally { $stream.Dispose() }
    [pscustomobject]@{Path=$item.FullName;Bytes=$bytes.Length;
        SHA256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes));Text=[Text.UTF8Encoding]::new($false,$true).GetString($bytes)}
}
function Read-SmokeChildReceipt([string]$Path) {
    try {
        $item=Get-Item -LiteralPath $Path -ErrorAction Stop
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid receipt path.' }
        $stream=[IO.File]::Open($item.FullName,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
        try {
            if ($stream.Length -le 0 -or $stream.Length -gt 1024) { throw 'Receipt size outside bounds.' }
            $bytes=[byte[]]::new([int]$stream.Length);$stream.ReadExactly($bytes,0,$bytes.Length)
        } finally { $stream.Dispose() }
        $text=[Text.UTF8Encoding]::new($false,$true).GetString($bytes)
        $document=[System.Text.Json.JsonDocument]::Parse($text)
        try {
            if ($document.RootElement.ValueKind -ne [System.Text.Json.JsonValueKind]::Object) { throw 'Receipt object required.' }
            $properties=@($document.RootElement.EnumerateObject())
            $childProcessId=0
            if ($properties.Count -ne 1 -or $properties[0].Name -cne 'ProcessId' -or
                $properties[0].Value.ValueKind -ne [System.Text.Json.JsonValueKind]::Number -or
                !$properties[0].Value.TryGetInt32([ref]$childProcessId) -or $childProcessId -le 0) {
                throw 'Exactly one positive int32 ProcessId is required.'
            }
            return $childProcessId
        } finally { $document.Dispose() }
    } catch { throw ('Invalid owned child PID receipt: '+$_.Exception.Message) }
}
function Get-SmokeClientInvocation([string]$ClientAssembly,[string]$DotnetHost,[string]$InstalledExe,
    [string]$World,[string]$AdapterName,[ValidateSet('42','20261111')][string]$SeedValue='42') {
    $arguments=@('--volume-flight-smoke','flight',$World,$AdapterName,$SeedValue)
    if (![string]::IsNullOrEmpty($InstalledExe)) {
        return [pscustomobject]@{Executable=$InstalledExe;Arguments=$arguments;WorkingDirectory=[IO.Path]::GetDirectoryName($InstalledExe)}
    }
    [pscustomobject]@{Executable=$DotnetHost;Arguments=@($ClientAssembly)+$arguments;WorkingDirectory=[Environment]::CurrentDirectory}
}
function Get-SmokePackageGSmoke([bool]$Edited) {
    if ($Edited) { return '0' }
    return '1'
}
function Assert-SmokeEditedPadMode([bool]$Installed,[bool]$SelectC,[bool]$Extent,[string]$MaterialName,$Consumer,[string]$SeedValue='42') {
    if ($SeedValue -cne '42') { throw 'EditedPadRoute remains restricted to its original seed 42 cohort.' }
    if (!$Installed -or !$SelectC -or !$Extent -or $MaterialName -cne 'vertex' -or $null -eq $Consumer) {
        throw 'EditedPadRoute requires installed C-only vertex capture at the reference extent.'
    }
    # This route is qualified only for the already authenticated frozen diagnostic
    # consumer, not for current master or a newly self-declared manifest.
    $required=@{
        Kind='REGISTERED_INSTALLED_APPHOST';WyuCommit='c6dbd132d7c2badf91ca7ea9a53da4e12e0005a6'
        GroundworkCommit='4580b3dc700a95f2574326a352e9c7f3cd17a8b3'
        GroundworkVersion='0.1.0-dev.48168695620.1';ExpectedBundledRuntime='10.0.14'
        GroundworkManifestSha256='BA924F836A17289BFD4C582035D75562070825459259C3B225A17052DF310348'
        ManifestSha256='63CDFD9E57368831677F027A54C8441974DB7276A8C490AE969C82554BD3C6D9'
    }
    foreach ($name in $required.Keys) {
        if ($null -eq $Consumer.PSObject.Properties[$name] -or $Consumer.$name -isnot [string] -or
            $Consumer.$name -cne $required[$name]) { throw "EditedPadRoute frozen consumer mismatch: $name" }
    }
}
function Read-SmokeEditedFile([string]$Path,[long]$Maximum=4MB) {
    Assert-SmokeLocalPath $Path
    $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        if ($stream.Length -le 0 -or $stream.Length -gt $Maximum) { throw 'Edited evidence file bound exceeded.' }
        $bytes=[byte[]]::new([int]$stream.Length);$stream.ReadExactly($bytes,0,$bytes.Length)
    } finally { $stream.Dispose() }
    [pscustomobject]@{Bytes=$bytes.Length;SHA256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes));
        Text=[Text.UTF8Encoding]::new($false,$true).GetString($bytes)}
}
function Convert-SmokeEditedJson([string]$Text) {
    $document=[System.Text.Json.JsonDocument]::Parse($Text)
    try {
        Assert-SmokeUniqueJson $document.RootElement
        [pscustomobject]@{Element=$document.RootElement.Clone();Value=($Text | ConvertFrom-Json -DateKind String)}
    } finally { $document.Dispose() }
}
function Read-SmokeEditedPadEvidence([string]$Path) {
    $file=Read-SmokeEditedFile $Path 8MB
    $lines=[regex]::Split($file.Text,'\r?\n')
    if ($lines.Count -gt 65536) { throw 'Edited route line count exceeds bound.' }
    $number='[-+]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[Ee][-+]?[0-9]+)?'
    $patterns=@{
        Pad="^WP11 FLIGHT PAD before=(?<before>$number) edited=(?<edited>$number) revision=(?<revision>[0-9]+)$"
        Launch="^WP11 FLIGHT launch tick=0 revision=(?<revision>[0-9]+) overlay=(?<overlay>[a-f0-9]{64}) p=(?<x>$number),(?<y>$number),(?<z>$number) v=(?<vx>$number),(?<vy>$number),(?<vz>$number) drift=(?<drift>$number)$"
        Landed="^WP11 LANDED generation=2 tick=(?<tick>[0-9]+) revision=(?<revision>[0-9]+) overlay=(?<overlay>[a-f0-9]{64}) craft=(?<x>$number),(?<y>$number),(?<z>$number) player=(?<px>$number),(?<py>$number),(?<pz>$number)$"
        Shutdown='^PASS: WYU WP11 exploration, rebase and native shutdown\.$'
    }
    $prefixes=@{Pad='WP11 FLIGHT PAD';Launch='WP11 FLIGHT launch';Landed='WP11 LANDED';Shutdown='PASS: WYU WP11 exploration, rebase and native shutdown'}
    $found=@{}
    for ($index=0;$index -lt $lines.Count;$index++) {
        foreach ($kind in $patterns.Keys) {
            if (!$lines[$index].StartsWith($prefixes[$kind],[StringComparison]::Ordinal)) { continue }
            $match=[regex]::Match($lines[$index],$patterns[$kind],[Text.RegularExpressions.RegexOptions]::CultureInvariant)
            if (!$match.Success -or $found.ContainsKey($kind)) { throw "Missing, malformed or duplicate edited route marker: $kind" }
            foreach ($name in @('before','edited','x','y','z','vx','vy','vz','drift','px','py','pz')) {
                if (!$match.Groups[$name].Success) { continue }
                $value=[double]::Parse($match.Groups[$name].Value,[Globalization.CultureInfo]::InvariantCulture)
                if (![double]::IsFinite($value)) { throw 'Non-finite edited route numeric value.' }
            }
            $found[$kind]=[pscustomobject]@{Index=$index;Match=$match}
        }
    }
    if ($found.Count -ne 4 -or !($found.Pad.Index -lt $found.Launch.Index -and
        $found.Launch.Index -lt $found.Landed.Index -and $found.Landed.Index -lt $found.Shutdown.Index)) {
        throw 'Edited route requires one ordered PAD/launch/landed/shutdown chain.'
    }
    $before=[double]::Parse($found.Pad.Match.Groups['before'].Value,[Globalization.CultureInfo]::InvariantCulture)
    $edited=[double]::Parse($found.Pad.Match.Groups['edited'].Value,[Globalization.CultureInfo]::InvariantCulture)
    $revision=[ulong]::Parse($found.Pad.Match.Groups['revision'].Value,[Globalization.CultureInfo]::InvariantCulture)
    $launchRevision=[ulong]::Parse($found.Launch.Match.Groups['revision'].Value,[Globalization.CultureInfo]::InvariantCulture)
    $landedRevision=[ulong]::Parse($found.Landed.Match.Groups['revision'].Value,[Globalization.CultureInfo]::InvariantCulture)
    $landedTick=[ulong]::Parse($found.Landed.Match.Groups['tick'].Value,[Globalization.CultureInfo]::InvariantCulture)
    $overlay=$found.Launch.Match.Groups['overlay'].Value
    if ($before -lt 0 -or ![double]::IsFinite($edited-$before) -or $edited-$before -lt 0.5 -or
        $revision -lt 2 -or $launchRevision -ne $revision -or $landedRevision -ne $revision -or $landedTick -eq 0 -or
        $found.Landed.Match.Groups['overlay'].Value -cne $overlay -or
        $overlay -ceq 'af5570f5a1810b7af78caf4bc70a660f0df51e42baf91d4de5b2328de0e83dfc') {
        throw 'Edited displacement/revision/overlay chain is not a real retained Add-pad observation.'
    }
    [pscustomobject]@{Schema='wyu.edited-pad-observation.v1';Qualification='BLOCKED';StdoutSha256=$file.SHA256;
        BeforeRadiusMeters=$before;EditedRadiusMeters=$edited;DisplacementMeters=($edited-$before);
        TerrainRevision=$revision;CanonicalOverlaySha256=$overlay;LandedGeneration=2;LandedTick=$landedTick;
        PadLine=$found.Pad.Index;LaunchLine=$found.Launch.Index;LandedLine=$found.Landed.Index;ShutdownLine=$found.Shutdown.Index}
}
function Assert-SmokeEditedCapture($Report,[string]$Capture,$Evidence,[int]$ExpectedProcessId) {
    if ($ExpectedProcessId -le 0) { throw 'Edited capture requires its actual positive owned child PID.' }
    foreach ($field in @('NativeFrames','OracleKnownFrames','OracleUnknownFrames','OracleMismatchCount','ObservedOracleMismatches',
        'UniquePresentCandidates','VerifiedPresentCalls','SuccessfulPresentCalls','AmbiguousPresentFrames','MissingPresentFrames')) {
        if ($null -eq $Report.PSObject.Properties[$field] -or ($Report.$field -isnot [long] -and $Report.$field -isnot [int])) {
            throw "Edited capture is missing strict verifier field: $field"
        }
    }
    if ($Report.Integrity -isnot [string] -or $Report.Qualification -isnot [string] -or $Report.RuntimeImplementation226 -isnot [string] -or
        $Report.Integrity -cne 'VERIFIED' -or $Report.Qualification -cne 'BLOCKED' -or $Report.RuntimeImplementation226 -cne 'NO-GO' -or
        $Report.NativeFrames -le 0 -or $Report.OracleKnownFrames -ne $Report.NativeFrames -or $Report.OracleUnknownFrames -ne 0 -or
        $Report.OracleMismatchCount -ne 0 -or $Report.ObservedOracleMismatches -ne 0 -or $Report.AmbiguousPresentFrames -ne 0 -or
        $Report.MissingPresentFrames -ne 0 -or $Report.UniquePresentCandidates -ne $Report.NativeFrames -or
        $Report.VerifiedPresentCalls -ne $Report.NativeFrames -or $Report.SuccessfulPresentCalls -ne $Report.NativeFrames) {
        throw 'Edited route requires all native frames Known and uniquely joined to successful Present, with zero mismatches.'
    }
    $inventory=(Convert-SmokeEditedJson (Read-SmokeEditedFile (Join-Path $Capture 'manifest.json')).Text).Value
    $contextFile=Read-SmokeEditedFile (Join-Path $Capture 'contexts.json')
    $contextJson=Convert-SmokeEditedJson $contextFile.Text
    if ($inventory.schema -isnot [string] -or $inventory.schema -cne 'wyu.native-orbit-inventory.v1' -or $inventory.pages -isnot [array] -or
        $inventory.pages.Count -lt 1 -or $inventory.pages.Count -gt 64 -or
        $contextJson.Value.schema -isnot [string] -or $contextJson.Value.schema -cne 'wyu.orbit-proof-contexts.v1') { throw 'Edited capture inventory/context schema or count is invalid.' }
    $contexts=$contextJson.Element.GetProperty('contexts')
    if ($contexts.ValueKind -ne [System.Text.Json.JsonValueKind]::Array -or $contexts.GetArrayLength() -lt 1 -or $contexts.GetArrayLength() -gt 64) {
        throw 'Edited context count is invalid.'
    }
    $byHash=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $world=$null;$sourceEpoch=$null;$destinationEpoch=$null
    foreach ($entry in $contexts.EnumerateArray()) {
        $hash=$entry.GetProperty('sha256').GetString();$sidecar=$entry.GetProperty('sidecar')
        $actual=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($sidecar.GetRawText())))
        if ($hash -cnotmatch '^[A-F0-9]{64}$' -or $hash -cne $actual -or $byHash.ContainsKey($hash)) { throw 'Edited context hash is missing, duplicate or invalid.' }
        $value=($sidecar.GetRawText() | ConvertFrom-Json -DateKind String)
        $source=$sidecar.GetProperty('source').GetRawText()
        if ($value.schema -isnot [string] -or $value.mode -isnot [string] -or $value.profile -isnot [string] -or
            $value.schema -cne 'wyu.orbit-proof-context.v1' -or $value.mode -cne 'Horizon' -or $value.profile -cne 'OpaqueVertexTerrain' -or
            $value.authoritativeAtSubmit -isnot [bool] -or !$value.authoritativeAtSubmit -or
            $source -cne $sidecar.GetProperty('currentAtSubmit').GetRawText() -or
            $source -cne $sidecar.GetProperty('core').GetProperty('Terrain').GetRawText() -or
            $sidecar.GetProperty('descriptor').GetRawText() -cne $sidecar.GetProperty('core').GetProperty('Descriptor').GetRawText() -or
            ($value.source.TerrainRevision -isnot [long] -and $value.source.TerrainRevision -isnot [int]) -or
            $value.source.TerrainRevision -ne $Evidence.TerrainRevision -or $value.core.OverlaySha256 -isnot [string] -or
            $value.core.OverlaySha256 -cne $Evidence.CanonicalOverlaySha256 -or
            ($value.descriptor.Seed -isnot [long] -and $value.descriptor.Seed -isnot [int]) -or $value.descriptor.Seed -ne 42 -or
            $value.descriptor.WorldId -isnot [string] -or
            ($value.source.View.RendererEpoch -isnot [long] -and $value.source.View.RendererEpoch -isnot [int]) -or $value.source.View.RendererEpoch -le 0 -or
            ($value.destinationEpoch -isnot [long] -and $value.destinationEpoch -isnot [int]) -or $value.destinationEpoch -le 0) {
            throw 'Edited context is not the same current revision/overlay/source/core authority.'
        }
        $worldId=[guid]::Parse($value.descriptor.WorldId)
        if ($worldId -eq [guid]::Empty -or ($null -ne $world -and ($world -cne $value.descriptor.WorldId -or
            $sourceEpoch -ne $value.source.View.RendererEpoch -or $destinationEpoch -ne $value.destinationEpoch))) {
            throw 'Edited contexts contain unrelated worlds or renderer epochs.'
        }
        $world=$value.descriptor.WorldId;$sourceEpoch=$value.source.View.RendererEpoch;$destinationEpoch=$value.destinationEpoch
        $byHash.Add($hash,$value)
    }
    $used=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $nativeKeys=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $observed=0;$pageIndex=0
    foreach ($page in $inventory.pages) {
        if ($page.name -isnot [string] -or $page.name -cne ('native-orbit-{0:D4}.jsonl' -f $pageIndex) -or
            ($page.bytes -isnot [int] -and $page.bytes -isnot [long]) -or $page.bytes -le 0 -or $page.bytes -gt 4MB -or
            $page.sha256 -isnot [string] -or $page.sha256 -cnotmatch '^[A-F0-9]{64}$' -or
            ($page.rows -isnot [int] -and $page.rows -isnot [long]) -or $page.rows -le 0) { throw 'Edited page identity/bound is invalid.' }
        $file=Read-SmokeEditedFile (Join-Path $Capture $page.name)
        if ($file.Bytes -ne $page.bytes -or $file.SHA256 -cne $page.sha256) { throw 'Edited page hash/length changed.' }
        $lineCount=0
        foreach ($line in [regex]::Split($file.Text,'\r?\n')) {
            if ($line.Length -eq 0) { continue }
            if ($line.Length -gt 64KB) { throw 'Edited capture row exceeds bound.' }
            $lineCount++
            $row=(Convert-SmokeEditedJson $line).Value
            if ($row.schema -ceq 'groundwork.native-present.v1') { continue }
            if ($row.schema -cne 'wyu.native-orbit-frame.v1') { throw 'Unexpected edited capture row schema.' }
            foreach ($field in 'ProcessId','GroupCount','Width','Height','OwnerLifetime','SwapChainLifetime','Sequence','QueueFence') {
                if (($row.native.$field -isnot [int] -and $row.native.$field -isnot [long]) -or $row.native.$field -le 0) {
                    throw 'Edited native identity/extent/group fields require positive integers.'
                }
            }
            if ($row.contextSha256 -isnot [string] -or !$byHash.ContainsKey($row.contextSha256) -or
                $row.native.ProcessId -ne $ExpectedProcessId -or ($row.native.ProcessId -isnot [int] -and $row.native.ProcessId -isnot [long]) -or
                $row.native.GroupCount -ne 97 -or $row.native.Width -ne 1920 -or $row.native.Height -ne 1080 -or
                $row.native.HorizonAdmitted -isnot [bool] -or !$row.native.HorizonAdmitted -or
                $row.publicFrameMatches -isnot [bool] -or !$row.publicFrameMatches -or
                $row.positionsMatch -isnot [bool] -or !$row.positionsMatch -or
                $row.oracle.Known -isnot [bool] -or !$row.oracle.Known -or
                ($row.oracle.Mismatches -isnot [int] -and $row.oracle.Mismatches -isnot [long]) -or $row.oracle.Mismatches -ne 0) {
                throw 'Edited native row is not an actual Known admitted C frame from this installed child/context.'
            }
            $key='{0}/{1}/{2}' -f $row.native.OwnerLifetime,$row.native.Sequence,$row.native.QueueFence
            if (!$nativeKeys.Add($key)) { throw 'Duplicate edited native frame identity.' }
            [void]$used.Add($row.contextSha256);$observed++
        }
        if ($lineCount -ne $page.rows) { throw 'Edited page row count changed.' }
        $pageIndex++
    }
    if ($observed -ne $Report.NativeFrames -or $used.Count -ne $byHash.Count) { throw 'Edited capture has missing frames or unrelated/unused contexts.' }
    [pscustomobject]@{Qualification='BLOCKED';Observation=$Evidence;NativeFrames=$observed;WorldId=$world;
        SourceRendererEpoch=$sourceEpoch;DestinationRendererEpoch=$destinationEpoch;ContextCount=$used.Count;
        ContextsSha256=$contextFile.SHA256;AllNativeFramesCurrentEditedRevision=$true;
        DestinationEpochScope='Hash-bound sidecar destination epoch; not inferred from source epoch or native OwnerLifetime';
        GeometryScope='Base far proxy plus marker, not exact edited-world meshing'}
}
$fullFrameFlags=Get-SmokeFullFrameFlags $FullFrameTiming.IsPresent $RawGpuTiming.IsPresent $ReferenceOrbitSamples.IsPresent $RootSelectC.IsPresent $ReferenceExtent.IsPresent $EditedPadRoute.IsPresent $ReferencePair $ReferencePhase
$referenceSamplePhase=$fullFrameFlags['WYU_ORBIT_FULL_FRAME_REFERENCE']
$volumeReference=$referenceSamplePhase -cin @('surface','ascent','landing')
$arms=@(Get-SmokeArms $RootSelectC.IsPresent $ReferencePair $ReverseReferencePair.IsPresent)
$absoluteDeadline=Read-SmokeDeadline $DeadlineUtc ([DateTimeOffset]::UtcNow)
Assert-SmokeBudget $absoluteDeadline ([DateTimeOffset]::UtcNow) ($arms.Count * (Get-SmokeChildrenPerArm $FullFrameTiming.IsPresent $volumeReference))
$isInstalled=$PSCmdlet.ParameterSetName -ceq 'Installed'
$installedConsumer=$null
$installedHelper=Join-Path $PSScriptRoot 'Read-NativeOrbitInstalledProvenance.ps1'
$installedLeaseSource=Join-Path $PSScriptRoot 'NativeOrbitPayloadLease.cs'
$frozenInstalledHelper=$null;$frozenInstalledLeaseSource=$null
if ($isInstalled) {
    $frozenInstalledHelper=Read-SmokeToolSource $installedHelper
    $frozenInstalledLeaseSource=Read-SmokeToolSource $installedLeaseSource
    . ([scriptblock]::Create($frozenInstalledHelper.Text))
    if ('NativeOrbitPayloadLease' -as [type]) { throw 'Use a fresh PowerShell process for an installed capture.' }
    Add-Type -TypeDefinition $frozenInstalledLeaseSource.Text
    $installedConsumer=Read-SmokeInstalledConsumer $InstalledExecutable $InstallerManifest $ExpectedInstallerManifestSha256
    $client=$installedConsumer.ClientAssembly
} else { $client=(Resolve-Path -LiteralPath $Assembly).Path }
if ($EditedPadRoute) { Assert-SmokeEditedPadMode $isInstalled $RootSelectC.IsPresent $ReferenceExtent.IsPresent $Material $installedConsumer $Seed }
$verifier = (Resolve-Path -LiteralPath $VerifierAssembly).Path
$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$workerHost=Join-Path $PSHOME 'pwsh.exe'
$jobSource=Join-Path $PSScriptRoot 'ReferenceSkyTraceJob.cs'
if (-not (Test-Path -LiteralPath $workerHost -PathType Leaf) -or
    -not (Test-Path -LiteralPath $jobSource -PathType Leaf)) { throw 'Windows PowerShell worker or owned-job helper is missing.' }
if ([IO.Path]::GetExtension($client) -cne '.dll' -or [IO.Path]::GetExtension($verifier) -cne '.dll') {
    throw 'Client and verifier must be exact built DLL entry points.'
}
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or $OutputDirectory.StartsWith('\\') -or
    (Test-Path -LiteralPath $OutputDirectory)) { throw 'Use a fresh absolute local evidence directory.' }
if ($isInstalled -and [IO.Path]::GetFullPath($OutputDirectory).StartsWith(
    $installedConsumer.Directory+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Store capture evidence outside the installed directory.'
}
$root = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
for ($ancestor = Get-Item -LiteralPath $root; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output is unsupported.' }
}
# Freeze both executable closures, including native dependencies and runtime configuration.
$hashes = @(foreach ($role in @(@{Name='client';Path=$client},@{Name='verifier';Path=$verifier})) {
    foreach ($file in Get-ChildItem -LiteralPath (Split-Path -Parent $role.Path) -File -Recurse) {
        if ($file.Extension -in '.dll','.exe','.json') {
            if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse payload is unsupported.' }
            [pscustomobject]@{Role=$role.Name;Path=$file.FullName;Bytes=$file.Length;SHA256=(Get-FileHash -LiteralPath $file.FullName).Hash}
        }
    }
})
$hashes += [pscustomobject]@{Role='host';Path=$dotnet;Bytes=(Get-Item -LiteralPath $dotnet).Length;SHA256=(Get-FileHash -LiteralPath $dotnet).Hash}
$tools=@($workerHost,$jobSource)
if ($isInstalled) {
    foreach ($source in @($frozenInstalledHelper,$frozenInstalledLeaseSource)) {
        $hashes += [pscustomobject]@{Role='installed-helper';Path=$source.Path;Bytes=$source.Bytes;SHA256=$source.SHA256}
    }
    $hashes += [pscustomobject]@{Role='installer-manifest';Path=$installedConsumer.ManifestPath;
        Bytes=$installedConsumer.ManifestBytes;SHA256=$installedConsumer.ManifestSha256}
}
foreach ($tool in $tools) {
    if ((Get-Item -LiteralPath $tool).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse worker tool is unsupported.' }
    $hashes += [pscustomobject]@{Role='custody';Path=$tool;Bytes=(Get-Item -LiteralPath $tool).Length;SHA256=(Get-FileHash -LiteralPath $tool).Hash}
}
function Assert-Payload {
    if ($isInstalled) { [void](Read-SmokeInstalledConsumer $InstalledExecutable $InstallerManifest $ExpectedInstallerManifestSha256) }
    foreach ($role in @(@{Name='client';Path=$client},@{Name='verifier';Path=$verifier})) {
        $current=@(Get-ChildItem -LiteralPath (Split-Path -Parent $role.Path) -File -Recurse |
            Where-Object { $_.Extension -in '.dll','.exe','.json' } | ForEach-Object FullName | Sort-Object)
        $frozen=@($hashes | Where-Object Role -CEQ $role.Name | ForEach-Object Path | Sort-Object)
        if (($current -join [char]0) -cne ($frozen -join [char]0)) { throw 'Frozen dependency inventory changed.' }
    }
    foreach ($hash in $hashes) {
        if ((Get-Item -LiteralPath $hash.Path).Length -ne $hash.Bytes -or
            (Get-FileHash -LiteralPath $hash.Path).Hash -cne $hash.SHA256) {
            throw "Frozen $($hash.Role) dependency changed: $($hash.Path)"
        }
    }
}
# A bounded wrapper is shared by the client and the offline verifier. Environment changes
# apply only to the owned child; inherited profilers/event collectors cannot contaminate it.
function Get-SmokeWorkerScript {
    # Reuses the existing ReferenceSkyTraceJob suspended-worker pattern. This worker and
    # every child are inside the kill-on-close job BEFORE any managed worker code runs.
    return @'
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$config=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('__SMOKE_INPUT__')) | ConvertFrom-Json -DateKind String
$start=[Diagnostics.ProcessStartInfo]::new($config.executable)
$start.UseShellExecute=$false; $start.CreateNoWindow=$true
$start.WorkingDirectory=$config.workingDirectory
$start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
foreach ($argument in $config.arguments) { $start.ArgumentList.Add($argument) }
$process=$null; $stdout=$null; $stderr=$null
try {
    $stdout=[IO.FileStream]::new($config.stdout,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read,1)
    $stderr=[IO.FileStream]::new($config.stderr,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::Read,1)
    $process=[Diagnostics.Process]::Start($start)
    if ($null -eq $process) { throw 'Owned capture child did not start.' }
    [IO.File]::WriteAllText($config.child,([pscustomobject]@{ProcessId=$process.Id} | ConvertTo-Json -Compress))
    $copies=[Threading.Tasks.Task[]]@($process.StandardOutput.BaseStream.CopyToAsync($stdout),
        $process.StandardError.BaseStream.CopyToAsync($stderr))
    # The outer assigned job owns this wait, including a parent that exits with pipe holders.
    $process.WaitForExit()
    if (-not [Threading.Tasks.Task]::WaitAll($copies,5000)) { throw 'Owned child output pipes did not close within the cleanup deadline.' }
    foreach ($copy in $copies) { [void]$copy.GetAwaiter().GetResult() }
    exit $process.ExitCode
} catch {
    [IO.File]::WriteAllText($config.failure,$_.Exception.Message)
    exit 1
} finally {
    if ($null -ne $process) { $process.Dispose() }
    if ($null -ne $stdout) { $stdout.Dispose() }
    if ($null -ne $stderr) { $stderr.Dispose() }
}
'@
}
function Invoke-BoundedChild([string[]]$Arguments,[hashtable]$Flags,[string]$Prefix,
    [string]$Executable=$dotnet,[string]$WorkingDirectory=[Environment]::CurrentDirectory) {
    Assert-Payload
    Assert-SmokeBudget $absoluteDeadline ([DateTimeOffset]::UtcNow)
    $runDeadline=[DateTimeOffset]::UtcNow.AddSeconds(210)
    $start = [Diagnostics.ProcessStartInfo]::new($Executable)
    $start.UseShellExecute=$false; $start.CreateNoWindow=$true
    foreach ($key in @($start.Environment.Keys)) {
        if ($key -match '^(WYU_|GROUNDWORK_|DOTNET_|COMPlus_|CORECLR_|COR_)') {
            $start.Environment.Remove($key) | Out-Null
        }
    }
    foreach ($key in $Flags.Keys) { $start.Environment[$key]=$Flags[$key] }
    $childEnvironment=[Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $start.Environment.GetEnumerator()) { $childEnvironment[$entry.Key]=$entry.Value }
    $environmentBlock=(($childEnvironment.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join "`0")+"`0`0"
    $result=[pscustomobject]@{StartedUtc=[DateTime]::UtcNow.ToString('O');ProcessId=0;ChildReceiptValid=$false;ChildReceiptError=$null;ExitCode=$null;
        TimedOut=$false;OutputLimitExceeded=$false;CleanupFailed=$false;CleanupVerified=$false;CleanupError=$null;
        Executable=$Executable;Arguments=$Arguments;WorkingDirectory=$WorkingDirectory;
        Custody='ReferenceSkyTraceJob suspended worker; kill-on-close/no-breakaway';DeadlineUtc=$absoluteDeadline.ToString('O');
        RunDeadlineUtc=$runDeadline.ToString('O');EndedUtc=$null;PayloadLease=$null;Stdout=$Prefix+'.stdout';Stderr=$Prefix+'.stderr'}
    $inputJson=@{executable=$Executable;arguments=$Arguments;workingDirectory=$WorkingDirectory;stdout=$result.Stdout;stderr=$result.Stderr;
        child=$Prefix+'.child.json';failure=$Prefix+'.worker-error'} | ConvertTo-Json -Compress
    $inputBase64=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($inputJson))
    $worker=(Get-SmokeWorkerScript).Replace('__SMOKE_INPUT__',$inputBase64)
    $encoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($worker))
    $job=$null; $payloadLease=$null
    try {
        if (-not ('ReferenceSkyTraceJob' -as [type])) { Add-Type -Path $jobSource }
        # Recheck after compilation/configuration: they cannot consume the full child allowance.
        Assert-Payload
        Assert-SmokeBudget $absoluteDeadline ([DateTimeOffset]::UtcNow)
        $runDeadline=[DateTimeOffset]::UtcNow.AddSeconds(210)
        $result.RunDeadlineUtc=$runDeadline.ToString('O')
        if ($isInstalled) {
            $leasePaths=[string[]]@($installedConsumer.ManifestPayload | ForEach-Object {Join-Path $installedConsumer.Directory $_.path})
            $leaseHashes=[string[]]@($installedConsumer.ManifestPayload | ForEach-Object sha256)
            $payloadLease=[NativeOrbitPayloadLease]::Acquire($installedConsumer.Directory,$leasePaths,$leaseHashes)
            $result.PayloadLease=[pscustomobject]@{AuthenticatedFiles=$payloadLease.FileCount;DirectoryHandles=$payloadLease.DirectoryCount;
                DirectoryIdentities=$payloadLease.DirectoryIdentities;Released=$false;ReleaseError=$null;
                HeldThroughVerifiedChildCleanup=$false;PostCleanupInventoryVerified=$false;
                Coverage='Authenticated payload file handles deny write/delete; directory path handles deny rename/delete but permit unrelated writes';
                Exclusions='No claim for unlisted Inno metadata, transient directory-content additions or loaded module paths not observed'}
            Assert-SmokeBudget $absoluteDeadline ([DateTimeOffset]::UtcNow)
            $runDeadline=[DateTimeOffset]::UtcNow.AddSeconds(210);$result.RunDeadlineUtc=$runDeadline.ToString('O')
        }
        $job=[ReferenceSkyTraceJob]::new()
        $job.Start($workerHost,$encoded,[Environment]::CurrentDirectory,$environmentBlock)
        $clock=[Diagnostics.Stopwatch]::StartNew()
        while (-not $job.WaitForRoot(100)) {
            $result.TimedOut=$clock.ElapsedMilliseconds -ge 210000 -or [DateTimeOffset]::UtcNow -ge $runDeadline -or
                [DateTimeOffset]::UtcNow -ge $absoluteDeadline.AddSeconds(-15)
            $result.OutputLimitExceeded=((Test-Path -LiteralPath $result.Stdout) -and (Get-Item -LiteralPath $result.Stdout).Length -gt 8MB) -or
                ((Test-Path -LiteralPath $result.Stderr) -and (Get-Item -LiteralPath $result.Stderr).Length -gt 1MB)
            if ($result.TimedOut -or $result.OutputLimitExceeded) { break }
        }
        if ($result.TimedOut -or $result.OutputLimitExceeded) { throw 'Owned child runtime/output bound exceeded.' }
        $result.ExitCode=$job.ExitCode
        # Root exit never proves descendant termination. Query the job, not a stale parent PID.
        if (-not $job.IsEmpty()) { throw 'Owned worker exited with live descendants.' }
        $result.CleanupVerified=$true
        if (Test-Path -LiteralPath ($Prefix+'.worker-error')) {
            throw (Get-Content -LiteralPath ($Prefix+'.worker-error') -Raw)
        }
        $result.OutputLimitExceeded=(Get-Item -LiteralPath $result.Stdout).Length -gt 8MB -or (Get-Item -LiteralPath $result.Stderr).Length -gt 1MB
    } finally {
        if ($null -ne $job) {
            try {
                # This also runs when the root already exited while descendants retained pipes.
                if (-not $result.CleanupVerified) { $result.CleanupVerified=$job.TerminateAndWait(5000) }
                $result.CleanupFailed=-not $result.CleanupVerified
            } catch { $result.CleanupFailed=$true; $result.CleanupError=$_.Exception.Message }
            finally {
                try { $job.Dispose() } catch { $result.CleanupFailed=$true;$result.CleanupError='Owned job disposal failed: '+$_.Exception.Message }
            }
        }
        try {
            $result.ProcessId=Read-SmokeChildReceipt ($Prefix+'.child.json')
            $result.ChildReceiptValid=$true
        } catch { $result.ChildReceiptError=$_.Exception.Message }
        if ($null -ne $payloadLease) {
            $result.PayloadLease.HeldThroughVerifiedChildCleanup=$result.CleanupVerified
            try {
                # COMPLETE inventory is checked while authenticated files/path identities remain locked.
                Assert-SmokeInstalledPayload $installedConsumer.Directory ([pscustomobject]@{payload=$installedConsumer.ManifestPayload}) -InventoryOnly -DeadlineUtc $absoluteDeadline
                $result.PayloadLease.PostCleanupInventoryVerified=$true
            } catch { $result.CleanupFailed=$true;$result.CleanupError='Post-cleanup installed inventory verification failed: '+$_.Exception.Message }
            finally {
                try { $payloadLease.Dispose();$result.PayloadLease.Released=$payloadLease.Released }
                catch { $result.CleanupFailed=$true;$result.PayloadLease.ReleaseError=$_.Exception.Message }
            }
        }
        $result.EndedUtc=[DateTimeOffset]::UtcNow.ToString('O')
        # Retain timeout/start/cleanup failures even when the caller never receives a result.
        $result | ConvertTo-Json | Set-Content -LiteralPath ($Prefix+'.process.json') -Encoding utf8
    }
    if (!$result.ChildReceiptValid -or $result.TimedOut -or $result.CleanupFailed -or $result.OutputLimitExceeded -or $result.ExitCode -ne 0 -or
        (Get-Item -LiteralPath $result.Stderr).Length -ne 0) { throw "Owned child failed: $Prefix; all evidence retained." }
    return $result
}
function Assert-FunctionalCoverage($Report,[string]$Capture,[string]$ExpectedMode,[int]$ExpectedGroups,
    [bool]$RequireReferenceExtent=$false,[int]$ExpectedProcessId=0,[ulong]$ExpectedSeed=42) {
    foreach ($field in @('NativeFrames','OracleKnownFrames','SuccessfulPresentCalls','ObservedOracleMismatches')) {
        if ($null -eq $Report.PSObject.Properties[$field] -or $Report.$field -isnot [long] -and $Report.$field -isnot [int]) {
            throw "Missing or invalid verifier coverage: $field"
        }
    }
    if ($Report.NativeFrames -le 0 -or $Report.OracleKnownFrames -le 0 -or $Report.SuccessfulPresentCalls -le 0 -or
        $Report.ObservedOracleMismatches -ne 0 -or $Report.Qualification -cne 'BLOCKED' -or
        $Report.RuntimeImplementation226 -cne 'NO-GO') { throw 'Minimum functional capture coverage is absent or mismatched.' }
    # The strict verifier already validated every file, digest and binding. Check actual
    # native rows against the requested arm, not an environment label or producer verdict.
    $inventory=Get-Content -LiteralPath (Join-Path $Capture 'manifest.json') -Raw | ConvertFrom-Json
    $contexts=Get-Content -LiteralPath (Join-Path $Capture 'contexts.json') -Raw | ConvertFrom-Json
    $byHash=@{}
    foreach ($context in $contexts.contexts) { $byHash[$context.sha256]=$context.sidecar }
    $observed=0; $freshC=0
    foreach ($page in $inventory.pages) {
        if ($page.name -cnotmatch '^native-orbit-[0-9]{4}\.jsonl$') { throw 'Unexpected verified page name.' }
        $reader=[IO.StreamReader]::new((Join-Path $Capture $page.name))
        try {
          while ($null -ne ($line=$reader.ReadLine())) {
            $row=$line | ConvertFrom-Json
            if ($row.schema -cne 'wyu.native-orbit-frame.v1') { continue }
            if ($ExpectedProcessId -gt 0 -and ($row.native.ProcessId -isnot [int] -and $row.native.ProcessId -isnot [long] -or
                $row.native.ProcessId -ne $ExpectedProcessId)) { throw 'Actual native capture process disagrees with the launched consumer.' }
            if ($RequireReferenceExtent -and ($row.native.Width -isnot [int] -and $row.native.Width -isnot [long] -or
                $row.native.Height -isnot [int] -and $row.native.Height -isnot [long] -or
                $row.native.Width -ne 1920 -or $row.native.Height -ne 1080)) {
                throw 'Actual native capture extent disagrees with requested 1920x1080 reference extent.'
            }
            $context=$byHash[$row.contextSha256]
            if ($null -eq $context -or $context.mode -cne $ExpectedMode -or $row.native.GroupCount -ne $ExpectedGroups) {
                throw 'Actual native group count or hash-bound context mode disagrees with the requested arm.'
            }
            if ($null -eq $context.PSObject.Properties['descriptor'] -or
                $null -eq $context.descriptor -or $null -eq $context.descriptor.PSObject.Properties['Seed'] -or
                ($context.descriptor.Seed -isnot [int] -and $context.descriptor.Seed -isnot [long] -and $context.descriptor.Seed -isnot [ulong]) -or
                $context.descriptor.Seed -ne $ExpectedSeed) {
                throw 'Actual hash-bound context descriptor seed disagrees with the requested cohort.'
            }
            if ($ExpectedMode -ceq 'GroupedUnculled' -and ($row.native.FrustumEnabled -or $row.native.HorizonAdmitted)) {
                throw 'B unexpectedly enabled native culling.'
            }
            if ($ExpectedMode -ceq 'Baseline' -and $row.native.HorizonAdmitted) { throw 'A unexpectedly admitted horizon culling.' }
            if ($ExpectedMode -ceq 'Horizon' -and $row.native.HorizonAdmitted -and $context.authoritativeAtSubmit) { $freshC++ }
            $observed++
          }
        } finally { $reader.Dispose() }
    }
    if ($observed -ne $Report.NativeFrames -or ($ExpectedMode -ceq 'Horizon' -and $freshC -le 0)) {
        throw 'Actual native rows or current-world C admission coverage are missing.'
    }
    return [pscustomobject]@{ContextMode=$ExpectedMode;ActualGroups=$ExpectedGroups;NativeFrames=$observed;
        AdmittedCurrentWorldCFrames=$freshC;EveryNativeRowReferenceExtentVerified=$RequireReferenceExtent;VerifiedSeed=$ExpectedSeed}
}
$attempts=[Collections.Generic.List[object]]::new()
$failure=$null
try {
    # A is the original TWO-mesh baseline. Frustum-only grouped is a separate diagnostic.
    foreach ($arm in $arms) {
        $name='{0:D2}-{1}' -f ($attempts.Count+1),$arm.Mode
        $world=Join-Path $root ($name+'-world')
        New-Item -ItemType Directory -Path $world | Out-Null
        New-Item -ItemType File -Path (Join-Path $world 'wyu-volume-smoke.fixture') | Out-Null
        $capture=Join-Path $root ($name+'-capture')
        $attempt=[pscustomobject]@{Name=$name;Mode=$arm.Mode;ExpectedContext=$arm.Context;ExpectedGroups=$arm.Groups;
            Seed=[ulong]$Seed;Capture=$capture;Client=$null;Verifier=$null;Coverage=$null;Report=$null;RuntimeObservation=$null;
            EditedPadRoute=$EditedPadRoute.IsPresent;NormalCone=($NormalCone.IsPresent -and $arm.Mode -ceq 'horizon');ObservedEditEvidence=$null;RawGpuTiming=$RawGpuTiming.IsPresent;FullFrameTiming=$FullFrameTiming.IsPresent;ReferenceOrbitSamples=$ReferenceOrbitSamples.IsPresent;ReferenceSamplePhase=$referenceSamplePhase;FullFrameVerifier=$null;FullFrameReport=$null;VolumeFrameVerifier=$null;VolumeFrameReport=$null;Passed=$false}
        $attempts.Add($attempt)
        $flags=@{
            WYU_PACKAGE_G_MEASURE='on';WYU_SKY_MEASURE_SMOKE='1';WYU_SKY_MEASURE_PHASES='1'
            WYU_PACKAGE_G='on';WYU_PACKAGE_G_SMOKE=(Get-SmokePackageGSmoke $EditedPadRoute.IsPresent);WYU_PACKAGE_E='on';WYU_WP13_MEASURE='on'
            WYU_WP15='off';WYU_WP16='off';WYU_SKY_MEASURE_COMPOSITION='far-horizon'
            WYU_SKY_DIAGNOSTICS='1';GROUNDWORK_TWILIGHT_PREVIEW='1'
            WYU_ORBIT_NATIVE_CAPTURE='1';WYU_ORBIT_NATIVE_CAPTURE_DIRECTORY=$capture
            WYU_ORBIT_MESHES=$arm.Mode;WYU_ORBIT_PBR='off'
        }
        foreach ($key in $fullFrameFlags.Keys) { $flags[$key]=$fullFrameFlags[$key] }
        if ($NormalCone -and $arm.Mode -ceq 'horizon') { $flags.WYU_ORBIT_NORMAL_CONE='1' }
        if ($ReferenceExtent) { $flags.WYU_ORBIT_NATIVE_CAPTURE_REFERENCE_EXTENT='1' }
        if ($RouteTrace) { $flags.WYU_ORBIT_ROUTE_MEASURE='1' }
        if ($RawGpuTiming) { $flags.WYU_ORBIT_NATIVE_TIMING='1' }
        if ($Material -ceq 'pbr') {
            $flags.WYU_SKY_MEASURE_COMPOSITION='orbit-combined'
            $flags.WYU_ORBIT_DEMO_SMOKE='1';$flags.WYU_ORBIT_PBR='on';$flags.WYU_ORBIT_BOULDER='on'
            $flags.WYU_WP15='on';$flags.WYU_WP16='on';$flags.WYU_WP16_SMOKE='1'
        }
        $entry=Get-SmokeClientInvocation $client $dotnet $(if($isInstalled){$installedConsumer.Executable}else{''}) $world $Adapter $Seed
        $attempt.Client=Invoke-BoundedChild $entry.Arguments $flags (Join-Path $root $name) $entry.Executable $entry.WorkingDirectory
        if (-not (Select-String -LiteralPath $attempt.Client.Stdout -SimpleMatch 'PASS: WYU WP11 exploration, rebase and native shutdown.' -Quiet)) {
            throw "Capture flight $name missed its successful shutdown marker."
        }
        $editedEvidence=if($EditedPadRoute){Read-SmokeEditedPadEvidence $attempt.Client.Stdout}else{$null}
        $attempt.Verifier=Invoke-BoundedChild @($verifier,'--native-capture',$capture) @{} (Join-Path $root ($name+'.verification'))
        $attempt.Report=Get-Content -LiteralPath $attempt.Verifier.Stdout -Raw | ConvertFrom-Json
        if ($isInstalled) {
            $attempt.RuntimeObservation=Read-SmokeInstalledCaptureMetadata (Join-Path $capture 'manifest.json') $installedConsumer
        }
        $attempt.Coverage=Assert-FunctionalCoverage $attempt.Report $capture $arm.Context $arm.Groups $ReferenceExtent.IsPresent $attempt.Client.ProcessId ([ulong]$Seed)
        if ($EditedPadRoute) { $attempt.ObservedEditEvidence=Assert-SmokeEditedCapture $attempt.Report $capture $editedEvidence $attempt.Client.ProcessId }
        if ($FullFrameTiming) {
            $attempt.FullFrameVerifier=Invoke-SmokeFullFrameVerifier $verifier $capture (Join-Path $root ($name+'-full-frame-verifier'))
            $attempt.FullFrameReport=Get-Content -LiteralPath $attempt.FullFrameVerifier.Stdout -Raw | ConvertFrom-Json
            Assert-SmokeFullFrameReport $attempt.FullFrameReport ([bool]$referenceSamplePhase -and !$volumeReference) $referenceSamplePhase
            if ($volumeReference) {
                $attempt.VolumeFrameVerifier=Invoke-BoundedChild @($verifier,'--volume-frame-timing',$capture) @{} (Join-Path $root ($name+'-volume-frame-verifier'))
                $attempt.VolumeFrameReport=Get-Content -LiteralPath $attempt.VolumeFrameVerifier.Stdout -Raw | ConvertFrom-Json
                Assert-SmokeVolumeFrameReport $attempt.VolumeFrameReport $referenceSamplePhase
            }
        }
        $attempt.Passed=$true
    }
} catch { $failure=$_.Exception.Message }
finally {
    [pscustomobject]@{Schema='wyu.native-orbit-smoke.v1';Qualification='BLOCKED';RuntimeImplementation226='NO-GO';
        FunctionalSmokePassed=($null -eq $failure -and $attempts.Count -eq $arms.Count);Failure=$failure;
        RootSelectC=$RootSelectC.IsPresent;ReferencePair=$ReferencePair;ReverseReferencePair=$ReverseReferencePair.IsPresent;ReferenceExtent=$ReferenceExtent.IsPresent;RouteTrace=$RouteTrace.IsPresent;EditedPadRoute=$EditedPadRoute.IsPresent;DeadlineUtc=$absoluteDeadline.ToString('O');
        Adapter=$Adapter;Material=$Material;Seed=[ulong]$Seed;Assembly=$client;VerifierAssembly=$verifier;InstalledConsumer=$installedConsumer;Hashes=$hashes;Attempts=@($attempts.ToArray());
        PresentEndpoint='See per-arm verified native Present call counts; physical display remains unavailable';
        PhysicalDisplay=$null;FullPhaseCpuGpu=$null;Installed=$isInstalled;InstalledQualification='BLOCKED';InstalledLifecycleQualified=$false;
        FullFrameTiming=$FullFrameTiming.IsPresent;ReferenceOrbitSamples=$ReferenceOrbitSamples.IsPresent;ReferenceSamplePhase=$referenceSamplePhase;FullFrameQualification="BLOCKED";
        RawGpuTiming=$RawGpuTiming.IsPresent;RawGpuTimingVerification=$(if($RawGpuTiming){'SEPARATE_OFFLINE_REQUIRED'}else{'NOT_REQUESTED'});
        ConsumerMode=if($isInstalled){'RegisteredInstalledExe'}else{'SourceDll'};
        Limitations=@('Only the explicitly requested reference phase has full sample counts; other phases remain reduced-count diagnostics','Historical R09 failures unresolved','No timing or equal-quality visual acceptance',
        'Unknown and missing oracle/timing samples remain explicit','No complete destructive-edit/camera-cut matrix',
        'No physical-display evidence','No installer lifecycle repeated')} |
        ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $root 'smoke.json') -Encoding utf8
}
if ($failure) { throw $failure }
Write-Host 'PASS: bounded selected native capture smoke; qualification remains BLOCKED.'
