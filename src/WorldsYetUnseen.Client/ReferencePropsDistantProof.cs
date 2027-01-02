using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Trees and stones on the hills around the terrain window. Uses the real samplers, terrain and prop admission without a
// renderer, so it says nothing about native uploads, drawn images or frame time.
internal static partial class GameHost
{
    internal static void VerifyDistantProps()
    {
        // The terrain window is a cube on the planet axes. It cuts the ground straight at a pole and slanted elsewhere.
        foreach (var (seed, slanted) in new[] { (42UL, false), (20261110UL, true) })
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), seed);
            foreach (var plants in new[] { false, true })
                Console.WriteLine(RunEditProofWorld(world => VolumeExploration.ProveDistantProps(world, planet, slanted, cancel.Token, plants)));
            // One place in each biome.
            foreach (var place in VolumeExploration.FindBiomes(planet))
            {
                Console.WriteLine(RunEditProofWorld(world => VolumeExploration.ProveKeptPlants(world, planet, place, cancel.Token)));
                Console.WriteLine(RunEditProofWorld(world => VolumeExploration.ProveGroundCover(world, planet, place, cancel.Token)));
            }
        }
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<string> ProveDistantProps(WorldSafetyPorts world, ReferencePlanet planet, bool slanted,
        CancellationToken token, bool plants = false)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain();
        var position = slanted ? FlightVector.Scale(FlightVector.Unit(new(0.55, 0.68, 0.48)), planet.Descriptor.RadiusMeters)
            : planet.FindSpawnCandidates().First();
        var selection = exploration.SelectTerrain(position, East);
        _ = await exploration.PublishPropProofTerrain(terrain, planet, position, selection, 1, token).ConfigureAwait(false);

        var props = ReferenceProps.ForProof(planet, distant: true, plants: plants);
        try
        {
            var screen = new ReferenceProps.DistantScreen(props);
            var first = await ShowAsync().ConfigureAwait(false);
            props.VerifyDistantPlan(selection, first, token);
            var added = screen.Staged;

            // Walk on until the window moves. Trees of both views must never disappear in between.
            var steps = 0;
            var previous = selection;
            for (; selection.Minimum == previous.Minimum; steps++)
            {
                Check(steps < 20, "The terrain window did not move.");
                position = FlightVector.Add(position, FlightVector.Scale(East, 8));
                selection = exploration.SelectTerrain(position, East);
            }
            // Preparing the next hills early must not replace the current ones. An edit still publishes their window again.
            props.PrepareDistantAhead(selection, token);
            var ahead = props.DistantAheadForProof;
            Check(ahead is not null && props.PrepareDistant(previous, token).IsCompletedSuccessfully &&
                props.DistantAheadForProof == ahead && props.DistantStepForProof != ahead, "Preparing the next hills replaced the current ones.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            // A window can move before the player is far enough for another origin.
            _ = terrain.View.Frame.TryRebase(position, out var frame);
            var view = terrain.ChangeView(frame, 1);
            Check(terrain.ConfirmMask(view), "Distant prop mask refused.");
            Check(terrain.TryStage(VolumeWorkClass.Movement, selection, 1, 1, exploration.MeshBytes, exploration.Charge(selection),
                planet.Field, out var staged) == VolumeAdmission.Accepted && staged is not null, "Distant prop terrain refused.");
            using (var work = staged!)
            {
                Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "Distant prop terrain did not build.");
                _ = await exploration.PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
            }
            screen.Restart();
            var second = await ShowAsync().ConfigureAwait(false);
            Check(props.DistantStepForProof == ahead, "The hills prepared early were placed again.");
            var plan = props.VerifyDistantPlan(selection, second, token);
            screen.VerifyKept(first, second);
            Check(screen.Faded > 0, "New hills did not fade in after the window moved.");
            await ReferenceProps.VerifyDistantRevealAsync(planet, terrain, exploration._published, selection, position, second, plants, token).ConfigureAwait(false);
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            return $"PASS: distant props seed {planet.Descriptor.Seed}{(plants ? " with all plants" : "")}: {plan}. {added} cells staged at first, " +
                $"{screen.Staged} after the window moved, no shared prop disappeared or faded in again, {screen.Faded} new cells faded in. A landing shows near ground and hills outwards in 12 waves. No renderer.";

            async Task<Dictionary<(PropCellKey, uint), ReferenceProps.PlacedProp>> ShowAsync()
            {
                await props.PrepareDistant(selection, token).ConfigureAwait(false);
                props.Refresh(terrain, exploration._published, selection, position, null, token);
                screen.Present(position);
                while (props.PlacementActive || props.DistantStagingPending)
                {
                    await Task.Delay(1, token).ConfigureAwait(false);
                    props.Pump();
                    screen.Present(position);
                }
                Check(props.Failed == 0, "A distant prop placement failed.");
                Check(screen.Pending == 0, $"{screen.Pending} requests of cells stay open. New cells get no place once they fill the stream.");
                return screen.Read();
            }
        }
        finally { await props.StopAsync().ConfigureAwait(false); }
    }
}

