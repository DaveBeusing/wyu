using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    // Far Horizon, seed 42, written by commit 357f884, the last one without climate zones, lakes and health, with the engine package of that time.
    // A hole and a block of basalt lie beside the start. The player has blocks, a power supply with a workbench, a waypoint and a craft.
    private const string OlderSave =
        "H4sIAAAAAAAC/5WYa2wUVRiGZ/bSnSmlF2xnzjm1BQoiFEunC9KQGLvbxWKkBLK2oIIYQ4XwwwvhohEbLgmXKJqUawkJxdhGxR82qajVpI2BBBWMhoSAUCAQNSa0tNHww8R2me6+my6N" +
        "4xtO0p595ux839s+eyY5u2jF8qX1sWVVuhYLT81/pWHPltZPvznXNzCStyYedXZt+vjw1z9c6fn5l5t/aRjP1lZN2dx0ZPcn3T9e7R/OnTy3rEBrXPjm2r1HT357/tqdxNWLzxS2bf33" +
        "6S6rp+to8MwH5bhPz/jpKmnfNxg8HvwnfKhs1mdt51cfKB8auf6h0RaJneg4te3F1B2dkdQ8VLM3R9OWnI3frXXe3/1b38Uv371RER7YPNgVX9W6LvZRw7ms4eJmE338Gf2Sc/T3/cdG" +
        "EpWR0werxTajM5LmTZcnFgwlBmvOrmzv/vXO672dW8ST/dcGe3Jr5rQ03VrYm328vOWdgTO9aZ7uFhtNVITCofzUnObt2v2cXrfIuu2xbpD6BqlveNS3SH6L5LdIfovkt0h+i+S3SX6b" +
        "5LdJfpvkt0l+m+QXXvUTqSG86nus2x7rJqlvkvqmR31J8kuSX5L8kuSXJL8k+RXJr0h+RfIrkl+R/IrkT3MW1gvHPfDGrxeRdYus2x7rIdI/RPqHSP8Q6W+Q/gbpb5D+Bulvkv4m6W+S" +
        "/qZHf0H8C+JfEP+C+BfEvyD+BfEviH9B/AviXxD/gvgXxL8g/gXxL4h/SfxL4l8S/5L4l8S/JP4l8S+Jf0n8S+JfEv+S+JfEvyT+JfEviX9F/CviXxH/ivhXxL8i/hXxr4h/Rfwr4l8R" +
        "/4r4V8S/Iv4V8a+I/xXPNy6KLnnqcUdz/I6ecdDBHEif1DSfe013D0S6+yqQfBV0f7v3x0avO+47whmHMm3S29p/DV9G7dHjlR8cRLcAODvJweT1Uc5L/RVaFrgQKUNgCTbApWATPA2c" +
        "DZ4JngCuAOeAw+CJ4GpwLvgJcB44Cs4H14ELwIvBk8DLwA+BG8GF4BfAReCXwBa4CWyD14MF+DWwBG8EK/Bb4GJwM/hh8E5wCXgPuBS8DzwZ3AKeAj4Mngo+Bi4DnwBPA3eAp4NPgh8B" +
        "fw6eAf4C/Ci4GzwT3AOeBT4NLgd/D54N/gn8GPgCuAJ8CTwH3AeuBN8EO+A/wFXg22B3vyxfWu9U1yb3QsAfyNgXyc+KH186FH+VvBbA3vBnhZJz5JauBX1+d8vpPp8f1ean/ss6NpYT" +
        "uVF5ezhspL/ycCKB2MuvvoE3zyvQWtMx5r5XN/YciMWjdQ06duf458D9Ax1mjHXQ/ncM1WgPOCK1qR2fv6F/wXOXToVL9euz5/35XWu8LbHOzlmzo3Nx492S+r9L7gEzmq62cxIAAA==";

    internal static void VerifyOlderSave()
    {
        using var source = new GZipStream(new MemoryStream(Convert.FromBase64String(OlderSave)), CompressionMode.Decompress);
        using var file = new MemoryStream();
        source.CopyTo(file);
        var planet = new ReferencePlanet(new Guid("00112233-4455-6677-8899-aabbccddeeff"), 42);
        var read = VolumeCheckpointCodec.Decode(file.ToArray(), new Guid("10213243-5465-7687-98a9-bacbdcedfe0f"), new Guid("30415263-7485-96a7-b8c9-dabecfd0e1f2"),
            planet.Descriptor);
        Check(read is { Status: VolumeCheckpointStatus.Valid, Checkpoint: not null }, $"An older save cannot be opened ({read.Status}).");
        var save = read.Checkpoint!;
        Check(InventoryCheckpoint.Read(save, out var items, out var construction, out var landing, out var clock, out var craft, out _, out var waypoints,
            out var power, out var life) == SaveGameValidation.Valid && items is not null && construction is not null, "The game in an older save cannot be read.");
        Check(save.TerrainRevision == 3 && clock == 18_059 && power.Devices.Length == 4 && power.Cables.Length == 3 && craft is not null && waypoints.Items.Length == 1 &&
            construction!.Blocks.Length == PowerState.MaximumDevices && life == PlayerLife.New, "An older save lost a part of its game.");
        var again = new byte[VolumeCheckpoint.MaximumGameBytes];
        var length = InventoryCheckpoint.Write(items!, construction!, landing, save.Player, save.TerrainRevision, clock, craft, [], waypoints, power, life, again);
        Check(length > 0 && save.Game.SequenceEqual(again.AsSpan(0, length)), "An older save is written in another way.");
        RunEditProofWorld(world => VolumeExploration.VerifyOlderSaveAsync(world, planet, save, CancellationToken.None), save.Tick,
            id => new CaveInventory(id, items!, landing) { Construction = construction!, Craft = craft, Waypoints = waypoints, Power = power, Life = life, FreeGround = true });
        Console.WriteLine("PASS: a save from before the climate zones opens with the same ground, edits, pose and game.");
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<bool> VerifyOlderSaveAsync(WorldSafetyPorts world, ReferencePlanet planet, VolumeCheckpoint save, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null) { UnsavedPlanet = true };
        exploration._tick = save.Tick;
        using var terrain = exploration.CreateTerrain(save);
        var player = save.Player ?? throw new InvalidOperationException("The older save has no player.");
        await exploration.PublishScanTerrainAsync(terrain, player.Position, token, save.TerrainRevision).ConfigureAwait(false);
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The ground of the older save cannot be read."))
        {
            // Around the hole and the block: the densities and materials that the old version read before it saved.
            LatticeCoordinate center = new(22, 4104, 22);
            var densities = new List<string>();
            for (var x = -2; x <= 5; x++)
            for (var y = -2; y <= 2; y++)
            for (var z = -2; z <= 2; z++)
            {
                Check(lease.TryReadDensity(new(planet.Descriptor.WorldId, planet.Descriptor.PlanetId, new(center.X + x, center.Y + y, center.Z + z)), out var density),
                    "The edited ground is not loaded.");
                densities.Add(density.ToString(CultureInfo.InvariantCulture));
            }
            Check(Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(',', densities)))) ==
                "dd762acbb4cad2c781297aed3ea490b359c5ccc93290c87ab1a8b9f48f016730", "The edited ground of an older save changed.");
            (ushort Material, double Height)[] surface = [(2, 4103.6710), (2, 4102.8141), (1, 4102.8141), (1, 4102.9637), (1, 4105.2117), (1, 4105.2109), (1, 4105.0595), (2, 4103.9928)];
            for (var index = 0; index < surface.Length; index++)
            {
                var hits = new VolumeRayHit[8];
                var above = new PlanetVector(center.X - 2 + index + .25, center.Y + 5, center.Z + .25);
                var ray = lease.Raycast(above, above with { Y = center.Y - 5 }, hits, CaveQueries);
                Check(ray.Count == 1 && hits[0].Material == surface[index].Material && Math.Abs(hits[0].Position.Y - surface[index].Height) < .001,
                    "The surface of an older save has another height or material.");
            }
        }
        var start = player.Position;
        var grounded = false;
        for (var step = 0; step < 60; step++)
        {
            if (step > 0)
                terrain.BeginTick(await exploration.BeginAsync(token).ConfigureAwait(false));
            var draft = exploration.PlanWalkingStep(terrain, player, 0, 0, out var status) ?? throw new InvalidOperationException($"The player of an older save cannot move ({status}).");
            var commit = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = terrain.TryPrepareMovement(draft, commit, []) ?? throw new InvalidOperationException("The step of an older save was refused.");
            Check(exploration.Finish(commit, prepared).Status == BarrierStatus.Committed, "The step of an older save was not committed.");
            (player, grounded) = (draft.Result.State, draft.Result.Grounded);
        }
        // The fixture was saved while the player still settled on the ground.
        Check(grounded && start.Y - player.Position.Y is >= 0 and < .5, FormattableString.Invariant($"The player of an older save moved from {start.Y} to {player.Position.Y}, grounded: {grounded}."));
        return true;
    }
}
