using System.Numerics;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// WP16 placement across edits, Save/Continue and LOD changes. Uses the real sampler, terrain worker, save slot and
// engine selection without a renderer, so it says nothing about native uploads, draws or timing.
internal static partial class GameHost
{
    internal static void VerifyReferencePropEdits()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        var receipts = RunEditProofWorld(world =>
            VolumeExploration.ProveReferencePropEdit(world, planet, null, cancel.Token));
        ReferenceProps.VerifyLodHysteresis(receipts);
    }

    internal static void VerifyReferencePropContinue(string fixtureRoot)
    {
        foreach (var seed in new ulong[] { 42, 20261110 })
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var root = Path.Combine(fixtureRoot, "props-continue",
                seed.ToString(System.Globalization.CultureInfo.InvariantCulture), "v2");
            Dictionary<PropCellKey, byte[]> saved;
            Guid id;
            using (var slot = VolumeWorldSlot.Create(root, seed, VolumeWorldSlot.WorldProfile.Reference))
            {
                id = VolumeWorldSlot.List(root).Single();
                saved = RunEditProofWorld(world =>
                    VolumeExploration.ProveReferencePropEdit(world, slot.Planet!, slot, cancel.Token));
            }
            using var continued = VolumeWorldSlot.Open(root, id, out var status);
            if (status != VolumeSlotStatus.Loaded || continued?.Checkpoint is not { } checkpoint)
                throw new InvalidOperationException($"Prop Continue could not reopen the edited save ({status}).");
            var restored = RunEditProofWorld(world =>
                VolumeExploration.ProveReferencePropRestore(world, continued, cancel.Token), checkpoint.Tick);
            Check(ReferenceProps.SameReceipts(saved, restored), "Continue changed prop IDs, models, transforms or tints.");
            Console.WriteLine($"PASS: props Save/Continue seed {seed}: {restored.Count} cells match after a support edit. No renderer.");
        }
    }
}

internal sealed partial class VolumeExploration
{
    // Place props, remove the ground beneath a tree, and return the placements of the edited terrain.
    internal static async Task<Dictionary<PropCellKey, byte[]>> ProveReferencePropEdit(WorldSafetyPorts world,
        ReferencePlanet planet, VolumeWorldSlot? slot, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, slot, null);
        using var terrain = exploration.CreateTerrain();
        var position = planet.FindSpawnCandidates().First();
        var selection = exploration.SelectTerrain(position, East);
        var begin = await exploration.PublishPropProofTerrain(terrain, planet, position, selection, 1, token).ConfigureAwait(false);
        Check(planet.TryConfirmSpawn(terrain, position, out var spawn), "Prop proof spawn failed.");
        var movement = terrain.TryPlanMovement(new(spawn.Foot, East, default), 0, 0, out _)
            ?? throw new InvalidOperationException("Prop proof standing player refused.");
        var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        var prepared = terrain.TryPrepareMovement(movement, cut, [])
            ?? throw new InvalidOperationException("Prop proof pose publication refused.");
        Check(exploration.Finish(cut, prepared).Status == BarrierStatus.Committed, "Prop proof pose did not commit.");

