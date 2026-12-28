using System.Text.Json;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Explicit, isolated WARP functional evidence; not performance or physical-display qualification.
    private async Task RunR1WalkingProofAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        PlanetWalkState state, CancellationToken token)
    {
        if (Program.R1SavedOverlapFixture is not null)
        {
            await RunR1SavedOverlapProofAsync(terrain,renderHost,state,token).ConfigureAwait(false);
            return;
        }
        if (Program.R1EditWalkingFixture is not null)
        {
            await RunR1EditWalkingProofAsync(terrain,renderHost,state,token).ConfigureAwait(false);
            return;
        }
        CheckConstructionProof(Program.R1WalkingProofRequested && ConstructionRenderer is not null,
            "R1 requires its explicit CLI and construction receipts");
        var building = (ReadInventory() ?? throw new InvalidOperationException("R1 needs a construction fixture.")).Construction;
        CheckConstructionProof(building.Anchors.Length == 1 && building.Blocks.Length == 2,
            "R1 fixture requires one floor and one wall");
        var frame = building.Anchors[0].Frame;
        var floor = building.Blocks.Single(block => block.Type == ConstructionBlockType.Long);
        var wall = building.Blocks.Single(block => block.Type == ConstructionBlockType.Cube);
        var start = frame.ToLocal(state.Position);
        CheckConstructionProof(Within(start.X,.125) && Within(start.Y,.25) && Within(start.Z,.125) &&
            Dot(state.Heading,frame.XAxis)>.999 && floor is { X:0,Y:0,Z:0,Orientation:0 } &&
            wall is { X:2,Y:1,Z:0,Orientation:0 }, "R1 fixture pose and geometry must match the existing motion control");
        var collision = Collision(building);
        var present = await PresentR1WalkingPoseAsync(terrain,renderHost,state,token).ConfigureAwait(false);

        // Obtain genuine geometry-query refusals without publishing an overlapping/uncovered player.
        // Replaying them at the static callback boundary tests authority refusal, not pose admission.
        var overlap = collision.Query(CaveBody(frame.ToWorld(new(.625,.25,.125))),
            CaveBody(frame.ToWorld(new(.625,.25,.125))));
        CheckConstructionProof(overlap.Status==VolumeQueryStatus.InitialOverlap,"wall probe must actually overlap");
        var wallContact=collision.Query(CaveBody(state.Position),CaveBody(Add(state.Position,Scale(frame.XAxis,1))));
        CheckConstructionProof(wallContact.Status==VolumeQueryStatus.Contact,"wall corridor must produce actual Contact");
        Console.WriteLine("R1-WALKING-GEOMETRY "+JsonSerializer.Serialize(new{overlap,wallContact}));
        VolumeSweepResult uncovered;
        using(var lease=terrain.TryRead() ?? throw new InvalidOperationException("R1 has no terrain lease."))
            uncovered=lease.Sweep(CaveBody(Add(state.Position,new(1000,0,0))),default,CaveQueries);
        CheckConstructionProof(uncovered.Status==VolumeQueryStatus.CoverageUnavailable,"remote probe must be uncovered");
        foreach(var refusal in new[]{overlap,uncovered})
        {
            var begin=await BeginAsync(token).ConfigureAwait(false);terrain.BeginTick(begin);
            var root=_ports.Committed.Read().Root;
            var draft=terrain.TryPlanMovementWithStaticObstacles(state,1,0,(_,_)=>refusal,
                VolumeWalkingPolicy.ExactSlide,out var status,VolumeQueryLimits.Default);
            CheckConstructionProof(draft is null && status==refusal.Status &&
                ReferenceEquals(root,_ports.Committed.Read().Root),"refused callback cannot create or publish movement");
            Write("callback-refusal",state,state,status,present,false);
            Finish(await SealAsync(Groundwork.Core.BarrierKind.CommitResults,token).ConfigureAwait(false));
        }

        // Compare the actual cave production adapter and direct ExactSlide at the same admitted root.
        // A successful ordinary control does not claim the fallback was exercised.
        for(var step=0;step<13;step++)
        {
            var previous=state;
            var begin=await BeginAsync(token).ConfigureAwait(false);terrain.BeginTick(begin);
            var planningBefore=_ports.Committed.Read();
            var (production,productionStatus,exact,status)=PlanR1WalkingAttempt(terrain,state,collision,step,"native-warp");
            var planningAfter=_ports.Committed.Read();
            CheckConstructionProof(ReferenceEquals(planningBefore.Root,planningAfter.Root) && planningBefore.Stamp==planningAfter.Stamp,
                "R1 planning must preserve committed authority");
            CheckConstructionProof(productionStatus==VolumeQueryStatus.Clear && production is not null &&
                status==VolumeQueryStatus.Clear && exact is not null &&
                (step!=0 || exact.Result.Grounded && production.Result.Grounded),"both planners require answers; free floor requires grounding");
            VerifyR1DiagnosticClearance(terrain,collision,frame,production!.Result.State,$"native-control-{step}");
            VerifyR1DiagnosticClearance(terrain,collision,frame,exact!.Result.State,$"native-step-{step}");
            Console.WriteLine("R1-WALKING-CONTROL "+JsonSerializer.Serialize(new{step,productionStatus=productionStatus.ToString(),
                result=production!.Result,limits=CaveQueries,adapter="cave-production",fallbackExercised="not asserted"}));
            state=(await CommitConstructionMotionAsync(terrain,exact!,token).ConfigureAwait(false)).State;
            CheckConstructionProof(frame.ToLocal(state.Position).X+PlanetSurfaceWalker.BodyRadius<=.50001,
                "exact movement must not penetrate the wall");
            present=await PresentR1WalkingPoseAsync(terrain,renderHost,state,token).ConfigureAwait(false);
            Write(step==0?"floor":"wall",previous,state,status,present,true);
        }
        CheckConstructionProof(frame.ToLocal(state.Position).X>start.X,"wall approach must include actual travel");
        var comparisonBegin=await BeginAsync(token).ConfigureAwait(false);terrain.BeginTick(comparisonBegin);
        PlanetWalkResult expectedRebaseResult;
        VolumeQueryStatus comparisonStatus;
        var comparisonTickOpen=true;
        try
        {
            var comparisonBefore=_ports.Committed.Read();
            var comparison=terrain.TryPlanMovementWithStaticObstacles(state,1,0,collision.Query,
                VolumeWalkingPolicy.ExactSlide,out comparisonStatus,VolumeQueryLimits.Default);
            Console.WriteLine("R1-REBASE-COMPARISON "+JsonSerializer.Serialize(new{phase="before",input=state,
                status=comparisonStatus.ToString(),result=comparison?.Result,limits=VolumeQueryLimits.Default}));
            var comparisonAfter=_ports.Committed.Read();
            CheckConstructionProof(ReferenceEquals(comparisonBefore.Root,comparisonAfter.Root) && comparisonBefore.Stamp==comparisonAfter.Stamp &&
                comparisonStatus==VolumeQueryStatus.Clear && comparison is not null,"pre-rebase comparison requires an authoritative clear plan");
            VerifyR1DiagnosticClearance(terrain,collision,frame,comparison!.Result.State,"before-rebase");
            expectedRebaseResult=comparison!.Result;
            // Once sealing starts, never attempt to seal this cut a second time on failure.
            comparisonTickOpen=false;
            Finish(await SealAsync(BarrierKind.CommitResults,token).ConfigureAwait(false));
        }
        catch(Exception originalFailure)
        {
            if(comparisonTickOpen)
            {
                try
                {
                    if(_ports.Committed.Read().Stamp==comparisonBegin)
                    {
                        comparisonTickOpen=false;
                        Finish(await SealAsync(BarrierKind.CommitResults,token).ConfigureAwait(false));
                    }
                }
                catch(Exception cleanupFailure)
                {
                    try { Console.Error.WriteLine("R1 comparison tick cleanup also failed; preserving original failure: "+
                        originalFailure+"; cleanup: "+cleanupFailure); }
                    catch { /* Diagnostic output must not replace the original failure. */ }
                }
            }
            throw;
        }
        var prior=terrain.View.Frame;
        CheckConstructionProof(prior.TryRebase(Add(state.Position,Scale(frame.XAxis,24)),out var rebased),"R1 must force rebase");
        CheckConstructionProof(await LoadAsync(terrain,renderHost.Active,state.Position,state.Heading,rebased,token).ConfigureAwait(false)
            ==TerrainPublicationOutcome.Presented && terrain.View.Frame.Origin!=prior.Origin,"rebased terrain must be presented");
        present=await PresentR1WalkingPoseAsync(terrain,renderHost,state,token).ConfigureAwait(false);
        var rebaseBegin=await BeginAsync(token).ConfigureAwait(false);terrain.BeginTick(rebaseBegin);
        var repeatedBefore=_ports.Committed.Read();
        var repeated=terrain.TryPlanMovementWithStaticObstacles(state,1,0,collision.Query,
            VolumeWalkingPolicy.ExactSlide,out var repeatedStatus,VolumeQueryLimits.Default);
        Console.WriteLine("R1-REBASE-COMPARISON "+JsonSerializer.Serialize(new{phase="after",input=state,
            status=repeatedStatus.ToString(),result=repeated?.Result,limits=VolumeQueryLimits.Default}));
        var repeatedAfter=_ports.Committed.Read();
        CheckConstructionProof(ReferenceEquals(repeatedBefore.Root,repeatedAfter.Root) && repeatedBefore.Stamp==repeatedAfter.Stamp &&
            repeatedStatus==comparisonStatus && repeated is not null &&
            repeated.Result.Status==expectedRebaseResult.Status && repeated.Result.Grounded==expectedRebaseResult.Grounded &&
            SameState(repeated.Result.State,expectedRebaseResult.State),"rebase must preserve the same-input result bit-exactly");
        VerifyR1DiagnosticClearance(terrain,collision,frame,repeated!.Result.State,"after-rebase");
        var beforeRebaseStep=state;
        state=(await CommitConstructionMotionAsync(terrain,repeated!,token).ConfigureAwait(false)).State;
        present=await PresentR1WalkingPoseAsync(terrain,renderHost,state,token).ConfigureAwait(false);
        Write("rebase",beforeRebaseStep,state,repeatedStatus,present,true);
        Console.WriteLine("PASS R1 walking bounded WARP floor/wall/rebase and callback-refusal; terrain-density edit, forced production fallback, physical display and performance NOT RUN.");

        void Write(string stage,PlanetWalkState before,PlanetWalkState after,VolumeQueryStatus status,ulong sequence,bool committed)
        {
            Console.WriteLine("R1-WALKING "+JsonSerializer.Serialize(new{stage,before,after,status=status.ToString(),committed,
                requestedPresent=sequence,observedPresent=renderHost.Active.Read().LastPresentedSequence,terrain=_published,view=terrain.View,buildingRevision=building.Revision,
                limits=VolumeQueryLimits.Default,policy="ExactSlide",adapter="cave-production-control",nativeAdapter="warp"}));
        }
    }

    private async Task<ulong> PresentR1WalkingPoseAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        PlanetWalkState state, CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        await PresentConstructionProofAsync(terrain,renderHost,state,deadline.Token).ConfigureAwait(false);
        deadline.Token.ThrowIfCancellationRequested();
        var renderer=renderHost.Active;
        RequireHealthyRenderer(renderer.Read());
        var requested=++_sequence;
        RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation,requested,
            Camera(terrain.View,state.Position,state.Heading)));
        await WaitAsync(renderer,()=>renderer.Read().LastPresentedSequence>=requested,deadline.Token).ConfigureAwait(false);
        CheckConstructionProof(ReadHealthyRenderer(renderer).LastPresentedSequence>=requested,
            "R1 committed pose requires its own acknowledged camera frame");
        return requested;
    }
}

