param([switch]$ChildCustody)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
# Load only actual pure guards from the runner; never launch a process or call a graphics API.
$tokens=$null; $parseErrors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Capture-NativeOrbitSmoke.ps1'),[ref]$tokens,[ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors -join "`n") }
foreach ($name in 'Get-SmokeArms','Read-SmokeDeadline','Assert-SmokeBudget','Assert-FunctionalCoverage',
    'Get-SmokeWorkerScript','Invoke-BoundedChild','Get-SmokeClientInvocation','Read-SmokeChildReceipt') {
    $definition=$ast.Find({param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name
    },$false)
    if ($null -eq $definition) { throw "Missing actual runner guard $name" }
    . ([scriptblock]::Create($definition.Extent.Text))
}
function Reject([scriptblock]$Action,[string]$Label) {
    $failed=$false
    try { & $Action | Out-Null } catch { $failed=$true }
    if (-not $failed) { throw "Adapter guard accepted $Label" }
}
$default=@(Get-SmokeArms $false); $selected=@(Get-SmokeArms $true)
if ($default.Count -ne 4 -or ($default.Mode -join ',') -cne 'baseline,grouped-unculled,baseline,horizon' -or
    ($default.Groups -join ',') -cne '2,97,2,97' -or $selected.Count -ne 1 -or
    $selected[0].Context -cne 'Horizon' -or $selected[0].Groups -ne 97) { throw 'Arm selection changed.' }
$sourceEntry=Get-SmokeClientInvocation 'C:\fixture\client.dll' 'C:\fixture\dotnet.exe' '' 'C:\world with spaces' 'hardware'
$installedEntry=Get-SmokeClientInvocation 'C:\fixture\client.dll' 'C:\fixture\dotnet.exe' 'C:\fixture\WorldsYetUnseen.Client.exe' 'C:\world with spaces' 'hardware'
if ($sourceEntry.Executable -cne 'C:\fixture\dotnet.exe' -or $sourceEntry.Arguments.Count -ne 6 -or
    $sourceEntry.Arguments[0] -cne 'C:\fixture\client.dll' -or $sourceEntry.Arguments[3] -cne 'C:\world with spaces' -or
    $installedEntry.Executable -cne 'C:\fixture\WorldsYetUnseen.Client.exe' -or $installedEntry.Arguments.Count -ne 5 -or
    $installedEntry.Arguments[0] -cne '--volume-flight-smoke' -or $installedEntry.Arguments[2] -cne 'C:\world with spaces' -or
    $installedEntry.WorkingDirectory -cne 'C:\fixture') { throw 'Source DLL versus direct installed EXE invocation changed.' }
$command=Get-Command (Join-Path $PSScriptRoot 'Capture-NativeOrbitSmoke.ps1')
$sourceSet=@($command.ParameterSets | Where-Object Name -CEQ 'Source')
$installedSet=@($command.ParameterSets | Where-Object Name -CEQ 'Installed')
if ($sourceSet.Count -ne 1 -or $installedSet.Count -ne 1 -or
    !@($sourceSet[0].Parameters | Where-Object { $_.Name -ceq 'Assembly' -and $_.IsMandatory }).Count -or
    @($sourceSet[0].Parameters | Where-Object Name -CEQ 'InstalledExecutable').Count -or
    @($installedSet[0].Parameters | Where-Object Name -CEQ 'Assembly').Count) { throw 'Entry-point parameter sets are not disjoint.' }
foreach ($name in 'InstalledExecutable','InstallerManifest','ExpectedInstallerManifestSha256') {
    if (!@($installedSet[0].Parameters | Where-Object { $_.Name -ceq $name -and $_.IsMandatory }).Count) {
        throw 'Installed entry point omitted a required provenance input.'
    }
}
& (Join-Path $PSScriptRoot 'Test-NativeOrbitInstalledProvenance.ps1') -PayloadLease:$ChildCustody
$now=[DateTimeOffset]::Parse('2026-12-10T09:00:00Z')
if ((Read-SmokeDeadline '2026-12-10T09:20:00Z' $now) -ne $now.AddMinutes(20) -or
    (Read-SmokeDeadline '' $now) -ne $now.AddMinutes(31)) { throw 'Absolute UTC deadline changed.' }
