using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Digs and fills in a real world with the real terrain worker. There is no renderer.
internal static partial class GameHost
{
    internal static void VerifyGroundStone()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyGroundStoneAsync(world, cancel.Token),
            initialState: static id => new CaveInventory(id, InventoryState.Starter)));
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<string> VerifyGroundStoneAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("9b0b8cfe-00e1-42e7-b651-709edf108998"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var position = planet.FindSpawnCandidates().First();
        var begin = await exploration.PublishPropProofTerrain(terrain, planet, position, exploration.SelectTerrain(position, East), 1, token)
            .ConfigureAwait(false);
        var up = FlightVector.Unit(position);
        var state = new PlanetWalkState(position, East, default);
        var ground = At(-1);
        var air = At(8);

        Check(OpenPoints(air) == 27 && exploration.FillHold(terrain, air) == "Filling here needs 27 stone. You carry 0.\nDig the ground to get stone.",
            "A fill without stone was offered.");

        // The carried stone always equals the ground taken out of the world, also after repeated and overlapping edits.
        var taken = 0;
        var most = 0;
        var unchanged = false;
        foreach (var (center, operation) in new[]
        {
            (ground, VolumeBrushOperation.Remove), (ground, VolumeBrushOperation.Remove),
            (ground with { X = ground.X + 1 }, VolumeBrushOperation.Remove), (ground with { Z = ground.Z + 2 }, VolumeBrushOperation.Remove),
            (air, VolumeBrushOperation.Add), (air with { Y = air.Y + 3 }, VolumeBrushOperation.Add),
            (air, VolumeBrushOperation.Remove), (air with { Y = air.Y + 3 }, VolumeBrushOperation.Remove)
        })
        {
            var open = OpenPoints(center);
            var points = operation == VolumeBrushOperation.Add ? open : open - 27;
            Check(operation != VolumeBrushOperation.Add || exploration.FillHold(terrain, center) is null, "A fill was held although there is enough stone.");
            var revision = exploration.ReadInventory()!.Items.Revision;
            Check(await EditAsync(center, operation).ConfigureAwait(false), $"A paid edit was refused ({operation} at {center}, {points} points, {Stone()} stone).");
            taken -= points;
            most = Math.Max(most, taken);
            unchanged |= points == 0;
            Check(Stone() == taken && exploration.ReadInventory()!.GroundSince(revision) == new GroundMove(points, -points),
                $"The world lost {taken} points of ground, but the player carries {Stone()} stone.");
        }
        Check(unchanged, "No edit left the ground as it was.");
        Check(most > 27 && taken == most, "Filling and digging the same place changed the stone.");

        // A full bag loses stone but never stops the shovel.
        var before = exploration.ReadInventory()!;
        var load = before.Items.Load;
        var ore = (int)((load.WeightCapacity - load.Weight - 500) / 250);
        var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        Check(exploration.CommitInventoryRoot(cut, before, before with { Items = InventoryOperations.AcquireOre(before.Items, ore).State }, token),
            "The bag was not filled.");
        begin = await exploration.BeginAsync(token).ConfigureAwait(false);
        terrain.BeginTick(begin);
        Check(await EditAsync(ground with { X = ground.X - 3 }, VolumeBrushOperation.Remove).ConfigureAwait(false), "A full bag stopped digging.");
        var full = exploration.ReadInventory()!;
        Check(!full.Items.Load.Overloaded && full.LastGround.Stone is > 0 and < 10 && full.LastGround.Stone < -full.LastGround.Points &&
            Stone() == taken + full.LastGround.Stone, "A full bag took the wrong amount of stone.");
        Check(GroundNotice(new(-18, 7), 40) == "\nStone +7 | Inventory 40\n11 stone did not fit and are lost." &&
            GroundNotice(new(-18, 18), 18) == "\nStone +18 | Inventory 18" && GroundNotice(new(9, -9), 0) == "\nStone -9 | Inventory 0" &&
            GroundNotice(default, 5).Length == 0, "A ground change has the wrong text.");

        await BuryAsync().ConfigureAwait(false);
        await DigLargeAsync().ConfigureAwait(false);

        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return $"PASS: digging gave {most} stone, one for each point, filling cost the same, a fill without stone or over a chest was refused and a full bag kept digging. " +
            "A dig module gives 125 stone at once and loses what does not fit. No renderer.";

        // A fill over a chest or bundle would close it for good, so the player gets a reason instead.
        async Task BuryAsync()
        {
            var above = FlightVector.Add(position, new(-4, 3, -4));
            var hits = new VolumeRayHit[1];
            using (var lease = terrain.TryRead()!)
                Check(lease.Raycast(above, FlightVector.Add(above, FlightVector.Scale(up, -8)), hits).Status == VolumeQueryStatus.Contact, "The fixture has no ground for a chest.");
            var foot = hits[0].Position;
            var center = planet.Descriptor.SampleAt(FlightVector.Add(foot, up)).Vertex;
            Check(exploration.BuriedHold(center) is null, "A fill of open ground is held.");
            foreach (var (kind, name) in new[] { (InventoryContainerKind.ReliefDrop, "bundle"), (InventoryContainerKind.Chest, "chest") })
            {
                var owner = new InventoryContainer(1, kind, FlightVector.Add(foot, FlightVector.Scale(up, 0.03)), [new(0, InventoryItem.Ore, 1)]);
                await SetItemsAsync(InventoryState.Empty with { Carried = [new(0, InventoryItem.Stone, 60)], Containers = [owner], NextContainerId = 2 }).ConfigureAwait(false);
                Check(exploration.BuriedHold(center) == $"Terrain fill is blocked by a {name}." && Opens(owner), $"A {name} can be buried.");
                Check(exploration.BuriedHold(center with { X = center.X - 3 }) is null, $"A {name} holds a fill beside it.");
            }

            // Without the check the chest is gone below the ground.
            var chest = exploration.ReadInventory()!.Items.Containers[0];
            Check(await EditAsync(center, VolumeBrushOperation.Add).ConfigureAwait(false) && !Opens(chest), "The fixture does not bury the chest.");
            Check(await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false) && Opens(chest), "The chest stays buried.");
            await SetItemsAsync(InventoryState.Empty).ConfigureAwait(false);
        }

        bool Opens(InventoryContainer owner)
        {
            using var lease = terrain.TryRead()!;
            return CanAccessInventory(lease, FlightVector.Add(owner.Position, new(-2.5, 0, 0)), owner, null);
        }

        async Task DigLargeAsync()
        {
            Check(exploration.SwitchHoleSize().StartsWith("Large holes need a dig module.", StringComparison.Ordinal) && !exploration._smallHole &&
                exploration.HoleHint.Length == 0 && Aim(VolumeBrushOperation.Remove).HalfWidth == 1, "A large hole needs no module.");
            await SetItemsAsync(InventoryState.Empty with { Carried = [new(0, InventoryItem.DigModule, 1)] }).ConfigureAwait(false);
            Check(exploration.DigHalfWidth == 1, "A carried module already digs large holes.");
            var fitted = InventoryOperations.Equip(exploration.ReadInventory()!.Items, 0, atWorkbench: true).State;
            await SetItemsAsync(fitted).ConfigureAwait(false);
            Check(exploration.HoleHint == " · H small hole" && Aim(VolumeBrushOperation.Add).HalfWidth == 1 &&
                Aim(VolumeBrushOperation.Remove) is { HalfWidth: 2 } large &&
                TerrainAimNotice(large with { Status = TerrainEditAimStatus.NoTarget }) == "Aim at visible terrain 4.5–10 m away.", "A fitted module digs another hole.");
            // Straight down the ground is 1.65 m away, so there is a view on ground between the two nearest distances.
            Check(exploration.SwitchHoleSize() == "Small hole: 3 × 3 × 3 points\nAim 3.5–10 m away." && exploration.HoleHint == " · H large hole", "H does not choose the small hole.");
            var between = false;
            for (exploration._pitch = -1.2f; !between && exploration._pitch < 0; exploration._pitch += 0.02f)
            {
                exploration._smallHole = true;
                between = exploration.AimTerrainEdit(terrain, state, VolumeBrushOperation.Remove).Status == TerrainEditAimStatus.Target;
                exploration._smallHole = false;
                between &= exploration.AimTerrainEdit(terrain, state, VolumeBrushOperation.Remove).Status == TerrainEditAimStatus.NoTarget;
            }
            Check(between, "A large hole may be nearer than 4.5 m.");

            Check(exploration.SmallHoleAdvice(2) == "\nA small hole may still work. H switches." && exploration.SmallHoleAdvice(1).Length == 0, "A refused large hole names no way out.");
            var deep = At(-6);
            Check(await EditAsync(deep, VolumeBrushOperation.Remove, 2).ConfigureAwait(false) && Stone() == 125 &&
                exploration.ReadInventory()!.LastGround == new GroundMove(-125, 125), $"A large hole gave {Stone()} stone.");
            Check(await EditAsync(deep, VolumeBrushOperation.Remove, 2).ConfigureAwait(false) && Stone() == 125, "An empty hole gave stone.");
            // 20 kg without a backpack: the module weighs 1.5 kg and 185 stone fit.
            Check(await EditAsync(deep with { Z = deep.Z + 5 }, VolumeBrushOperation.Remove, 2).ConfigureAwait(false) && Stone() == 185 &&
                exploration.ReadInventory()! is { LastGround: { Points: -125, Stone: 60 }, Items.Load.Overloaded: false }, $"A full bag holds {Stone()} stone.");
        }

        TerrainEditAim Aim(VolumeBrushOperation operation)
        {
            foreach (var pitch in new[] { -0.2f, -0.25f, -0.3f, -0.35f })
            {
                exploration._pitch = pitch;
                if (exploration.AimTerrainEdit(terrain, state, operation) is { Status: TerrainEditAimStatus.Target } aim)
                    return aim;
            }
            throw new InvalidOperationException("The fixture shows no ground.");
        }

        async Task SetItemsAsync(InventoryState items)
        {
            var current = exploration.ReadInventory()!;
            var seal = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            Check(exploration.CommitInventoryRoot(seal, current, current with { Items = items with { Revision = current.Items.Revision + 1 } }, token),
                "The fixture items were not set.");
            begin = await exploration.BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
        }

        LatticeCoordinate At(double height) => planet.Descriptor.SampleAt(FlightVector.Add(position, FlightVector.Scale(up, height))).Vertex;

        int Stone() => exploration.ReadInventory()!.Items.Count(InventoryItem.Stone);

        int OpenPoints(LatticeCoordinate center)
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
            Check(exploration.TryCountOpenPoints(lease, center, out var points), "The terrain at the edit is not loaded.");
            return points;
        }

        async Task<bool> EditAsync(LatticeCoordinate center, VolumeBrushOperation operation, int halfWidth = 1)
        {
            (var changed, begin) = await exploration.EditWithoutRendererAsync(terrain, begin, position, center, operation, token,
                halfWidth: halfWidth).ConfigureAwait(false);
            return changed;
        }
    }
}