internal static partial class GameHost
{
    internal static int RunR1WalkingCpuProof(string fixture)=>RunR1WalkingCpuProofCore(fixture,false);
    internal static int RunR1WalkingContactCpuProof(string fixture)=>RunR1WalkingCpuProofCore(fixture,true);

    private static int RunR1WalkingCpuProofCore(string fixture,bool contact)
    {
        if(!Path.IsPathFullyQualified(fixture) || fixture.Length<3 || !char.IsAsciiLetter(fixture[0]) ||
            fixture[1]!=':' || fixture[2] is not ('\\' or '/'))
            throw new InvalidOperationException("CPU R1 requires a fully qualified local fixture; UNC and device paths are refused.");
        var root=Path.GetFullPath(fixture);
        for(var cursor=new DirectoryInfo(root);cursor is not null;cursor=cursor.Parent)
            if((cursor.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Reparse fixture refused.");
        if(!File.Exists(Path.Combine(root,"wyu-planet-playtest.fixture")) ||
            !File.Exists(Path.Combine(root,"wyu76-construction-motion.fixture")))
            throw new InvalidOperationException("Both construction fixture markers are required.");
        var v2=Path.Combine(root,"test-worlds","v2");
        var id=VolumeWorldSlot.List(v2).Single();
        using var slot=VolumeWorldSlot.Open(v2,id,out var status);
        if(status!=VolumeSlotStatus.Loaded || slot is null || slot.NeedsInventoryImport ||
            slot.Checkpoint is not { Player:not null } checkpoint || slot.Cave is not { } cave ||
            cave.Descriptor.Seed!=8 || cave.Descriptor.GeneratorVersion!=PlanetGeologyField.ConnectedGeneratorVersion ||
            checkpoint.Planet!=cave.Descriptor)
            throw new InvalidOperationException("CPU R1 requires the exact loaded seed8 connected fixture.");
        if(InventoryCheckpoint.Read(checkpoint,out var items,out var construction,out var landing,out _)!=SaveGameValidation.Valid ||
            items is null || construction is null || construction.Anchors.Length!=1 || construction.Blocks.Length!=2)
            throw new InvalidOperationException("CPU R1 game payload refused.");
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(60));
        return RunEditProofWorld(world=>VolumeExploration.RunR1WalkingCpu(world,slot,construction,cancel.Token,contact),
            checkpoint.Tick,world=>new CaveInventory(world,items,landing){Construction=construction});
    }
}

internal sealed partial class VolumeExploration
{
    private static (VolumeMovementDraft? Production,VolumeQueryStatus ProductionStatus,VolumeMovementDraft? Exact,VolumeQueryStatus ExactStatus)
        PlanR1WalkingAttempt(VolumeStreamingCoordinator terrain,PlanetWalkState state,ConstructionCollision collision,int step,string admission)
    {
        var callbacks=new List<object>(64);
        long callbackSeen=0,callbackSkipped=0;
        Func<VolumeCapsule,VolumeCapsule,VolumeSweepResult> Observe(string planner)=>(start,end)=>
        {
            var result=collision.Query(start,end);
            callbackSeen++;
            if(callbacks.Count<64)
                callbacks.Add(new{planner,start,end,status=result.Status.ToString(),result.Fraction,result.Normal});
            else callbackSkipped++;
            return result;
        };
        var production=CaveTerrain.TryPlanMovement(terrain,state,step==0?0:1,0,out var productionStatus,Observe("production"));
        var exact=terrain.TryPlanMovementWithStaticObstacles(state,step==0?0:1,0,Observe("exact"),
            VolumeWalkingPolicy.ExactSlide,out var exactStatus,VolumeQueryLimits.Default);
        Console.WriteLine("R1-WALKING-ATTEMPT "+JsonSerializer.Serialize(new{step,admission,state,forward=step==0?0:1,right=0,
            productionStatus=productionStatus.ToString(),production=production?.Result,productionLimits=CaveQueries,
            exactStatus=exactStatus.ToString(),exact=exact?.Result,exactLimits=VolumeQueryLimits.Default,
            movementHeld=terrain.Statistics.MovementHeld,view=terrain.View,callbackSeen,callbackStored=callbacks.Count,callbackSkipped,callbacks}));
        return(production,productionStatus,exact,exactStatus);
    }

