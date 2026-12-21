using Groundwork.Core;
using Groundwork.Platform.Windows;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    /// <summary>WP18 integrated-frame comparison with 128 active and 1,024 sleeping rocks. Both arms keep the camera,
    /// barriers, visible rocks and submission. Playback omits the physics read, proposal, staging and adoption.</summary>
    private async Task RunLooseBodyGateAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        LooseBodyFleetOwner owner, PlanetWalkState player, CancellationToken token)
    {
        var (playback, path, ticks) = LooseBodyGate.Read();
        var fleet = owner.Fleet;
        var schedule = new LooseBodyGateSchedule(ticks);
        // The first live run writes the recording. Every later live run must reproduce it exactly.
        bool verify = !playback && File.Exists(path);
        var recording = playback || verify
            ? LooseBodyRecording.Load(path, ticks, fleet.ProjectedContact)
            : new LooseBodyRecording(ticks, fleet.ProjectedContact);
        var up = Unit(player.Position);
        var forward = Unit(Subtract(player.Heading, Scale(up, Dot(player.Heading, up))));
        var right = Unit(CraftPose.Cross(up, forward));
        var center = Add(Add(player.Position, Scale(forward, 9.5)), Scale(up, 1.3));
        var scene = new LooseBodyGateScene(fleet, center, right, forward, spacing: 0.5, columns: 32);
        LooseBodySnapshot[] visible;
        if (playback)
        {
            visible = new LooseBodySnapshot[LooseBodyFleet.Capacity];
            recording.ShowSleepers(visible);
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
            var sleepers = visible.AsSpan(0, LooseBodyFleet.MaximumSleeping);
            if (!verify) recording.CaptureSleepers(sleepers);
            else if (!recording.MatchesSleepers(sleepers)) throw new InvalidOperationException("Sleeping rocks differ from the recording.");
        }

        var measurement = new LooseBodyGateMeasurement(ticks);
        using var cadence = new PeriodicTimer(TimeSpan.FromSeconds(1d / 60));
        // Show every rock before the warm-up, so its first upload is not part of either arm.
        while (RequireHealthyRenderer(renderHost.Active.Read()).Surface != Groundwork.Rendering.RenderSurfaceState.Drawable ||
            !ConstructionRenderer!.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction,
                looseBodies: visible.AsSpan(0, LooseBodyFleet.MaximumSleeping), looseSequence: ulong.MaxValue))
        {
            Props?.Pump(); Drain(terrain);
            await cadence.WaitForNextTickAsync(token).ConfigureAwait(false);
        }
        // Settling, recording storage and file loading differ between the arms; neither may leave garbage for the samples.
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        ulong firstPresented = 0;
        int skippedUpdates = 0;
        for (int frame = 0; frame < recording.Frames; frame++)
        {
            await cadence.WaitForNextTickAsync(token).ConfigureAwait(false);
            bool measured = LooseBodyGateSchedule.Measured(frame);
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
                count = recording.ShowActive(frame, visible);
            }
            else
            {
                committed = await CommitLooseBodyStepAsync(terrain, owner, measurement.Prepare, token).ConfigureAwait(false);
                scene.Refresh();
                count = scene.Count;
            }
            Props?.Pump(); Drain(terrain);
            bool updated = ConstructionRenderer.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction,
                looseBodies: visible.AsSpan(0, count), looseSequence: (ulong)frame + 1);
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
            var bodies = visible.AsSpan(0, count);
            if (!verify) recording.CaptureActive(frame, bodies);
            else if (!recording.MatchesActive(frame, bodies)) throw new InvalidOperationException($"Live rocks differ from the recording at frame {frame}.");
        }
        if (!playback && !verify) recording.Save(path);
        var presented = renderHost.Active.Read().LastPresentedSequence - firstPresented;
        Console.WriteLine(FormattableString.Invariant(
            $"WP18 GATE ROUTE arm={(playback ? "playback" : "live")} projected={(fleet.ProjectedContact ? 1 : 0)} verified={(verify ? 1 : 0)} ticks={ticks} frames={recording.Frames} presented={presented} skippedUpdates={skippedUpdates}"));
        measurement.Write(Console.Out);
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
