using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed record EditedCheckpointWitness(VolumeCheckpoint Checkpoint, LatticeCoordinate Center,
    long[] Density, VolumeRayHit[] Hits, MinedDeposits Deposits);

internal static partial class GameHost
{
    internal static void VerifyEditedCheckpoints(string fixtureRoot)
    {
        // Seed 42 has no coal in the collision window of the start of Ember Seams. On Summit Sea a coal deposit lies beside the start of
        // seed 66, and with the high mountains beside the start of seed 139.
        foreach (var (profile, seed) in new[] { (VolumeWorldSlot.WorldProfile.Reference, 42UL), (VolumeWorldSlot.WorldProfile.Connected, 42UL),
            (VolumeWorldSlot.WorldProfile.Seamed, 20261111UL), (VolumeWorldSlot.WorldProfile.SummitSea, 66UL),
            (VolumeWorldSlot.WorldProfile.AlpineSummitSea, 139UL) })
        {
            var root = Path.Combine(fixtureRoot, "edited-continue", profile.ToString(), "v2");
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            EditedCheckpointWitness saved;
            Guid id;
            ReferenceBiomeBlend[]? biomes;
            using (var slot = VolumeWorldSlot.Create(root, seed, profile))
            {
                id = VolumeWorldSlot.List(root).Single();
                biomes = Biomes(slot.Planet);
                saved = RunEditProofWorld(world => VolumeExploration.ProveEditedCheckpoint(world, slot, null, cancel.Token));
            }
            // Two fresh hosts: the first continues editing; the second verifies its new save.
            for (var generation = 1; generation <= 2; generation++)
            {
                using var slot = VolumeWorldSlot.Open(root, id, out var status);
                if (status != VolumeSlotStatus.Loaded || slot?.Checkpoint is not { } checkpoint)
                    throw new InvalidOperationException($"Edited Continue failed ({profile}, {status}).");
                Check(checkpoint.Planet == saved.Checkpoint.Planet && checkpoint.Player == saved.Checkpoint.Player &&
                    checkpoint.Operation == saved.Checkpoint.Operation && checkpoint.Tick == saved.Checkpoint.Tick &&
                    checkpoint.TerrainRevision == saved.Checkpoint.TerrainRevision &&
                    checkpoint.Overlay.SequenceEqual(saved.Checkpoint.Overlay) && checkpoint.Game.SequenceEqual(saved.Checkpoint.Game),
                    "Edited Continue changed identity, pose, revision, overlay or resources.");
                Check(biomes is null || biomes.SequenceEqual(Biomes(slot.Planet)!), "Editing/Continue changed canonical biomes.");
                var previous = saved;
                saved = RunEditProofWorld(world => VolumeExploration.ProveEditedCheckpoint(world, slot, previous, cancel.Token,
                    editAgain: generation == 1), checkpoint.Tick, worldId => RestoreInventory(worldId, checkpoint));
            }
            Console.WriteLine($"PASS: edited {profile} checkpoint restored twice; density/materials, identity, pose and resources match; post-Continue edits saved.");
        }

        static CaveInventory RestoreInventory(WorldId world, VolumeCheckpoint checkpoint)
        {
            Check(InventoryCheckpoint.Read(checkpoint, out var items, out var construction, out var landing, out _, out var craft) ==
                SaveGameValidation.Valid && items is not null && construction is not null, "Edited inventory decode failed.");
            return new(world, items!, landing) { Construction = construction!, Craft = craft, FreeGround = true };
        }

        static ReferenceBiomeBlend[]? Biomes(ReferencePlanet? planet)
        {
            if (planet is null) return null;
            var biomes = new ReferenceBiomes(planet);
            var radius = planet.Descriptor.RadiusMeters;
            return [biomes.Evaluate(new(16, radius, 16)), biomes.Evaluate(new(radius, 0, 0)),
                biomes.Evaluate(new(-radius, 0, 0)), biomes.Evaluate(new(0, 0, radius)), biomes.Evaluate(new(0, 0, -radius))];
        }
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>Publishes the terrain of a new or continued world and commits its standing player.</summary>
    private static async Task<PlanetVector> OpenSavedFixtureAsync(WorldSafetyPorts world, VolumeExploration exploration,
        VolumeStreamingCoordinator terrain, VolumeWorldSlot slot, CancellationToken token)
    {
        var position = slot.Planet?.FindSpawnCandidates().First() ?? CavePlanet.SurfaceProbe;
        var heading = slot.Cave is null ? East : CavePlanet.Heading;
        var selection = exploration.SelectTerrain(position, heading);
        Check(terrain.View.Frame.TryRebase(position, out var frame), "Edited fixture frame refused.");
        var view = terrain.ChangeView(frame, 1);
        Check(terrain.ConfirmMask(view), "Edited fixture mask refused.");
        var revision = slot.Resume?.TerrainRevision ?? 1;
        Check(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, revision, exploration.MeshBytes,
            exploration.Charge(selection), exploration.Field, out var staged) == VolumeAdmission.Accepted && staged is not null,
            "Edited fixture terrain refused.");
        using (var work = staged!)
        {
            Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "Edited fixture terrain did not build.");
            await exploration.PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
        }

