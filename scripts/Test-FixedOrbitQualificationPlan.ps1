Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$tool=Join-Path $PSScriptRoot 'New-FixedOrbitQualificationPlan.ps1'
$temporary=Join-Path $env:TEMP ('orbit-plan-tests-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporary | Out-Null
$first=Join-Path $temporary 'first/plan.json';$second=Join-Path $temporary 'second/plan.json'
$one=& $tool -OutputPath $first; $two=& $tool -OutputPath $second
if($one.validation-cne'PASSED' -or $one.execution-cne'BLOCKED' -or $two.execution-cne'BLOCKED' -or
    (Get-FileHash -LiteralPath $first).Hash-cne(Get-FileHash -LiteralPath $second).Hash){throw 'Plan generation is not deterministic/blocked'}
$passed=1
$baseline=Get-Content -LiteralPath $first -Raw
function Reject([string]$Case,[scriptblock]$Mutation,[string]$Action='ValidateOnly') {
    $plan=$baseline | ConvertFrom-Json -AsHashtable -Depth 30
    & $Mutation $plan
    $path=Join-Path $temporary ($Case+'.json')
    [IO.File]::WriteAllText($path,($plan | ConvertTo-Json -Depth 30),[Text.UTF8Encoding]::new($false))
    $rejected=$false
    try { & $tool -Action $Action -PlanPath $path | Out-Null } catch { $rejected=$true }
    if(!$rejected){throw "Plan accepted $Case"}
    $script:passed++
}
$committed=Join-Path $PSScriptRoot '../docs/qualification/fixed-orbit-reference/fixture-plan.json'
if(!(Test-Path -LiteralPath $committed) -or (Get-Content -LiteralPath $committed -Raw).Replace("`r`n","`n") -cne $baseline.Replace("`r`n","`n")){throw 'Committed requested-fixture plan drifted from generator'}
$passed++
$preflight=& $tool -Action Preflight -PlanPath $first
if($preflight.execution-cne'BLOCKED' -or $preflight.blockers.Count-ne 6){throw 'Failed prerequisites were not reported'}
$passed++
# Full semantic validation accepts JSON object-key reordering, including nested edit records.
function Reverse-Keys($Dictionary) {
    $keys=@($Dictionary.Keys); [array]::Reverse($keys); $copy=[ordered]@{}
    foreach($key in $keys){$copy[$key]=$Dictionary[$key]}; return $copy
}
$reordered=$baseline | ConvertFrom-Json -AsHashtable -Depth 30
foreach($fixture in $reordered.fixtures){
    $fixture.camera=Reverse-Keys $fixture.camera; $fixture.perturbation=Reverse-Keys $fixture.perturbation
    if($null -ne $fixture.perturbation.editRequests){
        for($i=0;$i-lt $fixture.perturbation.editRequests.Count;$i++){
            $fixture.perturbation.editRequests[$i]=Reverse-Keys $fixture.perturbation.editRequests[$i]
        }
    }
}
$reordered.protocol=Reverse-Keys $reordered.protocol
$reorderedPath=Join-Path $temporary 'property-order.json'
[IO.File]::WriteAllText($reorderedPath,($reordered | ConvertTo-Json -Depth 30),[Text.UTF8Encoding]::new($false))
$positive=& $tool -Action ValidateOnly -PlanPath $reorderedPath
if($positive.validation-cne'PASSED' -or $positive.execution-cne'BLOCKED'){throw 'Equivalent JSON key ordering rejected'}
$passed++
$horizon=($baseline | ConvertFrom-Json -AsHashtable -Depth 30).fixtures[2].camera
$eye=$horizon.position; $target=$horizon.target
$norm=$target[0]*$target[0]+$target[1]*$target[1]+$target[2]*$target[2]
$dot=$target[0]*($eye[0]-$target[0])+$target[1]*($eye[1]-$target[1])+$target[2]*($eye[2]-$target[2])
$toTarget=@(($target[0]-$eye[0]),($target[1]-$eye[1]),($target[2]-$eye[2]))
$length=[Math]::Sqrt($toTarget[0]*$toTarget[0]+$toTarget[1]*$toTarget[1]+$toTarget[2]*$toTarget[2])
$angle=[Math]::Acos(-$toTarget[0]/$length)
if([Math]::Abs($norm-1)-gt 1e-12 -or [Math]::Abs($dot)-gt 1e-12 -or
    $angle -le $horizon.verticalFovRadians/2){throw 'Horizon camera does not aim at the nominal tangent outside the centre-view half-FOV'}
$passed++
Reject 'missing-phase' {param($p)$p.fixtures=@($p.fixtures | Where-Object id -ne 'landing')}
Reject 'wrong-phase' {param($p)$p.fixtures[0].phase='orbit'}
Reject 'quality-change' {param($p)$p.quality.level=3}
Reject 'unequal-quality' {param($p)$p.fixtures[3].quality='reduced'}
Reject 'baseline-horizon' {param($p)$p.variants[0].horizon=$true}
Reject 'B-still-frustum' {param($p)$p.variants[1].frustum='conservative'}
Reject 'C-no-horizon' {param($p)$p.variants[2].horizon=$false}
Reject 'insufficient-frames' {param($p)$p.runs[0].measuredFrames=1999}
Reject 'missing-pair' {param($p)$p.runs=$p.runs[0..558]}
Reject 'changed-order' {param($p)$p.runs[0].arm='B'}
Reject 'r09-failed-cleared' {param($p)$p.blockers[0].status='PASSED'}
Reject 'stale-proof' {param($p)$p.binding.authoritativeOccluderProof=@{revision=0;currentRevision=1}}
Reject 'missing-binding' {param($p)$p.binding.Remove('installerSha256')}
Reject 'forged-binding' {param($p)$p.binding.installerSha256=('A'*64)}
Reject 'nominal-zero-display' {param($p)$p.metrics.physicalDisplayEndpoint.value=0}
Reject 'missing-display' {param($p)$p.metrics.Remove('physicalDisplayEndpoint')}
Reject 'conflated-endpoints' {param($p)$p.metrics.Remove('presentEndpoint')}
Reject 'stretch-binding' {param($p)$p.stretch.bindingAcceptance=$true}
Reject 'gate-weakened' {param($p)$p.requirements.cpuP99RatioMaximum=1.03}
Reject 'boolean-string' {param($p)$p.variants[2].horizon='false'}
Reject 'traversal-ID' {param($p)$p.fixtures[0].id='../surface'}
Reject 'null-coordinate' {param($p)$p.fixtures[0].camera.position[0]=$null}
Reject 'huge-coordinate' {param($p)$p.fixtures[0].camera.position[0]=1e30}
Reject 'unbounded-edit' {param($p)$p.fixtures[9].perturbation.editRequests[2].radiusMeters=1e9}
Reject 'pooled-phases' {param($p)$p.protocol.poolAcrossPhases=$true}
Reject 'native-forged' {param($p)$p.nativeExecutorImplemented=$true}
Reject 'zero-rebase' {param($p)$p.fixtures[10].perturbation.rebaseMeters=@(0,0,0)}
Reject 'changed-cut' {param($p)$p.fixtures[8].perturbation.cutPositionRadii=@(2,0,0)}
Reject 'missing-coverage' {param($p)$p.fixtures[13].perturbation.Remove('coverage')}
Reject 'missing-upload' {param($p)$p.fixtures[11].perturbation.Remove('uploadState')}
Reject 'missing-edits' {param($p)$p.fixtures[9].perturbation.Remove('editRequests')}
Reject 'degenerate-up' {param($p)$p.fixtures[0].camera.up=@(0,0,0)}
Reject 'coincident-target' {param($p)$p.fixtures[0].camera.target=$p.fixtures[0].camera.position}
Reject 'changed-pose' {param($p)$p.fixtures[3].camera.position=@(3,0,0)}
Reject 'changed-yaw' {param($p)$p.fixtures[7].camera.keyframeYawRadians=@(0,0,0)}
Reject 'changed-control-seed' {param($p)$p.fixtures[0].perturbation.seed=9999}
Reject 'changed-edit-state' {param($p)$p.fixtures[9].perturbation.editState='unchanged'}
Reject 'changed-coverage' {param($p)$p.fixtures[13].perturbation.coverage='complete-requested'}
Reject 'changed-upload-state' {param($p)$p.fixtures[11].perturbation.uploadState='normal'}
Reject 'protocol-warmup' {param($p)$p.protocol.warmupFramesPerArm=0}
Reject 'protocol-comparisons' {param($p)$p.protocol.comparisons=@('A-B')}
Reject 'protocol-quantile' {param($p)$p.protocol.quantile='pooled mean'}
Reject 'protocol-endpoints' {param($p)$p.protocol.endpoints='Present is physical scanout'}
Reject 'protocol-retention' {param($p)$p.protocol.retain='only fastest successful frames'}
Reject 'horizon-centre-target' {param($p)$p.fixtures[2].camera.target=@(0,0,0)}
Reject 'extra-scenario-field' {param($p)$p.fixtures[0].perturbation.unreviewed=$true}
Reject 'execute-denied' {param($p)} 'Execute'
$oversized=Join-Path $temporary 'oversized.json';[IO.File]::WriteAllBytes($oversized,[byte[]]::new(1048577))
$rejected=$false;try{& $tool -Action ValidateOnly -PlanPath $oversized | Out-Null}catch{$rejected=$true}
if(!$rejected){throw 'Oversized plan accepted'};$passed++
$malformed=Join-Path $temporary 'malformed-utf8.json'
$bytes=[Text.Encoding]::UTF8.GetBytes($baseline)
$offset=$baseline.IndexOf('NOT RUN:')
$bytes[[Text.Encoding]::UTF8.GetByteCount($baseline.Substring(0,$offset))]=255
[IO.File]::WriteAllBytes($malformed,$bytes)
$rejected=$false;try{& $tool -Action ValidateOnly -PlanPath $malformed | Out-Null}catch{$rejected=$true}
if(!$rejected){throw 'Malformed UTF-8 plan accepted'};$passed++
$rejected=$false;try{& $tool -OutputPath $first | Out-Null}catch{$rejected=$true}
if(!$rejected){throw 'Existing output overwritten'};$passed++
Write-Host "PASS: $passed fixed Orbit preparation cases; deterministic plan, fail-closed execution, bounded malformed inputs. No native process launched."
