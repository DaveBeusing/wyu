using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Walks across render origins with the real movement, terrain worker, streaming budget and prop sampler.
// There is no renderer, so it says nothing about the length of the hold in the game.
internal static partial class GameHost
{
    internal static void VerifyWalkAhead()
    {
        VolumeExploration.VerifyWalkPrediction();
        foreach (var seed in new ulong[] { 42, 20261110 })
        foreach (var (turning, hills, reversing) in new[]
            { (false, false, false), (true, false, false), (false, true, false), (false, true, true) })
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyWalkAhead(world, seed, turning, hills, reversing, cancel.Token)));
        }
    }
}

internal sealed partial class VolumeExploration
{
    internal static void VerifyWalkPrediction()
    {
        PlanetVector origin = new(100, 4000, -50);
        Check(!TryPredictRebase(origin, At(7.8), At(7.9), out _), "Walk terrain started too early.");
        Check(TryPredictRebase(origin, At(8), At(8.1), out var target) && Reach(target) is > 11.999 and < 12.001 &&
            Math.Abs(target.Z - origin.Z) < 1e-9, "Walk terrain missed the straight crossing.");
        Check(!TryPredictRebase(origin, At(9), At(9), out _), "A standing player predicted a crossing.");
        Check(!TryPredictRebase(origin, At(9.1), At(9), out _), "Walking back towards the origin predicted a crossing.");
        Check(!TryPredictRebase(origin, At(12), At(12.1), out _), "A crossing was predicted after it happened.");
        Check(TryPredictRebase(origin, Below(0), Below(0.25), out target) && Reach(target) is > 12 and < 12.5,
            "A fall of 15 m/s did not predict its crossing at once.");
        Check(!TryPredictRebase(origin, Below(-1), Below(-0.88), out _), "A short fall predicted a crossing more than a second ahead.");
        Check(!TryPredictRebase(origin, Below(0), Below(0.05), out _), "A step down predicted a fall.");
        Check(!TryPredictRebase(origin, Below(0.25), Below(0), out _), "A rise predicted a fall.");

        PlanetVector At(double distance) => FlightVector.Add(origin, new(distance, 0, 0));
        PlanetVector Below(double distance) => FlightVector.Add(origin, FlightVector.Scale(FlightVector.Unit(origin), -distance));
        double Reach(PlanetVector point) => FlightVector.Length(FlightVector.Subtract(point, origin));
    }

    internal static void VerifyWalkerSupport(PlanetDescriptor descriptor, PlanetVector foot)
    {
        var selection = VolumeStreamingSelection.Select(descriptor, foot, East);
        Check(SupportsWalker(selection, foot, foot), "A window did not support its own centre.");
        Check(!SupportsWalker(selection, foot, At(4.1)), "A window was kept too far from its prediction.");
        Check(!SupportsWalker(selection, At(40), At(40)), "A window was kept at its edge.");
        var coarse = Enumerable.Repeat(2, selection.Requests.Length).ToArray();
        Check(!SupportsWalker(selection.WithMeshStrides(coarse), foot, foot), "Coarse terrain was kept below the player.");

        PlanetVector At(double distance) => FlightVector.Add(foot, new(distance, 0, 0));
    }

