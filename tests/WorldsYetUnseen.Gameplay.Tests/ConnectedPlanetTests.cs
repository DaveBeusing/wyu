using System.Buffers.Binary;
using Groundwork.Core;
using Groundwork.Voxels;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using WorldsYetUnseen.Client;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>WP17 portable checks on the connected V3 relief: the client's own start and landing queries run
/// against published collision of the same terrain windows that the game loads.</summary>
internal static class ConnectedPlanetTests
{
    private static readonly Guid World = new("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11");
    private const long MeshBytes = 32L * 1024 * 1024;
    private const double WalkedMetres = 1;

    // The menu seed, the second test seed, a seed whose first two probes overlap the ground, the largest seed
    // and the steepest start found in a survey of 48 seeds.
    private static readonly ulong[] Seeds = [42, 20261111, 1, ulong.MaxValue, 7594092294190458234];

    internal static void RecipeIdentities()
    {
        var caves = new CavePlanet(World, CavePlanet.Seed).Descriptor;
        var ridges = new CavePlanet(World, CavePlanet.Seed, connected: true).Descriptor;
        var horizon = new ReferencePlanet(World, 42).Descriptor;
        Check(horizon.GeneratorVersion == PlanetDensityField.GeneratorVersion &&
            caves.GeneratorVersion == PlanetGeologyField.GeneratorVersion &&
            ridges.GeneratorVersion == PlanetGeologyField.ConnectedGeneratorVersion &&
            new[] { horizon.GeneratorVersion, caves.GeneratorVersion, ridges.GeneratorVersion }.Distinct().Count() == 3,
            "The V1, V2 and V3 generators are no longer distinct.");
        var seams = new CavePlanet(World, CavePlanet.Seed, coal: true).Descriptor;
        Check(seams.ParameterSha256 == "c99cfcfc6eaaf90497d7a6abc8d3d8b8c46e531a64ea230badc5ff6d00abd5e4", $"V4 recipe hash changed to {seams.ParameterSha256}.");
        Check(caves.ParameterSha256 == "6bdb11c8c473f22ad2a7904981e10ddb481eded2c5c8fca3ff9c5dfafbabbac6", $"V2 recipe hash changed to {caves.ParameterSha256}.");
        Check(ridges.ParameterSha256 == "5cce6d88258ad2859b581c1f7b98cb62ebc8bbb78e12f807aee109e5a1bcb12e", $"V3 recipe hash changed to {ridges.ParameterSha256}.");
    }

    /// <summary>Ember Seams keeps the ground of Ember Ridges, so the start, walk and landing checks of V3 hold for it.</summary>
    internal static void SeamsOnlyReplaceTheRockOfOre()
    {
        foreach (var seed in Seeds)
        {
            var ridges = new CavePlanet(World, seed, connected: true);
            var seams = new CavePlanet(World, seed, coal: true);
            Check(seams.Connected && seams.HasCoal && !ridges.HasCoal &&
                seams.Descriptor.GeneratorVersion == PlanetGeologyField.SeamGeneratorVersion, "The V4 world is not a V3 world with coal.");
            var origin = seams.Descriptor.SampleAt(CavePlanet.Entrance).Vertex;
            var (rock, ore, coal, nearest) = (0, 0, 0, double.PositiveInfinity);
            for (var x = -96; x <= 8; x += 2)
            for (var y = -48; y <= 48; y += 2)
            for (var z = -48; z <= 48; z += 2)
            {
                var cell = new LatticeCoordinate(origin.X + x, origin.Y + y, origin.Z + z);
                var (before, after) = (ridges.Field.SampleMaterial(cell), seams.Field.SampleMaterial(cell));
                Check(ridges.Field.SampleDensity(cell) == seams.Field.SampleDensity(cell), "Coal changed the shape of the ground.");
                Check(before == after || before is CavePlanet.MiddleRock or CavePlanet.Ore && after == CavePlanet.Coal,
                    $"Material {before} became {after}.");
                if (before is not (CavePlanet.MiddleRock or CavePlanet.Ore) || seams.Field.SampleDensity(cell) >= 0) continue;
                rock++;
                if (after == CavePlanet.Ore) ore++;
                if (after != CavePlanet.Coal) continue;
                coal++;
                nearest = Math.Min(nearest, Math.Sqrt(x * x + y * y + z * z) * seams.Descriptor.CellSizeMeters);
            }
            Console.WriteLine(FormattableString.Invariant($"Ember Seams seed {seed}: {100.0 * coal / rock:F1} % of the slate is coal and {100.0 * ore / rock:F1} % ore, nearest coal {nearest:F0} m from the cave mouth"));
            Check(coal * 50 > rock && coal * 10 < rock && ore > coal, "Coal is no longer rare but present near the cave.");
        }
    }

