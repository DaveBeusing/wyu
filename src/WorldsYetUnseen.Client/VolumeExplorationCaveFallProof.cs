using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Falls down the deep shaft of a cave world with the real movement, terrain worker and streaming budget.
// There is no renderer, so it says nothing about the length of the hold in the game.
internal static partial class GameHost
{
    internal static void VerifyCaveFall()
    {
        foreach (var connected in new[] { false, true })
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyCaveFall(world, connected, cancel.Token)));
        }
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>Every render origin crossed in a fast fall takes over terrain that was started right after the last one,
    /// even while its build still runs.</summary>
    internal static async Task<string> VerifyCaveFall(WorldSafetyPorts world, bool connected, CancellationToken token)
    {
        const int steps = 10 * 60, firstSteps = 2;
        const double fastFall = 15;
        using var exploration = new VolumeExploration(world, null, null!, null, null, null, null, freeTestWorld: true)
        {
            UnsavedCave = new(new Guid("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11"), CavePlanet.Seed, connected)
        };
        using var terrain = exploration.CreateTerrain(restore: false);
        await exploration.PublishCaveFallbackTerrainAsync(terrain, CavePlanet.SurfaceProbe, CavePlanet.Heading, 1, token).ConfigureAwait(false);
        PlanetWalkState state;
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The cave start is unavailable."))
            state = CaveTerrain.TryConfirm(lease, CavePlanet.SurfaceProbe) ?? throw new InvalidOperationException("The cave start was refused.");
        int origins = 0, falls = 0, missed = 0, running = 0, sinceOrigin = 0, startedAfter = -1;
        double entered = 0, fastest = 0;
        var waits = new List<double>();
        try
        {
            for (var step = 0; step < steps; step++)
            {
                var movement = CaveTerrain.TryPlanMovement(terrain, state, 1, 0, out var status)
                    ?? throw new InvalidOperationException($"Cave fall movement held at step {step} ({status}).");
                var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
                var prepared = terrain.TryPrepareMovement(movement, cut, [])
                    ?? throw new InvalidOperationException("Cave fall movement did not prepare.");
                Check(exploration.Finish(cut, prepared).Status == BarrierStatus.Committed, "Cave fall movement did not commit.");
                var previous = state.Position;
                state = movement.Result.State;
                fastest = Math.Max(fastest, FallSpeed());
                exploration.PrepareWalkTerrain(terrain, previous, state, token);
                sinceOrigin++;
                if (startedAfter < 0 && exploration._walkAhead is not null)
                    startedAfter = sinceOrigin;
                if (!terrain.View.Frame.TryRebase(state.Position, out var frame))
                {
                    terrain.BeginTick(await exploration.BeginAsync(token).ConfigureAwait(false));
                    exploration.Drain(terrain);
                    continue;
                }

                var selection = exploration.SelectTerrain(state.Position, state.Heading);
                var ahead = exploration._walkAhead;
                // Headless steps are much faster than 60 Hz, so most builds still run here.
                var unfinished = ahead is { Build.IsCompleted: false };
                var matches = ahead?.Selection.Requests.SequenceEqual(selection.Requests) == true;
                var waiting = Stopwatch.GetTimestamp();
                using var donor = await exploration.TakeWalkTerrainAsync(selection).ConfigureAwait(false);
                Check(!matches || donor is not null, "A running build for the same window was thrown away.");
                if (entered > fastFall && FallSpeed() > fastFall)
                {
                    Check(startedAfter is > 0 and <= firstSteps,
                        $"A fall of {entered:F0} m/s started its terrain after {startedAfter} steps.");
                    falls++;
                    // Rock beside the shaft can turn the player aside.
                    missed += matches ? 0 : 1;
                    running += unfinished ? 1 : 0;
                    waits.Add(Stopwatch.GetElapsedTime(waiting).TotalMilliseconds);
                }

                var view = terrain.ChangeView(frame, terrain.View.RendererEpoch);
                Check(terrain.ConfirmMask(view), "Cave fall mask refused.");
                VolumeStreamingWorkDetailedProfile full = default;
                if (matches)
                {
                    using (var comparison = Stage(selection))
                        Check(comparison.ExecuteDetailedProfiled(out full, token), "Cave fall full build failed.");
                    // The next view releases the comparison.
                    view = terrain.ChangeView(frame, terrain.View.RendererEpoch);
                    Check(terrain.ConfirmMask(view), "Cave fall mask refused.");
                }
                using var work = Stage(selection);
                if (matches)
                {
                    Check(work.ExecuteDetailedProfiled(donor!, out var reused, token), "Cave fall load failed.");
                    Check(reused.ReusedMeshPlan && reused.Meshes.ToArray().All(static mesh => mesh.Reused) &&
                        reused.Bricks.ToArray().Select(static brick => brick with { ElapsedTicks = 0, Reused = false })
                            .SequenceEqual(full.Bricks.ToArray().Select(static brick => brick with { ElapsedTicks = 0 })) &&
                        reused.Meshes.ToArray().Select(static mesh => mesh with { ElapsedTicks = 0, Reused = false })
                            .SequenceEqual(full.Meshes.ToArray().Select(static mesh => mesh with { ElapsedTicks = 0 })),
                        "Terrain built ahead of a fall differs from a full build.");
                }
                else
                    Check(await ExecuteTerrainAsync(work, token, prebuilt: donor).ConfigureAwait(false), "Cave fall load failed.");
                _ = await exploration.PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
                origins++;
                (sinceOrigin, startedAfter, entered) = (0, -1, FallSpeed());
            }
            Check(falls >= 4 && running > 0, $"The player crossed only {falls} render origins in a fast fall, {running} with a running build.");
            Check(missed <= 1, $"{missed} of {falls} crossings in a fast fall did not predict their terrain window.");
            await exploration.DropWalkTerrainAsync().ConfigureAwait(false);
            Check(terrain.Statistics.Generations == 1, "Abandoned cave terrain kept its reservation.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        }
        finally
        {
            await exploration.DropWalkTerrainAsync().ConfigureAwait(false);
        }
        return FormattableString.Invariant($"PASS: cave fall {(connected ? CavePlanet.ConnectedName : CavePlanet.Name)}: {origins} render origins, ") +
            FormattableString.Invariant($"{falls} in a fast fall up to {fastest:F0} m/s, {running} met a running build, {missed} needed another window, ") +
            FormattableString.Invariant($"reused terrain equal to full builds. Wait without the time of the fall {string.Join('/', waits.Select(static wait => FormattableString.Invariant($"{wait:F0}")))} ms. No renderer.");

        double FallSpeed() => -FlightVector.Dot(state.Velocity, FlightVector.Unit(state.Position));

        VolumeStreamingWork Stage(VolumeStreamingSelection selection) =>
            terrain.TryStage(VolumeWorkClass.Movement, selection, 1, 1, exploration.MeshBytes, exploration.Charge(selection),
                exploration.Field, out var staged) == VolumeAdmission.Accepted && staged is not null
                ? staged : throw new InvalidOperationException("Cave fall admission refused.");
    }
}