        var props = ReferenceProps.ForProof(planet, solid: true);
        try
        {
            var before = await Place(selection, null).ConfigureAwait(false);
            Check(props.CoverageCount == ReferenceProps.RenderCellCapacity && before.Requests == props.CoverageCount,
                "The first publication did not sample its whole prop coverage.");
            // A second placement instance has nothing to reuse and must reach the same result.
            var repeated = await PlaceCompletely(selection).ConfigureAwait(false);
            Check(repeated.Requests == before.Requests && ReferenceProps.SameReceipts(before.Receipts, repeated.Receipts),
                "Sampling the same terrain twice changed prop placement.");

            // A landing shows the same props in waves.
            var gradual = await ReferenceProps.PlaceGraduallyForProofAsync(planet, terrain, exploration._published, selection,
                position, token).ConfigureAwait(false);
            Check(gradual.Requests == before.Requests && ReferenceProps.SameReceipts(before.Receipts, gradual.Receipts),
                "Showing props in waves changed prop placement.");

            // The nearest tree stays inside the editable terrain window; the clearance keeps the ground under the player.
            var tree = ReferenceProps.Read(before.Receipts.Values)
                .Where(prop => prop.Model == ReferenceProps.TreeModelIndex && Distance(prop) > 6).MinBy(Distance);
            Check(tree.Id != default, "The reference sampler placed no tree near the player.");
            ReferenceStonesVerification.VerifyPlacement(before.Receipts,
                (await PlaceCompletely(selection, texturedStones: true).ConfigureAwait(false)).Receipts);
            var trunks = Trunks(tree.Position);
            Check(trunks > 0, "The tree to remove is not solid.");
            var center = planet.Descriptor.SampleAt(tree.Position).Vertex;
            begin = await exploration.BeginAsync(token).ConfigureAwait(false);
            _ = terrain.BeginTick(begin);
            var brush = new VolumeBrushIntent(begin.Tick, 1, exploration._published.TerrainRevision,
                new(center.X - 1, center.Y - 1, center.Z - 1), new(center.X + 1, center.Y + 1, center.Z + 1),
                VolumeBrushOperation.Remove, 0);
            var up = FlightVector.Unit(tree.Position);
            _ = await exploration.ExecuteLocalEditCpuStep(terrain, reuse: true, begin, position, center,
                VolumeBrushOperation.Remove, false, FlightVector.Add(tree.Position, FlightVector.Scale(up, 6)),
                FlightVector.Add(tree.Position, FlightVector.Scale(up, -10)), token).ConfigureAwait(false);
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));

            var editedSelection = exploration.SelectTerrain(position, East, brush);
            Check(ReferenceProps.SameCollisionCut(selection, editedSelection), "The edit moved the terrain window, so reuse is not exercised.");
            var edited = await Place(editedSelection, brush).ConfigureAwait(false);
            Check(edited.Requests > 0 && edited.Requests < before.Requests, "The edit did not reuse unaffected prop cells.");
            Check(edited.Requested.Contains(tree.Id.Cell),
                "The edited tree's cell was not sampled again.");
            Check(!ReferenceProps.Read(edited.Receipts.Values).Any(prop => prop.Id == tree.Id && prop.Position == tree.Position),
                "The tree survived at its old position after its support was removed.");
            Check(Trunks(tree.Position) < trunks, "The removed tree still blocks the way.");

            // Reused cells plus resampled cells must equal a complete resample of the edited terrain.
            var merged = new Dictionary<PropCellKey, byte[]>(before.Receipts);
            foreach (var cell in edited.Requested) merged.Remove(cell);
            foreach (var (cell, receipt) in edited.Receipts) merged.Add(cell, receipt);
            var complete = await PlaceCompletely(editedSelection).ConfigureAwait(false);
            Check(complete.Requests == before.Requests && ReferenceProps.SameReceipts(merged, complete.Receipts),
                "Reusing props after an edit differs from sampling the edited terrain completely.");
            Check(!ReferenceProps.SameReceipts(before.Receipts, complete.Receipts), "The support edit changed no prop.");

            if (slot is not null)
            {
                var result = await exploration.SaveAsync(terrain, token).ConfigureAwait(false);
                Check(result.Status == VolumeSlotStatus.Committed && result.Checkpoint?.TerrainRevision == exploration._published.TerrainRevision,
                    $"Prop proof Save did not commit the edit ({result.Status}).");
            }
            Console.WriteLine($"PASS: props support edit seed {planet.Descriptor.Seed}: {edited.Requests} of {before.Requests} cells sampled again, " +
                "result equals a complete resample. No renderer.");
            return complete.Receipts;
        }
        finally { await props.StopAsync().ConfigureAwait(false); }

        // Boxes whose middle still belongs to a trunk on the ground before the edit.
        int Trunks(PlanetVector foot)
        {
            var count = 0;
            var up = FlightVector.Unit(foot);
            if (props.FindSolid(terrain, exploration._published, foot) is { } solid)
                foreach (var box in solid.Boxes)
                {
                    var way = FlightVector.Subtract(box.Center, foot);
                    var rise = FlightVector.Dot(way, up);
                    if (rise is > 0 and < 1.5 && FlightVector.Length(FlightVector.Subtract(way, FlightVector.Scale(up, rise))) < 0.001) count++;
                }
            return count;
        }

        double Distance(ReferenceProps.PlacedProp prop) => FlightVector.Length(FlightVector.Subtract(prop.Position, spawn.Foot));

        Task<PropPlacementWitness> Place(VolumeStreamingSelection selected, VolumeBrushIntent? edit) =>
            props.PlaceForProofAsync(terrain, exploration._published, selected, position, edit, token);

        async Task<PropPlacementWitness> PlaceCompletely(VolumeStreamingSelection selected, bool texturedStones = false)
        {
            var fresh = texturedStones ? ReferenceProps.ForTexturedStonesProof(planet) : ReferenceProps.ForProof(planet);
            try { return await fresh.PlaceForProofAsync(terrain, exploration._published, selected, position, null, token).ConfigureAwait(false); }
            finally { await fresh.StopAsync().ConfigureAwait(false); }
        }
    }

    internal static async Task<Dictionary<PropCellKey, byte[]>> ProveReferencePropRestore(WorldSafetyPorts world,
        VolumeWorldSlot slot, CancellationToken token)
    {
        var planet = slot.Planet ?? throw new InvalidOperationException("Prop proof needs Far Horizon.");
        using var exploration = new VolumeExploration(world, planet, null!, null, null, slot, null);
        using var terrain = exploration.CreateTerrain();
        var position = planet.FindSpawnCandidates().First();
        var selection = exploration.SelectTerrain(position, East);
        _ = await exploration.PublishPropProofTerrain(terrain, planet, position, selection,
            slot.Checkpoint!.TerrainRevision, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        var props = ReferenceProps.ForProof(planet);
        try
        {
            return (await props.PlaceForProofAsync(terrain, exploration._published, selection, position, null, token)
                .ConfigureAwait(false)).Receipts;
        }
        finally { await props.StopAsync().ConfigureAwait(false); }
    }

    private async Task<BarrierStamp> PublishPropProofTerrain(VolumeStreamingCoordinator terrain, ReferencePlanet planet,
        PlanetVector position, VolumeStreamingSelection selection, ulong revision, CancellationToken token)
    {
        Check(terrain.View.Frame.TryRebase(position, out var frame), "Prop proof frame refused.");
        var view = terrain.ChangeView(frame, 1);
        Check(terrain.ConfirmMask(view), "Prop proof mask refused.");
        Check(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, revision, MeshBytes, Charge(selection), planet.Field,
            out var staged) == VolumeAdmission.Accepted && staged is not null, "Prop proof terrain refused.");
        using var work = staged!;
        Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "Prop proof terrain did not build.");
        return await PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
    }
}

