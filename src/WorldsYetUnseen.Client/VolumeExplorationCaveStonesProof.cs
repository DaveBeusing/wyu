using System.Diagnostics;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Places the stones of the cave worlds on real published terrain. There is no renderer, so nothing is drawn.
internal static partial class GameHost
{
    internal static void VerifyCaveStones()
    {
        VolumeExploration.VerifyCaveStoneShapes();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        foreach (var (seed, seams) in new[] { (CavePlanet.Seed, false), (CavePlanet.Seed, true), (7UL, true), (13UL, true) })
            Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyCaveStonesAsync(world, seed, seams, cancel.Token)));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyDeepCaveStonesAsync(world, cancel.Token)));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyDugCaveStonesAsync(world, cancel.Token)));
        // A boulder that is dug away must not come back beside the player.
        var before = Boulders(null);
        foreach (var boulder in before)
            foreach (var foot in Boulders(boulder))
                if (foot == boulder || !before.Contains(foot))
                    throw new InvalidOperationException($"A boulder stands {Length(Subtract(foot, boulder)):F1} m beside one that was dug away, {before.Min(old => Length(Subtract(foot, old))):F2} m from its old places.");
        // Every boulder stays when the ground far below one is dug, seen from the surface and from the cave.
        foreach (var depth in new[] { 0, 8 })
            if (before.Except(Boulders(Scale(Unit(before[0]), Length(before[0]) - 16), depth)).Any())
                throw new InvalidOperationException("Digging deep below an entrance removed a boulder at the surface.");
        Console.WriteLine($"PASS: {before.Count} boulders stay away after they were dug out. No renderer.");

        List<PlanetVector> Boulders(PlanetVector? dug, int depth = 8) =>
            RunEditProofWorld(world => VolumeExploration.SampleBouldersAsync(world, dug, depth, cancel.Token));
    }
}

internal sealed partial class VolumeExploration
{
    // Half of the terrain triangles at an entrance.
    private const int MaximumDrawnTriangles = 20_000;
    private const float LargestGap = 0.05f;
    // The widest camera angle of the game, in degrees.
    private const float WidestView = 100;
    private static readonly Guid StoneWorld = new("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11");

    internal static void VerifyCaveStoneShapes()
    {
        (int Near, int Far)[] triangles =
        [
            (CaveStones.DripstoneNearTriangles, CaveStones.DripstoneFarTriangles),
            (CaveStones.StalagmiteNearTriangles, CaveStones.StalagmiteFarTriangles),
            (CaveStones.StonesNearTriangles, CaveStones.StonesFarTriangles),
            (CaveStones.BoulderNearTriangles, CaveStones.BoulderFarTriangles),
            (CaveStones.SlabsNearTriangles, CaveStones.SlabsFarTriangles),
            (CaveStones.ScreeNearTriangles, CaveStones.ScreeFarTriangles),
            (CaveStones.PoolNearTriangles, CaveStones.PoolFarTriangles),
            (CaveStones.PlatesNearTriangles, CaveStones.PlatesFarTriangles),
        ];
        Check(CaveStones.Assets.Length == triangles.Length, "A kind of cave stone has no triangle limit.");
        for (var kind = 0; kind < triangles.Length; kind++)
        {
            var asset = CaveStones.Assets[kind];
            Check(asset.Near.Indices.Length == 3 * triangles[kind].Near && asset.Far.Indices.Length == 3 * triangles[kind].Far,
                $"Cave stone {kind} changed its triangles to {asset.Near.Indices.Length / 3} and {asset.Far.Indices.Length / 3}.");
            foreach (var mesh in new[] { asset.Near, asset.Far })
            {
                Check(mesh.Colors.Length == mesh.Positions.Length, $"Cave stone {kind} lost its colors.");
                foreach (var position in mesh.Positions)
                    Check(position.Length() <= asset.Model.Radius, $"Cave stone {kind} leaves its model sphere.");
            }
        }
        // The player walks through these, so none may reach the knee.
        foreach (var (kind, largest) in new[] { (CaveStones.Slabs, 1.2f), (CaveStones.Scree, 1.1f), (CaveStones.Pool, 1.2f), (CaveStones.Plates, 1.2f) })
            Check(ReferenceFoliage.Bounds(CaveStones.Assets[kind].Near.Positions).High.Y * largest < 0.45f, $"Cave stone {kind} is too high to walk through.");
        var tip = ReferenceFoliage.Bounds(CaveStones.Assets[CaveStones.Dripstone].Near.Positions).High.Y;
        Check(MathF.Abs(tip - CaveStones.DripstoneLength) < 1e-5f, "The dripstone has another length than its placement expects.");
    }

