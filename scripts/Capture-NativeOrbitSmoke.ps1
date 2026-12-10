param(
    [Parameter(Mandatory)][string]$Assembly,
    [Parameter(Mandatory)][string]$VerifierAssembly,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('hardware','warp')][string]$Adapter = 'hardware',
    [ValidateSet('vertex','pbr')][string]$Material = 'vertex',
    [switch]$RootSelectC,
    [switch]$ReferenceExtent,
    [switch]$RouteTrace,
    [string]$DeadlineUtc
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
function Get-SmokeArms([bool]$SelectC) {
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
$arms=@(Get-SmokeArms $RootSelectC.IsPresent)
$absoluteDeadline=Read-SmokeDeadline $DeadlineUtc ([DateTimeOffset]::UtcNow)
Assert-SmokeBudget $absoluteDeadline ([DateTimeOffset]::UtcNow) ($arms.Count*2)
$client = (Resolve-Path -LiteralPath $Assembly).Path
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
foreach ($tool in @($workerHost,$jobSource)) {
    if ((Get-Item -LiteralPath $tool).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse worker tool is unsupported.' }
    $hashes += [pscustomobject]@{Role='custody';Path=$tool;Bytes=(Get-Item -LiteralPath $tool).Length;SHA256=(Get-FileHash -LiteralPath $tool).Hash}
}
function Assert-Payload {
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
$config=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('__SMOKE_INPUT__')) | ConvertFrom-Json
$start=[Diagnostics.ProcessStartInfo]::new($config.executable)
$start.UseShellExecute=$false; $start.CreateNoWindow=$true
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
function Invoke-BoundedChild([string[]]$Arguments,[hashtable]$Flags,[string]$Prefix) {
    Assert-Payload
    Assert-SmokeBudget $absoluteDeadline ([DateTimeOffset]::UtcNow)
    $runDeadline=[DateTimeOffset]::UtcNow.AddSeconds(210)
    $start = [Diagnostics.ProcessStartInfo]::new($dotnet)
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
    $result=[pscustomobject]@{StartedUtc=[DateTime]::UtcNow.ToString('O');ProcessId=0;ExitCode=$null;
        TimedOut=$false;OutputLimitExceeded=$false;CleanupFailed=$false;CleanupVerified=$false;CleanupError=$null;
        Custody='ReferenceSkyTraceJob suspended worker; kill-on-close/no-breakaway';DeadlineUtc=$absoluteDeadline.ToString('O');
        RunDeadlineUtc=$runDeadline.ToString('O');EndedUtc=$null;Stdout=$Prefix+'.stdout';Stderr=$Prefix+'.stderr'}
    $inputJson=@{executable=$dotnet;arguments=$Arguments;stdout=$result.Stdout;stderr=$result.Stderr;
        child=$Prefix+'.child.json';failure=$Prefix+'.worker-error'} | ConvertTo-Json -Compress
    $inputBase64=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($inputJson))
    $worker=(Get-SmokeWorkerScript).Replace('__SMOKE_INPUT__',$inputBase64)
    $encoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($worker))
    $job=$null
    try {
        if (-not ('ReferenceSkyTraceJob' -as [type])) { Add-Type -Path $jobSource }
        # Recheck after compilation/configuration: they cannot consume the full child allowance.
        Assert-Payload
        Assert-SmokeBudget $absoluteDeadline ([DateTimeOffset]::UtcNow)
        $runDeadline=[DateTimeOffset]::UtcNow.AddSeconds(210)
        $result.RunDeadlineUtc=$runDeadline.ToString('O')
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
            finally { $job.Dispose() }
        }
        if (Test-Path -LiteralPath ($Prefix+'.child.json')) {
            try { $result.ProcessId=(Get-Content -LiteralPath ($Prefix+'.child.json') -Raw | ConvertFrom-Json).ProcessId }
            catch { $result.CleanupFailed=$true; $result.CleanupError='Child PID receipt malformed.' }
        }
        $result.EndedUtc=[DateTimeOffset]::UtcNow.ToString('O')
        # Retain timeout/start/cleanup failures even when the caller never receives a result.
        $result | ConvertTo-Json | Set-Content -LiteralPath ($Prefix+'.process.json') -Encoding utf8
    }
    if ($result.TimedOut -or $result.CleanupFailed -or $result.OutputLimitExceeded -or $result.ExitCode -ne 0 -or
        (Get-Item -LiteralPath $result.Stderr).Length -ne 0) { throw "Owned child failed: $Prefix; all evidence retained." }
    return $result
}
function Assert-FunctionalCoverage($Report,[string]$Capture,[string]$ExpectedMode,[int]$ExpectedGroups,
    [bool]$RequireReferenceExtent=$false) {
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
            if ($RequireReferenceExtent -and ($row.native.Width -isnot [int] -and $row.native.Width -isnot [long] -or
                $row.native.Height -isnot [int] -and $row.native.Height -isnot [long] -or
                $row.native.Width -ne 1920 -or $row.native.Height -ne 1080)) {
                throw 'Actual native capture extent disagrees with requested 1920x1080 reference extent.'
            }
            $context=$byHash[$row.contextSha256]
            if ($null -eq $context -or $context.mode -cne $ExpectedMode -or $row.native.GroupCount -ne $ExpectedGroups) {
                throw 'Actual native group count or hash-bound context mode disagrees with the requested arm.'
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
        AdmittedCurrentWorldCFrames=$freshC;EveryNativeRowReferenceExtentVerified=$RequireReferenceExtent}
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
            Seed=42;Capture=$capture;Client=$null;Verifier=$null;Coverage=$null;Report=$null;Passed=$false}
        $attempts.Add($attempt)
        $flags=@{
            WYU_PACKAGE_G_MEASURE='on';WYU_SKY_MEASURE_SMOKE='1';WYU_SKY_MEASURE_PHASES='1'
            WYU_PACKAGE_G='on';WYU_PACKAGE_G_SMOKE='1';WYU_PACKAGE_E='on';WYU_WP13_MEASURE='on'
            WYU_WP15='off';WYU_WP16='off';WYU_SKY_MEASURE_COMPOSITION='far-horizon'
            WYU_SKY_DIAGNOSTICS='1';GROUNDWORK_TWILIGHT_PREVIEW='1'
            WYU_ORBIT_NATIVE_CAPTURE='1';WYU_ORBIT_NATIVE_CAPTURE_DIRECTORY=$capture
            WYU_ORBIT_MESHES=$arm.Mode;WYU_ORBIT_PBR='off'
        }
        if ($ReferenceExtent) { $flags.WYU_ORBIT_NATIVE_CAPTURE_REFERENCE_EXTENT='1' }
        if ($RouteTrace) { $flags.WYU_ORBIT_ROUTE_MEASURE='1' }
        if ($Material -ceq 'pbr') {
            $flags.WYU_SKY_MEASURE_COMPOSITION='orbit-combined'
            $flags.WYU_ORBIT_DEMO_SMOKE='1';$flags.WYU_ORBIT_PBR='on';$flags.WYU_ORBIT_BOULDER='on'
            $flags.WYU_WP15='on';$flags.WYU_WP16='on';$flags.WYU_WP16_SMOKE='1'
        }
        $attempt.Client=Invoke-BoundedChild @($client,'--volume-flight-smoke','flight',$world,$Adapter,'42') $flags (Join-Path $root $name)
        if (-not (Select-String -LiteralPath $attempt.Client.Stdout -SimpleMatch 'PASS: WYU WP11 exploration, rebase and native shutdown.' -Quiet)) {
            throw "Capture flight $name missed its successful shutdown marker."
        }
        $attempt.Verifier=Invoke-BoundedChild @($verifier,'--native-capture',$capture) @{} (Join-Path $root ($name+'.verification'))
        $attempt.Report=Get-Content -LiteralPath $attempt.Verifier.Stdout -Raw | ConvertFrom-Json
        $attempt.Coverage=Assert-FunctionalCoverage $attempt.Report $capture $arm.Context $arm.Groups $ReferenceExtent.IsPresent
        $attempt.Passed=$true
    }
} catch { $failure=$_.Exception.Message }
finally {
    [pscustomobject]@{Schema='wyu.native-orbit-smoke.v1';Qualification='BLOCKED';RuntimeImplementation226='NO-GO';
        FunctionalSmokePassed=($null -eq $failure -and $attempts.Count -eq $arms.Count);Failure=$failure;
        RootSelectC=$RootSelectC.IsPresent;ReferenceExtent=$ReferenceExtent.IsPresent;RouteTrace=$RouteTrace.IsPresent;DeadlineUtc=$absoluteDeadline.ToString('O');
        Adapter=$Adapter;Material=$Material;Assembly=$client;VerifierAssembly=$verifier;Hashes=$hashes;Attempts=@($attempts.ToArray());
        PresentEndpoint='See per-arm verified native Present call counts; physical display remains unavailable';
        PhysicalDisplay=$null;FullPhaseCpuGpu=$null;Installed=$false;
        Limitations=@('Reduced-count diagnostic only','Historical R09 failures unresolved','No timing or equal-quality visual acceptance',
        'Unknown and missing oracle/timing samples remain explicit','No complete destructive-edit/camera-cut matrix',
        'No physical-display evidence','No installer lifecycle repeated')} |
        ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $root 'smoke.json') -Encoding utf8
}
if ($failure) { throw $failure }
Write-Host 'PASS: bounded selected native capture smoke; qualification remains BLOCKED.'
