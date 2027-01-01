using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Ground cover on real terrain, with the real samplers and prop admission but without a renderer.
internal sealed partial class VolumeExploration
{
    internal static PlanetVector[] FindBiomes(ReferencePlanet planet)
    {
        var biomes = new ReferenceBiomes(planet);
        var radius = planet.Descriptor.RadiusMeters;
        return [.. Enum.GetValues<ReferenceBiome>().Select(biome => Enumerable.Range(0, 4096).Select(static index => index * Math.Tau / 4096)
            .Select(angle => Scale(Unit(new(Math.Cos(angle), .31 * Math.Sin(angle), Math.Sin(angle))), radius))
            .First(place => biomes.Evaluate(place) is var blend && blend.Dominant == biome && blend is { Meadow: 255 } or { Steppe: 255 } or { Highland: 255 }))
            .Select(place => Scale(Unit(place), radius + planet.GroundHeight(place)))];
    }

    /// <summary>More kinds of plants leave every rock, every trunk and its collision in Far Horizon where saved worlds have them.</summary>
    internal static async Task<string> ProveKeptPlants(WorldSafetyPorts world, ReferencePlanet planet, PlanetVector position, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain();
        var selection = exploration.SelectTerrain(position, East);
        _ = await exploration.PublishPropProofTerrain(terrain, planet, position, selection, 1, token).ConfigureAwait(false);
        var views = new ReferenceProps.PlacedProp[2][];
        var solid = new int[2];
        ReferenceProps[] both = [ReferenceProps.ForProof(planet, distant: true, solid: true), ReferenceProps.ForProof(planet, distant: true, solid: true, plants: true)];
        for (var index = 0; index < both.Length; index++)
        {
            var props = both[index];
            await props.PrepareDistant(selection, token).ConfigureAwait(false);
            var placed = await props.PlaceForProofAsync(terrain, exploration._published, selection, position, null, token).ConfigureAwait(false);
            views[index] = [.. ReferenceProps.Read(placed.Receipts.Values), .. props.ReadHills(selection, token)];
            await props.StopAsync().ConfigureAwait(false);
        }
        var known = views[1].ToDictionary(static prop => prop.Id);
        var (crowns, undergrowth) = (0, 0);
        foreach (var old in views[0])
        {
            Check(known.Remove(old.Id, out var now), "A plant or rock of a saved world is gone.");
            // The place of a cell is that of its first prop, which the cover does not change.
            Check(now.Origin == old.Origin && now.Placement.Translation == old.Placement.Translation && now.Placement.Scale == old.Placement.Scale &&
                now.Placement.Orientation == old.Placement.Orientation, "A plant or rock of a saved world moved.");
            var tree = ReferenceProps.IsTree(old.Model);
            Check(now.Model == old.Model || tree && ReferenceProps.IsTree(now.Model) ||
                old.Model == (int)ReferencePlant.Grass && (ReferencePlant)now.Model is ReferencePlant.Fern or ReferencePlant.Bush,
                $"{(ReferencePlant)old.Model} became {(ReferencePlant)now.Model}.");
            if (now.Model != old.Model)
                _ = tree ? crowns++ : undergrowth++;
            if (Length(Subtract(old.Position, position)) > 24 || !tree && old.Model != (int)ReferencePlant.Boulder)
                continue;
            for (var index = 0; index < both.Length; index++)
                solid[index] += both[index].FindSolid(terrain, exploration._published, old.Position) is null ? 0 : 1;
            Check(both[0].SolidForProof.SequenceEqual(both[1].SolidForProof), "A trunk or rock has another collision.");
        }
        Check(known.Values.All(static prop => prop.Model >= ReferenceProps.FirstCoverModel), "Something besides ground cover is new.");
        Check(solid[0] > 0 && solid[0] == solid[1], "No trunk or rock was compared.");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return $"PASS: {new ReferenceBiomes(planet).Describe(position)} of Far Horizon seed {planet.Descriptor.Seed}: {views[0].Length} plants and rocks kept place, size and " +
            $"collision, {crowns} trees have another crown, {undergrowth} clumps of grass are ferns or bushes, {known.Count} patches of cover are new.";
    }

