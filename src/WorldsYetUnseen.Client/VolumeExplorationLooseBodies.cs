using System.Numerics;
using Groundwork.Core;
using Groundwork.Voxels;
using Groundwork.Persistence;
using Groundwork.Rendering.D3D12;
using Groundwork.Platform.Windows;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private string LooseRockControls => "Mouse look · Space drop · R reset · E remove first rock support\n" +
        $"P pause · B rebase · {Keys.Name(GameKey.Save)} save · {Keys.Name(GameKey.SaveAndLeave)} save and leave";

    internal LooseBodyFleetOwner? LooseBodiesOwner { get; set; }
    /// <summary>Fixes the terrain's level-of-detail map for the WP18 reference mesh. Set before the first terrain is created.</summary>
    internal bool LooseBodyReferenceTerrain { get; init; }
    private ExplorationObserver? _looseBodyObserver;

    private async Task RunLooseBodiesAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        PlanetWalkState player, bool scripted, CancellationToken token)
    {
        _pitch = -0.75f;
        var owner = LooseBodiesOwner ?? throw new InvalidOperationException("Loose body participant was not initialized before terrain startup.");
        var fleet = owner.Fleet;
        var demo = new LooseBodyDemoState(fleet);
        var snapshots = demo.Snapshots;
        if (_ports.Committed.Read().Root is not VolumeWorldRoot { Player: not null })
        {
            var begin = await BeginAsync(token).ConfigureAwait(false); terrain.BeginTick(begin);
            var initial = terrain.TryPlanMovement(player, 0, 0, out _);
            var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = initial is null ? null : terrain.TryPrepareMovement(initial, cut, []);
            if (Finish(cut, prepared).Status != BarrierStatus.Committed || initial is null)
                throw new InvalidOperationException("Loose body demo requires a verified parked player.");
            player = initial.Result.State;
        }
        if (scripted && LooseBodyGate.Enabled)
        {
            await RunLooseBodyGateAsync(terrain, renderHost, owner, player, token).ConfigureAwait(false);
            return;
        }
        if (slot?.Resume is { } saved)
        {
            if (InventoryCheckpoint.Read(saved, out _, out _, out _, out _, out _, out var restored) != SaveGameValidation.Valid)
                throw new InvalidDataException("Invalid loose body save.");
            if (restored is not null)
            {
                if (!demo.TryRestore(restored)) throw new InvalidDataException("Loose bodies cannot be restored.");
            }
            else Spawn(3);
        }
        else Spawn(3);
        var measurement = scripted && LooseBodyMeasurement.Enabled ? new LooseBodyMeasurement() : null;
        // No menu, pause, edit, drop or save callback is enabled before an actual initial Core commit/adoption.
        while (!await CommitStepAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (overlay is not null) overlay.Menu = "Loose rocks - preparing committed state; controls and saving will be available when ready.";
            Props?.Pump(); Drain(terrain);
            await Task.Delay(TimeSpan.FromMilliseconds(16), token).ConfigureAwait(false);
        }
        bool paused = false; int attempts = 0, accepted = 0; string status = "Preparing";
        using var cadence = new PeriodicTimer(TimeSpan.FromSeconds(1d / 60));
        await using var session = OpenSessionMenu(() => LooseRockControls, token);
        try
        {
            if (slot is not null) slot.CaptureLooseBodies = demo.CaptureCommitted;
            while (await cadence.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                measurement?.BeginFrame();
                var input = window.Capture(); var renderer = renderHost.Active; var surface = window.Read();
                if (renderer.Read() is { Lifecycle: Groundwork.Rendering.RendererLifecycle.Stopping or Groundwork.Rendering.RendererLifecycle.Stopped }) return;
                bool focused = surface.Focused && !input.TransitionLoss;
                bool drawable = RequireHealthyRenderer(renderer.Read()).Surface == Groundwork.Rendering.RenderSurfaceState.Drawable;
                if (session.Menu.IsOpen || !scripted && PrototypeMenu.Pressed(input, InputControl.Escape))
                {
                    if (await HandleSessionMenuAsync(session, terrain, input, drawable && focused, token).ConfigureAwait(false)) return;
                    continue;
                }
                if (!drawable || !scripted && !focused) continue;
                mouse?.Update(!scripted, ref _yaw, ref _pitch);
                if (!scripted && PrototypeMenu.Pressed(input, InputControl.P)) paused = !paused;
                if (!scripted && !paused && PrototypeMenu.Pressed(input, InputControl.Space))
                {
                    if (!Spawn(1)) Notice("Loose rock limit reached; pending drops remain queued until committed.");
                }
                if (!scripted && !paused && PrototypeMenu.Pressed(input, InputControl.R))
                {
                    if (demo.TryReset()) Spawn(3);
                    else Notice("Reset held until queued drops or removals have been committed.");
                }
                // No proposal is pending while a save, edit, view change, renderer recovery or menu command executes.
                if (!scripted && (Keys.Pressed(input, GameKey.Save) || Keys.Pressed(input, GameKey.SaveAndLeave)))
                {
                    await HandleWorldCommandsAsync(terrain, renderer, player, input, token).ConfigureAwait(false);
                    status = CurrentNotice ?? ReadSaveStatus();
                    if (_quitAfterSave) return;
                }
                if (!scripted && PrototypeMenu.Pressed(input, InputControl.B))
                {
                    var frame = terrain.View.Frame;
                    if (frame.TryRebase(Add(frame.Origin, Scale(East, 24)), out var rebased))
                        status = $"Rebase: {await LoadAsync(terrain, renderer, player.Position, player.Heading, rebased, token).ConfigureAwait(false)}";
                }
                if (!scripted && PrototypeMenu.Pressed(input, InputControl.E) && demo.CommittedCount > 0 && slot?.ReadOnly == false)
                {
                    var first = snapshots[0];
                    var center = Descriptor.SampleAt(Subtract(first.State.Position, Scale(Unit(first.State.Position), first.Settings.Radius + 0.5))).Vertex;
                    Notice($"Support removal: {await EditAsync(terrain, renderer, player, center, VolumeBrushOperation.Remove, 0, token).ConfigureAwait(false)}");
                }
                if (measurement?.RespawnDue == true && (!demo.TryReset() || !Spawn(LooseBodyCheckpoint.MaximumBodies)))
                    throw new InvalidOperationException("Loose-body measurement could not drop its rocks again.");
                bool tickPaused = paused || scripted && measurement is null && attempts is >= 120 and < 130;
                bool stepCommitted = false;
                if (!tickPaused)
                {
                    stepCommitted = await CommitStepAsync().ConfigureAwait(false);
                    if (stepCommitted) accepted++;
                    status = stepCommitted ? "Running" : "Held; committed rocks retained";
                }
                else status = "Paused — all rocks held";
                demo.RefreshCommitted();
                Props?.Pump(); Drain(terrain);
                ConstructionRenderer?.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction,
                    looseBodies: snapshots.AsSpan(0,demo.CommittedCount), looseSequence: fleet.Publication.Sequence,
                    power: ReadInventory()!.Power, outposts: CurrentOutposts());
                RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, ++_sequence,
                    SkyMeasurements.Submit(Camera(terrain.View, player.Position, player.Heading))));
                if (overlay is not null)
                {
                    var stats = fleet.Statistics;
                    overlay.Menu = $"Loose rocks · {status}\n{demo.CommittedCount}/{LooseBodyCheckpoint.MaximumBodies} rocks · active {stats.Active} · resting {stats.Sleeping} · support checks pending {stats.WakeDebt}\n{LooseRockControls} · Esc menu\nRocks collide with the terrain{(fleet.BodyContacts ? " and with each other" : " only")}.";
                }
                attempts++;
                if (measurement is not null)
                {
                    measurement.EndFrame(fleet.Statistics, stepCommitted);
                    if (!measurement.Complete) continue;
                    measurement.Write(Console.Out, fleet.ProjectedContact);
                    return;
                }
                if (scripted && attempts >= 240)
                {
                    if (accepted != 230 || demo.CommittedCount != 3) throw new InvalidOperationException($"Loose-body smoke incomplete: {accepted} steps, {demo.CommittedCount} rocks.");
                    Console.WriteLine($"LOOSE BODY ROUTE PASS accepted={accepted} bodies={demo.CommittedCount} resting={fleet.Statistics.Sleeping}"); return;
                }
            }
        }
        finally { if (slot is not null) slot.CaptureLooseBodies = null; }

        async ValueTask<bool> CommitStepAsync()
        {
            bool committed = await CommitLooseBodyStepAsync(terrain, owner, measurement is null ? null : measurement.Prepare, token).ConfigureAwait(false);
            if (committed)
            {
                demo.Adopted();
                ObserveRain(terrain, player.Position);
                ObserveWind(terrain, player.Position);
            }
            return committed;
        }

        bool Spawn(int number)
        {
            var up = Unit(player.Position);
            var forward = Unit(Subtract(player.Heading, Scale(up, Dot(player.Heading,up))));
            var right = Unit(CraftPose.Cross(up, forward));
            int columns = Math.Min(number, 8);
            for (int i = 0; i < number; i++)
            {
                var position = Add(Add(Add(player.Position, Scale(forward, 1.5 + i / columns * 0.5)),
                    Scale(right, (i % columns - (columns - 1) / 2d) * 0.5)), Scale(up, 1.3));
                if (!demo.TryAdd(new(position, Quaternion.Identity, default, default), new(0.18, 0.85, 0.1))) return false;
            }
            return true;
        }
    }

    private async ValueTask<bool> CommitLooseBodyStepAsync(VolumeStreamingCoordinator terrain, LooseBodyFleetOwner owner,
        Func<LooseBodyFleetOwner, BarrierStamp, LooseBodyFleetStep>? prepare, CancellationToken token)
    {
        var fleet = owner.Fleet;
        var begin = await BeginAsync(token).ConfigureAwait(false); terrain.BeginTick(begin);
        var step = prepare is null ? owner.Prepare(begin) : prepare(owner, begin);
        try
        {
            var candidates = await SealFleetValuesAsync(token).ConfigureAwait(false);
            bool staged = step.ReadStatus == VolumePhysicsReadStatus.Completed && step.Proposal.IsValid &&
                terrain.IsCurrentPhysicsTerrain(begin, step.Proposal.Terrain) && fleet.TryStagePublication(candidates, step.Proposal);
            var outcome = FinishFleetValues(candidates);
            if (!staged || outcome.Status != BarrierStatus.Committed) return false;
            if (!fleet.TryAdopt(step.Proposal, terrain, outcome))
                throw new InvalidOperationException("Core accepted fleet values but exact atomic adoption failed.");
            if (cave is null) _environmentTick = checked(_environmentTick + 1);
            return true;
        }
        finally { fleet.Cancel(step.Proposal); }
    }
    private BarrierOutcome FinishFleetValues(ValueCandidateSet candidates)
    {
        var pending = world.State.Read().PendingFaultGeneration;
        if (_ports.ValuePreparation!.TryPrepare(candidates, _ports.Committed.Read().Root, pending, [], default,
            out var prepared) != ValuePreparationStatus.Prepared)
            throw WorldFailure("Could not prepare the fleet value barrier.");
        var outcome = _ports.ValueFinalization!.TryFinalize(prepared);
        if (outcome.Stamp is not { } stamp)
            throw WorldFailure($"Fleet value barrier failed ({outcome.Status}); committed rocks retained.");
        _looseBodyObserver ??= new ExplorationObserver(stamp.World);
        if (_ports.Observer.TryPublish(new(stamp, pending, _looseBodyObserver)) != ObserverPublication.Published)
            throw WorldFailure("Could not publish the fleet observer.");
        return outcome;
    }
    private async ValueTask<ValueCandidateSet> SealFleetValuesAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var request = new BarrierRequest(_ports.Committed.Read().Stamp, _tick, BarrierKind.CommitResults);
        var drain = await _ports.Borrow.CloseAndDrainAsync(request, world.CreateBorrowedDrainDeadline()).ConfigureAwait(false);
        if (drain != BorrowDrainStatus.Drained ||
            _ports.ValueCandidates!.SealCandidates(request, out var candidates) != ValueCandidateSealStatus.Sealed)
            throw WorldFailure("Unable to seal the fleet value barrier.");
        return candidates;
    }
}