internal sealed partial class ReferenceProps
{
    internal Task? DistantAheadForProof => _distantAhead?.Step;
    internal Task? DistantStepForProof => _distantStep;

    // Both layers name a prop by its own 8 m cell.
    private static (PropCellKey Cell, uint Ordinal) Identity(PropCellKey cell, uint ordinal) => cell.Z < DistantLayer ? (cell, ordinal) :
        (new((cell.X << 2) + (ordinal / Candidates & 3), (cell.Y << 2) + (ordinal / Candidates >> 2), cell.Z - DistantLayer), ordinal % Candidates);

    private static PlacedProp Candidate(PlacedProp prop)
    {
        var (cell, ordinal) = Identity(prop.Id.Cell, prop.Id.Ordinal);
        return prop with { Id = prop.Id with { Cell = cell, Ordinal = ordinal } };
    }

    /// <summary>Compares the shown trees and stones with one placement for every candidate around the window.</summary>
    internal string VerifyDistantPlan(VolumeStreamingSelection selection,
        Dictionary<(PropCellKey, uint), PlacedProp> shown, CancellationToken token)
    {
        var started = Stopwatch.GetTimestamp();
        var plan = PlaceDistant(selection, token);
        var elapsed = Stopwatch.GetElapsedTime(started);
        var again = PlaceDistant(selection, token);
        Check(plan.Window.AsSpan().SequenceEqual(again.Window) && plan.Cells.Length == again.Cells.Length &&
            plan.Cells.Zip(again.Cells).All(pair => pair.First.Key == pair.Second.Key && pair.First.SameContent(pair.Second)),
            "Placing the same window twice gave another result.");
        var hills = plan.Cells.Sum(cell => cell.Placements.Length);
        Check(plan.Window.Length is > 0 and <= WindowCellCapacity && plan.Cells.Length is > 0 and <= DistantCellCapacity &&
            hills <= DistantInstanceCapacity && plan.Cells.All(cell => cell.Placements.Length <= DistantCandidates),
            "The placement around the window exceeds its limits.");
        Check(plan.Cells.All(cell => cell.Placements.All(prop => shown.ContainsKey(Identity(cell.Key, prop.Ordinal)))),
            "A prop on the hills is not shown.");

        // The same ground as hills: an earlier window shows it before the player arrives.
        var center = selection.Minimum.Vertex(0, 0, 0);
        var edge = selection.Width * PlanetDescriptor.BrickEdge;
        var aside = FlightVector.Unit(new(center.X + edge / 2d, center.Y + edge / 2d, center.Z + edge / 2d));
        var before = VolumeStreamingSelection.Select(planet.Descriptor,
            FlightVector.Scale(FlightVector.Unit(FlightVector.Add(FlightVector.Scale(aside, planet.Descriptor.RadiusMeters), new(0, 0, 96))),
                planet.Descriptor.RadiusMeters), new(1, 0, 0));
        var window = plan.Window.Select(near => near.Key).ToHashSet();
        var earlier = PlaceDistant(before, token);
        var same = 0;
        var worst = 0d;
        foreach (var cell in earlier.Cells)
            foreach (var placement in cell.Placements)
            {
                var hill = Candidate(new(new(0, Recipe, cell.Key, placement.Ordinal), placement.ModelIndex,
                    new(cell.Origin.X, cell.Origin.Y, cell.Origin.Z), placement));
                if (!window.Contains(hill.Id.Cell) || !shown.TryGetValue((hill.Id.Cell, hill.Id.Ordinal), out var near))
                    continue;
                same++;
                Check(near.Model == hill.Model && Math.Abs(Quaternion.Dot(near.Placement.Orientation, placement.Orientation)) > 0.9999f &&
                    near.Placement.Scale == placement.Scale && near.Placement.Tint == placement.Tint, "A tree changes when the window reaches it.");
                worst = Math.Max(worst, FlightVector.Length(FlightVector.Subtract(near.Position, hill.Position)));
            }
        // Coarse meshing and the landform differ a little. A tree is about five metres high.
        // Few trees stand on the walls of high mountains.
        Check(same > (planet.HasHighMountains ? 30 : 50) && worst < 0.5, $"Trees move by up to {worst:F2} m when the window reaches them ({same} compared).");
        return $"{hills} on {plan.Cells.Length} hill cells, {plan.Window.Length} cells in the window, {same} shared props move at most {worst:F2} m, " +
            $"{elapsed.TotalMilliseconds:F0} ms";
    }

