using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private async Task RunR1SavedOverlapProofAsync(VolumeStreamingCoordinator terrain,ProceduralRenderHost renderHost,
        PlanetWalkState state,CancellationToken token)
    {
        var fixture=R1SavedOverlapInputs.CheckRoot(Program.R1SavedOverlapFixture!);
        R1SavedOverlapInputs.RequireMarker(fixture);
        var beforeFiles=R1SavedOverlapInputs.Hashes(fixture);
        Exception? primary=null;
        BarrierStamp? ownedTick=null;
        try
        {
            var checkpoint=slot?.Checkpoint ?? throw new InvalidOperationException("Overlap proof requires a loaded save.");
            var building=(ReadInventory() ?? throw new InvalidOperationException("Missing construction state.")).Construction;
            R1SavedOverlapInputs.RequireFixture(checkpoint,building);
            var expected=R1SavedOverlapInputs.OverlapPlayer(building);
            CheckConstructionProof(SameState(state,expected) && checkpoint.Player is { } saved && SameState(saved,state),
                "overlap actor must be the actually loaded saved player");
            var root=_ports.Committed.Read().Root;
            CheckConstructionProof(root is VolumeWorldRoot {Player:{ } actor} && SameState(actor,state),
                "overlap actor must match published Core authority, never a substituted query pose");
            var present=await PresentR1WalkingPoseAsync(terrain,renderHost,state,token).ConfigureAwait(false);
            var begin=await BeginAsync(token).ConfigureAwait(false);ownedTick=begin;terrain.BeginTick(begin);
            CheckConstructionProof(!terrain.Statistics.MovementHeld,"overlap proof needs admitted terrain, not a held generation");
            var before=_ports.Committed.Read();
            var collision=Collision(building);
            var callbacks=new List<object>(8);
            long seen=0,skipped=0;
            var productionOverlaps=0;var exactOverlaps=0;
            Func<VolumeCapsule,VolumeCapsule,VolumeSweepResult> Observe(string planner)=>(start,end)=>
            {
                var result=collision.Query(start,end); // Actual production caster; no replay or injected refusal.
                seen++;
                // The real walker constructs this stationary validation capsule from the supplied saved actor.
                // Do not impose bit identity with a separately normalized client-side capsule.
                if(start==end && result.Status==VolumeQueryStatus.InitialOverlap)
                {
                    if(planner=="cave-production")productionOverlaps++;
                    else exactOverlaps++;
                }
                if(callbacks.Count<8)callbacks.Add(new{planner,start,end,status=result.Status.ToString(),result.Fraction,result.Normal});
                else skipped++;
                return result;
            };
            var production=CaveTerrain.TryPlanMovement(terrain,state,1,0,out var productionStatus,Observe("cave-production"));
            var exact=terrain.TryPlanMovementWithStaticObstacles(state,1,0,Observe("exact"),
                VolumeWalkingPolicy.ExactSlide,out var exactStatus,VolumeQueryLimits.Default);
            var after=_ports.Committed.Read();
            Console.WriteLine("R1-SAVED-OVERLAP-ATTEMPT "+JsonSerializer.Serialize(new{state,present,terrain=_published,view=terrain.View,
                beforeStamp=before.Stamp,afterStamp=after.Stamp,rootUnchanged=ReferenceEquals(before.Root,after.Root),
                savedPlayer=checkpoint.Player,savedGeneration=checkpoint.Generation,savedTick=checkpoint.Tick,
                productionStatus=productionStatus.ToString(),production=production?.Result,
                exactStatus=exactStatus.ToString(),exact=exact?.Result,caveLimits=CaveQueries,exactLimits=VolumeQueryLimits.Default,
                seen,skipped,productionOverlaps,exactOverlaps,callbacks}));
            CheckConstructionProof(production is null && exact is null && productionStatus==VolumeQueryStatus.InitialOverlap &&
                exactStatus==VolumeQueryStatus.InitialOverlap && productionOverlaps>0 && exactOverlaps>0 &&
                ReferenceEquals(before.Root,after.Root) && before.Stamp==after.Stamp,
                "real saved overlap must refuse both planners without changing authority");
            ownedTick=null;
            Finish(await SealAsync(BarrierKind.CommitResults,token).ConfigureAwait(false));
        }
        catch(Exception error)
        {
            primary=error;
            if(ownedTick is { } owned)
            {
                try
                {
                    if(_ports.Committed.Read().Stamp==owned)
                    {
                        ownedTick=null;
                        Finish(await SealAsync(BarrierKind.CommitResults,token).ConfigureAwait(false));
                    }
                }
                catch(Exception cleanup)
                {
                    try {Console.Error.WriteLine("Overlap owned-tick cleanup also failed: "+cleanup);}
                    catch { /* Preserve primary failure. */ }
                }
            }
            throw;
        }
        finally
        {
            try
            {
                var afterFiles=R1SavedOverlapInputs.Hashes(fixture);
                Console.WriteLine("R1-SAVED-OVERLAP-INPUTS "+JsonSerializer.Serialize(new{beforeFiles,afterFiles}));
                CheckConstructionProof(beforeFiles.SequenceEqual(afterFiles),"overlap proof changed durable inputs without Save");
            }
            catch(Exception hashFailure) when(primary is not null)
            {
                try {Console.Error.WriteLine("Overlap input verification also failed: "+hashFailure);}
                catch { /* Preserve primary failure. */ }
            }
        }
        Console.WriteLine("PASS R1 saved construction overlap admitted and refused by real planners; no broader native qualification.");
    }
}

