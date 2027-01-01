using System.Numerics;
using System.Security.Cryptography;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private static readonly VolumeQueryLimits CaveQueries = CaveTerrain.Queries;
    private const double QualificationDepth = 4.5;
    private int CarriedStone => ReadInventory()?.Items.Count(InventoryItem.Stone) ?? 0;
    private int CarriedCoal => ReadInventory()?.Items.Count(InventoryItem.Coal) ?? 0;
    private int CaveOre => (_ports.Committed.Read().Root as VolumeWorldRoot)?.State is CaveInventory inventory
        ? inventory.Ore : 0;

    private VolumeStreamingSelection SelectTerrain(PlanetVector position, PlanetVector heading,
        VolumeBrushIntent? edit = null, int supportCells = 8)
    {
        if (LooseBodyReferenceTerrain)
            return LooseBodyReferenceMesh.Select(VolumeStreamingSelection.Select(Descriptor, position, East, supportCells: supportCells));
        if (cave is null)
            return volumeAurora is not null
                ? VolumeAuroraProfile.Select(Descriptor, position, East, supportCells)
                : VolumeStreamingSelection.Select(Descriptor, position, East, supportCells: supportCells);
        VolumeEditDependencies? footprint = edit is { } brush &&
            VolumeStreamingCoordinator.TryGetEditDependencies(brush, out var dependencies) ? dependencies : null;
        return CaveTerrain.Select(Descriptor, position, heading, footprint, supportCells);
    }

    private static VolumeCapsule CaveBody(PlanetVector foot) => CaveTerrain.Body(foot);

    private async Task<PlanetWalkState> OpenCaveTerrainAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        CancellationToken token)
    {
        foreach (var probe in CaveTerrain.Probes())
            if (await TryOpenCaveSpawnAsync(terrain, renderer, probe, token).ConfigureAwait(false) is { } spawn)
                return spawn;
        throw new PlanetLoadException("No verified cave spawn for this seed. Reopen the world selector and try another seed.");
    }

    private async Task<PlanetWalkState?> TryOpenCaveSpawnAsync(VolumeStreamingCoordinator terrain,
        D3D12Renderer renderer, PlanetVector probe, CancellationToken token)
    {
        await LoadAsync(terrain, renderer, probe, CavePlanet.Heading, PlanetLocalFrame.Create(probe), token)
            .ConfigureAwait(false);
        using var lease = terrain.TryRead() ?? throw new PlanetLoadException("Cave entrance terrain is unavailable.");
        return CaveTerrain.TryConfirm(lease, probe);
    }

    private long _nextGroundAim;
    private (HudTargetKind Kind, string Name) _groundAim = (HudTargetKind.OutOfReach, "Aim at nearby terrain");

    private long _nextMouthCheck;
    private bool? _naturalMouth;
    private bool? _mouthOpen;

    /// <summary>Reads a naturally closed mouth in the published terrain, so that the player's own hole counts as open.
    /// Without loaded terrain the last answer stays, and null means that the mouth was not read yet.</summary>
    private bool? IsCaveMouthOpen(VolumeStreamingCoordinator terrain)
    {
        if (_naturalMouth ??= cave!.HasOpenMouth)
            return true;
        var now = Environment.TickCount64;
        if (now < _nextMouthCheck)
            return _mouthOpen;
        _nextMouthCheck = now + 500;
        using var lease = terrain.TryRead();
        if (lease is not null)
            _mouthOpen = CaveTerrain.IsMouthOpen(lease, Descriptor) ?? _mouthOpen;
        return _mouthOpen;
    }

    /// <summary>Above the ground the way to the mouth, below it the way out with the keys for the session.</summary>
    private HudGuide GuideInCave(VolumeStreamingCoordinator terrain, PlanetWalkState state)
    {
        if (!IsBelowCaveSurface(state))
        {
            var mouth = (IsCaveMouthOpen(terrain), state.Position, Keys);
            return _caveMouthMemo.TryGet(mouth, out var way) ? way : _caveMouthMemo.Set(mouth, new(HudGuideKind.CaveMouth, [],
                CavePlanet.DescribeMouth(mouth.Item1, state.Position, Keys.Name(GameKey.Dig), Keys.Name(GameKey.MoveForward))));
        }
        var exit = (AtCaveExitRope(state) || IsUnderground(state), Keys);
        return _caveExitMemo.TryGet(exit, out var known) ? known : _caveExitMemo.Set(exit, new(HudGuideKind.CaveExit,
            [new(HudActionKind.Menu, "Esc", "session menu"), new(HudActionKind.Save, Keys.Name(GameKey.Save), "save"),
                new(HudActionKind.SaveAndLeave, Keys.Name(GameKey.SaveAndLeave), "save and leave")],
            exit.Item1 ? $"{Keys.Name(GameKey.Climb)} climb to the surface" : "Walk up the ramp to leave"));
    }

    private static bool IsBelowCaveSurface(PlanetWalkState state) => Length(state.Position) < CavePlanet.Radius - 1;

    private static string? DepositName(ushort material) => material switch
    {
        CavePlanet.Ore => "Ember ore",
        CavePlanet.Coal => "Coal",
        _ => null,
    };

    /// <summary>Names the ground that the player aims at, five times a second. A world without caves names only ore and coal;
    /// other ground needs no words there.</summary>
    private HudTarget? FindGroundTarget(VolumeStreamingCoordinator terrain, PlanetWalkState state)
    {
        if (!HasOre || cave is null && WaterDepth(state.Position) > 0)
            return null;
        var now = Environment.TickCount64;
        if (now >= _nextGroundAim)
        {
            _nextGroundAim = now + 200;
            var aim = AimTerrainEdit(terrain, state, VolumeBrushOperation.Remove);
            if (aim.Status != TerrainEditAimStatus.Target)
                _groundAim = (HudTargetKind.OutOfReach, _aimRangeMemo.TryGet(aim.HalfWidth, out var range) ? range
                    : _aimRangeMemo.Set(aim.HalfWidth, $"Aim at terrain {AimRange(aim.HalfWidth)} m away"));
            else if (DepositName(aim.Material) is { } deposit)
                _groundAim = (HudTargetKind.Deposit, deposit);
            else
                _groundAim = (HudTargetKind.Ground, aim.Material switch
                {
                    CavePlanet.MiddleRock => "Slate",
                    CavePlanet.DeepRock => "Deep basalt",
                    _ => "Surface basalt",
                });
        }
        return cave is null && _groundAim.Kind != HudTargetKind.Deposit ? null : GroundTarget(_groundAim.Name, _groundAim.Kind);
    }

    private HudMemo<(bool?, PlanetVector, KeyBindings), HudGuide> _caveMouthMemo;
    private HudMemo<(bool, KeyBindings), HudGuide> _caveExitMemo;
    private HudMemo<int, string> _aimRangeMemo;

    private static VolumeMovementDraft? PlanCaveMovement(VolumeStreamingCoordinator terrain, PlanetWalkState state,
        double forward, double right, out VolumeQueryStatus status,
        Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult>? obstacles = null) =>
        CaveTerrain.TryPlanMovement(terrain, state, forward, right, out status, obstacles);

    internal async Task RunCaveSmokeAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        string phase, CancellationToken token)
    {
        var renderer = renderHost.Active;
        if (Connected)
        {
            phase = phase[3..];

        }
        var state = await OpenTerrainAsync(terrain, renderer, token).ConfigureAwait(false);
        if (phase == "landed")
        {
            WriteConnectedLandingWitness(terrain, state, "continued");
            return;
        }
        if (phase == "init")
        {
            state = await CommitInitialSmokePoseAsync(terrain, state, token).ConfigureAwait(false);
            var start = state.Position;
            for (var step = 0; step < 480 && !HasCaveRoof(terrain, state); step++)
            {
                if (terrain.View.Frame.TryRebase(state.Position, out var frame))
                    await LoadAsync(terrain, renderer, state.Position, state.Heading, frame, token).ConfigureAwait(false);
                var begin = await BeginAsync(token).ConfigureAwait(false);
                terrain.BeginTick(begin);
                var draft = PlanCaveMovement(terrain, state, 1, 0, out var status);
                var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
                var prepared = draft is null ? null : terrain.TryPrepareMovement(draft, cut, []);
                if (Finish(cut, prepared).Status != BarrierStatus.Committed || draft is null)
                    throw new InvalidOperationException($"Cave descent held at step {step} ({status}, foot {state.Position}).");
                state = draft.Result.State;
                Drain(terrain);
                if (step % 40 != 0)
                    continue;
                var sequence = ++_sequence;
                RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence,
                    Camera(terrain.View, state.Position, state.Heading)));
                await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence, token).ConfigureAwait(false);
                Console.WriteLine(FormattableString.Invariant($"WP12 descent step={step} foot={state.Position.X:R},{state.Position.Y:R},{state.Position.Z:R}"));
            }
            if (!HasCaveRoof(terrain, state) || Length(Subtract(state.Position, start)) < 5)
                throw new InvalidOperationException($"Cave route did not descend underground (foot {state.Position}).");

            var target = FindVisibleOre(terrain, state);
            var aimSequence = ++_sequence;
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, aimSequence,
                Camera(terrain.View, state.Position, state.Heading)));
            await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= aimSequence, token).ConfigureAwait(false);
            if (await EditAsync(terrain, renderer, state, target, VolumeBrushOperation.Remove, 0, token).ConfigureAwait(false) !=
                TerrainPublicationOutcome.Presented ||
                CaveOre <= 0)
                throw new InvalidOperationException("The visible cave deposit did not award ore.");
            RequireSmokeSave(await SaveAsync(terrain, token).ConfigureAwait(false), 1);
        }

        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing cave collision after Continue.");
        var checkpoint = slot?.Checkpoint ?? throw new InvalidOperationException("Missing cave checkpoint.");
        if (checkpoint.Generation != 1 || checkpoint.Player != state || checkpoint.TerrainRevision != _published.TerrainRevision ||
            CaveOre <= 0 || !HasCaveRoof(terrain, state))
            throw new InvalidOperationException("The saved cave inventory, revision or underground pose did not restore.");
        if (Connected && CheckLaunchSurface(terrain, state.Position) == TakeoffStatus.Ready)
            throw new InvalidOperationException("An underground V3 checkpoint was accepted for takeoff.");
        var eye = Camera(terrain.View, state.Position, state.Heading).Position;
        if (Length(eye) >= CavePlanet.Radius || !lease.TryReadDensity(Descriptor.SampleAt(eye), out var caveAir) || caveAir <= 0)
            throw new InvalidOperationException("The checkpoint is not inside generated air below the surface.");
        var overlayBytes = new byte[lease.EditOverlayBytes];
        if (!lease.TryWriteEditOverlay(overlayBytes, out var written) || written != overlayBytes.Length ||
            !overlayBytes.AsSpan().SequenceEqual(checkpoint.Overlay) ||
            lease.Sweep(CaveBody(state.Position), default, CaveQueries).Status != VolumeQueryStatus.Clear)
            throw new InvalidOperationException("The saved cave edit or collision did not restore.");
        var resumedState = state;
        if (phase == "resume")
        {
            var begin = await BeginAsync(token).ConfigureAwait(false);
            if (!terrain.BeginTick(begin))
                throw new InvalidOperationException("The resumed cave view did not reopen movement.");
            var draft = PlanCaveMovement(terrain, state, 0, 0, out var status);
            var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = draft is null ? null : terrain.TryPrepareMovement(draft, cut, []);
            if (Finish(cut, prepared).Status != BarrierStatus.Committed || draft is null)
                throw new InvalidOperationException($"The resumed cave tick could not commit ({status}).");
            resumedState = draft.Result.State;
        }
        var marker = phase == "init" ? "saved" : "continued";
        var hash = Convert.ToHexStringLower(SHA256.HashData(overlayBytes));
        Console.WriteLine(FormattableString.Invariant(
            $"WP12 cave {marker}: ore={CaveOre} generation={checkpoint.Generation} revision={checkpoint.TerrainRevision} overlay={hash} pose={state.Position.X:R},{state.Position.Y:R},{state.Position.Z:R}"));
        if (phase == "resume")
        {
            lease.Dispose();
            state = resumedState;
            _caveExitRoute = CaveExitRoute;
            _caveExitWaypoint = 0;
            while (NextCaveClimb(state) is { } climb)
            {
                if (terrain.View.Frame.TryRebase(state.Position, out var frame))
                    await LoadAsync(terrain, renderer, state.Position, state.Heading, frame, token).ConfigureAwait(false);
                var begin = await BeginAsync(token).ConfigureAwait(false);
                terrain.BeginTick(begin);
                var draft = terrain.TryPlanCaveClimb(state, climb, out var status, CaveQueries);
                var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
                var prepared = draft is null ? null : terrain.TryPrepareMovement(draft, cut, []);
                if (Finish(cut, prepared).Status != BarrierStatus.Committed || draft?.Result.Status != PlanetWalkStatus.Moved)
                    throw new InvalidOperationException($"Cave exit blocked at waypoint {_caveExitWaypoint}: {state.Position} ({status}).");
                state = draft.Result.State;
                Drain(terrain);
            }
            var grounded = false;
            for (var tick = 0; tick < 90 && !grounded; tick++)
            {
                var begin = await BeginAsync(token).ConfigureAwait(false);
                terrain.BeginTick(begin);
                var draft = PlanCaveMovement(terrain, state, 0, 0, out var status);
                var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
                var prepared = draft is null ? null : terrain.TryPrepareMovement(draft, cut, []);
                if (Finish(cut, prepared).Status != BarrierStatus.Committed || draft is null)
                    throw new InvalidOperationException($"Cave exit could not settle on the surface ({status}).");
                state = draft.Result.State;
                grounded = draft.Result.Grounded;
                Drain(terrain);
            }
            if (!grounded || state.Position.Y < 60 || Length(state.Position) < CavePlanet.Radius - 0.3 ||
                CaveOre <= 0 || _published.TerrainRevision != checkpoint.TerrainRevision)
                throw new InvalidOperationException("Cave exit did not reach supported surface with the restored inventory.");
            var sequence = ++_sequence;
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence,
                Camera(terrain.View, state.Position, state.Heading)));
            await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence, token).ConfigureAwait(false);
            Console.WriteLine(FormattableString.Invariant($"WP12 cave reached supported surface: {state.Position.X:R},{state.Position.Y:R},{state.Position.Z:R}"));
            if (Connected)
            {
                var landing = await FlyAsync(terrain, renderHost, state, null, scripted: true, token).ConfigureAwait(false);
                if (landing.Quit || CaveOre <= 0 || _published.TerrainRevision != checkpoint.TerrainRevision)
                    throw new InvalidOperationException("V3 flight did not retain the edited cave and inventory.");
                RequireSmokeSave(await SaveAsync(terrain, token).ConfigureAwait(false), 2);
                WriteConnectedLandingWitness(terrain, landing.Player, "saved");
                Console.WriteLine("PASS: WP17 V3 orbit and return retained cave edits and ore.");

            }
        }
    }

    internal async Task VerifyConnectedProfilesAsync(VolumeStreamingCoordinator terrain,
        Groundwork.Rendering.RenderMeshPair globe, CancellationToken token)
    {
        var field = cave!.Field;
        var points = new (PlanetVector Direction, double Height)[3];
        FindFeatures(globe.First.Mesh.Positions);
        FindFeatures(globe.Second.Mesh.Positions[..^4]); // Omit the landing marker.
        string[] names = ["ridge", "main", "tributary"];
        for (var i = 0; i < names.Length; i++)
        {
            var (direction, height) = points[i];
            if (Math.Abs(height) < 0.4)
                throw new InvalidOperationException($"The generated orbit mesh does not resolve the V3 {names[i]}.");
            var position = Scale(direction, Descriptor.RadiusMeters);
            var axis = Math.Abs(direction.X) < 0.8 ? East : new PlanetVector(0, 1, 0);
            var heading = Unit(Subtract(axis, Scale(direction, Dot(axis, direction))));
            var selection = SelectTerrain(position, heading);
            var frame = PlanetLocalFrame.Create(position);
            if (frame.Revision <= terrain.View.Frame.Revision && !terrain.View.Frame.TryRebase(position, out frame))
                throw new InvalidOperationException("Could not rebase the profile fixture.");
            var view = terrain.ChangeView(frame, terrain.View.RendererEpoch);
            if (!terrain.ConfirmMask(view))
                throw new InvalidOperationException("Could not confirm the profile fixture mask.");
            var revision = i == 0 ? 0UL : 1UL;
            var admission = terrain.TryStage(VolumeWorkClass.Movement, selection, revision, 1, MeshBytes,
                Charge(selection), Field, out var work);
            if (admission != VolumeAdmission.Accepted || work is null)
                throw TerrainAdmissionFailure(admission);
            using var ownedWork = work;
            if (!await ExecuteTerrainAsync(work, token).ConfigureAwait(false))
                throw new InvalidOperationException("Could not generate the near profile mesh.");
            await BeginAsync(token).ConfigureAwait(false);
            var candidates = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = terrain.TryPreparePublication(work.Generation, candidates, [])
                ?? throw new InvalidOperationException("Could not prepare publication of the near profile mesh.");
            if (Finish(candidates, prepared).Status != BarrierStatus.Committed)
                throw new InvalidOperationException("Could not publish the near profile mesh.");
            Drain(terrain);
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing published near terrain.");
            var hits = new VolumeRayHit[8];
            var ray = lease.Raycast(Add(position, Scale(direction, 6)), Add(position, Scale(direction, -6)), hits, CaveQueries);
            if (ray.Status != VolumeQueryStatus.Contact || ray.Count == 0)
                throw new InvalidOperationException($"Published near mesh did not resolve the V3 {names[i]} ({ray.Status}).");
            var near = Length(hits[0].Position) - Descriptor.RadiusMeters;
            if (Math.Sign(near) != Math.Sign(height) || Math.Abs(near - height) > 0.12)
                throw new InvalidOperationException($"V3 {names[i]} mesh height mismatch: {near:R} / {height:R}.");
            Console.WriteLine(FormattableString.Invariant($"WP17 mesh profile {names[i]}: near={near:F4} m orbit={height:F4} m."));
        }

        void FindFeatures(ReadOnlySpan<Vector3> vertices)
        {
            foreach (var vertex in vertices)
            {
                // Exclude the cave route around +X, where this baseline has no edits.
                if (vertex.X > 0.98 * Descriptor.RadiusMeters)
                    continue;
                var position = new PlanetVector(vertex.X, vertex.Y, vertex.Z);
                var relief = field.SampleConnectedRelief(Descriptor.SampleAt(position).Vertex);
                var height = Length(position) - Descriptor.RadiusMeters;
                var index = height > 0 ? 0 : relief.MainValley > relief.Tributary ? 1 : 2;
                if (index == 2 && relief.Tributary <= relief.MainValley)
                    continue;
                if (Math.Abs(height) > Math.Abs(points[index].Height))
                    points[index] = (Unit(position), height);
            }
        }
    }
    private static bool HasCaveRoof(VolumeStreamingCoordinator terrain, PlanetWalkState state)
    {
        if (Length(state.Position) > CavePlanet.Radius - QualificationDepth)
            return false;
        using var lease = terrain.TryRead();
        if (lease is null)
            return false;
        var up = Unit(state.Position);
        var eye = Add(state.Position, Scale(up, 1.65));
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        var roof = lease.Raycast(eye, Add(eye, Scale(up, 12)), hits, CaveQueries);
        return roof.Status == VolumeQueryStatus.Contact && roof.Count > 0 &&
            Dot(hits[0].Normal, up) < -0.2 && Length(hits[0].Position) <= CavePlanet.Radius + 0.01;
    }

    private LatticeCoordinate FindVisibleOre(VolumeStreamingCoordinator terrain, PlanetWalkState state)
    {
        for (var direction = 0; direction < 24; direction++)
        foreach (var pitch in new[] { 0f, -0.32f, 0.32f, -0.6f, 0.6f })
        {
            _yaw = direction * MathF.Tau / 24;
            _pitch = pitch;
            var aim = AimTerrainEdit(terrain, state, VolumeBrushOperation.Remove);
            if (aim is { Status: TerrainEditAimStatus.Target, Material: CavePlanet.Ore, Center: var target } && IncludesNaturalOre(target))
                return target;
        }
        throw new InvalidOperationException("The cave route reached no visible ore within mining range.");

        bool IncludesNaturalOre(LatticeCoordinate target)
        {
            for (var z = -1; z <= 0; z++)
            for (var y = -1; y <= 0; y++)
            for (var x = -1; x <= 0; x++)
                if (Field.SampleMaterial(new(target.X + x, target.Y + y, target.Z + z)) == CavePlanet.Ore)
                    return true;
            return false;
        }
    }
}