foreach ($value in '2026-12-10T09:20:00','2026-12-10T09:20:00+01:00','tomorrow','2026-99-10T09:20:00Z') {
    Reject { Read-SmokeDeadline $value $now } 'non-UTC or malformed deadline'
}
Assert-SmokeBudget ($now.AddSeconds(225)) $now
Assert-SmokeBudget ($now.AddSeconds(450)) $now 2
Reject { Assert-SmokeBudget ($now.AddMilliseconds(224999)) $now } 'insufficient single child reserve'
Reject { Assert-SmokeBudget ($now.AddSeconds(449)) $now 2 } 'insufficient second child reserve'
Reject { Assert-SmokeBudget ($now.AddHours(-1)) $now } 'expired deadline'

$root=Join-Path ([IO.Path]::GetTempPath()) ('wyu-native-adapter-proof-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$pidReceipt=Join-Path $root 'child-pid.json'
[IO.File]::WriteAllText($pidReceipt,'{"ProcessId":123}')
if ((Read-SmokeChildReceipt $pidReceipt) -ne 123) { throw 'Positive child PID receipt rejected.' }
[IO.File]::WriteAllText($pidReceipt,'{"ProcessId":2147483647}')
if ((Read-SmokeChildReceipt $pidReceipt) -ne [int]::MaxValue) { throw 'Int32 child PID boundary rejected.' }
foreach ($bad in '{"ProcessId":0}','{"ProcessId":-1}','{"ProcessId":"123"}','{"ProcessId":true}',
    '{"ProcessId":1.0}','{"ProcessId":1e0}','{"ProcessId":2147483648}',
    '{"ProcessId":123,"ProcessId":123}','{"ProcessId":123,"extra":0}','{"processId":123}',
    '{}','[]','null','{"ProcessId":') {
    [IO.File]::WriteAllText($pidReceipt,$bad)
    Reject { Read-SmokeChildReceipt $pidReceipt } 'invalid or ambiguous child PID receipt'
}
[IO.File]::WriteAllBytes($pidReceipt,[byte[]]@(255,254,0))
Reject { Read-SmokeChildReceipt $pidReceipt } 'invalid UTF8 child PID receipt'
[IO.File]::WriteAllText($pidReceipt,(' '*1025))
Reject { Read-SmokeChildReceipt $pidReceipt } 'oversized child PID receipt'
Remove-Item -LiteralPath $pidReceipt
Reject { Read-SmokeChildReceipt $pidReceipt } 'missing child PID receipt'
Write-Host 'PASS: child PID receipt presence/int32/type/duplicate/size/UTF8 guards; no process launched.'
# Keep all synthetic evidence for inspection. This is not a verifier-valid live capture.
@{pages=@(@{name='native-orbit-0000.jsonl'})} | ConvertTo-Json -Depth 6 |
    Set-Content -LiteralPath (Join-Path $root 'manifest.json') -Encoding utf8
@{contexts=@(@{sha256='synthetic';sidecar=@{mode='Horizon';authoritativeAtSubmit=$true}})} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'contexts.json') -Encoding utf8
$report=[pscustomobject]@{NativeFrames=2;OracleKnownFrames=2;SuccessfulPresentCalls=2;ObservedOracleMismatches=0;
    Qualification='BLOCKED';RuntimeImplementation226='NO-GO'}