    private void VerifyR1DiagnosticClearance(VolumeStreamingCoordinator terrain,ConstructionCollision collision,
        ConstructionFrame frame,PlanetWalkState pose,string phase)
    {
        static bool Finite(PlanetVector v)=>double.IsFinite(v.X)&&double.IsFinite(v.Y)&&double.IsFinite(v.Z);
        CheckConstructionProof(Finite(pose.Position)&&Finite(pose.Heading)&&Finite(pose.Velocity),"R1 result must be finite");
        var before=_ports.Committed.Read();
        using var lease=terrain.TryRead() ?? throw new InvalidOperationException("R1 diagnostic clearance has no terrain lease.");
        var body=ConstructionCollision.Body(pose);
        var terrainClearance=lease.Sweep(body,default,VolumeQueryLimits.Default);
        var staticClearance=collision.Query(body,body);
        var after=_ports.Committed.Read();
        Console.WriteLine("R1-DIAGNOSTIC-WORK "+JsonSerializer.Serialize(new{phase,pose,body,
            scope="separate zero-motion clearance; never fed into movement planning",
            terrainSweeps=1,staticSweeps=1,terrainLimits=VolumeQueryLimits.Default,
            staticBudget="unchanged ConstructionCollision sweep limits",
            terrainClearance,staticClearance,local=frame.ToLocal(pose.Position)}));
        CheckConstructionProof(ReferenceEquals(before.Root,after.Root)&&before.Stamp==after.Stamp,
            "diagnostic queries must preserve committed authority");
        CheckConstructionProof(terrainClearance.Status==VolumeQueryStatus.Clear && staticClearance.Status==VolumeQueryStatus.Clear &&
            frame.ToLocal(pose.Position).X+PlanetSurfaceWalker.BodyRadius<=.50001,
            "R1 pose must independently clear terrain and static collision and retain the wall boundary");
    }

