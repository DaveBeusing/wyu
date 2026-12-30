using System.Numerics;
using System.Security.Cryptography;
using Groundwork.Persistence;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal static class LooseBodyProof
{
    internal static int Run(string[] args)
    {
        if (args.Length != 1) { Console.Error.WriteLine("Usage: --loose-body-proof"); return 2; }
        try
        {
            LooseBodyStartupTests.Run();
            ContinueInNewSession();
            CheckpointValidation();
            SharedCheckpointEnvelope();
            CraftCheckpointTests.Run();
            InventoryCheckpointVerification.Run();
            var a = Replay(false); var b = Replay(true);
            Check(a == b, "Rebase/recreation changed deterministic committed replay");
            var original = Replay(false, projectedContact: false);
            Check(original == Replay(true, projectedContact: false), "Rebase/recreation changed original contact replay");
            LooseBodyContactSwitchProof.Run();
            LooseBodyRockContactProof.Run();
            Console.WriteLine($"PASS: loose body Core/terrain holds, canceled-stage rejection, stale/session proposal, capacity, checkpoint and deterministic replay {a}");
            LooseBodyGateProof.Run();
            Console.WriteLine("PASS: serial loose-body publication, held-state, checkpoint and replay contracts.");
            return 0;
        }
        catch (Exception failure) { Console.Error.WriteLine(failure); return 1; }
    }
    private static string Replay(bool recreate, bool projectedContact = true)
    {
        using var host = new LooseBodyProofHost(projectedContact);
        Check(host.Fleet.ProjectedContact == projectedContact, "Contact path selection");
        var snapshot = new LooseBodySnapshot[LooseBodyCheckpoint.MaximumBodies];
        Check(host.Fleet.TryQueueAdd(new(new(0,0,18), Quaternion.Identity, default, default), new(0.18,0.85,0.1), out var id), "Add rock");
        double beforeRemoval = 0;
        for (int tick = 0; tick < 240; tick++)
        {
            if (tick == 30)
            {
                var before = Snapshot(host, snapshot);
                Check(!host.Advance(paused:true), "Pause accepted");
                Check(before == Snapshot(host,snapshot), "Pause mutated fleet");
                Check(!host.Advance(reject:true), "Canceled value stage accepted");
                Check(before == Snapshot(host,snapshot), "Canceled value stage mutated fleet");
            }
            if (tick == 60)
            {
                var before = Snapshot(host,snapshot);
                host.RevokeCoverage(); Check(!host.Advance(), "Missing coverage accepted");
                Check(before == Snapshot(host,snapshot), "Coverage hold mutated fleet"); host.RestoreCoverage();
            }
            if (tick == 110 && recreate)
            {
                Check(host.Terrain.View.Frame.TryRebase(new(32,0,16), out var rebased), "Proof rebase");
                host.Rebase(rebased);
            }
            if (tick == 150)
            {
                Check(host.Copy(snapshot) == 1, "Removal baseline"); beforeRemoval = snapshot[0].State.Position.Z;
                host.ReplaceTerrain(15);
            }
            if (tick == 180) host.ReplaceTerrain(16);
            Check(host.Advance(), "Expected committed step");
            if (tick == 170)
            {
                Check(host.Copy(snapshot) == 1 && snapshot[0].State.Position.Z < beforeRemoval - 0.01,
                    "Actual post-removal ticks did not move the rock downward");
            }
            if (tick == 10)
                Check(!host.Fleet.TryAdopt(host.Last.Proposal, host.Terrain, host.LastOutcome), "Adopted proposal replay accepted");
        }
        var countFinal = host.Copy(snapshot);
        Check(countFinal == 1 && snapshot[0].Id == id, "Stable body identity changed");
        // Terrain publication revisions differ across view recreation; canonical physical state must not.
        snapshot[0] = snapshot[0] with { RequiredTerrainRevision = 0 };
        var data = new byte[LooseBodyCheckpoint.Limit]; int used = LooseBodyCheckpoint.Write(snapshot.AsSpan(0,countFinal), data);
        return Convert.ToHexString(SHA256.HashData(data.AsSpan(0,used)));
    }
    private static void ContinueInNewSession()
    {
        using var original = new LooseBodyProofHost();
        Check(original.Fleet.TryQueueAdd(new(new(0, 0, 18), Quaternion.Identity, default, default), new(0.18, 0.85, 0.1), out _), "Continue seed rock");
        for (int tick = 0; tick < 5; tick++) Check(original.Advance(), "Continue original tick");
        var before = new LooseBodySnapshot[LooseBodyCheckpoint.MaximumBodies];
        int count = original.Copy(before);
        var bytes = new byte[LooseBodyCheckpoint.Limit];
        int length = LooseBodyCheckpoint.Write(before.AsSpan(0, count), bytes);
        Check(length > 0 && LooseBodyCheckpoint.Read(bytes.AsSpan(0, length), out var restored) == SaveGameValidation.Valid,
            "Continue canonical checkpoint");
        LooseBodyCheckpoint.Read(bytes.AsSpan(0, length), out var decoded);
        var oldPending = original.PreparePending();
        Check(oldPending.IsValid, "Old-session pending proposal");
        // A new runtime/world/terrain owns a newly precharged, prebound participant registry.
        using var continued = new LooseBodyProofHost();
        Check(continued.Fleet.TryQueueRestore(decoded!), "New-session bounded restore");
        Check(continued.Advance(), "New-session value commit/adoption");
        Check(!original.Fleet.TryAdopt(oldPending, continued.Terrain, continued.LastOutcome), "Old-session proposal adopted through new terrain");
        Check(!continued.Fleet.TryAdopt(oldPending, continued.Terrain, continued.LastOutcome), "Foreign fleet proposal adopted");
        Check(original.Fleet.Cancel(oldPending), "Old-session pending cleanup");
        Check(original.Advance(), "Original comparison tick");
        var expected = new LooseBodySnapshot[LooseBodyCheckpoint.MaximumBodies];
        var actual = new LooseBodySnapshot[LooseBodyCheckpoint.MaximumBodies];
        Check(original.Copy(expected) == count && continued.Copy(actual) == count, "Continue membership");
        for (int i = 0; i < count; i++)
            Check(expected[i].Id == actual[i].Id && expected[i].State == actual[i].State && expected[i].Settings == actual[i].Settings,
                "Continue changed canonical physical state instead of resuming the same step");
    }

    private static string Snapshot(LooseBodyProofHost host, LooseBodySnapshot[] scratch)
    {
        int count = host.Copy(scratch); var bytes = new byte[LooseBodyCheckpoint.Limit];
        int length = LooseBodyCheckpoint.Write(scratch.AsSpan(0,count),bytes);
        return Convert.ToHexString(SHA256.HashData(bytes.AsSpan(0,length)));
    }
    private static void CheckpointValidation()
    {
        var body = new LooseBodySnapshot(new(0,1), new(new(0,0,18), Quaternion.Identity, default, default), new(0.18,0.85,0.1),0,false,VolumeQueryStatus.Clear);
        var bytes = new byte[LooseBodyCheckpoint.Limit]; int length = LooseBodyCheckpoint.Write([body],bytes);
        Check(length == LooseBodyCheckpoint.HeaderBytes + LooseBodyCheckpoint.RecordBytes, "Checkpoint bound");
        Check(LooseBodyCheckpoint.Read(bytes.AsSpan(0,length),out var decoded) == SaveGameValidation.Valid && decoded![0] == body, "Checkpoint round trip");
        bytes[16+40] = 0xff; bytes[16+41] = 0xff; bytes[16+42] = 0xff; bytes[16+43] = 0x7f;
        Check(LooseBodyCheckpoint.Read(bytes.AsSpan(0,length),out _) == SaveGameValidation.Malformed, "NaN orientation accepted");
        LooseBodyCheckpoint.Write([body],bytes);
        System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(16+56), 1e308);
        Check(LooseBodyCheckpoint.Read(bytes.AsSpan(0,length),out _) == SaveGameValidation.Malformed, "Overflow velocity length accepted");
        Check(LooseBodyCheckpoint.Write([body,body],bytes) == -1, "Duplicate slot accepted");
        Check(LooseBodyCheckpoint.Read(bytes.AsSpan(0,15),out _) == SaveGameValidation.Malformed, "Truncated header accepted");
        var fleet = new LooseBodyFleet();
        for(int i=0;i<LooseBodyFleet.MaximumActive;i++)
            Check(fleet.TryQueueAdd(body.State,body.Settings,out _), "Bounded add");
        Check(!fleet.TryQueueAdd(body.State,body.Settings,out _), "Active capacity exceeded");
    }
    private static void SharedCheckpointEnvelope()
    {
        var planet = new WorldsYetUnseen.Gameplay.ReferencePlanet(new Guid("00112233-4455-6677-8899-aabbccddeeff"),42).Descriptor;
        var player = new PlanetWalkState(new(0,planet.RadiusMeters,0), new(1,0,0),default);
        var body = new LooseBodySnapshot(new(4,8),new(new(0,planet.RadiusMeters+2,0),Quaternion.Identity,default,default),new(0.18,0.8,0.1),5,false,VolumeQueryStatus.Contact);
        var section = new byte[LooseBodyCheckpoint.HeaderBytes + LooseBodyCheckpoint.RecordBytes];
        Check(LooseBodyCheckpoint.Write([body],section) == section.Length,"Save section");
        var game = new byte[VolumeCheckpoint.MaximumGameBytes];
        var craft = WorldsYetUnseen.Gameplay.ModularCraftFixture.Create(new(0,planet.RadiusMeters+3,0),PlanetFlightOrientation.Identity);
        int length = InventoryCheckpoint.Write(WorldsYetUnseen.Gameplay.InventoryState.Starter,WorldsYetUnseen.Gameplay.ConstructionState.Empty,null,player,5,123,craft,section,game);
        Check(length > 0 && game.AsSpan(0,length).StartsWith("WYUGAME3"u8),"Fleet save envelope");
        VolumeCheckpoint Save() => new(new(new Guid("10213243-5465-7687-98a9-bacbdcedfe0f"),0,new Guid("20314253-6475-8697-a8b9-cadbecfd0e1f")),
            new Guid("30415263-7485-96a7-b8c9-dabecfd0e1f2"),planet,77,5,new byte[8],game.AsSpan(0,length),player:player);
        var encoded = VolumeCheckpointCodec.Encode(Save());
        var decoded = VolumeCheckpointCodec.Decode(encoded,new Guid("10213243-5465-7687-98a9-bacbdcedfe0f"),new Guid("30415263-7485-96a7-b8c9-dabecfd0e1f2"),planet);
        Check(decoded.Status == VolumeCheckpointStatus.Valid && decoded.Checkpoint is not null,"Volume codec fleet round trip");
        Check(InventoryCheckpoint.Read(decoded.Checkpoint!,out var items,out var buildings,out var landing,out var environment,out var loadedCraft,out var bodies) == SaveGameValidation.Valid &&
            bodies is { Length:1 } && bodies[0] == body && loadedCraft == craft && environment == 123,"Complete checkpoint round trip");
        var rewritten = new byte[game.Length];
        Check(InventoryCheckpoint.Write(items!,buildings!,landing,player,5,environment,loadedCraft,section,rewritten) == length &&
            game.AsSpan(0,length).SequenceEqual(rewritten.AsSpan(0,length)),"Complete checkpoint canonical encoding");
        var other = InventoryCheckpoint.HeaderBytes + System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(game.AsSpan(8)) +
            System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(game.AsSpan(10));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(game.AsSpan(other+12),ushort.MaxValue);
        Check(InventoryCheckpoint.Validate(Save()) == SaveGameValidation.Malformed,"Unbounded nested fleet length accepted");
    }
    private static void Check(bool success, string message) => LooseBodyProofHost.Check(success,message);
}
