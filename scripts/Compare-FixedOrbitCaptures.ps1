param([Parameter(Mandatory)][string]$ManifestPath, [Parameter(Mandatory)][string]$PlanPath, [string]$OutputPath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
function Require([bool]$Condition,[string]$Message) { if(!$Condition){throw "Invalid fixed Orbit capture: $Message"} }
function Read-Bounded([string]$Path,[int]$Limit) {
    $stream=[IO.FileStream]::new($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        Require ($stream.Length -gt 0 -and $stream.Length -le $Limit) 'file byte bound'
        $bytes=[byte[]]::new([int]$stream.Length);$stream.ReadExactly($bytes,0,$bytes.Length)
        Require ($stream.ReadByte() -eq -1) 'file grew while reading'
        return ,$bytes
    } finally {$stream.Dispose()}
}
function Text([byte[]]$Bytes) { return [Text.UTF8Encoding]::new($false,$true).GetString($Bytes).TrimStart([char]0xFEFF) }
function Hash([byte[]]$Bytes) { return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Bytes)) }
function Digest($Value) { return ($Value -is [string] -and $Value -cmatch '^[A-Fa-f0-9]{64}$') }
function Raw-File($File,[string]$Root) {
    Require ($File.name -is [string] -and $File.name -cmatch '^[A-Za-z0-9][A-Za-z0-9_.-]{0,100}$' -and !$File.name.Contains('..') -and (Digest $File.sha256)) 'unsafe raw artifact reference'
    $path=Join-Path $Root $File.name
    Require (!((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint)) 'linked raw artifact'
    $bytes=Read-Bounded $path 4194304
    Require ((Hash $bytes) -ieq $File.sha256) 'raw artifact hash mismatch'
    return ,$bytes
}
function Quantiles($Values) {
    if($Values.Count -eq 0){return $null}
    $sorted=$Values.ToArray();[Array]::Sort($sorted)
    return [ordered]@{p50=$sorted[[int][Math]::Ceiling(.50*$sorted.Length)-1];p95=$sorted[[int][Math]::Ceiling(.95*$sorted.Length)-1];p99=$sorted[[int][Math]::Ceiling(.99*$sorted.Length)-1]}
}
# Keep semantic validation and the hashed plan snapshot under the same read lock.
$absolutePlan=[IO.Path]::GetFullPath($PlanPath)
$planGuard=[IO.FileStream]::new($absolutePlan,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
try{
    $null=& (Join-Path $PSScriptRoot 'New-FixedOrbitQualificationPlan.ps1') -Action ValidateOnly -PlanPath $absolutePlan
    $planBytes=Read-Bounded $absolutePlan 1048576
}finally{$planGuard.Dispose()}
$plan=(Text $planBytes) | ConvertFrom-Json -AsHashtable -Depth 30
Require ($plan.schema -ceq 'wyu.fixed-orbit-preparation.v1' -and $plan.purpose -ceq 'PREPARATION_ONLY') 'plan schema'
$manifestBytes=Read-Bounded ([IO.Path]::GetFullPath($ManifestPath)) 1048576
$m=(Text $manifestBytes) | ConvertFrom-Json -AsHashtable -Depth 30
Require ($m.schema -ceq 'wyu.fixed-orbit-captures.v1' -and (Digest $m.planSha256) -and $m.planSha256 -ieq (Hash $planBytes)) 'manifest/plan identity'
$fixture=@($plan.fixtures | Where-Object id -CEQ $m.fixture)
Require ($fixture.Count -eq 1 -and $m.phase -ceq $fixture[0].phase -and $m.seed -in @(42,20261111) -and $m.comparison -cin @('A-B','A-C','A-A')) 'fixture/phase/seed/comparison partition'
Require ($m.binding.engineCommit -cmatch '^[A-Fa-f0-9]{40}$' -and $m.binding.wyuCommit -cmatch '^[A-Fa-f0-9]{40}$' -and $m.binding.packageVersion -cmatch '^0\.1\.0-dev\.[0-9]+\.[0-9]+$') 'exact source/package identity'
$bindingNames=@('packageManifestSha256','installerSha256','payloadSha256','hardwareDriverSettingsSha256','collectorSha256','cameraSha256','materialSha256','canonicalGeometrySha256')
foreach($name in $bindingNames){Require ($m.binding.Contains($name) -and (Digest $m.binding[$name])) "missing binding $name"}
Require ($m.binding.quality -ceq 'fixed-level-2' -and $m.binding.clockUnit -ceq 'nanoseconds' -and $m.binding.cpuFrameMetric -ceq 'elapsed-host-frame' -and $m.binding.gpuFrameMetric -ceq 'gpu-timestamp-frame') 'quality/metric/clock domain'
Require ($m.runs.Count -eq 10 -and $m.attempts.Count -le 64) 'bounded five-pair denominator'
# A-A is the repeated-baseline noise control (owner decision 21 December 2026): its second arm is A2.
$root=Split-Path -Parent ([IO.Path]::GetFullPath($ManifestPath));$control=$m.comparison -ceq 'A-A';$candidate=if($control){'A2'}else{$m.comparison.Substring(2,1)}
$seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$rawNames=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$unavailable=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$failures=[Collections.Generic.List[string]]::new();$results=@()
$header='frame,kind,cpuFrameNs,gpuFrameNs,submittedTriangles,visibleGroups,rejectedGroups,drawCalls,cpuVisibilityNs,cpuSubmissionNs,uploadedBytes,residentBytes,retainedBytes,movementHolds,falseRejections,visualRegressions'
$columns=$header.Split(',');$holdsColumn=[Array]::IndexOf($columns,'movementHolds')
$floatStyle=[Globalization.NumberStyles]::Float;$invariant=[Globalization.CultureInfo]::InvariantCulture
foreach($attempt in $m.attempts){Require ($attempt.outcome -cin @('failed','excluded') -and ![string]::IsNullOrWhiteSpace($attempt.reason)) 'attempt outcome/reason';$null=Raw-File $attempt.raw $root}
foreach($run in $m.runs) {
    Require ($run.fixture -ceq $m.fixture -and $run.phase -ceq $m.phase -and $run.seed -eq $m.seed -and $run.comparison -ceq $m.comparison) 'mixed run partition'
    Require ($run.pair -in 1..5 -and $run.arm -cin @('A',$candidate) -and $seen.Add("$($run.pair)/$($run.arm)")) 'missing or duplicate pair/arm'
    Require ($run.warmupFrames -eq 256 -and $run.measuredFrames -ge 2000 -and $run.measuredFrames -le 4096) 'warmup/measurement count'
    $expectedOrder=if($run.pair%2){@('A',$candidate)}else{@($candidate,'A')}
    Require ($run.order -eq [Array]::IndexOf($expectedOrder,$run.arm)) 'paired arm order'
    Require ($run.binding -is [System.Collections.IDictionary]) 'run binding'
    foreach($name in @('engineCommit','wyuCommit','packageVersion','quality','clockUnit','cpuFrameMetric','gpuFrameMetric')+$bindingNames){Require ($run.binding[$name] -ceq $m.binding[$name]) "mixed arm binding $name"}
    Require ($run.render.frustum -is [bool] -and $run.render.horizonAdmitted -is [bool]) 'actual rendering flags'
    if($run.arm -ceq 'A' -or $run.arm -ceq 'A2'){Require ($run.render['terrainMeshes'] -eq 2 -and $run.render.frustum -and !$run.render.horizonAdmitted) 'A must use the existing two-mesh path'}
    else{Require ($run.render['terrainGroups'] -eq 96 -and ($run.render.frustum -eq ($candidate -eq 'C')) -and ($run.render.horizonAdmitted -eq ($candidate -eq 'C'))) 'B/C actual culling policy'}
    if($run.arm -eq 'C'){
        Require ($run.render.proof.world -is [string] -and [guid]::Parse($run.render.proof.world) -ne [guid]::Empty -and $run.render.proof.epoch -gt 0 -and $run.render.proof.epoch -eq $run.render.proof.currentEpoch -and $run.render.proof.revision -eq $run.render.proof.currentRevision -and $run.render.proof.authoritative -is [bool] -and $run.render.proof.authoritative) 'stale or absent C proof declaration'
    }
    Require ($rawNames.Add($run.raw.name)) 'reused measured capture file'
    $raw=Raw-File $run.raw $root;$text=Text $raw
    Require (($text -split "`n",2)[0].TrimEnd("`r") -ceq $header) 'CSV schema'
    Require (!$text.Contains('"') -and !$text.Contains([char]0)) 'quoted/multiline CSV fields are unsupported'
    $reader=[IO.StringReader]::new($text);$rows=[Collections.Generic.List[string[]]]::new()
    try{while($null-ne($line=$reader.ReadLine())){$fields=$line.Split(',');if($rows.Count-ge 4353 -or $line.Length-gt 512 -or $fields.Length-ne 16){Require $false 'CSV row/field bounds'};$rows.Add($fields)}}finally{$reader.Dispose()}
    $rows.RemoveAt(0)
    Require ($rows.Count -eq $run.warmupFrames+$run.measuredFrames -and $rows.Count -le 4352) 'CSV frame denominator'
    # Each comparison reads over 300,000 numbers. A function call per number would dominate its run time, so this loop has none.
    $samples=@{};foreach($column in 2..4){$samples[$column]=[Collections.Generic.List[double]]::new($run.measuredFrames)}
    $peaks=[double[]]::new(16);$missing=[bool[]]::new(16);$totalHolds=0.0;$n=0.0
    for($i=0;$i-lt $rows.Count;$i++){
        $fields=$rows[$i];$measured=$i-ge 256
        if($fields[0] -cne [string]$i -or $fields[1] -cne $(if($measured){'measured'}else{'warmup'})){Require $false 'duplicate/out-of-order frame or mixed warmup'}
        for($column=2;$column-lt 16;$column++){
            $value=$fields[$column]
            if([string]::IsNullOrWhiteSpace($value)){if($measured){$missing[$column]=$true};continue}
            # Columns 2 and 3 are the CPU and GPU durations, which must be positive.
            if(![double]::TryParse($value,$floatStyle,$invariant,[ref]$n) -or ![double]::IsFinite($n) -or $n-lt 0 -or $n-gt 1e15 -or ($column-lt 4 -and $n-eq 0)){Require $false 'nonfinite, negative, zero duration or over-cap number'}
            if(!$measured){continue}
            if($column-lt 5){$samples[$column].Add($n);continue}
            if($n-gt $peaks[$column]){$peaks[$column]=$n}
            if($column-eq $holdsColumn){$totalHolds+=$n}
        }
    }
    $cpu=$samples[2];$gpu=$samples[3];$triangles=$samples[4]
    $maxima=[ordered]@{};for($column=5;$column-lt 16;$column++){$maxima[$columns[$column]]=$peaks[$column]}
    for($column=2;$column-lt 16;$column++){if($missing[$column]){$null=$unavailable.Add($columns[$column])}}
    # Observed failures remain failures even if another measured counter sample is missing.
    foreach($name in @('falseRejections','visualRegressions')){if($maxima[$name]-gt 0){$failures.Add("pair $($run.pair)/$($run.arm): $name")}}
    for($column=5;$column-lt 16;$column++){if($missing[$column]){$maxima[$columns[$column]]=$null}};if($missing[$holdsColumn]){$totalHolds=$null}
    foreach($endpoint in @('present','physicalDisplay')){
        if(!$run.endpoints.Contains($endpoint) -or $null-eq$run.endpoints[$endpoint]){$null=$unavailable.Add($endpoint);continue}
        Require ($run.endpoints[$endpoint].kind -ceq $(if($endpoint-eq'present'){'DXGI-Present'}else{'physical-display'})) 'conflated endpoints'
        $null=Raw-File $run.endpoints[$endpoint].receipt $root
    }
    $results+= [pscustomobject]@{pair=[int]$run.pair;arm=$run.arm;raw=$run.raw;measuredFrames=$run.measuredFrames;cpu=if($cpu.Count-eq$run.measuredFrames){Quantiles $cpu}else{$null};gpu=if($gpu.Count-eq$run.measuredFrames){Quantiles $gpu}else{$null};meanSubmittedTriangles=if($triangles.Count-eq$run.measuredFrames){($triangles|Measure-Object -Average).Average}else{$null};observedMaxima=$maxima;totalMovementHolds=$totalHolds}
}
$pairs=@()
foreach($pair in 1..5){
    $a=@($results|Where-Object{ $_.pair-eq$pair -and $_.arm-eq'A' });$b=@($results|Where-Object{ $_.pair-eq$pair -and $_.arm-eq$candidate })
    Require ($a.Count-eq 1 -and $b.Count-eq 1 -and $a[0].measuredFrames-eq$b[0].measuredFrames) 'complete matched pair'
    $ratios=[ordered]@{}
    foreach($metric in @('cpu','gpu')){foreach($tail in @('p95','p99')){
        $key="$metric$tail";$ratios[$key]=$null
        if($null-ne$a[0].$metric -and $null-ne$b[0].$metric){$ratio=$b[0].$metric[$tail]/$a[0].$metric[$tail];$ratios[$key]=$ratio}
    }}
    $reduction=$null
    if($null-ne$a[0].meanSubmittedTriangles -and $null-ne$b[0].meanSubmittedTriangles){Require ($a[0].meanSubmittedTriangles-gt 0) 'zero baseline triangles';$reduction=1-$b[0].meanSubmittedTriangles/$a[0].meanSubmittedTriangles;if($m.fixture-ceq'orbit' -and $candidate-eq'C' -and $b[0].meanSubmittedTriangles-gt 0.8*$a[0].meanSubmittedTriangles){$failures.Add("pair $pair Orbit triangle reduction below 20%")}}
    if(!$control -and $fixture[0].kind-ceq'route-phase' -and $null-ne$b[0].totalMovementHolds -and $null-ne$a[0].totalMovementHolds -and $b[0].totalMovementHolds-gt$a[0].totalMovementHolds){$failures.Add("pair $pair added normal-route movement holds")}
    $pairs+= [ordered]@{pair=$pair;ratios=$ratios;orbitTriangleReduction=$reduction}
}
# Owner decisions (21 December 2026): p95 and p99 are decided on the median of the five per-pair ratios, so
# one noisy pair cannot decide alone. The A-A control of 21 December measured CPU p99 pair ratios of 0.936-1.034
# for identical arms. Unavailable ratios keep the median unavailable.
$medians=[ordered]@{}
foreach($key in @('cpup95','gpup95','cpup99','gpup99')){
    $values=@($pairs|ForEach-Object{$_.ratios[$key]}|Where-Object{$null-ne$_})
    $medians[$key]=if($values.Count-eq 5){@($values|Sort-Object)[2]}else{$null}
    $limit=if($key.EndsWith('p95')){1.0}else{1.02}
    if(!$control -and $null-ne$medians[$key] -and $medians[$key]-gt $limit){$failures.Add("median $key ratio $($medians[$key]) exceeds $limit")}
}
$result=[ordered]@{schema='wyu.fixed-orbit-statistics.v1';statistics=if($failures.Count){'CHANGES REQUIRED'}elseif($unavailable.Count){'BLOCKED'}else{'PASSED'};qualification='BLOCKED';runtimeImplementation226='NO-GO';fixture=$m.fixture;phase=$m.phase;seed=$m.seed;comparison=$m.comparison;control=$control;decisionRule=if($control){'A-A noise control: ratios are reported, no ratio limit applies'}else{'median of five pair ratios: p95 <= 1.00, p99 <= 1.02'};medianRatios=$medians;planSha256=(Hash $planBytes);manifestSha256=(Hash $manifestBytes);measuredArms=10;pairs=$pairs;arms=$results;unavailable=@($unavailable|Sort-Object);failures=@($failures);declaredExcludedAttempts=$m.attempts.Count;attempts=$m.attempts;limitations=@('Hashes establish file integrity, not capture authenticity or complete attempt disclosure.','This tool has no approved capture/provenance, R09-clearance or authoritative proof verifier; overall qualification is always BLOCKED.','No workloads are launched. Statistics remain partitioned by fixture/phase/seed/comparison/pair/arm; no warmup or excluded values enter quantiles.','Present receipts and physical-display evidence are independently bound declarations, not GPU/CPU timing samples.','An A-A control reports the measured paired noise only; it is not candidate evidence and cannot pass or relax a candidate limit.')}
if($OutputPath){$path=[IO.Path]::GetFullPath($OutputPath);$json=($result|ConvertTo-Json -Depth 25).Replace("`r`n","`n")+"`n";$file=[IO.FileStream]::new($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None);try{$bytes=[Text.UTF8Encoding]::new($false).GetBytes($json);$file.Write($bytes,0,$bytes.Length)}finally{$file.Dispose()}}
[pscustomobject]$result