    internal static async Task<string> ProveGroundCover(WorldSafetyPorts world, ReferencePlanet planet, PlanetVector position, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain();
        var selection = exploration.SelectTerrain(position, East);
        _ = await exploration.PublishPropProofTerrain(terrain, planet, position, selection, 1, token).ConfigureAwait(false);
        ConstructionState? buildings = null;
        var props = ReferenceProps.ForProof(planet, distant: true, buildings: () => buildings, plants: true);
        try
        {
            var screen = new ReferenceProps.DistantScreen(props);
            await props.PrepareDistant(selection, token).ConfigureAwait(false);
            var started = Stopwatch.GetTimestamp();
            props.Refresh(terrain, exploration._published, selection, position, null, token);
            while (props.PlacementActive || props.DistantStagingPending)
            {
                await Task.Delay(1, token).ConfigureAwait(false);
                props.Pump();
                screen.Present(position);
            }
            var elapsed = Stopwatch.GetElapsedTime(started);
            Check(props.Failed == 0, "A placement with ground cover failed.");
            var before = screen.ReadAll();
            var result = props.VerifyCover(before);

            // A block on the nearest patch.
            var patch = before.Values.Where(static prop => prop.Model >= ReferenceProps.FirstCoverModel)
                .MinBy(prop => Length(Subtract(prop.Position, position)));
            Check(ConstructionAnchor.TryCreate(patch.Position, out var anchor), "The patch is no place for a block.");
            buildings = new(1, 3, [anchor with { Id = 1 }], [new(2, 1, 0, 0, 0, ConstructionBlockType.Cube, 0)]);
            screen.Restart();
            props.Pump();
            screen.Present(position);
            var built = screen.ReadAll();
            var gone = before.Keys.Except(built.Keys).Select(key => before[key]).ToArray();
            Check(gone.Contains(patch) && gone.All(prop => ReferenceProps.IsSoft(prop.Model) && Length(Subtract(prop.Position, patch.Position)) < 5) &&
                built.Count + gone.Length == before.Count, "A block does not clear the soft plants around it, and only those.");
            Check(screen.Staged is > 0 and <= 9, $"One block replaced {screen.Staged} cells.");
            var replaced = screen.Staged;
            props.Pump();
            Check(screen.Staged == replaced, "Unchanged buildings replaced a cell.");
            buildings = ConstructionState.Empty;
            props.Pump();
            screen.Present(position);
            var cleared = screen.ReadAll();
            Check(cleared.Count == before.Count && before.All(pair => cleared.TryGetValue(pair.Key, out var prop) && prop == pair.Value),
                "The plants do not come back when the block is gone.");

            // A block in a wide crown gives a saved world its spruce back.
            var crowns = 0;
            foreach (var tree in planet.Climate is null ? before.Values.Where(prop => prop.Model >= ReferenceProps.BroadleafModelIndex &&
                ReferenceProps.IsTree(prop.Model) && Length(Subtract(prop.Position, position)) < 30).Take(8) : [])
            {
                var side = Unit(Subtract(East, Scale(Unit(tree.Position), Dot(East, Unit(tree.Position)))));
                var height = (tree.Model == (int)ReferencePlant.Acacia ? 4.1 : 2.6) * tree.Placement.Scale;
                foreach (var (away, other) in new[] { (.7, true), (5.5, false) })
                {
                    Check(ConstructionAnchor.TryCreate(Add(tree.Position, Add(Scale(Unit(tree.Position), height), Scale(side, away))), out var block), "The crown is no place for a block.");
                    buildings = new(1, 3, [block with { Id = 1 }], [new(2, 1, 0, 0, 0, ConstructionBlockType.Cube, 0)]);
                    props.Pump();
                    props.VerifyBuilt();
                    screen.Present(position);
                    var now = screen.ReadAll()[(tree.Id.Cell, tree.Id.Ordinal)];
                    Check(now.Position == tree.Position && now.Placement.Scale == tree.Placement.Scale && now.Placement.Orientation == tree.Placement.Orientation &&
                        now.Model == (other ? ReferenceProps.TreeModelIndex : tree.Model), $"A block {away} m from a trunk shows {(ReferencePlant)now.Model}.");
                }
                crowns++;
            }
            Check(planet.Climate is not null || crowns > 0 || new ReferenceBiomes(planet).Evaluate(position).Dominant == ReferenceBiome.Highland, "No crown was compared.");
            buildings = ConstructionState.Empty;
            props.Pump();
            screen.Present(position);
            Check(screen.ReadAll().All(pair => before[pair.Key] == pair.Value), "A crown does not come back when the block is gone.");

            // One more block beside the largest base costs the frame as little as beside a small one.
            var slab = Enumerable.Range(0, ConstructionState.MaximumBlocks).Select(static index =>
                new ConstructionBlock((uint)index + 2, 1, (short)(index % 48), 0, (short)(index / 48), ConstructionBlockType.Cube, 0)).ToArray();
            buildings = new(2, (uint)slab.Length + 2, [anchor with { Id = 1 }], [.. slab[..^1]]);
            props.Pump();
            screen.Present(position);
            buildings = new(3, (uint)slab.Length + 2, [anchor with { Id = 1 }], [.. slab]);
            screen.Restart();
            var pump = Stopwatch.GetTimestamp();
            props.Pump();
            var beside = Stopwatch.GetElapsedTime(pump);
            props.VerifyBuilt();
            var window = props.MeasureBuilt();
            Check(screen.Staged <= 9, $"One block beside a large base replaced {screen.Staged} cells.");
            screen.Present(position);
            buildings = null;
            props.Pump();
            props.VerifyBuilt();
            screen.Present(position);
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));

