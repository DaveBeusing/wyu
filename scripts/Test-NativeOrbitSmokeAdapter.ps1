$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
# Load only actual pure guards from the runner; never launch a process or call a graphics API.
$tokens=$null; $parseErrors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Capture-NativeOrbitSmoke.ps1'),[ref]$tokens,[ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors -join "`n") }
foreach ($name in 'Get-SmokeArms','Read-SmokeDeadline','Assert-SmokeBudget','Assert-FunctionalCoverage') {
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
# Keep all synthetic evidence for inspection. This is not a verifier-valid live capture.
@{pages=@(@{name='native-orbit-0000.jsonl'})} | ConvertTo-Json -Depth 6 |
    Set-Content -LiteralPath (Join-Path $root 'manifest.json') -Encoding utf8
@{contexts=@(@{sha256='synthetic';sidecar=@{mode='Horizon';authoritativeAtSubmit=$true}})} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'contexts.json') -Encoding utf8
$report=[pscustomobject]@{NativeFrames=2;OracleKnownFrames=2;SuccessfulPresentCalls=2;ObservedOracleMismatches=0;
    Qualification='BLOCKED';RuntimeImplementation226='NO-GO'}
function Write-ProofRows([int]$SecondWidth=1920,[object]$SecondHeight=1080) {
    @(@{schema='wyu.native-orbit-frame.v1';contextSha256='synthetic';native=@{GroupCount=97;
        Width=1920;Height=1080;HorizonAdmitted=$true}},
      @{schema='wyu.native-orbit-frame.v1';contextSha256='synthetic';native=@{GroupCount=97;
        Width=$SecondWidth;Height=$SecondHeight;HorizonAdmitted=$true}}) |
        ForEach-Object { $_ | ConvertTo-Json -Depth 5 -Compress } |
        Set-Content -LiteralPath (Join-Path $root 'native-orbit-0000.jsonl') -Encoding utf8
}
Write-ProofRows
$coverage=Assert-FunctionalCoverage $report $root 'Horizon' 97 $true
if (-not $coverage.EveryNativeRowReferenceExtentVerified -or $coverage.NativeFrames -ne 2) { throw 'Reference extent evidence missing.' }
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