internal readonly record struct PropPlacementWitness(int Requests, HashSet<PropCellKey> Requested,
    Dictionary<PropCellKey, byte[]> Receipts);

internal sealed partial class ReferenceProps
{
    internal const int TreeModelIndex = 2;
    internal const int BroadleafModelIndex = (int)ReferencePlant.Broadleaf;

    internal static bool IsTree(int model) => ReferencePlants.IsTree((ReferencePlant)model);

    internal readonly record struct PlacedProp(PropInstanceId Id, int Model, PlanetVector Origin, PropPlacement Placement)
    {
        internal PlanetVector Position => new(Origin.X + Placement.Translation.X, Origin.Y + Placement.Translation.Y,
            Origin.Z + Placement.Translation.Z);
    }

    // The stream only accepts placements here. Without a renderer nothing is uploaded or drawn.
    internal static ReferenceProps ForProof(ReferencePlanet planet, TimeProvider? clock = null, bool distant = false,
        bool receipts = true, bool solid = false, bool texturedStones = false, Func<ConstructionState?>? buildings = null, bool plants = false)
    {
        var props = new ReferenceProps(planet, texturedStones: texturedStones, distant: distant, plants: plants) { EnableQualificationReceipts = receipts, Clock = clock ?? TimeProvider.System, Solid = solid, Buildings = buildings ?? (static () => null) };
        props.UseAttachedStream(new D3D12PropCells(new(props.CellCapacity, props.CellCapacity, props.InstanceCapacity, props.InstanceCapacity, 2 * props._assets.Length),
            props.InstancesPerCell, planet.Descriptor.Seed, Recipe, props._assets));
        return props;
    }