            // No plants in a fresh pit.
            var begin = await exploration.BeginAsync(token).ConfigureAwait(false);
            _ = terrain.BeginTick(begin);
            _ = await exploration.ExecuteLocalEditCpuStep(terrain, reuse: true, begin, position, planet.Descriptor.SampleAt(patch.Position).Vertex,
                VolumeBrushOperation.Remove, false, Add(patch.Position, Scale(Unit(patch.Position), 6)),
                Add(patch.Position, Scale(Unit(patch.Position), -10)), token).ConfigureAwait(false);
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            props.Refresh(terrain, exploration._published, selection, position, null, token);
            while (props.PlacementActive || props.DistantStagingPending)
            {
                await Task.Delay(1, token).ConfigureAwait(false);
                props.Pump();
                screen.Present(position);
            }
            var dug = screen.ReadAll();
            Check(!dug.Values.Any(prop => prop.Model >= ReferenceProps.FirstCoverModel && Length(Subtract(prop.Position, patch.Position)) < .9),
                "Plants stand in a fresh pit.");
            props.VerifyCover(dug);
            return $"PASS: ground cover seed {planet.Descriptor.Seed}: {result}, placed with all props in {elapsed.TotalMilliseconds:F0} ms. " +
                $"A block hid {gone.Length} plants in {replaced} cells, and they came back. " +
                $"{crowns} crowns gave way to a block. The last block of the largest base took {beside.TotalMilliseconds:F2} ms, all cells of a window beside it {window:F2} ms. No renderer.";
        }
        finally { await props.StopAsync().ConfigureAwait(false); }
    }
}

