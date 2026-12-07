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
    private async Task RunLooseBodiesAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        PlanetWalkState player, bool scripted, CancellationToken token)
    {
        _pitch = -0.75f;
        using var owner = new LooseBodyFleetOwner();
        var fleet = owner.Fleet;
        var snapshots = new LooseBodySnapshot[LooseBodyCheckpoint.MaximumBodies];
        int count = 0;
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
        if (slot?.Checkpoint is { } saved)
        {
            if (InventoryCheckpoint.Read(saved, out _, out _, out _, out _, out _, out var restored) != SaveGameValidation.Valid)
                throw new InvalidDataException("Invalid loose body save.");
            if (restored is not null)
            {
                if (!fleet.TryQueueRestore(restored)) throw new InvalidDataException("Loose bodies cannot be restored.");
            }
            else Spawn(3);
        }
        else Spawn(3);
        byte[] Capture()
        {
            if (!fleet.CopySnapshot(fleet.Publication, snapshots, out count))
                throw new InvalidOperationException("No committed loose body publication is available to save.");
            var data = new byte[LooseBodyCheckpoint.HeaderBytes + count * LooseBodyCheckpoint.RecordBytes];
            if (LooseBodyCheckpoint.Write(snapshots.AsSpan(0, count), data) != data.Length)
                throw new InvalidDataException("Loose body checkpoint exceeds its bounded section.");
            return data;
        }
        if (slot is not null) slot.CaptureLooseBodies = Capture;
        bool paused = false; int attempts = 0, accepted = 0; string status = "Preparing";
        using var cadence = new PeriodicTimer(TimeSpan.FromSeconds(1d / 60));
        await using var session = new ExplorationSessionMenu(token);
        try
        {
            while (await cadence.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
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
                if (!scripted && !paused && PrototypeMenu.Pressed(input, InputControl.Space) && count < LooseBodyCheckpoint.MaximumBodies) Spawn(1);
                if (!scripted && !paused && PrototypeMenu.Pressed(input, InputControl.R))
                {
                    for (int i = 0; i < count; i++) fleet.TryQueueRemove(snapshots[i].Id);
                    Spawn(3);
                }
                // No proposal is pending while a save, edit, view change, renderer recovery or menu command executes.
                if (!scripted && (PrototypeMenu.Pressed(input, InputControl.F5) || PrototypeMenu.Pressed(input, InputControl.F10)))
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
                if (!scripted && PrototypeMenu.Pressed(input, InputControl.E) && count > 0 && slot?.ReadOnly == false)
                {
                    var first = snapshots[0];
                    var center = Descriptor.SampleAt(Subtract(first.State.Position, Scale(Unit(first.State.Position), first.Settings.Radius + 0.5))).Vertex;
                    Notice($"Support removal: {await EditAsync(terrain, renderer, player, center, VolumeBrushOperation.Remove, 0, token).ConfigureAwait(false)}");
                }
                bool tickPaused = paused || scripted && attempts is >= 120 and < 130;
                if (!tickPaused)
                {
                    var expected = ReadInventory() ?? throw new InvalidOperationException("Missing loose-body game root.");
                    var begin = await BeginAsync(token).ConfigureAwait(false); terrain.BeginTick(begin);
                    var step = await owner.PrepareAsync(terrain, begin).ConfigureAwait(false);
                    var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
                    bool committed = false;
                    if (step.ReadStatus == VolumePhysicsReadStatus.Completed && step.Proposal.IsValid &&
                        terrain.IsCurrentPhysicsTerrain(begin, step.Proposal.Terrain))
                    {
                        if (CommitInventoryRoot(cut, expected, expected with { FleetProposal = step.Proposal }, token, out var outcome))
                        {
                            if (!fleet.TryAdopt(step.Proposal, terrain, outcome))
                                throw new InvalidOperationException("Core accepted a fleet root but atomic adoption failed.");
                            committed = true; accepted++;
                            if (cave is null) _environmentTick = checked(_environmentTick + 1);
                        }
                    }
                    else Finish(cut);
                    if (!committed) fleet.Cancel(step.Proposal);
                    status = committed ? "Running" : $"Held: {step.ReadStatus}; committed rocks retained";
                }
                else status = "Paused — all rocks held";
                if (fleet.Publication.Sequence != 0 && !fleet.CopySnapshot(fleet.Publication, snapshots, out count))
                    throw new InvalidOperationException("Committed fleet snapshot became stale in serialized host.");
                Props?.Pump(); Drain(terrain);
                ConstructionRenderer?.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction,
                    looseBodies: snapshots.AsSpan(0,count), looseSequence: fleet.Publication.Sequence);
                RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, ++_sequence,
                    SkyMeasurements.Submit(Camera(terrain.View, player.Position, player.Heading))));
                if (overlay is not null)
                {
                    var stats = fleet.Statistics;
                    overlay.Menu = $"Loose rocks · {status}\n{count}/{LooseBodyCheckpoint.MaximumBodies} rocks · active {stats.Active} · resting {stats.Sleeping} · support checks pending {stats.WakeDebt}\nMouse look · Space drop · R reset · E remove first rock support\nP pause · B rebase · F5 save · F10 save and leave · Esc menu\nRocks use terrain collision; rock–rock collision is not simulated.";
                }
                attempts++;
                if (scripted && attempts >= 240)
                {
                    if (accepted != 230 || count != 3) throw new InvalidOperationException($"Loose-body smoke incomplete: {accepted} steps, {count} rocks.");
                    Console.WriteLine($"LOOSE BODY ROUTE PASS accepted={accepted} bodies={count} resting={fleet.Statistics.Sleeping}"); return;
                }
            }
        }
        finally { if (slot is not null) slot.CaptureLooseBodies = null; }

        void Spawn(int number)
        {
            var up = Unit(player.Position);
            var forward = Unit(Subtract(player.Heading, Scale(up, Dot(player.Heading,up))));
            var right = Unit(CraftPose.Cross(up, forward));
            for (int i = 0; i < number; i++)
            {
                var position = Add(Add(Add(player.Position, Scale(forward, 1.5)), Scale(right, (i - (number - 1) / 2d) * 0.5)), Scale(up, 1.3));
                if (!fleet.TryQueueAdd(new(position, Quaternion.Identity, default, default), new(0.18, 0.85, 0.1), out _))
                    throw new InvalidOperationException("Loose rock capacity reached.");
            }
        }
    }
}