        if (slot.Resume is null)
        {
            PlanetWalkState player;
            if (slot.Planet is { } planet)
            {
                Check(planet.TryConfirmSpawn(terrain, position, out var spawn), "Edited fixture spawn failed.");
                player = new(spawn.Foot, heading, default);
            }
            else
            {
                using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Edited fixture read refused.");
                player = CaveTerrain.TryConfirm(lease, position) ?? throw new InvalidOperationException("V3 checkpoint spawn failed.");
            }
            var movement = slot.Cave is null ? terrain.TryPlanMovement(player, 0, 0, out _) :
                CaveTerrain.TryPlanMovement(terrain, player, 0, 0, out _);
            Check(movement is not null, "Edited fixture standing player refused.");
            var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = terrain.TryPrepareMovement(movement!, cut, [])
                ?? throw new InvalidOperationException("Edited fixture pose publication refused.");
            Check(exploration.Finish(cut, prepared).Status == BarrierStatus.Committed, "Edited fixture pose did not commit.");
        }
        else
        {
            Check(world.Publication.Committed.Read().Root is VolumeWorldRoot { Player: { } actor } && actor == slot.Resume.Player,
                "Continued edited pose was not published.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        }

        return position;
    }

    internal static async Task<EditedCheckpointWitness> ProveEditedCheckpoint(WorldSafetyPorts world, VolumeWorldSlot slot,
        EditedCheckpointWitness? previous, CancellationToken token, bool editAgain = true)
    {
        using var exploration = new VolumeExploration(world, slot.Planet, null!, null, null, slot, null);
        using var terrain = exploration.CreateTerrain();
        var position = await OpenSavedFixtureAsync(world, exploration, terrain, slot, token).ConfigureAwait(false);
        var heading = slot.Cave is null ? East : CavePlanet.Heading;

        var center = previous?.Center ?? FindCenter();
        var before = Observe();
        if (previous is not null)
        {
            Check(before.Density.SequenceEqual(previous.Density) && before.Hits.SequenceEqual(previous.Hits) && before.Deposits == previous.Deposits,
                "Continue changed published density, material-bearing rays or live ore inventory.");
            if (exploration.HasOre) Check(CountDeposits().IsEmpty, "Continue resurrected a mined ore deposit.");
            if (!editAgain) return new(slot.Checkpoint!, center, before.Density, before.Hits, before.Deposits);
        }

        var oldOverlay = Overlay();
        var oldRevision = exploration._published.TerrainRevision;
        var carriedBefore = Carried();
        if (exploration.HasOre && previous is null)
        {
            var deposits = CountDeposits();
            Check(exploration.HasCoal ? deposits.Coal > 0 : deposits is { Ore: > 0, Coal: 0 }, "The fixture has no natural deposit to deplete.");
            await Edit(VolumeBrushOperation.Remove, 0).ConfigureAwait(false);
            Check(Carried() == new MinedDeposits(carriedBefore.Ore + deposits.Ore, carriedBefore.Coal + deposits.Coal) && CountDeposits().IsEmpty,
                "Mining did not award/deplete the deposits atomically.");
        }
        else if (!exploration.HasOre && previous is not null)
        {
            await Edit(VolumeBrushOperation.Remove, 0).ConfigureAwait(false);
        }
        else
        {
            // The rock around the deposit of Summit Sea is ochre stone, so basalt shows that the fill was kept.
            await Edit(VolumeBrushOperation.Add, slot.Cave is not null ? CavePlanet.MiddleRock : exploration.HasOre ? (ushort)1 : (ushort)2).ConfigureAwait(false);
            // A deposit of Summit Sea lies below closed ground. Its filled hole has no surface until it is dug again.
            Check(slot.Planet is { HasDeposits: true } || Observe().Hits.Any(hit => hit.Material == (slot.Cave is null ? 2 : CavePlanet.MiddleRock)),
                "The edited local material was not present in published collision.");
            if (exploration.HasOre)
            {
                Check(CountDeposits().IsEmpty, "Filling a continued deposit reset depletion.");
                await Edit(VolumeBrushOperation.Remove, 0).ConfigureAwait(false);
                Check(Carried() == carriedBefore && CountDeposits().IsEmpty, "Remining after Continue awarded duplicate ore.");
            }
        }
        Check(exploration._published.TerrainRevision > oldRevision && !Overlay().SequenceEqual(oldOverlay),
            "Edited checkpoint fixture did not change actual overlay data.");
        var after = Observe();
        Check(!after.Density.SequenceEqual(before.Density) || !after.Hits.SequenceEqual(before.Hits),
            "Edited checkpoint fixture did not change local geometry/materials.");
        var result = await exploration.SaveAsync(terrain, token).ConfigureAwait(false);
        if (result.Status != VolumeSlotStatus.Committed || result.Checkpoint is not { Player: not null } saved)
            throw new InvalidOperationException($"Edited Save did not commit ({result.Status}).");
        Check(saved.Generation == (previous?.Checkpoint.Generation ?? 0) + 1 && saved.TerrainRevision == exploration._published.TerrainRevision &&
            saved.Overlay.SequenceEqual(Overlay()) && saved.Planet == exploration.Descriptor, "Save missed the edited authoritative state.");
        return new(saved, center, after.Density, after.Hits, after.Deposits);

        LatticeCoordinate FindCenter()
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Edited center read refused.");
            if (slot.Cave is { } cave)
            {
                var origin = cave.Descriptor.SampleAt(position).Vertex;
                for (var x = -12; x <= -2; x++)
                for (var y = -18; y <= 8; y++)
                for (var z = -10; z <= 10; z++)
                {
                    var target = new LatticeCoordinate(origin.X + x, origin.Y + y, origin.Z + z);
                    if (cave.Field.SampleMaterial(target) == (cave.HasCoal ? CavePlanet.Coal : CavePlanet.Ore) &&
                        lease.TryReadDensity(new(cave.Descriptor.WorldId, cave.Descriptor.PlanetId, target), out var density) && density < 0 &&
                        (cave.Field.SampleDensity(target with { X = target.X + 1 }) > 0 ||
                         cave.Field.SampleDensity(target with { X = target.X - 1 }) > 0 ||
                         cave.Field.SampleDensity(target with { Y = target.Y + 1 }) > 0 ||
                         cave.Field.SampleDensity(target with { Y = target.Y - 1 }) > 0 ||
                         cave.Field.SampleDensity(target with { Z = target.Z + 1 }) > 0 ||
                         cave.Field.SampleDensity(target with { Z = target.Z - 1 }) > 0) &&
                        InventoryOrePreview.TryCount(lease, cave.Field, target, out var count) && (cave.HasCoal ? count.Coal : count.Ore) > 0)
                        return target;
                }
                throw new InvalidOperationException("No bounded natural deposit witness in the published entrance window.");
            }
            if (slot.Planet is { HasDeposits: true } planet)
            {
                var found = new PlanetDeposit[1];
                Check(planet.FindDeposits(position, 14, found) == 1, "The fixture has no deposit beside the start.");
                var radius = planet.Descriptor.RadiusMeters;
                var height = radius - found[0].DepthCells + planet.GroundHeight(new(found[0].X * radius, found[0].Y * radius, found[0].Z * radius));
                return planet.Descriptor.SampleAt(new(found[0].X * height, found[0].Y * height, found[0].Z * height)).Vertex;
            }
            var hits = new VolumeRayHit[8];
            var start = position with { X = position.X + 6, Y = position.Y + 8, Z = position.Z + 6 };
            var ray = lease.Raycast(start, start with { Y = position.Y - 10 }, hits);
            Check(ray.Status == VolumeQueryStatus.Contact && ray.Count > 0, "Edited reference ray missed.");
            var hit = hits[0];
            return exploration.Descriptor.SampleAt(new(hit.Position.X + .75 * hit.Normal.X,
                hit.Position.Y + .75 * hit.Normal.Y, hit.Position.Z + .75 * hit.Normal.Z)).Vertex;
        }

        MinedDeposits Carried() => new(exploration.CaveOre, exploration.CarriedCoal);

        MinedDeposits CountDeposits()
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Ore preview read refused.");
            Check(InventoryOrePreview.TryCount(lease, exploration.Field, center, out var count), "Ore preview failed.");
            return count;
        }