    internal static async Task<int> RunR1WalkingCpu(WorldSafetyPorts world,VolumeWorldSlot slot,ConstructionState construction,CancellationToken token,bool contact=false)
    {
        var checkpoint=slot.Checkpoint!;
        var state=checkpoint.Player!.Value;
        using var exploration=new VolumeExploration(world,null,null!,null,null,slot,null,freeTestWorld:true){_tick=checkpoint.Tick};
        using var terrain=exploration.CreateTerrain();
        var selection=exploration.SelectTerrain(state.Position,state.Heading);
        CheckConstructionProof(selection.Minimum==new LatticeBrick(127,-1,-1) && selection.Width==4,"CPU R1 native selection mismatch");
        CheckConstructionProof(terrain.View.Frame.TryRebase(state.Position,out var frame) &&
            frame.Origin==new PlanetVector(4152,56,32) && frame.Revision==2,"CPU R1 native frame mismatch");
        var view=terrain.ChangeView(frame,1);
        CheckConstructionProof(view.View==2 && view.RendererEpoch==1 && terrain.ConfirmMask(view),"CPU R1 native view mismatch");
        CheckConstructionProof(terrain.TryStage(VolumeWorkClass.Movement,selection,0,1,exploration.MeshBytes,
            exploration.Charge(selection),exploration.Field,out var work)==VolumeAdmission.Accepted && work is not null,"CPU R1 terrain admission refused");
        using var owned=work!;
        CheckConstructionProof(owned.Execute(token),"CPU R1 terrain generation refused");
        _=await exploration.PublishLocalEditCpuWork(terrain,owned,view,token).ConfigureAwait(false);
        CheckConstructionProof(exploration._published.Generation==1 && exploration._published.TerrainRevision==1 &&
            exploration._published.PlanIdentity=="44a30ca6bdac78fa1db689c788deb38b1304e4d57a9a07c832a02dec4536c6f2",
            "CPU R1 must match the native plan identity");
        Console.WriteLine("R1 CPU setup PASSED; CPU registration acknowledgements only, no native presentation.");
        var collision=exploration.Collision(construction);
        var anchor=construction.Anchors[0].Frame;
        var local=anchor.ToLocal(state.Position);
        CheckConstructionProof(Within(local.X,.125) && Within(local.Y,.25) && Within(local.Z,.125) &&
            Dot(state.Heading,anchor.XAxis)>.999 &&
            construction.Blocks.Count(b=>b is {Type:ConstructionBlockType.Long,X:0,Y:0,Z:0,Orientation:0})==1 &&
            construction.Blocks.Count(b=>b is {Type:ConstructionBlockType.Cube,X:2,Y:1,Z:0,Orientation:0})==1,
            "CPU R1 requires exact native floor/wall geometry and start pose");
        // Separate fixed trajectory coverage; the original CPU entry remains exactly three attempts.
        var attempts=contact?14:3;
        for(var step=0;step<attempts;step++)
        {
            token.ThrowIfCancellationRequested();
            if(step>0){var begin=await exploration.BeginAsync(token).ConfigureAwait(false);terrain.BeginTick(begin);CheckConstructionProof(!terrain.Statistics.MovementHeld,"CPU R1 movement remains held after BeginTick");}
            if(step==2)
            {
                var expected=new PlanetWalkState(new(4149.991744342894,55.16128326050951,35.21476983249033),
                    new(-.008483702686367996,-.00011251037877551225,.999964006417303),
                    new(-.03375011725183619,-.0004475902157061943,3.9998575868068285));
                CheckConstructionProof(SameState(state,expected),"CPU R1 step2 is not bit-identical to last native committed pose");
            }
            if(contact && step==13)
            {
                var expectedContact=new PlanetWalkState(new(4149.99160655877,55.16128143194483,35.273089258679114),
                    new(-.008497751868230995,-.00011269711912300379,.9999638871042021),
                    new(-4.929858240544909E-08,-1.560089685270995E-07,6.044107927870546E-06));
                CheckConstructionProof(SameState(state,expectedContact),"CPU R1 contact input must match native e8 attempt13 bit-exactly");
            }
            var before=world.Publication.Committed.Read();
            var(production,productionStatus,exact,exactStatus)=PlanR1WalkingAttempt(terrain,state,collision,step,
                contact?"cpu-contact14-ack-NOT-native":"cpu-ack-NOT-native");
            var after=world.Publication.Committed.Read();
            CheckConstructionProof(ReferenceEquals(before.Root,after.Root) && before.Stamp==after.Stamp,"CPU R1 planning changed authority");
            if(productionStatus!=VolumeQueryStatus.Clear || production is null || exactStatus!=VolumeQueryStatus.Clear || exact is null ||
                (step==0 && (!exact.Result.Grounded || !production.Result.Grounded)))
            {
                exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults,token).ConfigureAwait(false));
                Console.WriteLine("R1 walking acceptance CHANGES REQUIRED; diagnostic retained; no native qualification.");
                return 1;
            }
            exploration.VerifyR1DiagnosticClearance(terrain,collision,anchor,production.Result.State,$"cpu-control-{step}");
            exploration.VerifyR1DiagnosticClearance(terrain,collision,anchor,exact.Result.State,$"cpu-step-{step}");
            state=(await exploration.CommitConstructionMotionAsync(terrain,exact,token).ConfigureAwait(false)).State;
        }
        Console.WriteLine(contact?"R1 CPU fourteen-attempt contact diagnostic PASSED; native walking acceptance remains OPEN.":
            "R1 CPU three-step diagnostic PASSED; native walking acceptance remains OPEN.");
        return 0;
    }
}