function Write-ProofRows([int]$SecondWidth=1920,[object]$SecondHeight=1080,[object]$SecondPid=123) {
    @(@{schema='wyu.native-orbit-frame.v1';contextSha256='synthetic';native=@{GroupCount=97;
        Width=1920;Height=1080;ProcessId=123;HorizonAdmitted=$true}},
      @{schema='wyu.native-orbit-frame.v1';contextSha256='synthetic';native=@{GroupCount=97;
        Width=$SecondWidth;Height=$SecondHeight;ProcessId=$SecondPid;HorizonAdmitted=$true}}) |
        ForEach-Object { $_ | ConvertTo-Json -Depth 5 -Compress } |
        Set-Content -LiteralPath (Join-Path $root 'native-orbit-0000.jsonl') -Encoding utf8
}
Write-ProofRows
$coverage=Assert-FunctionalCoverage $report $root 'Horizon' 97 $true
if (-not $coverage.EveryNativeRowReferenceExtentVerified -or $coverage.NativeFrames -ne 2) { throw 'Reference extent evidence missing.' }
Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 | Out-Null
Write-ProofRows 1920 1080 321
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 } 'second row wrong process identity'
Write-ProofRows 1920 1080 '123'
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true 123 } 'string process identity'
Write-ProofRows 944 501
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true } 'second row wrong extent'
# Default mode retains original dimension behavior rather than asserting an invented reference extent.
Assert-FunctionalCoverage $report $root 'Horizon' 97 $false | Out-Null
Write-ProofRows 1920 '1080'
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true } 'string extent masquerading as integer'
Write-ProofRows
$report.NativeFrames=3
Reject { Assert-FunctionalCoverage $report $root 'Horizon' 97 $true } 'missing native row'
Write-Host "PASS: native adapter arm/deadline/reserve/every-row extent guards; synthetic evidence $root"
if ($ChildCustody) {
    $isInstalled=$false
    # Explicit bounded process regression; no client/native/GPU work. Uses the real wrapper,
    # with a PowerShell parent that exits while a descendant retains its inherited stdout pipe.
    $dotnet=$workerHost=Join-Path $PSHOME 'pwsh.exe'
    $jobSource=Join-Path $PSScriptRoot 'ReferenceSkyTraceJob.cs'
    $absoluteDeadline=[DateTimeOffset]::UtcNow.AddMinutes(4)
    function Assert-Payload { } # Synthetic launcher fixture, not evidence of a frozen live client.
    $descendantReceipt=Join-Path $root 'descendant.pid'
    $descendant="[IO.File]::WriteAllText('$($descendantReceipt.Replace("'","''"))',[string]`$PID); Start-Sleep -Seconds 30"
    $descendantEncoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($descendant))
    $parent=@'
$start=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'pwsh.exe'))
$start.UseShellExecute=$false; $start.CreateNoWindow=$true
foreach ($argument in @('-NoProfile','-NonInteractive','-EncodedCommand','__DESCENDANT__')) { $start.ArgumentList.Add($argument) }
$child=[Diagnostics.Process]::Start($start)
$until=[DateTime]::UtcNow.AddSeconds(3)
while (-not (Test-Path -LiteralPath '__RECEIPT__') -and [DateTime]::UtcNow -lt $until) { Start-Sleep -Milliseconds 20 }
if (-not (Test-Path -LiteralPath '__RECEIPT__')) { exit 2 }
$child.Dispose()
exit 0
'@
    $parent=$parent.Replace('__DESCENDANT__',$descendantEncoded).Replace('__RECEIPT__',$descendantReceipt.Replace("'","''"))
    $parentEncoded=[Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($parent))
    $prefix=Join-Path $root 'parent-exits-pipe-holder'
    $clock=[Diagnostics.Stopwatch]::StartNew(); $failure=$null
    try { Invoke-BoundedChild @('-NoProfile','-NonInteractive','-EncodedCommand',$parentEncoded) @{} $prefix | Out-Null }
    catch { $failure=$_.Exception.Message }
    $receipt=Get-Content -LiteralPath ($prefix+'.process.json') -Raw | ConvertFrom-Json
    if ($null -eq $failure -or -not $receipt.CleanupVerified -or $receipt.CleanupFailed -or
        $receipt.ProcessId -le 0 -or $clock.Elapsed.TotalSeconds -gt 20 -or
        -not (Test-Path -LiteralPath $descendantReceipt)) { throw "Owned job pipe-holder regression failed: $failure" }
    $descendantId=[int](Get-Content -LiteralPath $descendantReceipt -Raw)
    $survivor=$null
    try { $survivor=[Diagnostics.Process]::GetProcessById($descendantId) }
    catch [ArgumentException] { }
    if ($null -ne $survivor) {
        try { if (-not $survivor.WaitForExit(1000)) { throw 'Owned pipe-holder descendant survived verified job cleanup.' } }
        finally { $survivor.Dispose() }
    }
    Write-Host 'PASS: parent exit with inherited-pipe descendant fails closed and terminates the owned job.'
    # Exercise the actual direct-executable overload with literal argv and working directory.
    # The executable is PowerShell as a non-GPU fixture, never an installed-consumer proof.
    $argvScript=Join-Path $root 'direct-executable-argv.ps1'
    $argvReceipt=Join-Path $root 'direct-executable-argv.json'
    [IO.File]::WriteAllText($argvScript,'param([string]$World,[string]$Value); [IO.File]::WriteAllText($env:WYU_CAPTURE_ARGV_PROOF,(@{world=$World;value=$Value;directory=[Environment]::CurrentDirectory} | ConvertTo-Json))')
    $literal='literal " $() ` & ;'
    $direct=Invoke-BoundedChild @('-NoProfile','-NonInteractive','-File',$argvScript,'world with spaces',$literal) @{
        WYU_CAPTURE_ARGV_PROOF=$argvReceipt
    } (Join-Path $root 'direct-executable') $workerHost $root
    $argv=Get-Content -LiteralPath $argvReceipt -Raw | ConvertFrom-Json -DateKind String
    if ($direct.Executable -cne $workerHost -or $argv.world -cne 'world with spaces' -or $argv.value -cne $literal -or
        ![string]::Equals($argv.directory,$root,[StringComparison]::OrdinalIgnoreCase) -or !$direct.CleanupVerified) {
        throw 'Direct executable argv/working-directory forwarding failed.'
    }
    Write-Host 'PASS: real owned direct-executable argv/working-directory forwarding; synthetic consumer only.'
    # A worker exit0/empty job is insufficient without an actual child PID receipt.
    $savedWorker=(Get-Item Function:Get-SmokeWorkerScript).ScriptBlock
    function Get-SmokeWorkerScript {
        return '$config=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(''__SMOKE_INPUT__'')) | ConvertFrom-Json -DateKind String; [IO.File]::Create($config.stdout).Dispose(); [IO.File]::Create($config.stderr).Dispose(); exit 0'
    }
    $absoluteDeadline=[DateTimeOffset]::UtcNow.AddMinutes(4)
    $missingPrefix=Join-Path $root 'worker-without-child-receipt'
    $missingFailure=$null
    try { Invoke-BoundedChild @() @{} $missingPrefix | Out-Null }
    catch { $missingFailure=$_.Exception.Message }
    finally { Set-Item Function:Get-SmokeWorkerScript -Value $savedWorker }
    $missing=Get-Content -LiteralPath ($missingPrefix+'.process.json') -Raw | ConvertFrom-Json -DateKind String
    if ($null -eq $missingFailure -or $missing.ChildReceiptValid -or $missing.ProcessId -ne 0 -or
        !$missing.CleanupVerified -or $missing.ExitCode -ne 0) { throw 'Worker exit without a child PID receipt was not rejected cleanly.' }
    Write-Host 'PASS: successful empty worker without child PID evidence fails the actual wrapper closed.'
}