        byte[] Overlay()
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Overlay read refused.");
            var bytes = new byte[lease.EditOverlayBytes];
            Check(lease.TryWriteEditOverlay(bytes, out var written) && written == bytes.Length, "Overlay capture failed.");
            return bytes;
        }

        (long[] Density, VolumeRayHit[] Hits, MinedDeposits Deposits) Observe()
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Edited witness read refused.");
            var density = new long[125];
            var index = 0;
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
            for (var z = -2; z <= 2; z++)
                Check(lease.TryReadDensity(new(exploration.Descriptor.WorldId, exploration.Descriptor.PlanetId,
                    new(center.X + x, center.Y + y, center.Z + z)), out density[index++]), "Edited density sample unavailable.");
            var point = new PlanetVector(center.X, center.Y, center.Z);
            var observed = new List<VolumeRayHit>();
            foreach (var axis in new[] { new PlanetVector(5, 0, 0), new PlanetVector(0, 5, 0), new PlanetVector(0, 0, 5) })
            {
                var hits = new VolumeRayHit[8];
                var start = new PlanetVector(point.X + axis.X, point.Y + axis.Y, point.Z + axis.Z);
                var end = new PlanetVector(point.X - axis.X, point.Y - axis.Y, point.Z - axis.Z);
                var ray = lease.Raycast(start, end, hits, CaveQueries);
                Check(ray.Status is VolumeQueryStatus.Contact or VolumeQueryStatus.Clear, "Edited material ray was not answered.");
                observed.AddRange(hits[..ray.Count]);
            }
            return (density, observed.ToArray(), Carried());
        }

        async Task Edit(VolumeBrushOperation operation, ushort material)
        {
            var begin = await exploration.BeginAsync(token).ConfigureAwait(false);
            _ = terrain.BeginTick(begin);
            var old = exploration._published;
            var brush = new VolumeBrushIntent(begin.Tick, 1, old.TerrainRevision,
                new(center.X - 1, center.Y - 1, center.Z - 1), new(center.X + 1, center.Y + 1, center.Z + 1), operation, material);
            Check(terrain.SealEditTick(begin.Tick, exploration.Descriptor, [brush]) == VolumeAdmission.Accepted, "Edited seal refused.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var changedView = terrain.ChangeView(old.View.Frame, old.View.RendererEpoch);
            Check(terrain.ConfirmMask(changedView), "Edited mask refused.");
            var selected = exploration.SelectTerrain(position, heading, brush);
            var (work, admission) = await exploration.AdmitTerrainAsync(terrain,
                new(VolumeWorkClass.FirstEdit, changedView, old.TerrainRevision, old.TerrainRevision + 1, selected, brush),
                Stopwatch.GetTimestamp(), token).ConfigureAwait(false);
            Check(admission == VolumeAdmission.Accepted && work is not null, "Edited work refused.");
            using (work)
            {
                Check(await ExecuteTerrainAsync(work!, token).ConfigureAwait(false), "Edited CPU work failed.");
                await exploration.PublishLocalEditCpuWork(terrain, work!, changedView, token).ConfigureAwait(false);
            }
            Check(terrain.TryReadEdit(brush.Tick, brush.Id, out var status, out var receipt) &&
                status == VolumeEditStatus.Committed && receipt is not null, "Edited commit receipt missing.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        }
    }
}
