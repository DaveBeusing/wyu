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
    internal static async Task<string> ProveGroundCover(WorldSafetyPorts world, ReferencePlanet planet, PlanetVector position, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain();
        var selection = exploration.SelectTerrain(position, East);
        _ = await exploration.PublishPropProofTerrain(terrain, planet, position, selection, 1, token).ConfigureAwait(false);
        ConstructionState? buildings = null;
        var props = ReferenceProps.ForProof(planet, distant: true, buildings: () => buildings);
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
                $"The last block of the largest base took {beside.TotalMilliseconds:F2} ms. No renderer.";
        }
        finally { await props.StopAsync().ConfigureAwait(false); }
    }
}

internal sealed partial class ReferenceProps
{
    /// <summary>Every patch in reach of the eye stands where its plants can grow.</summary>
    internal string VerifyCover(Dictionary<(PropCellKey, uint), PlacedProp> shown)
    {
        var climate = planet.Climate ?? throw new InvalidOperationException("A world without a climate has no ground cover.");
        var kinds = new int[(int)ReferenceCoverKind.None];
        var triangles = 0;
        foreach (var prop in shown.Values.Where(static prop => prop.Model >= FirstCoverModel))
        {
            var kind = (ReferenceCoverKind)(prop.Model - FirstCoverModel);
            if (kind == ReferenceCoverKind.TallGrass && prop.Placement.Scale > ReedSize * .8f - .001f)
                kind = ReferenceCoverKind.Reeds;
            kinds[(int)kind]++;
            triangles += _assets[prop.Model].Far.Indices.Length / 3;
            var up = Unit(prop.Position);
            var height = Length(prop.Position) - planet.Descriptor.RadiusMeters - climate.WaterLevel(up);
            Check(height > (kind == ReferenceCoverKind.Reeds ? -.4 : .1), $"{kind} grow in the water, {height:F2} m.");
            Check(Math.Abs(Length(prop.Position) - planet.Descriptor.RadiusMeters - ExpectedElevation(prop.Position)) < CoverDugMeters + .2,
                $"{kind} grow on dug ground.");
            Check(!ClearsLandingPad(prop.Position), $"{kind} grow on the landing pad.");
            Check(_assets[prop.Model].Model.Range == ReferenceFoliage.CoverRange, "A cover model has another range.");
        }
        var covered = _soft.Values.Count(static cell => cell.Placements.Any(static prop => prop.ModelIndex >= FirstCoverModel));
        Check(covered < CoverCellCapacity, "The ground cover reaches its limit of cells and ends in view.");
        Check(_soft.Values.All(cell => cell.Placements.Length <= CellPlaces), "A cell holds more props than places.");
        return $"{kinds.Sum()} patches in reach ({string.Join(", ", kinds.Select(static (count, kind) => (count, kind)).Where(static pair => pair.count > 0)
            .Select(static pair => $"{pair.count} {(ReferenceCoverKind)pair.kind}"))}), {triangles} far triangles, {covered} covered cells";
    }

    /// <summary>The quick search beside a base hides the same plants as a test of every plant against every block.</summary>
    internal void VerifyBuilt()
    {
        Check(_rebuilt.Count == 0, "A cell beside a block waits for its plants.");
        foreach (var (key, cell) in _soft)
            Check(WithoutBuilt(cell).SequenceEqual(cell.Placements.Where(prop => _coverBoxes.All(box => IsFree(cell, prop, box)))), $"{key} shows the wrong plants beside a base.");
        Check((Buildings()?.BuildBoxes() ?? []).SequenceEqual(_coverBoxes), "The kept boxes are not those of the blocks.");
    }
}
