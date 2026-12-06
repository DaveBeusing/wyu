param(
    [ValidateSet('Create','ValidateOnly','Preflight','Execute')][string]$Action = 'Create',
    [string]$PlanPath,
    [string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$fixtureIds = @('surface','ascent','horizon','orbit','return','landing','extreme-relief','rapid-camera-turns',
    'camera-cuts','terrain-edits','rebases','saturated-uploads','handoff','recovery')
$metricNames = @('submittedTriangles','visibleGroups','rejectedGroups','drawCalls','cpuVisibilityNs','cpuSubmissionNs',
    'cpuFrameP50Ns','cpuFrameP95Ns','cpuFrameP99Ns','gpuFrameP50Ns','gpuFrameP95Ns','gpuFrameP99Ns',
    'uploadedBytes','residentBytes','retainedBytes','movementHolds','presentEndpoint','physicalDisplayEndpoint','visualEquivalence')
function Require([bool]$Condition, [string]$Message) { if (!$Condition) { throw "Invalid fixed Orbit plan: $Message" } }
function Test-SemanticEquality($Left, $Right) {
    $leftNode=[System.Text.Json.Nodes.JsonNode]::Parse((ConvertTo-Json -InputObject $Left -Depth 30 -Compress))
    $rightNode=[System.Text.Json.Nodes.JsonNode]::Parse((ConvertTo-Json -InputObject $Right -Depth 30 -Compress))
    return [System.Text.Json.Nodes.JsonNode]::DeepEquals($leftNode,$rightNode)
}
function New-Plan {
    $fixtures = @(); $runs = @(); $i = 0
    foreach ($id in $fixtureIds) {
        $phase = if ($i -lt 6) { $id } else { @('horizon','orbit','orbit','surface','orbit','return','handoff','recovery')[$i-6] }
        $radius = @(1.0005,1.02,1.15,2.0,1.15,1.0005,2.0,2.0,2.0,1.0005,2.0,1.15,1.02,1.0005)[$i]
        $camera = [ordered]@{ coordinateSystem='canonical-planet-radii'; position=@($radius,0.0,0.0);
            target=@(0.0,0.0,0.0); up=@(0.0,0.0,1.0); verticalFovRadians=1.05;
            scenario=$id; placement='requested descriptor; resolve and freeze verified runtime pose before execution'; keyframeTicks=@(0,1000,1999); keyframeYawRadians=@(0.0,0.0,0.0) }
        # Aim the nominal horizon fixture at the unit-sphere tangent, not its centre.
        # Runtime qualification still has to resolve/freeze a relief-aware authoritative pose.
        if ($id -eq 'horizon') { $camera.target=@((1.0/$radius),([Math]::Sqrt(1.0-1.0/($radius*$radius))),0.0) }
        if ($id -eq 'rapid-camera-turns') { $camera.keyframeYawRadians=@(0.0,3.141592653589793,-3.141592653589793) }
        if ($id -eq 'camera-cuts') { $camera.keyframeYawRadians=@(0.0,3.141592653589793,0.0) }
        $fixtures += [ordered]@{ id=$id; phase=$phase; kind=if($i-lt 6){'route-phase'}else{'adversarial-control'};
            quality='fixed-level-2'; camera=$camera; perturbation=[ordered]@{ seed=1701+$i;
                reliefOffsetMeters=if($id-eq'extreme-relief'){240}else{0};
                editState=if($id-eq'terrain-edits'){'cave-tunnel-large-removal-and-stale-certificate'}else{'unchanged'};
                rebaseMeters=if($id-eq'rebases'){@(8192,-4096,128)}else{@(0,0,0)};
                coverage=if($id-eq'recovery'){'missing-then-restored'}else{'complete-requested'};
                eventTicks=@(500,1000,1500); turnPeriodFrames=if($id-eq'rapid-camera-turns'){8}else{0};
                cutPositionRadii=if($id-eq'camera-cuts'){@(-$radius,0.0,0.0)}else{@($radius,0.0,0.0)};
                heldUploadFrames=if($id-eq'saturated-uploads'){256}else{0};
                editRequests=if($id-eq'terrain-edits'){@(
                    [ordered]@{kind='remove-sphere';localCenterMeters=@(0,0,-8);radiusMeters=4},
                    [ordered]@{kind='remove-capsule';localStartMeters=@(-8,0,-8);localEndMeters=@(8,0,-8);radiusMeters=1},
                    [ordered]@{kind='remove-sphere';localCenterMeters=@(24,0,-12);radiusMeters=8})}else{@()};
                proofStates=if($id-eq'terrain-edits'){@('current-before-edit','stale-revision','opening','missing-bounds','incomplete-coverage')}else{@('current-requested')};
                uploadState=if($id-eq'saturated-uploads'){'saturated'}else{'normal'} } }
        foreach ($seed in @(42,20261111)) { foreach ($comparison in @('A-B','A-C')) { foreach ($pair in 1..5) {
            $candidate=$comparison.Substring(2,1); $order=if($pair%2){@('A',$candidate)}else{@($candidate,'A')}
            foreach($arm in $order) { $runs += [ordered]@{ id="$id-$seed-$comparison-$pair-$arm";fixture=$id;seed=$seed;
                comparison=$comparison;pair=$pair;arm=$arm;warmupFrames=256;measuredFrames=2000 } }
        } } }
        $i++
    }
    $metrics=[ordered]@{}; foreach($name in $metricNames){$metrics[$name]=[ordered]@{value=$null;unavailableReason='NOT RUN: installed capture prerequisites are not satisfied'}}
    return [ordered]@{ schema='wyu.fixed-orbit-preparation.v1';purpose='PREPARATION_ONLY';nativeExecutorImplemented=$false;
        sourceBaseline=[ordered]@{groundwork='915cdde64c62f0c9349320851f7fece8c27ee853';wyu='b830ce4bec2c8e9a09bacdbccc9ddeabdb59255c'};
        quality=[ordered]@{id='fixed-level-2';level=2;trianglesIncludingMarker=49154;tiles=96;resolution=@(1920,1080);
            canonicalSampling='unchanged';materialEvaluation='unchanged';collisionAuthority='published-volumetric-terrain';adaptiveLod=$false};
        variants=@([ordered]@{id='A';terrainMeshes=2;terrainGroups=$null;frustum='existing-two-mesh-policy';horizon=$false},
            [ordered]@{id='B';terrainMeshes=$null;terrainGroups=96;frustum='disabled';horizon=$false},
            [ordered]@{id='C';terrainMeshes=$null;terrainGroups=96;frustum='conservative';horizon=$true});
        fixtures=$fixtures;runs=$runs;metrics=$metrics;
        binding=[ordered]@{availablePackage='0.1.0-dev.47511523128.1';candidateEngine=$null;candidateManifestSha256=$null;
            candidateWyu=$null;installerSha256=$null;payloadManifestSha256=$null;hardwareDriverSettings=$null;
            canonicalGeometryMaterialDigest=$null;authoritativeOccluderProof=$null;displayMeasurementMethod=$null};
        requirements=[ordered]@{minimumOrbitTriangleReduction=0.20;cpuP95RatioMaximum=1.0;gpuP95RatioMaximum=1.0;
            cpuP99RatioMaximum=1.02;gpuP99RatioMaximum=1.02;falseRejections=0;additionalMovementHolds=0;visualRegressions=0};
        stretch=[ordered]@{orbitTriangleReductionRange=@(0.40,0.50);orbitGpuFrameImprovement=0.10;bindingAcceptance=$false};
        protocol=[ordered]@{pairedRuns=5;measuredFramesPerArm=2000;warmupFramesPerArm=256;
            comparisons=@('A-B','A-C');quantile='empirical nearest rank';partitionBy=@('fixture','seed','comparison','pair','arm');
            poolAcrossPhases=$false;poolAcrossSeeds=$false;retain='all warmups, raw frames, failures, exclusions and complete-pair denominators';
            cameraStatus='deterministic requested fixture descriptors; runtime camera receipts still required';
            endpoints='CPU observations, GPU timestamps, DXGI Present and physical display remain separate'};
        blockers=@([ordered]@{id='r09';status='CHANGES REQUIRED';reason='Current full R09 matrix retains 134.6177 ms and 72.4709 ms against the unchanged 50 ms limit'},
            [ordered]@{id='unculled-B';status='PASSED';reason='Verified immutable master package exposes the explicit no-frustum API; grouped-unculled production probe confirms B policy at fixed canonical quality'},
            [ordered]@{id='opaque-proof';status='BLOCKED';reason='No authoritative current-world opaque-volume proof producer; requested horizon mode must fail open'},
            [ordered]@{id='phase-capture';status='BLOCKED';reason='Existing held collector offers 400..1000 frames in three views; 2000-frame full-phase collector is not yet available'},
            [ordered]@{id='metrics';status='BLOCKED';reason='Actual group/draw/triangle costs, GPU frame and physical display evidence require matching installed collectors'},
            [ordered]@{id='candidate-binding';status='BLOCKED';reason='Freeze and verify the exact candidate package, installer, payload, hardware, driver, quality and fixtures after prerequisites pass'}) }
}
function Read-Plan([string]$Path) {
    Require (![string]::IsNullOrWhiteSpace($Path)) 'PlanPath is required'
    $stream=[IO.FileStream]::new([IO.Path]::GetFullPath($Path),[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
    try {
        $length=$stream.Length
        Require ($length -gt 0 -and $length -le 1048576) 'input exceeds the 1 MiB plan bound'
        $bytes=[byte[]]::new([int]$length)
        $stream.ReadExactly($bytes,0,$bytes.Length)
        Require ($stream.ReadByte() -eq -1) 'input changed while reading'
        $json=[Text.UTF8Encoding]::new($false,$true).GetString($bytes)
        return ConvertFrom-Json -InputObject $json -AsHashtable -Depth 30
    } finally { $stream.Dispose() }
}
function Validate-Plan($P) {
    Require ($P.schema -ceq 'wyu.fixed-orbit-preparation.v1' -and $P.purpose -ceq 'PREPARATION_ONLY') 'schema/purpose'
    Require ($P.nativeExecutorImplemented -is [bool] -and !$P.nativeExecutorImplemented) 'this revision has no native executor'
    Require ($P.sourceBaseline.groundwork -ceq '915cdde64c62f0c9349320851f7fece8c27ee853' -and $P.sourceBaseline.wyu -ceq 'b830ce4bec2c8e9a09bacdbccc9ddeabdb59255c') 'source baseline identity'
    Require ($P.quality.id -ceq 'fixed-level-2' -and $P.quality.level -eq 2 -and $P.quality.trianglesIncludingMarker -eq 49154 -and $P.quality.tiles -eq 96 -and
        ($P.quality.resolution -join ',') -ceq '1920,1080' -and !$P.quality.adaptiveLod -and
        $P.quality.canonicalSampling -ceq 'unchanged' -and $P.quality.materialEvaluation -ceq 'unchanged' -and
        $P.quality.collisionAuthority -ceq 'published-volumetric-terrain') 'fixed canonical quality'
    Require ($P.quality.adaptiveLod -is [bool] -and $P.stretch.bindingAcceptance -is [bool] -and $P.protocol.poolAcrossPhases -is [bool] -and $P.protocol.poolAcrossSeeds -is [bool]) 'boolean field types'
    foreach($variant in $P.variants) { Require ($variant.horizon -is [bool]) 'horizon flag must be a boolean' }
    Require ($P.variants.Count -eq 3 -and ($P.variants.id -join ',') -ceq 'A,B,C' -and
        $P.variants[0].terrainMeshes -eq 2 -and !$P.variants[0].horizon -and $P.variants[0].frustum -ceq 'existing-two-mesh-policy' -and
        $P.variants[1].frustum -ceq 'disabled' -and !$P.variants[1].horizon -and $P.variants[1].terrainGroups -eq 96 -and
        $P.variants[2].frustum -ceq 'conservative' -and $P.variants[2].horizon -and $P.variants[2].terrainGroups -eq 96) 'A/B/C culling separation'
    Require ($P.fixtures.Count -eq 14 -and ($P.fixtures.id -join ',') -ceq ($fixtureIds -join ',')) 'fixture coverage/order'
    $expected=New-Plan; $fixtureIndex=0
    foreach($f in $P.fixtures) {
        Require ($f.phase -ceq $expected.fixtures[$fixtureIndex].phase -and $f.kind -ceq $expected.fixtures[$fixtureIndex].kind -and $f.camera.scenario -ceq $f.id) 'phase/scenario classification'
        Require (Test-SemanticEquality $f.camera $expected.fixtures[$fixtureIndex].camera) 'camera descriptor changed'
        Require (Test-SemanticEquality $f.perturbation $expected.fixtures[$fixtureIndex].perturbation) 'scenario perturbation changed'
        $fixtureIndex++
        Require ($f.id -cmatch '^[a-z][a-z-]{0,40}$' -and $f.quality -ceq $P.quality.id) 'unsafe fixture ID or unequal quality'
        Require ($f.camera.coordinateSystem -ceq 'canonical-planet-radii' -and $f.camera.position.Count -eq 3 -and
            $f.camera.target.Count -eq 3 -and $f.camera.up.Count -eq 3) 'camera coordinates'
        foreach($n in @($f.camera.position)+@($f.camera.target)+@($f.camera.up)+@($f.camera.keyframeYawRadians)+@($f.perturbation.rebaseMeters)+@($f.perturbation.cutPositionRadii)+@($f.camera.verticalFovRadians)) {
            Require (($n -is [int] -or $n -is [long] -or $n -is [double]) -and [double]::IsFinite([double]$n) -and [Math]::Abs([double]$n) -le 16384) 'nonfinite or over-cap fixture coordinate'
        }
        Require ($f.camera.verticalFovRadians -gt 0 -and $f.camera.verticalFovRadians -lt 3.1416 -and
            ($f.camera.keyframeTicks -join ',') -ceq '0,1000,1999') 'camera keyframe/FOV'
    }
    Require ($P.runs.Count -eq 560) 'bounded run count'
    for($i=0;$i-lt 560;$i++) { foreach($field in @('id','fixture','seed','comparison','pair','arm','warmupFrames','measuredFrames')) {
        Require ([string]$P.runs[$i][$field] -ceq [string]$expected.runs[$i][$field]) "run identity/order/count mismatch at $i/$field"
    } }
    foreach($field in $expected.requirements.Keys) { Require ($P.requirements[$field] -eq $expected.requirements[$field]) "approved gate changed: $field" }
    Require (!$P.stretch.bindingAcceptance -and $P.stretch.orbitTriangleReductionRange.Count -eq 2 -and $P.stretch.orbitTriangleReductionRange[0] -eq 0.40 -and $P.stretch.orbitTriangleReductionRange[1] -eq 0.50 -and
        $P.stretch.orbitGpuFrameImprovement -eq 0.10) 'stretch goals must remain separate'
    Require (Test-SemanticEquality $P.protocol $expected.protocol) 'protocol semantics/denominators/endpoints changed'
    Require ($P.metrics.Count -eq $metricNames.Count) 'metric coverage'
    foreach($name in $metricNames) { Require ($P.metrics.Contains($name) -and $null -eq $P.metrics[$name].value -and
        ![string]::IsNullOrWhiteSpace($P.metrics[$name].unavailableReason)) "missing/unavailable metric must not be fabricated: $name" }
    Require ($P.binding.availablePackage -ceq '0.1.0-dev.47511523128.1') 'available baseline package identity'
    foreach($name in @('candidateEngine','candidateManifestSha256','candidateWyu','installerSha256','payloadManifestSha256',
        'hardwareDriverSettings','canonicalGeometryMaterialDigest','authoritativeOccluderProof','displayMeasurementMethod')) {
        Require ($P.binding.Contains($name) -and $null -eq $P.binding[$name]) "candidate binding is not qualified here: $name"
    }
    Require ($P.blockers.Count -eq 6) 'prerequisite blocker coverage'
    for($i=0;$i-lt 6;$i++) { Require ($P.blockers[$i].id -ceq $expected.blockers[$i].id -and
        $P.blockers[$i].status -ceq $expected.blockers[$i].status -and ![string]::IsNullOrWhiteSpace($P.blockers[$i].reason)) 'missing or incorrectly cleared prerequisite' }
}
$plan=if($Action-eq'Create'){New-Plan}else{Read-Plan $PlanPath}
Validate-Plan $plan
if($OutputPath) {
    Require ($Action -eq 'Create') 'OutputPath only applies to Create'
    $absolute=[IO.Path]::GetFullPath($OutputPath); Require (!(Test-Path -LiteralPath $absolute)) 'output already exists'
    $parent=Split-Path -Parent $absolute; if(!(Test-Path -LiteralPath $parent)){New-Item -ItemType Directory -Path $parent | Out-Null}
    $json=($plan | ConvertTo-Json -Depth 30).Replace("`r`n","`n")+"`n"
    $bytes=[Text.UTF8Encoding]::new($false).GetBytes($json)
    $output=[IO.FileStream]::new($absolute,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try { $output.Write($bytes,0,$bytes.Length) } finally { $output.Dispose() }
}
if($Action-eq'Execute'){throw 'BLOCKED: preparation-only tool has no native executor; recorded prerequisites must pass through separately reviewed integration and installed capture.'}
[pscustomobject]@{validation='PASSED';execution='BLOCKED';purpose='PREPARATION_ONLY';fixtures=14;measuredArmRuns=560;
    measuredFramesPerArm=2000;blockers=$plan.blockers;output=if($OutputPath){[IO.Path]::GetFullPath($OutputPath)}else{$null}}