    internal static async Task<string> VerifyCaveStonesAsync(WorldSafetyPorts world, ulong seed, bool seams, CancellationToken token)
    {
        var cave = new CavePlanet(StoneWorld, seed, connected: seams, coal: seams);
        using var exploration = StoneProof(world, cave);
        using var terrain = exploration.CreateTerrain(restore: false);
        var place = new PlanetVector(CavePlanet.Radius - 8, 52, 35);
        ConstructionState? buildings = null;
        var staged = new Dictionary<PropCellKey, int>();
        var props = new CaveProps(cave) { Buildings = () => buildings, StagedForProof = (key, count) => staged[key] = count };
        try
        {
            // The stream with every model of the game must accept the stones.
            _ = new ConstructionVisuals().CreateStream(caveProps: new(cave) { ShowsSurfaces = true });
            props.UseAttachedStream(new ConstructionVisuals().CreateStream(caveProps: props));
            var elapsed = await PlaceAsync(place).ConfigureAwait(false);
            var stones = props.Stones.Values.SelectMany(static cell => cell).ToArray();
            var kinds = stones.CountBy(static stone => stone.Kind).ToDictionary();
            Check(kinds.GetValueOrDefault(CaveStones.Dripstone) >= 10 && kinds.GetValueOrDefault(CaveStones.Stones) >= 20,
                "The caves at the entrance have too few dripstones or loose stones to judge a distance.");
            Check(kinds.GetValueOrDefault(CaveStones.Boulder) >= 4, "No boulders mark the entrance.");
            var nearest = stones.Where(static stone => stone.Kind == CaveStones.Boulder).Min(static stone => CavePlacement.StartDistance(stone.Foot));
            Check(nearest >= CavePlacement.StartClearance, $"A boulder stands {nearest:F1} m from the start.");
            Check(stones.Length <= CaveProps.InstanceCapacity / 2, $"{stones.Length} stones come close to the capacity.");
            Check(staged.Values.Sum() == stones.Length, "The renderer refused stones.");
            // Rock hides many of these stones, so the game draws less.
            var triangles = stones.Where(stone => stone.Kind != CaveStones.Dripstone && Length(Subtract(stone.Foot, place)) < 14)
                .Max(stone => CountDrawnTriangles(stones, Add(stone.Foot, Scale(Unit(stone.Foot), PlanetSurfaceWalker.BodyHeight))));
            Check(triangles <= MaximumDrawnTriangles, $"One view draws {triangles} stone triangles.");
            using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The cave terrain is unavailable."))
                foreach (var stone in stones)
                {
                    CheckRoom(lease, stone);
                    CheckRock(lease, stone);
                }

            // The same stones appear from another place in the same terrain, and after it was sampled again.
            var before = props.Stones.ToDictionary();
            await PlaceAsync(Add(place, new(0, 9, 6))).ConfigureAwait(false);
            var shared = 0;
            foreach (var (key, cell) in props.Stones)
                if (before.TryGetValue(key, out var old))
                {
                    Check(cell.SequenceEqual(old), "A stone moved because the player walked.");
                    shared += cell.Count;
                }
            Check(shared > stones.Length / 3, "Too few stones stayed in range to compare them.");

            // A new block hides the stones around it and nothing else. Removing it brings them back.
            var all = staged.Where(cell => props.Stones.ContainsKey(cell.Key)).Sum(static cell => cell.Value);
            var beside = props.Stones.Values.SelectMany(static cell => cell).First(static stone => stone.Kind == CaveStones.Dripstone);
            Check(ConstructionAnchor.TryCreate(beside.Foot, out var anchor), "The proof block has no anchor.");
            anchor = anchor with { Id = 1 };
            var block = new ConstructionBlock(2, 1, 0, 0, 0, ConstructionBlockType.Cube, 0);
            buildings = new(2, 3, [anchor], [block]);
            var boxes = buildings.BuildBoxes().ToArray();
            props.Pump();
            var hidden = props.Stones.Values.SelectMany(static cell => cell).Count(stone => !CaveProps.IsFree(stone, boxes));
            Check(hidden > 0 && Shown() == all - hidden, $"A block hid {all - Shown()} instead of {hidden} stones.");
            await PlaceAsync(place).ConfigureAwait(false);
            Check(props.Stones.Values.SelectMany(static cell => cell).Any(stone => !CaveProps.IsFree(stone, boxes)) &&
                Shown() < stones.Length, "Terrain that loads later shows stones inside a building.");
            buildings = ConstructionState.Empty;
            props.Pump();
            Check(Shown() == stones.Length, "Stones stay hidden after their building is gone.");

            // Only a boulder stops the player.
            var boulder = stones.First(static stone => stone.Kind == CaveStones.Boulder);
            Check(props.FindSolid(boulder.Foot) is { Boxes.Length: > 0 }, "A boulder is not solid.");
            Check(props.FindSolid(stones.Where(static stone => stone.Kind == CaveStones.Dripstone).MinBy(static stone => Length(stone.Foot)).Foot) is null,
                "A dripstone blocks the cave.");

            // An edit samples only the cells around it.
            var center = cave.Descriptor.SampleAt(beside.Foot).Vertex;
            var edit = new VolumeBrushIntent(1, 1, 1, new(center.X - 1, center.Y - 1, center.Z - 1),
                new(center.X + 1, center.Y + 1, center.Z + 1), VolumeBrushOperation.Remove, 0);
            var affected = props.RenderCoverage.ToArray().Count(key => CavePlacement.Affects(cave.Descriptor, key, edit));
            var inside = props.Stones.Single(cell => cell.Value.Contains(beside)).Key;
            Check(CavePlacement.Affects(cave.Descriptor, inside, edit) && affected < props.RenderCoverage.Length / 3,
                $"An edit samples {affected} of {props.RenderCoverage.Length} cells again.");
            return FormattableString.Invariant($"PASS: cave stones {cave.DisplayName} {seed}: {string.Join(", ", kinds.OrderBy(static kind => kind.Key).Select(static kind => $"kind {kind.Key} x{kind.Value}"))}, at most {triangles} triangles in a view, ") +
                FormattableString.Invariant($"placed in {elapsed:F0} ms on a worker, {hidden} hidden by a block, {affected} of {props.RenderCoverage.Length} cells after an edit. No renderer.");
        }
        finally
        {
            await props.StopAsync().ConfigureAwait(false);
        }

        int Shown() => props.Stones.Keys.Sum(key => staged.GetValueOrDefault(key));

        // Like the game, every placement follows a new publication of the terrain window.
        async Task<double> PlaceAsync(PlanetVector position)
        {
            await exploration.PublishStoneTerrainAsync(terrain, cave.Field, place, token).ConfigureAwait(false);
            var started = Stopwatch.GetTimestamp();
            props.Refresh(terrain, exploration._published, exploration.SelectTerrain(place, CavePlanet.Heading), position, null, token);
            while (props.Sampling)
            {
                await Task.Delay(1, token).ConfigureAwait(false);
                props.Pump();
            }
            Check(props.Failed == 0 && props.Stones.Count == props.RenderCoverage.Length, "The cave stones were not sampled.");
            return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }

        // A player must fit under every dripstone.
        static void CheckRoom(VolumeStreamingLease lease, CaveStone stone)
        {
            if (stone.Kind != CaveStones.Dripstone)
                return;
            var up = Unit(stone.Foot);
            var tip = Add(stone.Foot, Scale(up, -stone.Scale * CaveStones.DripstoneLength));
            Span<VolumeRayHit> hits = stackalloc VolumeRayHit[4];
            Check(lease.Raycast(tip, Add(tip, Scale(up, -PlanetSurfaceWalker.BodyHeight)), hits, CaveTerrain.Queries).Status !=
                VolumeQueryStatus.Contact, "A dripstone hangs in the way of the player.");
        }
    }

