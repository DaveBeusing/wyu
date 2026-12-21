Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$root=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) ('Temp/wyu-fixed-orbit-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $root
$comparator=Join-Path $PSScriptRoot 'Compare-FixedOrbitCaptures.ps1'
$utf8=[Text.UTF8Encoding]::new($false)
$checks=0
function Check([bool]$Condition,[string]$Message){if(!$Condition){throw "Synthetic capture test failed: $Message"};$script:checks++}
function Save($Value){[IO.File]::WriteAllText((Join-Path $root 'capture.json'),($Value|ConvertTo-Json -Depth 30),$utf8)}
function Clone($Value){return ($Value|ConvertTo-Json -Depth 30|ConvertFrom-Json -AsHashtable -Depth 30)}
function File-Ref([string]$Name){return @{name=$Name;sha256=(Get-FileHash -LiteralPath (Join-Path $root $Name) -Algorithm SHA256).Hash}}
function Evaluate($Value){Save $Value;return (& $comparator -ManifestPath (Join-Path $root 'capture.json') -PlanPath (Join-Path $root 'plan.json'))}
function Reject($Value,[string]$Expected){$caught=$false;try{$null=Evaluate $Value}catch{if($_.Exception.Message-notlike "*$Expected*"){throw};$caught=$true};Check $caught "expected rejection: $Expected"}
function Rewrite-Raw($Value,[int]$Run,[scriptblock]$Change){$path=Join-Path $root $Value.runs[$Run].raw.name;$text=[IO.File]::ReadAllText($path);[IO.File]::WriteAllText($path,(& $Change $text),$utf8);$Value.runs[$Run].raw=File-Ref $Value.runs[$Run].raw.name}
try {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../docs/qualification/fixed-orbit-reference/fixture-plan.json') -Destination (Join-Path $root 'plan.json')
    $planHash=(Get-FileHash -LiteralPath (Join-Path $root 'plan.json')).Hash
    $binding=@{engineCommit=('a'*40);wyuCommit=('b'*40);packageVersion='0.1.0-dev.1.1';quality='fixed-level-2';clockUnit='nanoseconds';cpuFrameMetric='elapsed-host-frame';gpuFrameMetric='gpu-timestamp-frame'}
    foreach($name in @('packageManifestSha256','installerSha256','payloadSha256','hardwareDriverSettingsSha256','collectorSha256','cameraSha256','materialSha256','canonicalGeometrySha256')){$binding[$name]='c'*64}
    [IO.File]::WriteAllText((Join-Path $root 'present.txt'),'SYNTHETIC DXGI receipt - no hardware evidence',$utf8)
    [IO.File]::WriteAllText((Join-Path $root 'physical.txt'),'SYNTHETIC physical-display receipt - no hardware evidence',$utf8)
    $endpoints=@{present=@{kind='DXGI-Present';receipt=(File-Ref 'present.txt')};physicalDisplay=@{kind='physical-display';receipt=(File-Ref 'physical.txt')}}
    $header='frame,kind,cpuFrameNs,gpuFrameNs,submittedTriangles,visibleGroups,rejectedGroups,drawCalls,cpuVisibilityNs,cpuSubmissionNs,uploadedBytes,residentBytes,retainedBytes,movementHolds,falseRejections,visualRegressions'
    $m=@{schema='wyu.fixed-orbit-captures.v1';planSha256=$planHash;fixture='orbit';phase='orbit';seed=42;comparison='A-C';binding=$binding;runs=@();attempts=@()}
    foreach($pair in 1..5){foreach($arm in @('A','C')){
        $rawName="pair-$pair-$arm.csv";$rows=[Text.StringBuilder]::new();$null=$rows.AppendLine($header)
        $tri=if($arm-eq'A'){100000}else{80000}
        for($i=0;$i-lt 2256;$i++){$kind=if($i-lt 256){'warmup'}else{'measured'};$null=$rows.AppendLine("$i,$kind,1000000,2000000,$tri,76,20,77,100,200,0,1024,0,0,0,0")}
        [IO.File]::WriteAllText((Join-Path $root $rawName),$rows.ToString(),$utf8)
        $order=if($pair%2){[int]($arm-ne'A')}else{[int]($arm-eq'A')}
        $render=if($arm-eq'A'){@{terrainMeshes=2;frustum=$true;horizonAdmitted=$false}}else{@{terrainGroups=96;frustum=$true;horizonAdmitted=$true;proof=@{world='11111111-2222-3333-4444-555555555555';epoch=1;currentEpoch=1;revision=1;currentRevision=1;authoritative=$true}}}
        $m.runs+=@{fixture='orbit';phase='orbit';seed=42;comparison='A-C';pair=$pair;arm=$arm;order=$order;warmupFrames=256;measuredFrames=2000;binding=(Clone $binding);render=$render;raw=(File-Ref $rawName);endpoints=(Clone $endpoints)}
    }}
    $original=@{};foreach($r in $m.runs){$original[$r.raw.name]=[IO.File]::ReadAllText((Join-Path $root $r.raw.name))}
    function Reset-Raw {foreach($name in $original.Keys){[IO.File]::WriteAllText((Join-Path $root $name),$original[$name],$utf8)}}
    $result=Evaluate $m
    Check ($result.statistics-eq'PASSED' -and $result.qualification-eq'BLOCKED' -and $result.pairs.Count-eq 5) 'synthetic statistics never qualify hardware'
    Check ($result.arms[0].cpu.p50-eq 1000000 -and $result.arms[0].gpu.p99-eq 2000000) 'nearest-rank quantiles'
    $x=Clone $m;$x.runs[0].render.frustum=$false;Reject $x 'existing two-mesh path'
    $x=Clone $m;Rewrite-Raw $x 0 {param($s)[regex]::Replace($s,'(?m)^([0-9]+),warmup,[^\r\n]+',('$1,warmup,1000000,2000000,100000'+(','*11)))};$result=Evaluate $x;Check ($result.statistics-eq'PASSED' -and $result.arms[0].observedMaxima.drawCalls-eq 77 -and $result.unavailable.Count-eq 0) 'warmup-only missing counters do not contaminate measured statistics';Reset-Raw
    $x=Clone $m;Rewrite-Raw $x 0 {param($s)$s.Replace('0,warmup,1000000,2000000,100000,76,','0,warmup,1000000,2000000,100000,-1,')};Reject $x 'nonfinite, negative';Reset-Raw
    $x=Clone $m;$x.runs[1].raw.sha256='d'*64;Reject $x 'hash mismatch'
    $x=Clone $m;$x.runs[0].raw.name='../escape.csv';Reject $x 'unsafe raw artifact'
    $x=Clone $m;$x.runs=$x.runs[0..8];Reject $x 'five-pair denominator'
    $x=Clone $m;$x.runs[1].arm='A';Reject $x 'duplicate pair/arm'
    $x=Clone $m;$x.runs[0].phase='surface';Reject $x 'mixed run partition'
    $x=Clone $m;$x.runs[0].seed=20261111;Reject $x 'mixed run partition'
    $x=Clone $m;$x.runs[0].measuredFrames=1999;Reject $x 'measurement count'
    $x=Clone $m;$x.runs[1].render.proof.currentRevision=2;Reject $x 'stale or absent'
    $x=Clone $m;$x.runs[0].binding.collectorSha256='d'*64;Reject $x 'mixed arm binding'
    $x=Clone $m;Rewrite-Raw $x 0 {param($s)$s.Replace('256,measured,','255,measured,')};Reject $x 'duplicate/out-of-order';Reset-Raw
    $x=Clone $m;Rewrite-Raw $x 0 {param($s)$s.Replace(',2000000,',',0,')};Reject $x 'zero duration';Reset-Raw
    $x=Clone $m;Rewrite-Raw $x 0 {param($s)$s.Replace(',2000000,',',NaN,')};Reject $x 'nonfinite';Reset-Raw
    $x=Clone $m;Rewrite-Raw $x 0 {param($s)$s.Replace(',2000000,',',,')};$result=Evaluate $x;Check ($result.statistics-eq'BLOCKED' -and $null-eq$result.arms[0].gpu) 'missing GPU is unavailable, not zero';Reset-Raw
    # Exactly 40/2000 high samples place the p99 in the tail while leaving p95 unchanged.
    $x=Clone $m;foreach($idx in @(1,3,5,7,9)){Rewrite-Raw $x $idx {param($s)[regex]::Replace($s,'(?m)^(22(?:1[6-9]|[2-4][0-9]|5[0-5])),measured,1000000,','$1,measured,1020000,')}}
    $result=Evaluate $x;Check ($result.statistics-eq'PASSED' -and $result.pairs[0].ratios.cpup99-eq 1.02) 'p99 +2% equality passes without relaxing p95'
    # p99 is also decided on the median of the five pair ratios (owner decision 21 December 2026).
    Rewrite-Raw $x 1 {param($s)$s.Replace(',1020000,',',1020001,')};$result=Evaluate $x;Check ($result.statistics-eq'PASSED' -and $result.pairs[0].ratios.cpup99-gt 1.02 -and $result.medianRatios.cpup99-eq 1.02) 'one pair above +2% p99 does not decide alone'
    Rewrite-Raw $x 3 {param($s)$s.Replace(',1020000,',',1020001,')};$result=Evaluate $x;Check ($result.statistics-eq'PASSED') 'two of five pairs above +2% p99 keep the median'
    Rewrite-Raw $x 5 {param($s)$s.Replace(',1020000,',',1020001,')};$result=Evaluate $x;Check ($result.statistics-eq'CHANGES REQUIRED' -and $result.medianRatios.cpup99-gt 1.02) 'median p99 above +2% fails';Reset-Raw
    # p95 is decided on the median of the five pair ratios (owner decision 21 December 2026).
    $x=Clone $m;Rewrite-Raw $x 1 {param($s)$s.Replace(',1000000,',',1000001,')};$result=Evaluate $x;Check ($result.statistics-eq'PASSED' -and $result.pairs[0].ratios.cpup95-gt 1 -and $result.medianRatios.cpup95-eq 1) 'one noisy pair does not decide p95 alone';Reset-Raw
    $x=Clone $m;foreach($idx in @(1,3)){Rewrite-Raw $x $idx {param($s)$s.Replace(',1000000,',',1000001,')}};$result=Evaluate $x;Check ($result.statistics-eq'PASSED') 'two of five regressed pairs keep the median';Reset-Raw
    $x=Clone $m;foreach($idx in @(1,3,5)){Rewrite-Raw $x $idx {param($s)$s.Replace(',1000000,',',1000001,')}};$result=Evaluate $x;Check ($result.statistics-eq'CHANGES REQUIRED' -and $result.medianRatios.cpup95-gt 1) 'median p95 regression fails';Reset-Raw
    $x=Clone $m;foreach($idx in @(1,3,5)){Rewrite-Raw $x $idx {param($s)$s.Replace(',2000000,',',2000001,')}};$result=Evaluate $x;Check ($result.statistics-eq'CHANGES REQUIRED' -and $result.medianRatios.gpup95-gt 1) 'median GPU p95 regression fails';Reset-Raw
    $x=Clone $m;$x.runs[1].arm='A2';Reject $x 'missing or duplicate pair/arm'
    # The A-A control reuses the A path in both arms and reports noise without a ratio verdict.
    $x=Clone $m;$x.comparison='A-A';foreach($r in $x.runs){$r.comparison='A-A';if($r.arm-eq'C'){$r.arm='A2';$r.render=@{terrainMeshes=2;frustum=$true;horizonAdmitted=$false};Rewrite-Raw $x ([Array]::IndexOf($x.runs,$r)) {param($s)$s.Replace(',80000,',',100000,').Replace(',1000000,',',1100000,')}}}
    $result=Evaluate $x;Check ($result.statistics-eq'PASSED' -and $result.control -and $result.medianRatios.cpup95-eq 1.1 -and $result.pairs[0].ratios.cpup99-eq 1.1) 'A-A control reports ratios without a verdict'
    $x.runs[1].render=@{terrainGroups=96;frustum=$true;horizonAdmitted=$true};Reject $x 'existing two-mesh path';Reset-Raw
    $x=Clone $m;Rewrite-Raw $x 1 {param($s)$s.Replace(',1000000,',',900000,').Replace('2255,measured,900000,','2255,measured,2000000,').Replace('2254,measured,900000,','2254,measured,2000000,')};# two samples do not reach p99: explicit rank semantics
    $result=Evaluate $x;Check ($result.statistics-eq'PASSED') 'outliers below nearest-rank p99 population are not p99';Reset-Raw
    $x=Clone $m;foreach($idx in @(1,3,5)){Rewrite-Raw $x $idx {param($s)[regex]::Replace($s.Replace(',1000000,',',900000,'),'(?m)^(22(?:1[6-9]|[2-4][0-9]|5[0-5])),measured,900000,','$1,measured,1100000,')}};$result=Evaluate $x;Check ($result.statistics-eq'CHANGES REQUIRED' -and $result.medianRatios.cpup95-lt 1) 'faster p50/p95 cannot hide a failing p99 median';Reset-Raw
    $x=Clone $m;Rewrite-Raw $x 1 {param($s)$s.Replace(',0,0,0'+[Environment]::NewLine,',0,1,0'+[Environment]::NewLine)};$result=Evaluate $x;Check ($result.statistics-eq'CHANGES REQUIRED') 'false rejections fail';Reset-Raw
    $x=Clone $m;Rewrite-Raw $x 1 {param($s)$s.Replace(',0,0,0'+[Environment]::NewLine,',0,1,0'+[Environment]::NewLine).Replace('256,measured,1000000,2000000,80000,76,20,77,100,200,0,1024,0,0,1,0','256,measured,1000000,2000000,80000,76,20,77,100,200,0,1024,0,0,,0')};$result=Evaluate $x;Check ($result.statistics-eq'CHANGES REQUIRED' -and $null-eq$result.arms[1].observedMaxima.falseRejections -and $result.unavailable-contains'falseRejections') 'positive measured false rejection cannot be erased by another missing counter';Reset-Raw
    $x=Clone $m;$x.comparison='A-B';foreach($r in $x.runs){$r.comparison='A-B';if($r.arm-eq'C'){$r.arm='B';$r.render=@{terrainGroups=96;frustum=$false;horizonAdmitted=$false};Rewrite-Raw $x ([Array]::IndexOf($x.runs,$r)) {param($s)$s.Replace(',80000,',',100000,')}}}
    $result=Evaluate $x;Check ($result.statistics-eq'PASSED') 'unculled B has no 20% triangle gate'
    $x.runs[1].render.frustum=$true;Reject $x 'actual culling policy';Reset-Raw
    $x=Clone $m;$x.fixture='surface';$x.phase='surface';foreach($r in $x.runs){$r.fixture='surface';$r.phase='surface'};Rewrite-Raw $x 1 {param($s)$s.Replace(',0,0,0'+[Environment]::NewLine,',1,0,0'+[Environment]::NewLine)};$result=Evaluate $x;Check ($result.statistics-eq'CHANGES REQUIRED') 'additional normal-route holds fail';Reset-Raw
    $x=Clone $m;$x.runs[0].endpoints.physicalDisplay=$null;$result=Evaluate $x;Check ($result.statistics-eq'BLOCKED') 'missing physical endpoint is not inferred from Present'
    Write-Output "PASSED: $checks synthetic offline capture checks; no native/GPU evidence collected."
} finally {
    $resolved=[IO.Path]::GetFullPath($root);$temp=[IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Temp'))
    if(!$resolved.StartsWith($temp+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)){throw 'Refusing unsafe cleanup'}
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
