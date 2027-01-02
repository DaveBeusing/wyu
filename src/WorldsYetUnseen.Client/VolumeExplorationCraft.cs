using System.Diagnostics;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Physics.Bepu;
using Groundwork.Platform.Windows;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private string CraftControls => $"{Keys.Name(GameKey.MoveForward)}/{Keys.Name(GameKey.MoveBack)} forward/back · " +
        $"{Keys.Name(GameKey.MoveLeft)}/{Keys.Name(GameKey.MoveRight)} strafe · {Keys.Name(GameKey.CraftUp)}/{Keys.Name(GameKey.CraftDown)} up/down\n" +
        $"{Keys.Name(GameKey.YawLeft)}/{Keys.Name(GameKey.YawRight)} yaw · {Keys.Name(GameKey.PitchUp)}/{Keys.Name(GameKey.PitchDown)} pitch · " +
        $"{Keys.Name(GameKey.RollLeft)}/{Keys.Name(GameKey.RollRight)} roll · {Keys.Name(GameKey.PauseCraft)} pause · " +
        $"{Keys.Name(GameKey.Save)} save · {Keys.Name(GameKey.SaveAndLeave)} save and leave";

    private async Task RunCraftAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        PlanetWalkState player, bool scripted, CancellationToken token)
    {
        // Start with the small nearby fixture in view; mouse look remains available.
        _pitch = -1.4f;
        using var owner = new CraftSolverOwner();
        if (_ports.Committed.Read().Root is not VolumeWorldRoot { Player: not null })
        {
            var begin = await BeginAsync(token).ConfigureAwait(false); terrain.BeginTick(begin);
            var initial = terrain.TryPlanMovement(player, 0, 0, out _);
            var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = initial is null ? null : terrain.TryPrepareMovement(initial, cut, []);
            if (Finish(cut, prepared).Status != BarrierStatus.Committed || initial is null)
                throw new InvalidOperationException("The craft pilot requires a verified parked player.");
            player = initial.Result.State;
        }
        if (ReadInventory() is not { } inventory) throw new InvalidOperationException("Craft world root missing.");
        if (inventory.Craft is null)
        {
            var up = Unit(player.Position);
            var forward = Unit(Subtract(player.Heading, Scale(up, Dot(player.Heading, up))));
            var right = Unit(CraftPose.Cross(up, forward));
            var basis = new Matrix4x4((float)forward.X,(float)forward.Y,(float)forward.Z,0,
                (float)right.X,(float)right.Y,(float)right.Z,0,(float)up.X,(float)up.Y,(float)up.Z,0,0,0,0,1);
            var q = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(basis));
            var norm = Math.Sqrt((double)q.X*q.X + (double)q.Y*q.Y + (double)q.Z*q.Z + (double)q.W*q.W);
            // Center the footprint on the verified support under the parked player; nearby ledges are not a safe spawn.
            var craft = ModularCraftFixture.Create(Add(Subtract(Subtract(player.Position, Scale(forward, 0.25)), Scale(right, 0.25)), Scale(up, 0.05)),
                new(q.X/norm,q.Y/norm,q.Z/norm,q.W/norm));
            await BeginAsync(token).ConfigureAwait(false);
            var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            if (!CommitInventoryRoot(cut, inventory, inventory with { Craft = craft }, token))
                throw new InvalidOperationException("The initial craft state could not be committed.");
        }
        bool paused = false;
        int attempts = 0, accepted = 0;
        string status = "Ready";
        var mode = CraftMode.Ready;
        using var instruments = new InstrumentScope(overlay);
        CraftSolverStep lastStep = default;
        bool heldReported = false;
        using var cadence = new PeriodicTimer(TimeSpan.FromSeconds(1d / 60));
        await using var session = OpenSessionMenu(() => CraftControls, token);
        while (await cadence.WaitForNextTickAsync(token).ConfigureAwait(false))
        {
            using var audioIteration = _audioEvidence?.MeasureIteration();
            var input = window.Capture(); var renderer = renderHost.Active; var surface = window.Read();
            bool focused = surface.Focused && !input.TransitionLoss;
            if (!focused || session.Menu.IsOpen || PrototypeMenu.Pressed(input, InputControl.Escape) ||
                Keys.Pressed(input, GameKey.Save) || Keys.Pressed(input, GameKey.SaveAndLeave)) SuspendAudio();
            if (renderer.Read() is { Lifecycle: Groundwork.Rendering.RendererLifecycle.Stopping or Groundwork.Rendering.RendererLifecycle.Stopped })
                return;
            bool drawable = RequireHealthyRenderer(renderer.Read()).Surface == Groundwork.Rendering.RenderSurfaceState.Drawable;
            if (!drawable) SuspendAudio();
            if (session.Menu.IsOpen || !scripted && PrototypeMenu.Pressed(input, InputControl.Escape))
            {
                if (await HandleSessionMenuAsync(session, terrain, input, drawable && focused, token).ConfigureAwait(false)) return;
                continue;
            }
            if (!drawable || !scripted && !focused) continue;
            if (!scripted && UpdateConstructionPresentation(terrain, renderer, player)) { SuspendAudio(); continue; }
            mouse?.Update(!scripted, ref _yaw, ref _pitch);
            if (!scripted && Keys.Pressed(input, GameKey.PauseCraft)) paused = !paused;
            if (!scripted && (Keys.Pressed(input, GameKey.Save) || Keys.Pressed(input, GameKey.SaveAndLeave)) &&
                await HandleWorldCommandsAsync(terrain, renderer, player, input, token).ConfigureAwait(false))
            {
                if (_quitAfterSave) return;
                continue;
            }
            var command = scripted ? ScriptedCraftCommand(attempts) : ReadCraftCommand(input);
            bool refused = false;
            bool tickPaused = paused || scripted && attempts is >= 120 and < 130;
            var expected = ReadInventory() ?? throw new InvalidOperationException("Craft root missing.");
            var state = expected.Craft ?? throw new InvalidOperationException("Craft state missing.");
            if (!tickPaused)
            {
                // Insufficient fixture charge disables propulsion; gravity and inertial coasting remain active.
                if (!ModularCraftOperations.TryPlan(state, command, out var plan))
                {
                    refused = command != ModularCraftCommand.None;
                    command = ModularCraftCommand.None;
                    if (!ModularCraftOperations.TryPlan(state, command, out plan))
                        throw new InvalidDataException("Invalid committed craft state.");
                }
                ulong audioTickBefore = _tick;
                var audioCoreTick = _audioEvidence?.BeginCoreTick(audioTickBefore) ?? default;
                var begin = await BeginAsync(token).ConfigureAwait(false); terrain.BeginTick(begin);
                var step = await owner.SolveAsync(terrain, begin, state, plan.Wrench,
                    Scale(Unit(AggregateDynamics.GetCenterOfMass(ModularCraftFixture.Definition, state.Body)), -PlanetSurfaceWalker.GravityStrength)).ConfigureAwait(false);
                lastStep = step;
                if (step.Status != SolverStatus.Ready && !heldReported)
                {
                    heldReported = true;
                    var velocity = AggregateDynamics.GetLinearVelocity(ModularCraftFixture.Definition, state.Body);
                    var spin = AggregateDynamics.GetAngularVelocity(ModularCraftFixture.Definition, state.Body);
                    Console.WriteLine(FormattableString.Invariant($"CRAFT FIRST HOLD attempt={attempts} status={step.Status} read={step.ReadStatus} scans={step.ScannedTriangles} sweeps={step.TerrainSweeps} v={velocity.X:R},{velocity.Y:R},{velocity.Z:R} omega={spin.X:R},{spin.Y:R},{spin.Z:R}"));
                }
                var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
                if (step.Status == SolverStatus.Ready && terrain.IsCurrentPhysicsTerrain(begin, step.Terrain) &&
                    ModularCraftOperations.TryComplete(state, plan, step.Body, out var candidate))
                {
                    if (CommitInventoryRoot(cut, expected, expected with { Craft = candidate }, token))
                    {
                        ObserveRain(terrain, player.Position);
                        ObserveWind(terrain, player.Position);
                        ObserveCraftAudio(player, candidate, command != ModularCraftCommand.None && plan.DebitMilliJoules > 0);
                        accepted++; status = "Ready"; mode = CraftMode.Ready;
                        if (cave is null) _environmentTick = checked(_environmentTick + 1);
                    }
                    else { SuspendAudio(); status = "Publication rejected; state and charge held"; mode = CraftMode.Held; }
                }
                else { SuspendAudio(); Finish(cut); status = step.Status.ToString(); mode = CraftMode.Held; }
                _audioEvidence?.EndCoreTick(audioCoreTick, _tick, _tick > audioTickBefore);
            }
            else { SuspendAudio(); status = "Paused"; mode = CraftMode.Paused; }
            var current = ReadInventory()!.Craft!.Value;
            Props?.Pump(); Drain(terrain);
            if (ConstructionRenderer is { } visuals)
                visuals.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction, craft: current,
                    power: ReadInventory()!.Power, outposts: CurrentOutposts());
            ShowInstruments(CraftInstruments.Read(current, mode == CraftMode.Ready ? command : ModularCraftCommand.None, refused, mode,
                mode == CraftMode.Held ? status : null, CraftControls));
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, ++_sequence,
                SkyMeasurements.Submit(Camera(terrain.View, player.Position, player.Heading))));
            attempts++;
            if (scripted && attempts >= 240)
            {
                if (accepted != 230 || status != "Ready")
                    throw new InvalidOperationException($"Craft route requires all 230 unpaused steps; accepted {accepted} ({status}).");
                Console.WriteLine(FormattableString.Invariant($"CRAFT ROUTE PASS attempts={attempts} accepted={accepted} tick={current.Body.Tick} energy={current.EnergyMilliJoules} status={status} scans={lastStep.ScannedTriangles} sweeps={lastStep.TerrainSweeps}"));
                return;
            }
        }
    }

    private ModularCraftCommand ReadCraftCommand(InputSnapshot input)
    {
        bool Active(GameKey key) => Keys.Held(input, key) || Keys.Pressed(input, key);
        var command = ModularCraftCommand.None;
        if (Active(GameKey.MoveForward)) command |= ModularCraftCommand.Forward;
        if (Active(GameKey.MoveBack)) command |= ModularCraftCommand.Backward;
        if (Active(GameKey.MoveLeft)) command |= ModularCraftCommand.Left;
        if (Active(GameKey.MoveRight)) command |= ModularCraftCommand.Right;
        if (Active(GameKey.CraftUp)) command |= ModularCraftCommand.Up;
        if (Active(GameKey.CraftDown)) command |= ModularCraftCommand.Down;
        if (Active(GameKey.YawLeft)) command |= ModularCraftCommand.YawLeft;
        if (Active(GameKey.YawRight)) command |= ModularCraftCommand.YawRight;
        if (Active(GameKey.PitchUp)) command |= ModularCraftCommand.PitchUp;
        if (Active(GameKey.PitchDown)) command |= ModularCraftCommand.PitchDown;
        if (Active(GameKey.RollLeft)) command |= ModularCraftCommand.RollLeft;
        if (Active(GameKey.RollRight)) command |= ModularCraftCommand.RollRight;
        return command;
    }

    private static ModularCraftCommand ScriptedCraftCommand(int tick) => tick switch
    {
        < 40 => ModularCraftCommand.Forward,
        < 80 => ModularCraftCommand.Backward,
        >= 140 and < 150 => ModularCraftCommand.YawLeft,
        >= 150 and < 160 => ModularCraftCommand.YawRight,
        _ => ModularCraftCommand.None,
    };
}

internal static class CraftPose
{
    internal static PlanetVector Cross(PlanetVector a, PlanetVector b) => new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    internal static PlanetVector Rotate(PlanetFlightOrientation q, PlanetVector v)
    {
        var a = new PlanetVector(q.X,q.Y,q.Z); var t = Scale(Cross(a,v),2);
        return Add(v,Add(Scale(t,q.W),Cross(a,t)));
    }
}
