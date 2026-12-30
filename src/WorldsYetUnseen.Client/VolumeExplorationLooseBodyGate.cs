using Groundwork.Core;
using Groundwork.Platform.Windows;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using System.Reflection;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    /// <summary>WP18 integrated-frame comparison with 128 active and 1,024 sleeping rocks, with 128 of 1,024 sleeping rocks
    /// woken by repeated terrain edits, or with 128 of 1,024 rocks losing their terrain coverage. The protected scenario times terrain edits and window movements
    /// between ticks with 128 active rocks. The rebase scenario moves the rendering origin between ticks. Both arms keep the camera,
    /// barriers, terrain changes, visible rocks and submission. The reference mesh adds a wall before both arms measure.
    /// Playback omits the physics read, proposal, staging and adoption.</summary>
    private async Task RunLooseBodyGateAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        LooseBodyFleetOwner owner, PlanetWalkState player, CancellationToken token)
    {
        var (playback, path, schedule) = LooseBodyGate.Read();
        var fleet = owner.Fleet;
        // The first live run writes the recording. Every later live run must reproduce it exactly.
        bool verify = !playback && File.Exists(path);
        var recording = playback || verify
            ? LooseBodyRecording.Load(path, schedule, fleet.ProjectedContact)
            : new LooseBodyRecording(schedule, fleet.ProjectedContact);
        // Behind the start, two neighbouring regions keep their level of detail when the window moves.
        // The reference mesh changes its level of detail there as well.
        if (schedule.Coverage || schedule.ReferenceMesh) player = player with { Heading = FlightVector.Scale(player.Heading, -1) };
        LooseBodyReferencePaths? paths = null;
        if (schedule.ReferenceMesh)
        {
            var wall = LooseBodyReferenceMesh.Wall(terrain);
            var built = await EditAsync(terrain, renderHost.Active, player, wall.Minimum, wall.Maximum, VolumeBrushOperation.Add, wall.Material, token).ConfigureAwait(false);
            if (built != TerrainPublicationOutcome.Presented) throw new InvalidOperationException($"Gate wall: {built}.");
            Console.WriteLine($"WP18 GATE MESH {LooseBodyReferenceMesh.Verify(terrain)}");
            paths = new(wall);
        }
        var scene = LooseBodyGateScene.ForPlayer(fleet, terrain, player.Position, player.Heading, schedule);
        scene.FindPlaces();
        LooseBodySnapshot[] visible;
        if (playback)
        {
            visible = new LooseBodySnapshot[LooseBodyFleet.Capacity];
            recording.ShowSettled(visible);
        }
        else
        {
            visible = scene.Snapshots;
            await scene.SettleAsync(async () =>
            {
                token.ThrowIfCancellationRequested();
                bool committed = await CommitLooseBodyStepAsync(terrain, owner, null, token).ConfigureAwait(false);
                Props?.Pump(); Drain(terrain);
                return committed;
            }).ConfigureAwait(false);
            var sleepers = visible.AsSpan(0, scene.Count);
            if (!verify) recording.CaptureSettled(sleepers);
            else if (!recording.MatchesSettled(sleepers)) throw new InvalidOperationException("Sleeping rocks differ from the recording.");
        }

        var measurement = new LooseBodyGateMeasurement(schedule.Ticks);
        var pacing = new LooseBodyGatePacing();
        using var cadence = new PeriodicTimer(TimeSpan.FromSeconds(1d / 60));
        // Show every rock before the warm-up, so its first upload is not part of either arm.
        while (RequireHealthyRenderer(renderHost.Active.Read()).Surface != Groundwork.Rendering.RenderSurfaceState.Drawable ||
            !ConstructionRenderer!.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction,
                looseBodies: visible.AsSpan(0, LooseBodyFleet.MaximumSleeping), looseSequence: ulong.MaxValue, power: ReadInventory()!.Power))
        {
            Props?.Pump(); Drain(terrain);
            await cadence.WaitForNextTickAsync(token).ConfigureAwait(false);
        }
        // Settling, recording storage and file loading differ between the arms; neither may leave garbage for the samples.
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        ulong firstPresented = 0;
        int skippedUpdates = 0, rebases = 0;
        for (int frame = 0; frame < recording.Frames; frame++)
        {
            if (schedule.EditsTerrain(frame) || schedule.MovesWindow(frame) || schedule.MovesOrigin(frame))
            {
                // Both arms change the terrain between two ticks, so neither the build nor the publication is part of a sample.
                TerrainPublicationOutcome changed;
                long? requested = null;
                var prior = _published.Minimum;
                var origin = terrain.View.Frame.Origin;
                if (schedule.Protected)
                {
                    // Worst arrival: the request just misses the start of the previous tick and waits for all of its physics.
                    requested = measurement.TickStarted;
                    (_timeProtectedWork, _retryProtectedWork) = (true, schedule.RetriesAdmission(frame));
                    Console.WriteLine(FormattableString.Invariant(
                        $"WP18 GATE WORK {frame} {(schedule.EditsTerrain(frame) ? "FirstEdit" : "Movement")} {(_retryProtectedWork ? "Retry" : "Normal")} {(frame < schedule.WarmupFrames ? 1 : 0)} {fleet.Statistics.Active} {fleet.Statistics.Sleeping} {fleet.Statistics.HeldBodies} {measurement.TickPhysics:F3}"));
                }
                if (schedule.EditsTerrain(frame))
                {
                    var (center, operation, material) = scene.Edit(frame);
                    changed = await EditAsync(terrain, renderHost.Active, player, center, operation, material, token, operationStarted: requested).ConfigureAwait(false);
                }
                else
                    changed = await LoadAsync(terrain, renderHost.Active, player.Position, player.Heading,
                        schedule.MovesOrigin(frame) ? scene.Origin(frame) : terrain.View.Frame, token,
                        coverageCenter: schedule.WindowAway(frame) ? scene.AwayCenter : null, operationStarted: requested).ConfigureAwait(false);
                (_timeProtectedWork, _retryProtectedWork) = (false, false);
                if (changed != TerrainPublicationOutcome.Presented) throw new InvalidOperationException($"Gate terrain change at frame {frame}: {changed}.");
                if (schedule.MovesWindow(frame) && _published.Minimum == prior)
                    throw new InvalidOperationException($"The terrain window did not move at frame {frame}.");
                if (schedule.MovesOrigin(frame))
                {
                    if (terrain.View.Frame.Origin == origin || _published.Minimum != prior)
                        throw new InvalidOperationException($"The rendering origin did not move alone at frame {frame}.");
                    if (schedule.Measured(frame)) rebases++;
                }
                Props?.Pump(); Drain(terrain);
                measurement.ResumeInterval();
            }
            await pacing.WaitAsync(cadence, token).ConfigureAwait(false);
            bool measured = schedule.Measured(frame);
            if (!playback) scene.Queue(frame);
            measurement.BeginFrame();
            _ = window.Capture();
            var renderer = renderHost.Active;
            var state = RequireHealthyRenderer(renderer.Read());
            if (state.Surface != Groundwork.Rendering.RenderSurfaceState.Drawable)
                throw new InvalidOperationException("The gate window must stay visible.");
            int count;
            bool committed = true;
            if (playback)
            {
                await CommitLooseBodyBarrierAsync(terrain, token).ConfigureAwait(false);
                count = recording.Show(frame, visible);
            }
            else
            {
                committed = await CommitLooseBodyStepAsync(terrain, owner, measurement.Prepare, token).ConfigureAwait(false);
                scene.Refresh();
                count = scene.Count;
            }
            Props?.Pump(); Drain(terrain);
            bool updated = ConstructionRenderer.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction,
                looseBodies: visible.AsSpan(0, count), looseSequence: (ulong)frame + 1, power: ReadInventory()!.Power);
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, ++_sequence,
                SkyMeasurements.Submit(Camera(terrain.View, player.Position, player.Heading))));
            double work = measurement.EndFrame();

            // Evidence work stays outside the timed host interval.
            if (measured)
            {
                if (firstPresented == 0) firstPresented = state.LastPresentedSequence;
                if (!updated) skippedUpdates++;
                measurement.Record(work, fleet.Statistics, committed);
            }
            if (playback) continue;
            scene.Require(frame);
            var bodies = visible.AsSpan(0, count);
            if (measured) paths?.Observe(bodies);
            if (!verify) recording.Capture(frame, bodies);
            else if (!recording.Matches(frame, bodies)) throw new InvalidOperationException($"Live rocks differ from the recording at frame {frame}.");
        }
        if (!playback && !verify) recording.Save(path);
        var presented = renderHost.Active.Read().LastPresentedSequence - firstPresented;
        Console.WriteLine(FormattableString.Invariant(
            $"WP18 GATE ROUTE scenario={schedule.Scenario switch { LooseBodyGateScenario.Wake => "wake", LooseBodyGateScenario.Coverage => "coverage", LooseBodyGateScenario.Protected => "protected", LooseBodyGateScenario.Rebase => "rebase", _ => "sustained" }} terrain={(schedule.ReferenceMesh ? "reference" : "game")} arm={(playback ? "playback" : "live")} projected={(fleet.ProjectedContact ? 1 : 0)} verified={(verify ? 1 : 0)} ticks={schedule.Ticks} frames={recording.Frames} presented={presented} skippedUpdates={skippedUpdates}"));
        Console.WriteLine($"WP18 GATE MEMORY {LooseBodyMemory.OnReferencePlanet(SelectTerrain(player.Position, player.Heading), demo: false)}");
        Console.WriteLine($"WP18 GATE HOST {DescribeHost()}");
        if (schedule.Rebase) Console.WriteLine($"WP18 GATE REBASES {rebases}");
        if (!playback && paths is not null) Console.WriteLine($"WP18 GATE PATHS {paths}");
        measurement.Write(Console.Out);
    }

    /// <summary>The loaded client and engine versions and the runtime that executes them, so an installed run can prove its identity.</summary>
    private static string DescribeHost()
    {
        static string Version(Assembly assembly) => assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        return $"client={Version(typeof(VolumeExploration).Assembly)} engine={Version(typeof(D3D12Renderer).Assembly)} runtime={Environment.Version} core={typeof(object).Assembly.Location}";
    }

    /// <summary>The same tick and value barriers as a live step, without a fleet participant.</summary>
    private async ValueTask CommitLooseBodyBarrierAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        var begin = await BeginAsync(token).ConfigureAwait(false); terrain.BeginTick(begin);
        var candidates = await SealFleetValuesAsync(token).ConfigureAwait(false);
        FinishFleetValues(candidates);
        if (cave is null) _environmentTick = checked(_environmentTick + 1);
    }
}