// Dedicated six-file fixture factory, not a save migration path. No Core/renderer/audio initialization.
internal static class R1SavedOverlapInputs
{
    private const string IdText="fa8933c222d14374aa0efd912ff380dd";
    private static readonly Guid Id=Guid.ParseExact(IdText,"N");
    private const string Marker="r1-saved-overlap.fixture";
    private const string MarkerText="WYU R1 SAVED CONSTRUCTION OVERLAP 1\n";
    private static readonly string[] Durable=["wyu-planet-playtest.fixture","wyu76-construction-motion.fixture",
        $"test-worlds/v2/{IdText}.wyu",$"test-worlds/v2/{IdText}/volume.a",$"test-worlds/v2/{IdText}/volume.b",
        $"test-worlds/v2/{IdText}/volume.reservation"];

    internal static int Create(string source,string destination)
    {
        source=CheckRoot(source);destination=CheckRoot(destination);
        if(Directory.Exists(destination)||File.Exists(destination)||source.StartsWith(destination+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||
            destination.StartsWith(source+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Factory requires a fresh, separate artifact root.");
        var original=Hashes(source);
        Directory.CreateDirectory(destination);
        foreach(var relative in Durable)
        {
            var path=Path.Combine(destination,relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(Path.Combine(source,relative),path,overwrite:false);
        }
        if(!original.SequenceEqual(Hashes(destination))||!original.SequenceEqual(Hashes(source)))
            throw new InvalidDataException("Six-file copy did not preserve source inputs.");
        VolumeCheckpoint[] cuts;
        PlanetWalkState overlap;
        var v2=Path.Combine(destination,"test-worlds","v2");
        using(var loaded=Open(v2))
        {
            var current=loaded.Checkpoint!;
            if(InventoryCheckpoint.Read(current,out _,out var building,out _,out _)!=SaveGameValidation.Valid||building is null)
                throw new InvalidDataException("Construction checkpoint refused.");
            RequireFixture(current,building);
            overlap=OverlapPlayer(building);
            cuts=[Read("volume.a"),Read("volume.b")];
            VolumeCheckpoint Read(string leaf)
            {
                var decoded=VolumeCheckpointCodec.Decode(File.ReadAllBytes(Path.Combine(v2,IdText,leaf)),Id,current.Lineage,current.Planet);
                return decoded.Status==VolumeCheckpointStatus.Valid && decoded.Checkpoint is { } cut ? cut :
                    throw new InvalidDataException("Factory requires two intact production checkpoints.");
            }
        }
        var encoded=new byte[2][];
        for(var i=0;i<cuts.Length;i++)
        {
            var cut=cuts[i];
            if(!InventoryCheckpoint.IsCurrent(cut.Game)||
                InventoryCheckpoint.Read(cut,out var items,out var construction,out var landing,out var environment,out var craft,out var bodies)!=SaveGameValidation.Valid||
                items is null||construction is null||craft is not null||bodies is {Length:>0})
                throw new InvalidDataException("Factory only accepts current simple construction saves, without craft or loose bodies.");
            var game=new byte[VolumeCheckpoint.MaximumGameBytes];
            var length=InventoryCheckpoint.Write(items,construction,landing,overlap,cut.TerrainRevision,environment,game);
            if(length<=0)throw new InvalidDataException("Overlap game encoding failed.");
            var changed=new VolumeCheckpoint(cut.Operation,cut.Lineage,cut.Planet,cut.Tick,cut.TerrainRevision,cut.Overlay,
                game.AsSpan(0,length),cut.CaptureOrdinal,overlap);
            encoded[i]=VolumeCheckpointCodec.Encode(changed);
            var read=VolumeCheckpointCodec.Decode(encoded[i],Id,cut.Lineage,cut.Planet);
            var verified=read.Checkpoint;
            if(read.Status!=VolumeCheckpointStatus.Valid||verified is null||verified.Player!=overlap||verified.Operation!=cut.Operation||verified.Tick!=cut.Tick||
                verified.TerrainRevision!=cut.TerrainRevision||verified.CaptureOrdinal!=cut.CaptureOrdinal||
                !verified.Overlay.SequenceEqual(cut.Overlay)||InventoryCheckpoint.Validate(verified)!=SaveGameValidation.Valid)
                throw new InvalidDataException("Overlap production roundtrip consistency failed.");
        }
        // Only factory-owned copies are replaced; both snapshots use the same outer/game writer player.
        for(var i=0;i<encoded.Length;i++)
        {
            var path=Path.Combine(v2,IdText,i==0?"volume.a":"volume.b");
            CheckFile(path,4*1024*1024);
            File.WriteAllBytes(path,encoded[i]);
        }
        using(var loaded=Open(v2))
        {
            if(loaded.Checkpoint!.Player!=overlap)throw new InvalidDataException("Latest loaded actor differs from encoded overlap.");
        }
        if(!original.SequenceEqual(Hashes(source)))throw new InvalidDataException("Source fixture changed during factory preparation.");
        using(var stream=new FileStream(Path.Combine(destination,Marker),FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            var bytes=System.Text.Encoding.UTF8.GetBytes(MarkerText);stream.Write(bytes);stream.Flush(true);
        }
        Console.WriteLine("R1-SAVED-OVERLAP-FACTORY "+JsonSerializer.Serialize(new{source,destination,files=Durable,original,prepared=Hashes(destination),overlap,
            loadConsistency="PASSED",terrainRestore="NOT RUN",native="NOT RUN"}));
        return 0;
    }

    private static VolumeWorldSlot Open(string v2)
    {
        var slot=VolumeWorldSlot.Open(v2,Id,out var status);
        if(slot is not null && status==VolumeSlotStatus.Loaded && !slot.NeedsInventoryImport && slot.Checkpoint is { } cut &&
            slot.Cave is { } cave && cave.Descriptor.Seed==8 && cave.Descriptor.GeneratorVersion==PlanetGeologyField.ConnectedGeneratorVersion && cut.Planet==cave.Descriptor)
            return slot;
        slot?.Dispose();
        throw new InvalidDataException("Factory requires Loaded/current seed8 connected production codec.");
    }

    internal static void RequireFixture(VolumeCheckpoint cut,ConstructionState building)
    {
        if(cut.Operation.SlotId!=Id||cut.Planet.Seed!=8||cut.Planet.GeneratorVersion!=PlanetGeologyField.ConnectedGeneratorVersion||
            building.Anchors.Length!=1||building.Blocks.Length!=2||
            building.Blocks.Count(b=>b is {Type:ConstructionBlockType.Long,X:0,Y:0,Z:0,Orientation:0})!=1||
            building.Blocks.Count(b=>b is {Type:ConstructionBlockType.Cube,X:2,Y:1,Z:0,Orientation:0})!=1)
            throw new InvalidDataException("Requires the exact seed8 floor/wall fixture.");
    }

    internal static PlanetWalkState OverlapPlayer(ConstructionState building)=>
        new(building.Anchors[0].Frame.ToWorld(new(.625,.25,.125)),building.Anchors[0].Frame.XAxis,default);

    internal static void RequireMarker(string root)
    {
        var path=Path.Combine(root,Marker);CheckFile(path,128);
        if(File.ReadAllText(path)!=MarkerText)throw new InvalidDataException("Missing completed overlap-factory marker.");
    }

    internal static string CheckRoot(string path)
    {
        if(!Path.IsPathFullyQualified(path)||path.Length<3||!char.IsAsciiLetter(path[0])||path[1]!=':'||path[2] is not ('\\' or '/'))
            throw new InvalidOperationException("Only fully qualified local artifact paths are accepted.");
        var full=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var artifacts=Path.GetFullPath(@"D:\ChatGPT\GroundworkEngine\artifacts");
        if(!full.StartsWith(artifacts+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only isolated artifact fixtures are accepted.");
        NoReparse(full);
        return full;
    }

    internal static string[] Hashes(string root)=>Durable.Select(relative=>
    {
        var path=Path.Combine(CheckRoot(root),relative);CheckFile(path,4*1024*1024);
        using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream));
    }).ToArray();

    private static void CheckFile(string path,long maximum)
    {
        NoReparse(path);
        var info=new FileInfo(path);
        if(!info.Exists||info.Length>maximum)throw new InvalidDataException("Missing or oversized bounded fixture file.");
    }

    private static void NoReparse(string path)
    {
        for(string? cursor=Path.GetFullPath(path);cursor is not null;cursor=Path.GetDirectoryName(cursor))
        {
            try
            {
                if((File.GetAttributes(cursor)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException("Reparse fixture refused.");
            }
            catch(FileNotFoundException) { /* Fresh destination component; ancestors still checked. */ }
            catch(DirectoryNotFoundException) { /* Fresh destination component; ancestors still checked. */ }
        }
    }
}