    internal async Task<PropPlacementWitness> PlaceForProofAsync(VolumeStreamingCoordinator terrain, VolumePublicationInfo publication,
        VolumeStreamingSelection selection, PlanetVector position, VolumeBrushIntent? edit, CancellationToken token)
    {
        // Cells with props that this publication places again.
        var placed = _supports.Keys.ToHashSet();
        var again = 0;
        StagedForProof = (request, fadeIn) =>
        {
            if (!placed.Contains(request.Cell))
                return;
            again++;
            Check(!fadeIn, "Props that were just visible fade in again.");
        };
        Refresh(terrain, publication, selection, position, edit, token);
        var requested = _running?.Requests.Select(request => request.Cell).ToHashSet() ?? [];
        while (PlacementActive)
        {
            await Task.Delay(1, token).ConfigureAwait(false);
            Pump();
        }
        StagedForProof = null;
        Check(Failed == 0, "The prop placement worker failed.");
        Check(edit is null || placed.Count == 0 || again > 0, "The edit placed no visible cell again.");
        return new(requested.Count, requested, new(_qualificationReceipts!));
    }

    // Show one placement in waves and return its cells. Then stop a second reveal halfway.
    internal static async Task<PropPlacementWitness> PlaceGraduallyForProofAsync(ReferencePlanet planet,
        VolumeStreamingCoordinator terrain, VolumePublicationInfo publication, VolumeStreamingSelection selection,
        PlanetVector position, CancellationToken token)
    {
        var clock = new ProofClock();
        var props = ForProof(planet, clock);
        try
        {
            props.Refresh(terrain, publication, selection, position, null, token, gradual: true);
            var requested = props._running!.Requests.Select(request => request.Cell).ToHashSet();
            await Sampled().ConfigureAwait(false);
            var waves = 0;
            for (var expected = PropReveal.Waves; props.PlacementActive; expected--)
            {
                var before = props._running!.Handled;
                props.Pump();
                var after = props._running?.Handled ?? requested.Count;
                Check(expected > 0 && after > before && after - before <= CellCount / PropReveal.Waves + 1,
                    "A reveal wave showed no cell or too many cells.");
                // Without elapsed time, another frame shows nothing more.
                props.Pump();
                Check((props._running?.Handled ?? requested.Count) == after, "A reveal wave came before its time.");
                clock.Advance(PropReveal.Interval);
                waves++;
            }
            Check(waves == PropReveal.Waves && props.Failed == 0, $"The reveal took {waves} waves.");
            var witness = new PropPlacementWitness(requested.Count, requested, new(props._qualificationReceipts!));

            // A new renderer starts over. Stopping it halfway releases every reservation.
            props.UseAttachedStream(new D3D12PropCells(new(CellCount, CellCount, CellCount * Candidates, CellCount * Candidates, 8),
                Candidates, planet.Descriptor.Seed, Recipe, props._assets));
            props.Refresh(terrain, publication, selection, position, null, token, gradual: true);
            await Sampled().ConfigureAwait(false);
            props.Pump();
            var requests = props._running?.Requests ?? [];
            var handled = props._running?.Handled ?? 0;
            Check(handled > 0 && handled < CellCount, "A new renderer did not start a new reveal.");
            await props.StopAsync().ConfigureAwait(false);
            Check(!props.PlacementActive && requests.Skip(handled).All(request =>
                props._stream!.TryRequest(request.Cell, Candidates, out _) == PropCellResult.Accepted), "A stopped reveal kept reservations.");
            return witness;
        }
        finally { await props.StopAsync().ConfigureAwait(false); }

        Task Sampled() => props._running!.Result.WaitAsync(token);
    }

    private sealed class ProofClock : TimeProvider
    {
        private long _now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _now;
        internal void Advance(TimeSpan time) => _now += time.Ticks;
    }

    internal static bool SameReceipts(Dictionary<PropCellKey, byte[]> left, Dictionary<PropCellKey, byte[]> right) =>
        left.Count != 0 && left.Count == right.Count &&
        left.All(cell => right.TryGetValue(cell.Key, out var receipt) && receipt.AsSpan().SequenceEqual(cell.Value));