    internal static void PublishedSpawnWalkAndLanding()
    {
        var recovered = 0;
        foreach (var seed in Seeds)
            recovered += VerifyAsync(seed).GetAwaiter().GetResult();
        Check(released > 0, "No ordinary step ended in contact, so the walk did not cover the release.");
        Check(recovered > 0, "No step used up the ordinary sweep budget, so the walk did not cover the exact step.");
    }

    private static CaveFallbackMeasurement? _measurement;

    /// <summary>Times every step of the same walks. The first seed runs twice, and its first pass only warms up the code.</summary>
    internal static void MeasureCaveFallback()
    {
        _measurement = new();
        _ = VerifyAsync(Seeds[0]).GetAwaiter().GetResult();
        _measurement = new();
        foreach (var seed in Seeds)
            _ = VerifyAsync(seed).GetAwaiter().GetResult();
        _measurement.Write();
        _measurement = null;
    }

    /// <summary>Extracts one portable production fallback witness; this does not establish native acceptance.</summary>
    internal static void CaveFallbackFirstWitness() => FirstWitnessAsync().GetAwaiter().GetResult();

    private static async Task FirstWitnessAsync()
    {
        Check(CaveTerrain.Queries.TriangleTests == 16_000_000 && CaveTerrain.Queries.Iterations == 256,
            "The witness requires the unchanged production Cave limits.");
        var planet = new CavePlanet(World, 42, connected: true);
        const double diagonal = 0.70710678118654752;
        var inputs = new (double Forward, double Right)[]
        {
            (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1),
            (diagonal, diagonal), (diagonal, -diagonal), (-diagonal, diagonal), (-diagonal, -diagonal),
        };
        var probeIndex = 0;
        foreach (var probe in CaveTerrain.Probes())
        {
            probeIndex++;
            var selection = CaveTerrain.Select(planet.Descriptor, probe, CavePlanet.Heading);
            PublishedWindow? publication = null;
            var found = false;
            var confirmed = false;
            await PublishAsync(planet.Field, selection, terrain =>
            {
                using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing witness collision");
                if (CaveTerrain.TryConfirm(lease, probe) is not { } start)
                    return;
                confirmed = true;
                for (var inputIndex = 0; inputIndex < inputs.Length; inputIndex++)
                {
                    var (forward, right) = inputs[inputIndex];
                    var state = start;
                    for (var tick = 0; tick < 120; tick++)
                    {
                        var ordinary = terrain.TryPlanMovement(state, forward, right, VolumeWalkingPolicy.None,
                            out var ordinaryStatus, CaveTerrain.Queries);
                        var production = CaveTerrain.TryPlanMovement(terrain, state, forward, right, out var productionStatus)
                            ?? throw new InvalidOperationException($"Witness path held at input {inputIndex}, tick {tick} ({productionStatus}).");
                        if (ordinary is null && ordinaryStatus == VolumeQueryStatus.BudgetExceeded)
                        {
                            var exact = terrain.TryPlanMovement(state, forward, right, VolumeWalkingPolicy.ExactSlide,
                                out var exactStatus, CaveTerrain.Queries)
                                ?? throw new InvalidOperationException($"Direct exact witness held ({exactStatus}).");
                            var active = publication ?? throw new InvalidOperationException("Missing witness publication");
                            Check(productionStatus == VolumeQueryStatus.Clear && exactStatus == VolumeQueryStatus.Clear &&
                                production.Result == exact.Result,
                                "Production fallback and direct exact results differ.");
                            Check(production.Terrain == active.Terrain && exact.Terrain == active.Terrain &&
                                terrain.View == active.Terrain.View, "Witness terrain identity changed.");
                            var before = lease.Sweep(CaveTerrain.Body(state.Position), default, CaveTerrain.Queries);
                            var after = lease.Sweep(CaveTerrain.Body(production.Result.State.Position), default, CaveTerrain.Queries);
                            Check(before.Status == VolumeQueryStatus.Clear && after.Status == VolumeQueryStatus.Clear,
                                "Witness input or result overlaps terrain.");
                            Console.WriteLine("CAVE_FALLBACK_FIRST_WITNESS " + JsonSerializer.Serialize(new
                            {
                                schemaVersion = 1,
                                scope = "portable-planned-state-only; not native or committed-player acceptance",
                                assemblies = new[] { AssemblyIdentity(typeof(ConnectedPlanetTests)),
                                    AssemblyIdentity(typeof(RuntimeSafetyAuthority)), AssemblyIdentity(typeof(VolumeStreamingCoordinator)) },
                                planet = planet.Descriptor,
                                probeIndex, probe = Vector(probe), start = State(start), inputIndex, tick,
                                forward = Roundtrip(forward), right = Roundtrip(right), before = State(state),
                                body = CaveTerrain.Body(state.Position),
                                limits = CaveTerrain.Queries,
                                ordinaryPolicy = nameof(VolumeWalkingPolicy.None), ordinaryDraftIsNull = true,
                                ordinaryStatus = ordinaryStatus.ToString(),
                                productionStatus = productionStatus.ToString(), result = production.Result,
                                resultStateRoundtrip = State(production.Result.State),
                                exactPolicy = nameof(VolumeWalkingPolicy.ExactSlide), exactStatus = exactStatus.ToString(),
                                exactResult = exact.Result, resultsEqual = production.Result == exact.Result,
                                beforeClearance = before.Status.ToString(), afterClearance = after.Status.ToString(),
                                publication = active,
                                selection = new { selection.Minimum, selection.Width, selection.Camera, selection.SupportCells,
                                    selection.RequiresFineCoverage, requests = selection.Requests.ToArray() },
                            }));
                            found = true;
                            return;
                        }
                        state = production.Result.State;
                    }
                }
            }, active => publication = active);
            if (found)
                return;
            if (confirmed)
                throw new InvalidOperationException("Seed 42's existing bounded paths contain no Cave-budget fallback.");
        }
        throw new InvalidOperationException("Seed 42 has no confirmed production start.");

        static string Roundtrip(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        static string[] Vector(PlanetVector value) => [Roundtrip(value.X), Roundtrip(value.Y), Roundtrip(value.Z)];
        static object State(PlanetWalkState value) => new
        {
            position = Vector(value.Position), heading = Vector(value.Heading), velocity = Vector(value.Velocity),
        };
        static object AssemblyIdentity(Type type)
        {
            var assembly = type.Assembly;
            return new { assembly.FullName, path = assembly.Location,
                sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))) };
        }
    }

    private static async Task<int> VerifyAsync(ulong seed)
    {
        var planet = new CavePlanet(World, seed, connected: true);
        PlanetWalkState? confirmed = null;
        var probes = 0;
        var recovered = 0;
        foreach (var probe in CaveTerrain.Probes())
        {
            probes++;
            await PublishAsync(planet.Field, CaveTerrain.Select(planet.Descriptor, probe, CavePlanet.Heading), terrain =>
            {
                using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing start collision"))
                    confirmed = CaveTerrain.TryConfirm(lease, probe);
                if (confirmed is { } start)
                {
                    recovered = VerifyWalk(terrain, seed, start);
                    VerifyLaunchSurface(terrain, planet.Descriptor, seed, start);
                }
            });
            if (confirmed is not null)
                break;
        }
        var spawn = confirmed ?? throw new InvalidOperationException($"Seed {seed}: no confirmed start on V3 relief.");

        var center = LandingFootprint.CoverageCenter(planet.Descriptor, spawn.Position);
        var selection = CaveTerrain.Select(planet.Descriptor, center, spawn.Heading, supportCells: LandingFootprint.SupportCells);
        await PublishAsync(planet.Field, selection, terrain =>
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing landing collision");
            var blocked = "";
            foreach (var anchor in LandingFootprint.Anchors(spawn))
            {
                var outer = Scale(Unit(anchor), planet.Descriptor.RadiusMeters + LandingFootprint.OuterHeight + 1);
                if (!LandingFootprint.TryFindPad(lease, anchor, outer, out var pad, out blocked) ||
                    !LandingFootprint.HasFineCoverage(planet.Descriptor, selection, pad) ||
                    LandingFootprint.SweepCorridor(lease, anchor, pad, outer).Status != VolumeQueryStatus.Clear)
                    continue;
                Console.WriteLine(FormattableString.Invariant(
                    $"V3 seed {seed}: start after {probes} probes at {spawn.Position.X:F3},{spawn.Position.Y:F3},{spawn.Position.Z:F3}; pad {Length(Subtract(pad, spawn.Position)):F2} m away; {recovered} walking steps needed the exact sweep."));
                return;
            }
            throw new InvalidOperationException($"Seed {seed}: no landing pad beside the start ({blocked}).");
        });
        return recovered;
    }

    /// <summary>A new player can take off without walking first, but never from inside the cave or from the air.</summary>
    private static void VerifyLaunchSurface(VolumeStreamingCoordinator terrain, PlanetDescriptor planet, ulong seed, PlanetWalkState start)
    {
        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing launch collision");
        var up = Unit(start.Position);
        var launch = LaunchSurface.Check(lease, planet, start.Position);
        Check(launch == TakeoffStatus.Ready, $"Seed {seed}: takeoff from the start is held ({launch}).");
        var raised = LaunchSurface.Check(lease, planet, Add(start.Position, Scale(up, 1)));
        Check(raised == TakeoffStatus.OffGround, $"Seed {seed}: takeoff one metre above the ground answered {raised}.");
        var buried = LaunchSurface.Check(lease, planet, Add(start.Position, Scale(up, -3)));
        Check(buried == TakeoffStatus.UnderRoof, $"Seed {seed}: takeoff three metres below the surface answered {buried}.");
    }

    internal static void OnlyEditsAboveThePlayerMoveTheStartOfTheLook()
    {
        var planet = new ReferencePlanet(Guid.NewGuid(), 66, ReferenceWorld.AlpineSummitSea).Descriptor;
        var foot = new PlanetVector(0, planet.RadiusMeters + 16, 0);
        var ground = Length(foot);
        Check(LaunchSurface.Exterior([], planet, foot) == ground, "The look starts at the feet");
        Check(Look(0, 30, 0) == ground + 30 && Look(1, 30, 1) == Math.Sqrt((ground + 30) * (ground + 30) + 2), "A roof over the player counts");
        Check(Look(2, 30, 0) == ground && Look(300, 400, 0) == ground && Look(0, -3, 0) == ground, "A hole in a mountain nearby or below the feet does not");
        Check(LaunchSurface.Exterior(Row(0, -(long)planet.RadiusMeters - 800, 0), planet, foot) == ground, "The other side of the planet does not count");

        double Look(long x, long above, long z) => LaunchSurface.Exterior(Row(x, (long)ground + above, z), planet, foot);

        static byte[] Row(long x, long y, long z)
        {
            var overlay = new byte[40];
            foreach (var (index, value) in new[] { x, y, z }.Index())
                BinaryPrimitives.WriteInt64LittleEndian(overlay.AsSpan(8 + 8 * index), value);
            return overlay;
        }
    }

    internal static void TakeoffHoldsTellThePlayerWhatToDo()
    {
        var holds = Enum.GetValues<TakeoffStatus>().Where(status => status != TakeoffStatus.Ready).ToArray();
        var texts = holds.Select(static status => LaunchSurface.Describe(status, "F6")).ToArray();
        Check(texts.Distinct(StringComparer.Ordinal).Count() == holds.Length, "Two takeoff holds share one text.");
        foreach (var text in texts)
            Check(text.StartsWith("Takeoff blocked. ", StringComparison.Ordinal) && text.Length <= 110, $"Unexpected takeoff text: {text}");
        Check(!LaunchSurface.Describe(TakeoffStatus.TerrainClosed, "F6").Contains("F6", StringComparison.Ordinal),
            "A stopped terrain session offers another takeoff attempt.");
    }

    private static int released;

    private static int VerifyWalk(VolumeStreamingCoordinator terrain, ulong seed, PlanetWalkState start)
    {
        var recovered = 0;
        Check(Length(Subtract(Walk(0, 0).Position, start.Position)) < 0.1, $"Seed {seed}: a standing player drifted from the start.");
        Check(Length(Subtract(Walk(1, 0).Position, start.Position)) >= WalkedMetres, $"Seed {seed}: the route to the cave is blocked at the start.");
        const double diagonal = 0.70710678118654752;
        foreach (var (forward, right) in new[] { (-1, 0), (0, 1), (0, -1), (diagonal, diagonal), (diagonal, -diagonal), (-diagonal, diagonal), (-diagonal, -diagonal) })
            Walk(forward, right);
        return recovered;

        // Two seconds in one direction. A step may be blocked by terrain, but it must always get an answer.
        // A step that ends in contact at the final clearance would repeat forever, so the exact step must replace it.
        PlanetWalkState Walk(double forward, double right)
        {
            var state = start;
            for (var tick = 0; tick < 120; tick++)
            {
                var exhausted = terrain.TryPlanMovement(state, forward, right, out var ordinary, CaveTerrain.Queries) is null &&
                    ordinary == VolumeQueryStatus.BudgetExceeded;
                if (exhausted)
                    recovered++;
                _measurement?.Step(terrain, state, forward, right, exhausted);
                var draft = CaveTerrain.TryPlanMovement(terrain, state, forward, right, out var status)
                    ?? throw new InvalidOperationException($"Seed {seed}: walking {forward:F2},{right:F2} held at tick {tick} ({status}).");
                Check(status == VolumeQueryStatus.Clear, $"Seed {seed}: walking {forward:F2},{right:F2} froze at tick {tick} ({status}).");
                if (ordinary == VolumeQueryStatus.Contact)
                {
                    Check(draft.Result.State != state, $"Seed {seed}: the exact step did not release the player at tick {tick}.");
                    released++;
                }
                state = draft.Result.State;
            }
            _measurement?.EndWalk();
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing walk collision");
            Check(lease.Sweep(CaveTerrain.Body(state.Position), default, CaveTerrain.Queries).Status == VolumeQueryStatus.Clear,
                $"Seed {seed}: walking {forward:F2},{right:F2} ended inside terrain.");
            return state;
        }
    }

    /// <summary>Loads one terrain window through the engine's admission, publication and frame gate.</summary>
    internal static async Task PublishAsync(IPlanetBrickSource field, VolumeStreamingSelection selection, Action<VolumeStreamingCoordinator> verify,
        Action<PublishedWindow>? identify = null)
    {
        var quota = new ResourceQuota(1, 16,
            new JobQuota(8, 4, 16, 16, 4, 8, 16, 65536, 65536, 65536),
            new DiagnosticQuota(1, 16384, 12, 32768, 4, 4, 64, 1024));
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, quota));
        using var reservation = budget.TryReserveRuntime(quota) ?? throw new InvalidOperationException("Runtime quota");
        var timeout = TimeSpan.FromSeconds(5);
        var runtime = RuntimeSafetyAuthority.Create(TimeProvider.System, new(timeout, timeout, timeout), reservation);
        Check(runtime.TryAllocateWorldId(out var id), "World allocation");
        var world = runtime.OpenWorld(id, quota with
        {
            OutstandingOperations = 8,
            Diagnostics = quota.Diagnostics with { EmergencyRecords = 9, EmergencyBytes = 28672 },
        }, new ReferencePlanetTests.Supervisor(), new ReferencePlanetTests.Root(id), new ReferencePlanetTests.NoJobs());
        var charge = new VolumeResources(VolumeStreamingCoordinator.RequiredCpuBytes(selection, MeshBytes),
            100, 20, 100, 1, 1, 1, selection.Requests.Length, 1);
        var baseline = charge.Retained + charge.Retained;
        baseline = baseline with { LeaseSlots = baseline.LeaseSlots + 16 };
        var terrain = new VolumeStreamingCoordinator(world, field.Descriptor,
            new(baseline + charge + charge + charge + charge, baseline, charge, charge, charge, charge, 16, 16, 1024));
        try
        {
            Check(terrain.ConfirmMask(terrain.View), "Initial mask");
            Check(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1, MeshBytes, charge, field,
                out var work) == VolumeAdmission.Accepted, "Generation admission");
            using var staged = work ?? throw new InvalidOperationException("Missing staged work");
            Check(staged.Execute(), "Window meshing");
            await BeginTickAsync(1);
            var commit = await ReferencePlanetTests.SealAsync(world, BarrierKind.CommitResults);
            var published = world.Publication.Finalization.TryFinalize(terrain.TryPreparePublication(staged.Generation, commit, [])
                ?? throw new InvalidOperationException("Missing collision publication"));
            Check(published.Status == BarrierStatus.Committed && published.Stamp is not null, "Collision commit");
            Check(world.Publication.Observer.TryPublish(new ObserverPublicationDraft(published.Stamp!.Value,
                world.State.Read().PendingFaultGeneration, new Observer(id))) == ObserverPublication.Published, "Observer");
            using (var frame = terrain.TryRegisterFrame(staged.Generation, terrain.View, 1)
                ?? throw new InvalidOperationException("Frame registration"))
                Check(terrain.AcknowledgeFrame(frame), "Frame acknowledgment");
            await BeginTickAsync(2);
            Check(terrain.BeginTick(world.Publication.Committed.Read().Stamp), "Movement did not open");
            if (identify is not null)
            {
                var current = world.Publication.Committed.Read();
                var root = current.Root as VolumeWorldRoot ?? throw new InvalidOperationException("Missing volume root");
                identify(new PublishedWindow(current.Stamp, root.World, root.Terrain, root.Player));
            }
            verify(terrain);
        }
        finally
        {
            terrain.Stop();
            runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            runtime.SettleStop();
        }

        async Task BeginTickAsync(ulong tick)
        {
            var begin = await ReferencePlanetTests.SealAsync(world, BarrierKind.BeginTick, tick);
            var empty = world.Publication.Preparation.TryPrepare(new BarrierPublicationDraft(begin,
                world.Publication.Committed.Read().Root, world.State.Read().PendingFaultGeneration, [])).Publication
                ?? throw new InvalidOperationException("BeginTick preparation");
            Check(world.Publication.Finalization.TryFinalize(empty).Status == BarrierStatus.Unchanged, "BeginTick");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed record Observer(WorldId World) : IWorldObserverState;
    internal sealed record PublishedWindow(BarrierStamp Stamp, WorldId World, VolumePublicationInfo Terrain, PlanetWalkState? Player);
}