internal sealed partial class ReferenceProps
{
    /// <summary>Every patch in reach of the eye stands where its plants can grow.</summary>
    internal string VerifyCover(Dictionary<(PropCellKey, uint), PlacedProp> shown)
    {
        var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var triangles = 0;
        foreach (var prop in shown.Values.Where(static prop => prop.Model >= FirstCoverModel))
        {
            var reeds = prop.Model == CoverModel(ReferenceCoverKind.Reeds) && prop.Placement.Scale > ReedSize * .8f - .001f;
            var kind = prop.Model >= FirstDetailModel ? ((ReferenceDetailKind)(prop.Model - FirstDetailModel)).ToString()
                : (reeds ? ReferenceCoverKind.Reeds : (ReferenceCoverKind)(prop.Model - FirstCoverModel)).ToString();
            kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
            triangles += _assets[prop.Model].Far.Indices.Length / 3;
            var up = Unit(prop.Position);
            var height = Length(prop.Position) - planet.Descriptor.RadiusMeters - (planet.Climate?.WaterLevel(up) ?? 0);
            Check(planet.Climate is null || height > (reeds ? -.4 : .1), $"{kind} grow in the water, {height:F2} m.");
            Check(Math.Abs(Length(prop.Position) - planet.Descriptor.RadiusMeters - ExpectedElevation(prop.Position)) < CoverDugMeters + .01,
                $"{kind} grow on dug ground.");
            Check(!ClearsLandingPad(prop.Position), $"{kind} grow on the landing pad.");
            Check(_assets[prop.Model].Model.Range == (prop.Model < FirstDetailModel ? ReferenceFoliage.CoverRange : ReferenceFoliage.DetailRange((ReferenceDetailKind)(prop.Model - FirstDetailModel))),
                "A cover model has another range.");
        }
        var covered = _soft.Values.Count(static cell => cell.Placements.Any(static prop => prop.ModelIndex >= FirstCoverModel));
        Check(covered < CoverCellCapacity, "The ground cover reaches its limit of cells and ends in view.");
        Check(_soft.Values.All(cell => cell.Placements.Length <= CellPlaces), "A cell holds more props than places.");
        Check(shown.Values.Any(static prop => prop.Model >= FirstDetailModel), "No small thing lies between the cover.");
        return $"{kinds.Values.Sum()} patches and small things in reach ({string.Join(", ", kinds.Select(static pair => $"{pair.Value} {pair.Key}"))}), {triangles} far triangles, {covered} covered cells";
    }

    internal IEnumerable<ConstructionBox?> SolidForProof => _solid.OrderBy(static pair => pair.Key.Cell.X).ThenBy(static pair => pair.Key.Cell.Y)
        .ThenBy(static pair => pair.Key.Cell.Z).ThenBy(static pair => pair.Key.Ordinal).Select(static pair => pair.Value);

    internal IEnumerable<PlacedProp> ReadHills(VolumeStreamingSelection selection, CancellationToken token) =>
        PlaceDistant(selection, token).Cells.SelectMany(static cell => cell.Placements.Select(prop => new PlacedProp(new(0, Recipe, cell.Key, prop.Ordinal),
            prop.ModelIndex, new(cell.Origin.X, cell.Origin.Y, cell.Origin.Z), prop)));

    /// <summary>Milliseconds to compare every cell with the base, as a new terrain window does. The median of nine.</summary>
    internal double MeasureBuilt() => Enumerable.Range(0, 9).Select(_ =>
    {
        var started = Stopwatch.GetTimestamp();
        foreach (var cell in _soft.Values)
            WithoutBuilt(cell);
        return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }).Order().ElementAt(4);

    /// <summary>The quick search beside a base hides the same plants as a test of every plant against every block.</summary>
    internal void VerifyBuilt()
    {
        Check(_rebuilt.Count == 0, "A cell beside a block waits for its plants.");
        foreach (var (key, cell) in _soft)
            Check(WithoutBuilt(cell).SequenceEqual(BesideBoxes(cell, _coverBoxes)), $"{key} shows the wrong plants beside a base.");
        Check((Buildings()?.BuildBoxes() ?? []).SequenceEqual(_coverBoxes), "The kept boxes are not those of the blocks.");
    }
}