    /// <summary>The hills around the densest forests must fit into the limits, or their farthest trees would be cut off.</summary>
    internal static string VerifyForests(ReferencePlanet planet, CancellationToken token)
    {
        var props = new ReferenceProps(planet, distant: true);
        var radius = planet.Descriptor.RadiusMeters;
        var random = new Random(3);
        var (forests, most, cells, slowest) = (0, 0, 0, TimeSpan.Zero);
        for (var index = 0; index < 20_000 && forests < 8; index++)
        {
            var up = FlightVector.Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5));
            var height = planet.DistantHeight(FlightVector.Scale(up, radius));
            if (height < 5)
                continue;
            var place = FlightVector.Scale(up, radius + height);
            var weights = planet.Climate!.Evaluate(place).Weights;
            if (weights[(int)ClimateZone.TemperateForest] + weights[(int)ClimateZone.TropicalForest] < 250)
                continue;
            forests++;
            var aside = Math.Abs(up.X) < .8 ? new PlanetVector(1, 0, 0) : new PlanetVector(0, 1, 0);
            var ahead = FlightVector.Unit(FlightVector.Subtract(aside, FlightVector.Scale(up, FlightVector.Dot(aside, up))));
            var started = Stopwatch.GetTimestamp();
            var plan = props.PlaceDistant(VolumeStreamingSelection.Select(planet.Descriptor, place, ahead), token);
            slowest = TimeSpan.FromTicks(Math.Max(slowest.Ticks, Stopwatch.GetElapsedTime(started).Ticks));
            most = Math.Max(most, plan.Cells.Sum(cell => cell.Placements.Length));
            cells = Math.Max(cells, plan.Cells.Length);
            Check(plan.Cells.All(cell => cell.Placements.Length <= props.DistantCandidates), "A group of a forest is too large.");
        }
        Check(forests > 0 && most > 1000 && most < DistantInstanceCapacity - 200 && cells < DistantCellCapacity,
            $"{forests} forests put up to {most} trees and stones on {cells} hill cells.");
        return $"PASS: {forests} forests of seed {planet.Descriptor.Seed}: at most {most} of {DistantInstanceCapacity} trees and stones on the hills, {slowest.TotalMilliseconds:F0} ms.";
    }

    /// <summary>A landing shows near ground first, then the hills outwards, and ends with the direct placement.</summary>
    internal static async Task VerifyDistantRevealAsync(ReferencePlanet planet, VolumeStreamingCoordinator terrain,
        VolumePublicationInfo publication, VolumeStreamingSelection selection, PlanetVector position,
        Dictionary<(PropCellKey, uint), PlacedProp> direct, bool plants, CancellationToken token)
    {
        var clock = new ProofClock();
        var props = ForProof(planet, clock, distant: true, plants: plants);
        try
        {
            var screen = new DistantScreen(props);
            await props.PrepareDistant(selection, token).ConfigureAwait(false);
            props.Refresh(terrain, publication, selection, position, null, token, gradual: true);
            await props._running!.Result.WaitAsync(token).ConfigureAwait(false);
            var cells = props.CoverageCount + props._distantAdditions.Count;
            var staged = 0;
            var waves = 0;
            for (; props.PlacementActive || props.DistantStagingPending || waves == 0; waves++)
            {
                Check(waves < PropReveal.Waves, "The landing needs too many waves.");
                props.Pump();
                Check(!props.PlacementActive || props._distantStaged.Count == 0, "Hills appeared before the ground in front of them.");
                Check(screen.Staged > staged && screen.Staged - staged <= cells / PropReveal.Waves + 2, "A landing wave showed no cell or too many cells.");
                staged = screen.Staged;
                props.Pump();
                Check(screen.Staged == staged, "A landing wave came before its time.");
                screen.Present(position);
                clock.Advance(PropReveal.Interval);
            }
            Check(screen.Faded > cells / 2, "A landing showed cells without a fade.");
            var shown = screen.Read();
            Check(waves == PropReveal.Waves && props.Failed == 0 && shown.Count == direct.Count && direct.All(prop =>
                shown.TryGetValue(prop.Key, out var other) && other.Model == prop.Value.Model &&
                FlightVector.Length(FlightVector.Subtract(other.Position, prop.Value.Position)) < 0.001), "The landing ended with other props.");
        }
        finally { await props.StopAsync().ConfigureAwait(false); }
    }

    /// <summary>Installs staged cells like a frame does and records what each frame could draw.</summary>
    internal sealed class DistantScreen
    {
        private static readonly PropFrustumPlane[] Everywhere = [new(Vector3.UnitX, 1e6), new(-Vector3.UnitX, 1e6),
            new(Vector3.UnitY, 1e6), new(-Vector3.UnitY, 1e6), new(Vector3.UnitZ, 1e6), new(-Vector3.UnitZ, 1e6)];
        private readonly PropCellAdmission _admission;
        private readonly Array _streamReady;
        private readonly List<PropCellRequest> _ready = [];
        // New cells that dissolve in, from the frame that installs them. A frame does not count their props as shown.
        private readonly HashSet<PropCellKey> _fading = [];
        private readonly HashSet<PropCellKey> _fadeIn = [];
        private readonly List<HashSet<(PropCellKey, uint)>> _frames = [];
        private readonly VisibleProp[] _visible;
        private readonly uint[] _models;
        private PropPoint _eye;

        internal DistantScreen(ReferenceProps props)
        {
            _admission = (PropCellAdmission)Field("Admission");
            _streamReady = (Array)Field("Ready");
            _visible = new VisibleProp[props.InstanceCapacity];
            _models = [.. props._assets.Select(asset => asset.Model.Model)];
            props.StagedForProof = (request, fadeIn) =>
            {
                _ready.Add(request);
                Staged++;
                if (fadeIn)
                    _fadeIn.Add(request.Cell);
                else
                    _fadeIn.Remove(request.Cell);
            };

            // The renderer owns both. The proof takes its place.
            object Field(string name) => typeof(D3D12PropCells).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(props._stream)
                ?? throw new InvalidOperationException($"The prop stream has no field {name}.");
        }

        internal int Staged { get; private set; }
        /// <summary>Requests that hold a place in the stream.</summary>
        internal int Pending => _admission.Usage.PendingCells;
        /// <summary>New cells that faded in since the last restart.</summary>
        internal int Faded => _fading.Count;

        internal void Restart()
        {
            _frames.Clear();
            _fading.Clear();
            Staged = 0;
        }

        internal void Present(PlanetVector eye)
        {
            _eye = new(eye.X, eye.Y, eye.Z);
            // Like the renderer: only a cell without props starts to fade. A replacement keeps the state of its cell.
            var resident = Visible().Select(visible => visible.Id.Cell).ToHashSet();
            _fading.IntersectWith(resident);
            foreach (var request in _ready)
            {
                Check(_admission.TryInstall(request) == PropCellResult.Accepted, "A staged prop cell was refused.");
                if (!resident.Contains(request.Cell) && _fadeIn.Contains(request.Cell))
                    _fading.Add(request.Cell);
            }
            Array.Clear(_streamReady);
            _ready.Clear();
            var ids = new HashSet<(PropCellKey, uint)>();
            foreach (var (cell, prop) in Placed())
                if (!_fading.Contains(cell))
                    ids.Add((prop.Id.Cell, prop.Id.Ordinal));
            _frames.Add(ids);
        }

        /// <summary>The complete view. A tree in both layers would be drawn twice.</summary>
        internal Dictionary<(PropCellKey, uint), PlacedProp> Read()
        {
            var result = new Dictionary<(PropCellKey, uint), PlacedProp>();
            foreach (var (_, prop) in Placed())
                Check(result.TryAdd((prop.Id.Cell, prop.Id.Ordinal), prop), "A prop stands on the hills and in the window.");
            return result;
        }

        internal void VerifyKept(Dictionary<(PropCellKey, uint), PlacedProp> first, Dictionary<(PropCellKey, uint), PlacedProp> second)
        {
            var shared = first.Keys.Intersect(second.Keys).ToArray();
            Check(shared.Length > first.Count / 2 && _frames.Count > 1, "The views before and after the walk share too few props.");
            for (var frame = 0; frame < _frames.Count; frame++)
            {
                var missing = shared.Count(id => !_frames[frame].Contains(id));
                Check(missing == 0, $"{missing} of {shared.Length} props disappeared or faded in again in frame {frame + 1} after the window moved.");
            }
        }

        /// <summary>Everything drawn from the last eye, with the plants that only the window has.</summary>
        internal Dictionary<(PropCellKey, uint), PlacedProp> ReadAll() =>
            Placed(all: true).ToDictionary(static placed => (placed.Prop.Id.Cell, placed.Prop.Id.Ordinal), static placed => placed.Prop);

        private ArraySegment<VisibleProp> Visible() => new(_visible, 0, _admission.Select(_eye, Everywhere, _visible));

        private IEnumerable<(PropCellKey Cell, PlacedProp Prop)> Placed(bool all = false)
        {
            foreach (var visible in Visible())
            {
                var model = Array.IndexOf(_models, visible.Model);
                // Grass and scree have no counterpart on the hills.
                if (!all && model != StoneModelIndex && !IsTree(model))
                    continue;
                Check(_admission.TryRead(visible, out var data, out var origin), "A visible prop has no data.");
                yield return (visible.Id.Cell, Candidate(new(visible.Id, model, new(origin.X, origin.Y, origin.Z),
                    new(visible.Id.Ordinal, model, data.Translation, data.DecodeRotation(), data.Scale, data.Tint))));
            }
        }
    }
}