    // Inverse of QualificationRecord.
    internal static IEnumerable<PlacedProp> Read(IEnumerable<byte[]> receipts)
    {
        foreach (var receipt in receipts)
        {
            using var reader = new BinaryReader(new MemoryStream(receipt));
            while (reader.BaseStream.Position < receipt.Length)
            {
                var id = new PropInstanceId(reader.ReadUInt64(), reader.ReadUInt32(),
                    new(reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt64()), reader.ReadUInt32());
                var model = reader.ReadInt32();
                var origin = new PlanetVector(reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble());
                var translation = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                var orientation = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                yield return new(id, model, origin, new(id.Ordinal, model, translation, orientation, reader.ReadSingle(), reader.ReadUInt32()));
            }
        }
    }

    // Move the camera across the game's own LOD distances for one placed prop of every model.
    internal static void VerifyLodHysteresis(Dictionary<PropCellKey, byte[]> receipts)
    {
        var models = Array.ConvertAll(Assets.Value, asset => asset.Model);
        PropFrustumPlane[] everywhere = [new(Vector3.UnitX, 1e6), new(-Vector3.UnitX, 1e6), new(Vector3.UnitY, 1e6),
            new(-Vector3.UnitY, 1e6), new(Vector3.UnitZ, 1e6), new(-Vector3.UnitZ, 1e6)];
        var placed = Read(receipts.Values).ToArray();
        for (var index = 0; index < models.Length; index++)
        {
            var model = models[index];
            var prop = placed.FirstOrDefault(candidate => candidate.Model == index);
            Check(prop.Id != default, $"The reference sampler placed no prop of model {model.Model}.");
            Check(model.NearEnter < model.NearExit && model.NearExit < model.Range, $"Model {model.Model} has no hysteresis band.");
            var cell = placed.Where(candidate => candidate.Id.Cell == prop.Id.Cell).ToArray();
            var admission = new PropCellAdmission(new(1, 1, Candidates, Candidates, 2 * models.Length), prop.Id.Seed, prop.Id.Recipe, models);
            admission.Publish(new(Guid.NewGuid(), 1, 1, 1), [prop.Id.Cell]);
            var output = new VisibleProp[Candidates];
            var up = FlightVector.Unit(prop.Position);
            var band = (model.NearEnter + model.NearExit) / 2d;
            const double step = 0.01;

            Install();
            Expect(band, 1, "starts far inside the band");
            Expect(model.NearEnter - step, 0, "turns near at the enter distance");
            Expect(band, 0, "stays near inside the band");
            Expect(model.NearExit - step, 0, "stays near up to the exit distance");
            Install();
            Expect(band, 0, "keeps its detail when its cell is replaced");
            Expect(model.NearExit + step, 1, "turns far beyond the exit distance");
            Expect(band, 1, "stays far inside the band");
            Expect(model.NearEnter - step, 0, "turns near again");
            Expect(model.Range + step, null, "disappears beyond its range");
            Expect(band, 1, "returns far after leaving its range");
            Expect(model.NearEnter - step, 0, "turns near after returning");
            Check(admission.TryEvict(prop.Id.Cell), "Hysteresis cell was not resident.");
            Install();
            Expect(band, 1, "starts far again after its cell was unloaded");

            void Install()
            {
                Check(admission.TryRequest(prop.Id.Cell, Candidates, out var request) == PropCellResult.Accepted &&
                    admission.TryStage(request, new(prop.Origin.X, prop.Origin.Y, prop.Origin.Z),
                        Array.ConvertAll(cell, item => item.Placement)) == PropCellResult.Accepted &&
                    admission.TryInstall(request) == PropCellResult.Accepted, "Hysteresis cell was refused.");
            }

            void Expect(double distance, byte? lod, string behavior)
            {
                var eye = FlightVector.Add(prop.Position, FlightVector.Scale(up, distance));
                var count = admission.Select(new(eye.X, eye.Y, eye.Z), everywhere, output);
                byte? actual = null;
                foreach (var visible in output.AsSpan(0, count))
                    if (visible.Id == prop.Id) actual = visible.Lod;
                Check(actual == lod, $"Model {model.Model} no longer {behavior} at {distance} m (LOD {actual}).");
            }
        }
        Console.WriteLine($"PASS: props LOD hysteresis for {models.Length} models at their game distances, stable IDs. No renderer.");
    }
}