    internal static async Task<string> VerifyWalkAhead(WorldSafetyPorts world, ulong seed, bool turning, bool hills,
        bool reversing, CancellationToken token)
    {
        const int crossings = 4;
        var planet = new ReferencePlanet(new Guid("9b0b8cfe-00e1-42e7-b651-709edf108998"), seed);
        VerifyWalkerSupport(planet.Descriptor, planet.FindSpawnCandidates().First());
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null,
            volumeAurora: hills ? new VolumeAuroraOptions(PreviewDistantTerrain: true) : null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var position = planet.FindSpawnCandidates().First();
        var selection = exploration.SelectTerrain(position, East);
        _ = await exploration.PublishPropProofTerrain(terrain, planet, position, selection, 1, token).ConfigureAwait(false);
        Check(planet.TryConfirmSpawn(terrain, position, out var spawn), "Walk proof spawn failed.");
        PlanetWalkState state = new(spawn.Foot, East, default);

        var props = ReferenceProps.ForProof(planet);
        var screen = new PropScreen(planet.Descriptor.Seed);
        var crossed = 0;
        var angle = 0d;
        var samePlan = 0;
        var reusedMeshes = 0;
        var totalMeshes = 0;
        var kept = new List<double>();
        var ahead = new List<double>();
        var cold = new List<double>();
        var corrected = 0;
        var reversals = 0;
        ulong reversed = 0;
        var hillsAhead = 0;
        var hillWindows = 0;
        var hillsWait = new List<double>();
        try
        {
            screen.Publish(terrain.WorldIdentity, props,
                await props.PlaceForProofAsync(terrain, exploration._published, selection, position, null, token).ConfigureAwait(false),
                exploration._published);
            for (var step = 0; crossed < crossings; step++)
            {
                Check(step < (reversing ? 4000 : 1500), "Walk proof did not reach its render origins.");
                var movement = ReferenceWalking.TryPlanMovement(terrain, state, Math.Sin(angle), Math.Cos(angle), out var status,
                        VolumeWalkingPolicy.ExactSlide, null)
                    ?? throw new InvalidOperationException($"Walk proof movement held at step {step} ({status}).");
                var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
                var prepared = terrain.TryPrepareMovement(movement, cut, [])
                    ?? throw new InvalidOperationException("Walk proof movement did not prepare.");
                Check(exploration.Finish(cut, prepared).Status == BarrierStatus.Committed, "Walk proof movement did not commit.");
                var previous = state.Position;
                state = movement.Result.State;
                // Steep ground stops the walker. Go around it like a player.
                if (movement.Result.Status == PlanetWalkStatus.Held)
                    angle += Math.PI / 3;
                else if (turning)
                    angle += Math.PI / 600;
                exploration.PrepareWalkTerrain(terrain, previous, state, token);
                // Turn around once per origin, after its terrain was started, and leave on the other side.
                if (reversing && reversed != terrain.View.Frame.Revision && exploration._walkPredictions == 1)
                {
                    reversed = terrain.View.Frame.Revision;
                    reversals++;
                    angle += Math.PI;
                }
                // Headless steps are much faster than 60 Hz, so give the cancelled build its time.
                if (exploration._walkStagePending && exploration._walkAhead is { } outdated)
                    await ((Task)outdated.Build).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                if (!terrain.View.Frame.TryRebase(state.Position, out var frame))
                {
                    terrain.BeginTick(await exploration.BeginAsync(token).ConfigureAwait(false));
                    exploration.Drain(terrain);
                    continue;
                }

                var pending = exploration._walkAhead ?? throw new InvalidOperationException("No terrain was started before the render origin moved.");
                // Headless steps are much faster than 60 Hz.
                Check(await pending.Build.ConfigureAwait(false), "Walk terrain did not build.");
                var exact = exploration.SelectTerrain(state.Position, state.Heading);
                var predicted = exploration.TakeWalkSelection(terrain.View.Frame.Revision, state.Position);
                Check(predicted is not null && exploration.TakeWalkSelection(terrain.View.Frame.Revision, state.Position) is null,
                    "A walk did not keep its predicted window exactly once.");
                corrected += predicted!.Requests.SequenceEqual(exact.Requests) ? 0 : 1;
                selection = predicted;
                using var donor = await exploration.TakeWalkTerrainAsync(selection).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("Finished walk terrain was not handed over.");
                await VerifyHillsAsync().ConfigureAwait(false);
                var view = terrain.ChangeView(frame, terrain.View.RendererEpoch);
                Check(terrain.ConfirmMask(view), "Walk proof mask refused.");
                VolumeStreamingWorkDetailedProfile full;
                using (var comparison = Stage())
                {
                    Check(comparison.ExecuteDetailedProfiled(out full, token), "Walk proof full build failed.");
                    cold.Add(Milliseconds(full));
                }
                // The next view releases the comparison. The donor has to survive that as well.
                view = terrain.ChangeView(frame, terrain.View.RendererEpoch);
                Check(terrain.ConfirmMask(view), "Walk proof mask refused.");
                using var work = Stage();
                Check(work.ExecuteDetailedProfiled(donor, out var reused, token), "Walk proof load failed.");
                ahead.Add(Milliseconds(reused));
                Check(reused.Bricks.ToArray().Select(static brick => brick with { ElapsedTicks = 0, Reused = false })
                        .SequenceEqual(full.Bricks.ToArray().Select(static brick => brick with { ElapsedTicks = 0 })) &&
                    reused.Meshes.ToArray().Select(static mesh => mesh with { ElapsedTicks = 0, Reused = false })
                        .SequenceEqual(full.Meshes.ToArray().Select(static mesh => mesh with { ElapsedTicks = 0 })),
                    "Terrain built ahead of the player differs from a full build.");
                Check(reused.ReusedMeshPlan && reused.Meshes.ToArray().All(static mesh => mesh.Reused),
                    "Terrain was built again although its window was kept.");
                samePlan += reused.ReusedMeshPlan ? 1 : 0;
                reusedMeshes += reused.Meshes.ToArray().Count(static mesh => mesh.Reused);
                totalMeshes += reused.Meshes.Length;
                _ = await exploration.PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);

                Check(props.CanCarry(exploration._published), "A new render origin did not carry props.");
                var before = screen.Visible;
                var witness = await props.PlaceForProofAsync(terrain, exploration._published, selection, state.Position, null, token).ConfigureAwait(false);
                kept.Add(screen.Publish(terrain.WorldIdentity, props, witness, exploration._published));
                Check(before != 0 && kept[^1] > before / 2, $"Only {kept[^1]} of {before} props stayed visible at a new render origin.");
                crossed++;

                VolumeStreamingWork Stage() =>
                    terrain.TryStage(VolumeWorkClass.Movement, selection, 1, 1, exploration.MeshBytes,
                        exploration.Charge(selection), exploration.Field, out var staged) == VolumeAdmission.Accepted && staged is not null
                        ? staged : throw new InvalidOperationException("Walk proof admission refused.");
            }
            Check(!reversing || reversals >= crossings, "The walk did not turn around.");
            Check(!hills || hillsAhead > 0, "No walk took over hills that were built ahead.");
            // An abandoned build must leave no reservation behind.
            for (var step = 0; exploration._walkAhead is null; step++)
            {
                Check(step < 400, "Walk proof started no further terrain.");
                exploration.PrepareWalkTerrain(terrain, state.Position, state with { Position =
                    FlightVector.Add(terrain.View.Frame.Origin, FlightVector.Scale(East, 8 + step * 0.01)) }, token);
            }
            await exploration.DropWalkTerrainAsync().ConfigureAwait(false);
            Check(terrain.Statistics.Generations == 1, "Abandoned walk terrain kept its reservation.");
            // Falls that end before a crossing must not use up the predictions of the walk after them.
            var used = exploration._walkPredictions;
            var origin = terrain.View.Frame.Origin;
            for (var fall = 0; fall <= WalkPredictionsPerOrigin; fall++)
            {
                exploration._walkPrediction = null;
                exploration.PredictWalkTerrain(terrain.View.Frame, origin, state with { Position =
                    FlightVector.Add(origin, FlightVector.Scale(FlightVector.Unit(origin), -0.25)) });
                Check(exploration._walkPrediction is not null, "A fall did not predict its crossing.");
            }
            Check(exploration._walkPredictions == used, "A fall used up a prediction of the walk after it.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        }
        finally
        {
            await exploration.DropWalkTerrainAsync().ConfigureAwait(false);
            await props.StopAsync().ConfigureAwait(false);
        }
        return $"PASS: walk terrain seed {seed}{(turning ? ", turning" : reversing ? ", turning around" : "")}: {crossed} render origins, {samePlan} complete and " +
            $"{reusedMeshes} of {totalMeshes} meshes taken over, equal to full builds. Build at the origin {Join(ahead)} ms, full {Join(cold)} ms. " +
            $"{corrected} predicted windows differ from the exact ones. " +
            (hills ? $"Hills ready for {hillsAhead} of {hillWindows} new windows, equal to full builds of {Join(hillsWait)} ms. " : "") +
            $"Props kept visible {Join(kept)}, now {screen.Visible}. No renderer.";

        async Task VerifyHillsAsync()
        {
            if (!hills)
            {
                Check(exploration._distantAhead is null, "Hills were built without the option.");
                return;
            }
            // Headless steps are much faster than 60 Hz.
            if (exploration._distantAhead is { } ahead)
                await ahead.Build.ConfigureAwait(false);
            var known = exploration._distantTerrain?.Ground.Surrounds(planet.Descriptor, selection.Minimum, selection.Width) == true;
            var build = exploration.PrepareDistantTerrain(selection, WalkSupportCells, token)
                ?? throw new InvalidOperationException("Walk proof has no hills.");
            var ready = build.IsCompletedSuccessfully;
            var taken = await build.ConfigureAwait(false);
            var started = Stopwatch.GetTimestamp();
            // New patches too, so that the kept ones are compared with the field.
            PlanetHorizon? patches = null;
            var full = exploration.Dress(BuildDistantTerrain(planet, exploration.Field, ref patches, selection, taken.Ground.RangeMeters, token), token);
            if (!known)
            {
                hillWindows++;
                hillsAhead += ready ? 1 : 0;
                hillsWait.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
            Check(taken.Ground.Surrounds(planet.Descriptor, selection.Minimum, selection.Width) &&
                taken.Drawn.Mesh.Origin == full.Drawn.Mesh.Origin && taken.Drawn.Mesh.Triangles.SequenceEqual(full.Drawn.Mesh.Triangles),
                "Hills built ahead of the player differ from a full build.");
            exploration._distantTerrain = taken;
        }

        // Without the fingerprints of the comparison.
        static double Milliseconds(VolumeStreamingWorkDetailedProfile profile) =>
            Stopwatch.GetElapsedTime(profile.Timing.Started, profile.Timing.MeshBuilt).TotalMilliseconds;

        static string Join(IEnumerable<double> values) =>
            string.Join('/', values.Select(static value => value.ToString("F0", CultureInfo.InvariantCulture)));
    }

    // The engine's cell admission without a renderer: what stays drawable when the terrain is published again.
    private sealed class PropScreen(ulong seed)
    {
        private static readonly PropFrustumPlane[] Everywhere = [new(Vector3.UnitX, 1e6), new(-Vector3.UnitX, 1e6),
            new(Vector3.UnitY, 1e6), new(-Vector3.UnitY, 1e6), new(Vector3.UnitZ, 1e6), new(-Vector3.UnitZ, 1e6)];
        private const int Instances = ReferenceProps.RenderCellCapacity * ReferenceProps.RenderInstancesPerCell;
        private readonly PropCellAdmission _admission = new(new(ReferenceProps.RenderCellCapacity, ReferenceProps.RenderCellCapacity,
            Instances, Instances, 8), seed, 1, [new(1, 1, 1, 4096, 1, 2), new(2, 2, 1, 4096, 1, 2), new(3, 3, 1, 4096, 1, 2), new(4, 4, 1, 4096, 1, 2)]);

        internal int Visible { get; private set; }

        /// <summary>Applies one publication and its placement. Returns the props visible before the placement arrived.</summary>
        internal int Publish(Guid world, ReferenceProps props, PropPlacementWitness witness, VolumePublicationInfo terrain)
        {
            _admission.Publish(new(world, terrain.View.RendererEpoch, terrain.TerrainRevision, terrain.Generation),
                props.RenderCoverage, props.Hidden);
            var kept = _admission.Usage.ResidentInstances;
            foreach (var key in witness.Requested)
            {
                var placed = witness.Receipts.TryGetValue(key, out var receipt) ? ReferenceProps.Read([receipt]).ToArray() : [];
                var origin = placed.Length == 0 ? default : placed[0].Origin;
                Check(_admission.TryRequest(key, ReferenceProps.RenderInstancesPerCell, out var request) == PropCellResult.Accepted &&
                    _admission.TryStage(request, new(origin.X, origin.Y, origin.Z), Array.ConvertAll(placed, static item => item.Placement)) == PropCellResult.Accepted &&
                    _admission.TryInstall(request) == PropCellResult.Accepted, "A placed prop cell was refused.");
            }
            var output = new VisibleProp[Instances];
            var eye = props.RenderCoverage.IsEmpty ? default : terrain.View.Frame.Origin;
            Visible = _admission.Select(new(eye.X, eye.Y, eye.Z), Everywhere, output);
            Check(Visible == witness.Receipts.Values.Sum(static receipt => ReferenceProps.Read([receipt]).Count()),
                "The visible props differ from the new placement.");
            return kept;
        }
    }
}
