using System.Security.Cryptography;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // One edit and one movement only. All native work remains under the existing opt-in host deadline.
    private async Task RunR1EditWalkingProofAsync(VolumeStreamingCoordinator terrain,ProceduralRenderHost renderHost,
        PlanetWalkState state,CancellationToken token)
    {
        var fixture=Program.R1EditWalkingFixture ?? throw new InvalidOperationException("Missing isolated edit fixture.");
        var artifacts=Path.GetFullPath(@"D:\ChatGPT\GroundworkEngine\artifacts");
        CheckConstructionProof(fixture.StartsWith(artifacts+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
            "edit proof requires an independent artifact copy, never a user world");
        var saved=slot?.Checkpoint ?? throw new InvalidOperationException("Edit proof requires a loaded fixture.");
        var id=saved.Operation.SlotId.ToString("N");
        string[] durable=["wyu-planet-playtest.fixture","wyu76-construction-motion.fixture",
            $"test-worlds/v2/{id}.wyu",$"test-worlds/v2/{id}/volume.a",$"test-worlds/v2/{id}/volume.b",$"test-worlds/v2/{id}/volume.reservation"];
        var beforeFiles=FileHashes();
        Console.WriteLine("R1-EDIT-INPUTS "+JsonSerializer.Serialize(new{stage="before-edit",files=durable,hashes=beforeFiles}));
        LatticeCoordinate? witnessNeighbor=null;
        var priorHook=_editStageForProof;
        CheckConstructionProof(priorHook is null,"edit proof cannot replace another owner's hook");
        Exception? primaryFailure=null;
        BarrierStamp? openMovementTick=null;
        try
        {
            var building=(ReadInventory() ?? throw new InvalidOperationException("Missing construction fixture.")).Construction;
            CheckConstructionProof(Connected && Descriptor.Seed==8 && building.Anchors.Length==1 && building.Blocks.Length==2,
                "edit proof needs the existing seed8 connected construction fixture");
            var collision=Collision(building);
            var frame=building.Anchors[0].Frame;
            var local=frame.ToLocal(state.Position);
            CheckConstructionProof(Within(local.X,.125)&&Within(local.Y,.25)&&Within(local.Z,.125)&&Dot(state.Heading,frame.XAxis)>.999&&
                building.Blocks.Count(b=>b is {Type:ConstructionBlockType.Long,X:0,Y:0,Z:0,Orientation:0})==1&&
                building.Blocks.Count(b=>b is {Type:ConstructionBlockType.Cube,X:2,Y:1,Z:0,Orientation:0})==1,
                "edit proof must use the exact floor/wall/start control");
            var initialPresent=await PresentR1WalkingPoseAsync(terrain,renderHost,state,token).ConfigureAwait(false);
            var old=_published;
            var rootBefore=_ports.Committed.Read().Root;
            CheckConstructionProof(rootBefore is VolumeWorldRoot {Player:{ } player} && SameState(player,state),"fixture player authority mismatch");
            var target=FindWitness();
            var densityBefore=Density(target);
            var neighborPoint=witnessNeighbor ?? throw new InvalidOperationException("Missing boundary neighbor.");
            var neighborBefore=Density(neighborPoint);
            var oldOverlay=Overlay();
            var sealedObserved=false;var heldObserved=false;
            ExceptionDispatchInfo? deferredStageFailure=null;
            _editStageForProof=stage=>
            {
                // Generating runs after ExecuteTerrainAsync starts: observation must never unwind its owner.
                if(deferredStageFailure is not null)return;
                try
                {
                    var before=_ports.Committed.Read();
                    CheckConstructionProof(ReferenceEquals(rootBefore,before.Root) && before.Root is VolumeWorldRoot {Player:{ } actor} && SameState(actor,state) &&
                        ((VolumeWorldRoot)before.Root).Terrain==old,"edit changed the old player/terrain before publication");
                    if(stage==TerrainEditStage.Sealed)sealedObserved=true;
                    if(stage==TerrainEditStage.Generating)
                    {
                        heldObserved=true;
                        CheckConstructionProof(terrain.Statistics.MovementHeld,"generation must hold movement pending publication/presentation");
                        var refused=terrain.TryPlanMovement(state,1,0,VolumeWalkingPolicy.ExactSlide,out var status,VolumeQueryLimits.Default);
                        var after=_ports.Committed.Read();
                        Console.WriteLine("R1-EDIT-HELD "+JsonSerializer.Serialize(new{stage=stage.ToString(),status=status.ToString(),
                            draft=refused?.Result,old,view=terrain.View,limits=VolumeQueryLimits.Default}));
                        CheckConstructionProof(refused is null && status==VolumeQueryStatus.CoverageUnavailable &&
                            ReferenceEquals(before.Root,after.Root)&&before.Stamp==after.Stamp,"pending edit must refuse movement without changing authority");
                    }
                }
                catch(Exception stageFailure)
                {
                    deferredStageFailure ??= ExceptionDispatchInfo.Capture(stageFailure);
                }
            };
            TerrainPublicationOutcome outcome;
            try
            {
                outcome=await EditAsync(terrain,renderHost.Active,state,target,VolumeBrushOperation.Remove,0,token).ConfigureAwait(false);
            }
            catch
            {
                // Independent edit/generation failure remains primary; keep any observed stage failure secondary.
                if(deferredStageFailure is not null)
                {
                    try {Console.Error.WriteLine("R1 deferred edit-stage observation also failed: "+deferredStageFailure.SourceException);}
                    catch { /* Preserve the independent EditAsync exception. */ }
                }
                throw;
            }
            _editStageForProof=priorHook;
            // EditAsync has now awaited/settled its own generation. Fail before any further proof steps or PASS.
            deferredStageFailure?.Throw();
            CheckConstructionProof(outcome==TerrainPublicationOutcome.Presented && sealedObserved && heldObserved &&
                _published.TerrainRevision==old.TerrainRevision+1 && _published.Generation>old.Generation &&
                _published.View==terrain.View && _published.View.View>old.View.View,"edit requires actual new revision/generation/view publication");
            var densityAfter=Density(target);
            var neighborAfter=Density(neighborPoint);
            CheckConstructionProof(densityBefore<0 && neighborBefore>0 && densityAfter>0 && neighborAfter>0 && !oldOverlay.AsSpan().SequenceEqual(Overlay()),
                "real occupied boundary vertex must change sign and overlay, not just receive a receipt");
            var editPresent=await PresentR1WalkingPoseAsync(terrain,renderHost,state,token).ConfigureAwait(false);
            CheckConstructionProof(editPresent>initialPresent,"edited generation requires a fresh native pose frame");
            var begin=await BeginAsync(token).ConfigureAwait(false);openMovementTick=begin;terrain.BeginTick(begin);
            CheckConstructionProof(!terrain.Statistics.MovementHeld,"movement must reopen at the next admitted BeginTick");
            var planningBefore=_ports.Committed.Read();
            var(production,productionStatus,exact,exactStatus)=PlanR1WalkingAttempt(terrain,state,collision,1,"native-edit-publication");
            var planningAfter=_ports.Committed.Read();
            CheckConstructionProof(ReferenceEquals(planningBefore.Root,planningAfter.Root)&&planningBefore.Stamp==planningAfter.Stamp &&
                productionStatus==VolumeQueryStatus.Clear&&production is not null&&exactStatus==VolumeQueryStatus.Clear&&exact is not null,
                "post-edit planners must answer without mutating authority");
            VerifyR1DiagnosticClearance(terrain,collision,frame,production!.Result.State,"edit-production-control");
            VerifyR1DiagnosticClearance(terrain,collision,frame,exact!.Result.State,"edit-exact-control");
            // The existing commit helper owns sealing from here; do not retry an uncertain sealed cut.
            openMovementTick=null;
            var committed=(await CommitConstructionMotionAsync(terrain,production!,token).ConfigureAwait(false)).State;
            var movementPresent=await PresentR1WalkingPoseAsync(terrain,renderHost,committed,token).ConfigureAwait(false);
            CheckConstructionProof(movementPresent>editPresent,"committed movement needs a fresh native pose frame");
            Console.WriteLine("R1-EDIT-RESULT "+JsonSerializer.Serialize(new{target,witnessNeighbor,densityBefore,densityAfter,neighborBefore,neighborAfter,old,current=_published,
                initialPresent,editPresent,movementPresent,committed,productionStatus=productionStatus.ToString(),exactStatus=exactStatus.ToString(),
                caveLimits=CaveQueries,exactLimits=VolumeQueryLimits.Default,save="NOT RUN",forcedFallback="NOT RUN",initialOverlap="NOT RUN"}));
        }
        catch(Exception error)
        {
            primaryFailure=error;
            if(openMovementTick is { } owned)
            {
                try
                {
                    if(_ports.Committed.Read().Stamp==owned)
                    {
                        openMovementTick=null;
                        Finish(await SealAsync(BarrierKind.CommitResults,token).ConfigureAwait(false));
                    }
                }
                catch(Exception cleanup)
                {
                    try {Console.Error.WriteLine("R1 edit movement cut cleanup also failed: "+cleanup);}
                    catch { /* Preserve the original failure. */ }
                }
            }
            throw;
        }
        finally
        {
            _editStageForProof=priorHook;
            try
            {
                var afterFiles=FileHashes();
                Console.WriteLine("R1-EDIT-INPUTS "+JsonSerializer.Serialize(new{stage="after-edit",files=durable,hashes=afterFiles}));
                CheckConstructionProof(beforeFiles.SequenceEqual(afterFiles),"six durable fixture inputs changed despite no Save");
            }
            catch(Exception hashFailure) when(primaryFailure is not null)
            {
                try {Console.Error.WriteLine("R1 edit durable-input verification also failed: "+hashFailure);}
                catch { /* Preserve the original failure. */ }
            }
        }
        Console.WriteLine("PASS R1 one real density edit/publication and one cave production movement; no broader native qualification.");

        LatticeCoordinate FindWitness()
        {
            using var lease=terrain.TryRead() ?? throw new InvalidOperationException("No edit witness coverage.");
            var origin=Descriptor.SampleAt(state.Position).Vertex;
            // Same finite entrance witness domain as EditedCheckpointProof; one case, not a seed survey.
            for(var x=-12;x<=-2;x++)for(var y=-18;y<=8;y++)for(var z=-10;z<=10;z++)
            {
                token.ThrowIfCancellationRequested();
                var p=new LatticeCoordinate(origin.X+x,origin.Y+y,origin.Z+z);
                if(!lease.TryReadDensity(new(Descriptor.WorldId,Descriptor.PlanetId,p),out var d)||d>=0)continue;
                foreach(var q in new[]{p with {X=p.X+1},p with {X=p.X-1},p with {Y=p.Y+1},p with {Y=p.Y-1},p with {Z=p.Z+1},p with {Z=p.Z-1}})
                    if(lease.TryReadDensity(new(Descriptor.WorldId,Descriptor.PlanetId,q),out var neighbor)&&neighbor>0)
                    {
                        witnessNeighbor=q;
                        return p;
                    }
            }
            throw new InvalidOperationException("No bounded actual solid/air boundary witness; no edit attempted.");
        }
        long Density(LatticeCoordinate p)
        {
            using var lease=terrain.TryRead() ?? throw new InvalidOperationException("Missing edit density read.");
            if(!lease.TryReadDensity(new(Descriptor.WorldId,Descriptor.PlanetId,p),out var d))throw new InvalidOperationException("Density outside coverage.");
            return d;
        }
        byte[] Overlay()
        {
            using var lease=terrain.TryRead() ?? throw new InvalidOperationException("Missing overlay read.");
            var bytes=new byte[lease.EditOverlayBytes];
            CheckConstructionProof(lease.TryWriteEditOverlay(bytes,out var written)&&written==bytes.Length,"overlay read failed");
            return bytes;
        }
        string[] FileHashes()=>durable.Select(relative=>
        {
            var path=Path.GetFullPath(Path.Combine(fixture,relative));
            CheckConstructionProof(path.StartsWith(fixture+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"fixture path escaped");
            var info=new FileInfo(path);
            for(FileSystemInfo? entry=info;entry is not null;entry=entry is FileInfo file?file.Directory:((DirectoryInfo)entry).Parent)
                CheckConstructionProof((entry.Attributes&FileAttributes.ReparsePoint)==0,"reparse fixture refused");
            CheckConstructionProof(info.Length<=4*1024*1024,"fixture input exceeds bounded hash allowance");
            using var stream=File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }).ToArray();
    }
}
