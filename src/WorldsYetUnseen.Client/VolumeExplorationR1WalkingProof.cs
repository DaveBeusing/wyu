using System.Text.Json;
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
            var production=CaveTerrain.TryPlanMovement(terrain,state,step==0?0:1,0,out var productionStatus,collision.Query);
            var exact=terrain.TryPlanMovementWithStaticObstacles(state,step==0?0:1,0,collision.Query,
                VolumeWalkingPolicy.ExactSlide,out var status,VolumeQueryLimits.Default);
            CheckConstructionProof(productionStatus==VolumeQueryStatus.Clear && production is not null &&
                status==VolumeQueryStatus.Clear && exact is { Result.Grounded:true },"both planners require confirmed support and coverage");
            Console.WriteLine("R1-WALKING-CONTROL "+JsonSerializer.Serialize(new{step,productionStatus=productionStatus.ToString(),
                result=production!.Result,limits=CaveQueries,adapter="cave-production",fallbackExercised="not asserted"}));
            state=(await CommitConstructionMotionAsync(terrain,exact!,token).ConfigureAwait(false)).State;
            CheckConstructionProof(frame.ToLocal(state.Position).X+PlanetSurfaceWalker.BodyRadius<=.50001,
                "exact movement must not penetrate the wall");
            present=await PresentR1WalkingPoseAsync(terrain,renderHost,state,token).ConfigureAwait(false);
            Write(step==0?"floor":"wall",previous,state,status,present,true);
        }
        CheckConstructionProof(frame.ToLocal(state.Position).X>start.X,"wall approach must include actual travel");
        var prior=terrain.View.Frame;
        CheckConstructionProof(prior.TryRebase(Add(state.Position,Scale(frame.XAxis,24)),out var rebased),"R1 must force rebase");
        CheckConstructionProof(await LoadAsync(terrain,renderHost.Active,state.Position,state.Heading,rebased,token).ConfigureAwait(false)
            ==TerrainPublicationOutcome.Presented && terrain.View.Frame.Origin!=prior.Origin,"rebased terrain must be presented");
        present=await PresentR1WalkingPoseAsync(terrain,renderHost,state,token).ConfigureAwait(false);
        var rebaseBegin=await BeginAsync(token).ConfigureAwait(false);terrain.BeginTick(rebaseBegin);
        var repeated=terrain.TryPlanMovementWithStaticObstacles(state,1,0,collision.Query,
            VolumeWalkingPolicy.ExactSlide,out var repeatedStatus,VolumeQueryLimits.Default);
        CheckConstructionProof(repeatedStatus==VolumeQueryStatus.Clear && repeated is { Result.Grounded:true } &&
            repeated.Result.State.Position==state.Position,"rebased wall must retain the blocked pose");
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