    // Slabs come from slate and blocks from basalt. Ore stays visible. Water is level and nothing floats.
    private static void CheckRock(VolumeStreamingLease lease, CaveStone stone)
    {
        if (stone.Kind is not (CaveStones.Slabs or CaveStones.Scree or CaveStones.Pool or CaveStones.Plates))
            return;
        var up = Unit(stone.Foot);
        var axis = Vector3.Transform(Vector3.UnitY, stone.Rotation);
        if (stone.Kind == CaveStones.Pool)
            Check(Vector3.Distance(axis, ProceduralGlobe.Float(up)) < 1e-3f, "A pool is not level.");
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[4];
        var ray = lease.Raycast(Add(stone.Foot, Scale(up, 0.2)), Add(stone.Foot, Scale(up, -0.2)), hits, CaveTerrain.Queries);
        Check(ray.Count > 0 && hits[0].Material is not (CavePlanet.Ore or CavePlanet.Coal), $"Cave stone {stone.Kind} hides ore.");
        Check(stone.Kind is not (CaveStones.Slabs or CaveStones.Scree) ||
            (hits[0].Material is CavePlanet.ShallowRock or CavePlanet.DeepRock) == (stone.Kind == CaveStones.Scree),
            $"Cave stone {stone.Kind} lies on the wrong rock.");
        // The lower edge of every form lies in the ground.
        var positions = CaveStones.Assets[stone.Kind].Near.Positions;
        var lowest = ReferenceFoliage.Bounds(positions).Low.Y;
        var deepest = 0f;
        foreach (var position in positions)
            if (stone.Kind != CaveStones.Scree && position.Y < lowest + 0.1f)
            {
                var place = Vector3.Transform(position * stone.Scale, stone.Rotation);
                var bottom = Add(stone.Foot, new PlanetVector(place.X, place.Y, place.Z));
                var high = Add(bottom, new PlanetVector(axis.X, axis.Y, axis.Z));
                var low = Add(bottom, Scale(new PlanetVector(axis.X, axis.Y, axis.Z), -2));
                if (lease.Raycast(high, low, hits, CaveTerrain.Queries).Status == VolumeQueryStatus.Contact)
                    deepest = MathF.Max(deepest, (float)Length(Subtract(hits[0].Position, high)) - 1);
            }
        Check(deepest < LargestGap, $"Cave stone {stone.Kind} of size {stone.Scale:F2} floats {deepest:F2} m above the ground.");
    }

    /// <summary>The deep caves have the most stones, and only there every kind of rock debris and water occurs together.</summary>
    internal static async Task<string> VerifyDeepCaveStonesAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var cave = new CavePlanet(StoneWorld, 1, connected: true, coal: true);
        var place = new PlanetVector(CavePlanet.Radius - 76, 42, 35);
        CaveStone[] stones = [];
        await SampleStonesAsync(world, cave, cave.Field, place, token, lease =>
        {
            var placement = new CavePlacement(cave);
            stones = [.. placement.Sample(lease, placement.Cover(place), token).Values.SelectMany(static cell => cell)];
            foreach (var stone in stones)
                CheckRock(lease, stone);
        }).ConfigureAwait(false);
        foreach (var kind in new[] { CaveStones.Slabs, CaveStones.Scree, CaveStones.Pool, CaveStones.Plates })
            Check(stones.Count(stone => stone.Kind == kind) >= 3, $"The deep caves have too few stones of kind {kind}.");
        var triangles = stones.Where(static stone => stone.Kind != CaveStones.Dripstone)
            .Max(stone => CountDrawnTriangles(stones, Add(stone.Foot, Scale(Unit(stone.Foot), PlanetSurfaceWalker.BodyHeight))));
        Check(triangles <= MaximumDrawnTriangles, $"One view in the deep caves draws {triangles} stone triangles.");
        return $"PASS: {stones.Length} stones of every rock lie in the deep caves, at most {triangles} triangles in a view. No renderer.";
    }

    // The most triangles that the prop stream selects in any direction from one eye, with every stone near as long as it can be.
    private static int CountDrawnTriangles(CaveStone[] stones, PlanetVector eye)
    {
        var up = Unit(eye);
        var side = Unit(new PlanetVector(up.Y, -up.X, 0));
        var ahead = new PlanetVector(up.Y * side.Z - up.Z * side.Y, up.Z * side.X - up.X * side.Z, up.X * side.Y - up.Y * side.X);
        var visible = new List<(Vector3 Place, float Radius, int Triangles)>();
        foreach (var stone in stones)
        {
            var asset = CaveStones.Assets[stone.Kind];
            var offset = Subtract(stone.Foot, eye);
            var (distance, radius) = ((float)Length(offset), asset.Model.Radius * stone.Scale);
            if (distance - radius <= asset.Model.Range)
                visible.Add((new((float)Dot(offset, side), (float)Dot(offset, up), (float)Dot(offset, ahead)), radius,
                    (distance <= asset.Model.NearExit ? asset.Near : asset.Far).Indices.Length / 3));
        }
        var tall = MathF.Tan(WidestView * MathF.PI / 360);
        var wide = tall * 16 / 9;
        var most = 0;
        for (var pitch = -75; pitch <= 75; pitch += 15)
            for (var yaw = 0; yaw < 360; yaw += 15)
            {
                var view = Matrix4x4.CreateRotationY(yaw * MathF.PI / 180) * Matrix4x4.CreateRotationX(pitch * MathF.PI / 180);
                var drawn = 0;
                foreach (var (at, radius, triangles) in visible)
                {
                    var seen = Vector3.Transform(at, view);
                    if (seen.Z >= -radius && MathF.Abs(seen.X) - seen.Z * wide <= radius * MathF.Sqrt(1 + wide * wide) &&
                        MathF.Abs(seen.Y) - seen.Z * tall <= radius * MathF.Sqrt(1 + tall * tall))
                        drawn += triangles;
                }
                most = Math.Max(most, drawn);
            }
        return most;
    }

    /// <summary>Old worlds contain dug rooms. Nothing may stand or hang in them.</summary>
    internal static async Task<string> VerifyDugCaveStonesAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var cave = new CavePlanet(StoneWorld, CavePlanet.Seed);
        var room = new DugRoom(cave.Field, Scale(Unit(new PlanetVector(CavePlanet.Radius, 80, 80)), CavePlanet.Radius - 9), 7);
        var stones = await SampleStonesAsync(world, cave, room, room.Center, token, lease =>
        {
            var hits = new VolumeRayHit[4];
            Check(lease.Raycast(room.Center, Add(room.Center, Scale(Unit(room.Center), -12)), hits, CaveTerrain.Queries).Status == VolumeQueryStatus.Contact,
                "The proof room has no floor.");
        }).ConfigureAwait(false);
        Check(stones.Count > 0, "The ground around the dug room has no stones to compare with.");
        Check(stones.All(stone => Length(Subtract(stone.Foot, room.Center)) > room.Radius + 0.5), "A stone stands in a dug room.");
        return "PASS: a dug room stays free of cave stones. No renderer.";
    }

    /// <summary>The boulders at an entrance where few fit, so most of its cells have only the one that marks the edge.</summary>
    internal static async Task<List<PlanetVector>> SampleBouldersAsync(WorldSafetyPorts world, PlanetVector? dug, int depth, CancellationToken token)
    {
        var cave = new CavePlanet(StoneWorld, 13, connected: true, coal: true);
        IPlanetBrickSource field = dug is { } hole ? new DugRoom(cave.Field, hole, 2) : cave.Field;
        var stones = await SampleStonesAsync(world, cave, field, new(CavePlanet.Radius - depth, 52, 35), token).ConfigureAwait(false);
        return [.. stones.Where(static stone => stone.Kind == CaveStones.Boulder).Select(static stone => stone.Foot)];
    }

    private static async Task<List<CaveStone>> SampleStonesAsync(WorldSafetyPorts world, CavePlanet cave, IPlanetBrickSource field,
        PlanetVector place, CancellationToken token, Action<VolumeStreamingLease>? inspect = null)
    {
        using var exploration = StoneProof(world, cave);
        // Changed ground cannot be the natural source of an editable terrain, so this one is read-only.
        var unit = exploration.Charge(exploration.SelectTerrain(place, CavePlanet.Heading));
        var baseline = unit + unit with { LeaseSlots = unit.LeaseSlots + 16 };
        using var terrain = new VolumeStreamingCoordinator(world, cave.Descriptor,
            new(baseline + unit + unit + unit + unit, baseline, unit, unit, unit, unit, 12, 12, 256));
        await exploration.PublishStoneTerrainAsync(terrain, field, place, token).ConfigureAwait(false);
        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The dug terrain is unavailable.");
        inspect?.Invoke(lease);
        var placement = new CavePlacement(cave);
        return [.. placement.Sample(lease, placement.Cover(place), token).Values.SelectMany(static cell => cell)];
    }

    private static VolumeExploration StoneProof(WorldSafetyPorts world, CavePlanet cave) =>
        new(world, null, null!, null, null, null, null, freeTestWorld: true) { UnsavedCave = cave };

    private async Task PublishStoneTerrainAsync(VolumeStreamingCoordinator terrain, IPlanetBrickSource field, PlanetVector position,
        CancellationToken token)
    {
        var selection = SelectTerrain(position, CavePlanet.Heading);
        var revision = _published.TerrainRevision;
        var view = terrain.ChangeView(terrain.View.Frame.TryRebase(position, out var frame) ? frame : terrain.View.Frame, 1);
        Check(terrain.ConfirmMask(view), "The cave stone mask was refused.");
        Check(terrain.TryStage(VolumeWorkClass.Movement, selection, revision, 1, MeshBytes, Charge(selection), field, out var staged) ==
            VolumeAdmission.Accepted && staged is not null, "The cave stone terrain was refused.");
        using var work = staged!;
        Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "The cave stone terrain did not build.");
        await PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
    }

    private sealed class DugRoom(PlanetGeologyField natural, PlanetVector center, double radius) : IPlanetBrickSource
    {
        internal PlanetVector Center => center;
        internal double Radius => radius;
        public PlanetDescriptor Descriptor => natural.Descriptor;
        public ushort SampleMaterial(LatticeCoordinate cell) => natural.SampleMaterial(cell);
        public long SampleDensity(LatticeCoordinate vertex) => Math.Max(natural.SampleDensity(vertex),
            (long)(Math.Clamp(radius - Length(Subtract(new(vertex.X, vertex.Y, vertex.Z), center)), -4, 4) * PlanetDensityField.UnitsPerCell));
    }
}
