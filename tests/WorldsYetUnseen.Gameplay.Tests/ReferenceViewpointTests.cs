using System.Numerics;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Portable checks of the two fixed viewpoints: what they overlook, where they start and take off,
/// and that a player can walk between them without being held on gentle ground. Every contact comes from published collision.</summary>
internal static class ReferenceViewpointTests
{
    private const double DrawnMeters = 400;
    private const double EyeMeters = 1.65;
    private static readonly PlanetVector East = new(1, 0, 0);
    private static readonly ReferencePlanet Planet = new(new Guid("c0c1d1a0-4a5a-4a3e-9d43-0a4a1f0f7d18"), ReferenceViewpoints.OpenValley.Seed);
    private static readonly (string Name, ReferenceViewpoint Place)[] Places =
        [("open valley", ReferenceViewpoints.OpenValley), ("ridge layers", ReferenceViewpoints.RidgeLayers)];

    internal static void RidgesStandBehindLowerGround()
    {
        foreach (var (name, place) in Places)
        {
            Check(place.Seed == Planet.Descriptor.Seed, "The viewpoints are in different worlds.");
            const int columns = 45;
            var (layered, lower) = (0, 0);
            var most = 0;
            for (var column = 0; column < columns; column++)
            {
                // 88 degrees, the width of a 16:9 window.
                var (ridges, drop) = Look(place, place.Yaw + (column - columns / 2) * 2 * Math.PI / 180);
                most = Math.Max(most, ridges);
                if (ridges >= 3) layered++;
                if (drop >= 7) lower++;
            }
            Console.WriteLine($"Viewpoint {name}: three or more ridges in {layered} and visible ground at least 7 m lower in {lower} of {columns} directions, up to {most} ridges.");
            Check(layered >= columns * 2 / 3, $"The {name} lost its ridges.");
            Check(lower >= columns / 2, $"The {name} no longer looks over lower ground.");

            var ground = Surface(new(place.X, ReferencePlanet.RadiusMeters, place.Z));
            var weather = new ReferenceWeather(Planet);
            var cloudiness = (float)ReferenceCloudWeather.EvaluateCloudiness(weather, ground, place.Tick, 0);
            var (sun, later) = (Sun(place.Tick), Sun(place.Tick + ReferenceGroundMist.QuarterDayTicks));
            Check(ReferenceGroundMist.TryEvaluate(sun, later, cloudiness, weather.EvaluateCloudBiome(ground), out var mist) &&
                sun is > .1f and < .3f && mist.Density <= .3f, $"The {name} lost its low sun or clear air: {sun}, {mist.Density}.");

            float Sun(ulong tick) => Vector3.Dot(ToVector3(Unit(ground)), ReferenceWeather.SunDirection(tick));
            static Vector3 ToVector3(PlanetVector value) => new((float)value.X, (float)value.Y, (float)value.Z);
        }
    }

    internal static void StartsAndTakeoffPadsArePublished()
    {
        foreach (var (name, place) in Places)
        {
            var spawn = Start(name, place);
            var center = LandingFootprint.CoverageCenter(Planet.Descriptor, spawn.Position);
            // The same window as a takeoff in the game.
            var selection = VolumeStreamingSelection.Select(Planet.Descriptor, center, East, width: 4,
                supportCells: LandingFootprint.SupportCells).WithFineMeshes();
            Publish(selection, terrain =>
            {
                using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing landing collision");
                var blocked = "";
                var pads = 0;
                foreach (var anchor in LandingFootprint.Anchors(spawn))
                {
                    var outer = Scale(Unit(anchor), Planet.Descriptor.RadiusMeters + LandingFootprint.OuterHeight + 1);
                    if (LandingFootprint.TryFindPad(lease, anchor, outer, out var pad, out blocked) &&
                        LandingFootprint.HasFineCoverage(Planet.Descriptor, selection, pad) &&
                        LandingFootprint.SweepCorridor(lease, anchor, pad, outer).Status == VolumeQueryStatus.Clear)
                        pads++;
                }
                Console.WriteLine(FormattableString.Invariant(
                    $"Viewpoint {name}: start {spawn.Position.X:F2},{spawn.Position.Y:F2},{spawn.Position.Z:F2}, {pads} of 4 pads beside it are free."));
                Check(pads > 0, $"The {name} has no takeoff pad ({blocked}).");
            });
        }
        Check(Planet.FindStart(ReferencePlanet.MaximumStartOffset + 1, 0) is null && Planet.FindStart(0, int.MinValue) is null,
            "A start outside the upright area was offered.");
    }

    internal static void WalkBetweenViewpoints()
    {
        var (from, to) = (Start(Places[0].Name, Places[0].Place), Start(Places[1].Name, Places[1].Place));
        var middle = Scale(Add(from.Position, to.Position), 0.5);
        Publish(VolumeStreamingSelection.Select(Planet.Descriptor, middle, East, width: 6).WithFineMeshes(), terrain =>
        {
            Walk(from, to.Position);
            Walk(to, from.Position);

            void Walk(PlanetWalkState state, PlanetVector target)
            {
                for (var tick = 0; tick < 60 * 90; tick++)
                {
                    var up = Unit(state.Position);
                    var offset = Subtract(target, state.Position);
                    var level = Subtract(offset, Scale(up, Dot(offset, up)));
                    if (Length(level) < 0.5)
                    {
                        Check(Math.Abs(Dot(offset, up)) < 1, "The walk ended above or below the viewpoint.");
                        Console.WriteLine($"Walked {Length(Subtract(from.Position, to.Position)):F0} m between the viewpoints in {tick} steps.");
                        return;
                    }
                    var draft = ReferenceWalking.TryPlanMovement(terrain, state with { Heading = Unit(level) }, 1, 0, out var status)
                        ?? throw new InvalidOperationException($"The walk held at step {tick} ({status}).");
                    Check(status == VolumeQueryStatus.Clear, $"The walk froze at step {tick} ({status}).");
                    state = draft.Result.State;
                }
                throw new InvalidOperationException($"The walk did not reach the other viewpoint: {state.Position} for {target}.");
            }
        });
    }

    /// <summary>Ten seconds in 16 directions over open ground. Gentle ground must not hold a player who keeps walking.</summary>
    internal static void OpenGroundDoesNotHoldThePlayer()
    {
        const int directions = 16;
        var (walks, held, released) = (0, 0, 0);
        foreach (var (x, z) in new[] { (16, 16), (150, 150), (-150, 90), (60, -200) })
        {
            var ground = Planet.FindStart(x, z) ?? throw new InvalidOperationException("Missing ground");
            Publish(VolumeStreamingSelection.Select(Planet.Descriptor, ground, East, width: 4).WithFineMeshes(), terrain =>
            {
                for (var direction = 0; direction < directions; direction++, walks++)
                {
                    var (right, forward) = Math.SinCos(direction * Math.Tau / directions);
                    var state = new PlanetWalkState(ground with { Y = ground.Y + 0.3 }, East, default);
                    var still = 0;
                    for (var tick = 0; tick < 600 && still < 30; tick++)
                    {
                        // The player can walk out of the published window. That is not a hold.
                        if (ReferenceWalking.TryPlanMovement(terrain, state, forward, right, out var status) is not { } draft)
                        {
                            Check(status == VolumeQueryStatus.CoverageUnavailable, $"A step got no answer ({status}).");
                            break;
                        }
                        if (draft.Result.Status == PlanetWalkStatus.Moved && terrain.TryPlanMovement(state, forward, right, out _)
                            is { Result.Status: PlanetWalkStatus.Held })
                            released++;
                        still = Length(Subtract(draft.Result.State.Position, state.Position)) < 0.001 ? still + 1 : 0;
                        state = draft.Result.State;
                    }
                    if (still >= 30) held++;
                }
            });
        }
        Console.WriteLine($"{walks} walks over open ground, {held} held, {released} steps released by the exact step.");
        Check(held == 0 && released > 0, $"{held} of {walks} walks were held on open ground, {released} steps were released.");
    }

    /// <summary>The release must not become a climb. On a planet of steep ridges the exact step may free a stopped player onto walkable
    /// ground. A player who hangs on a steep edge without ground below may also come loose, but never upwards.</summary>
    internal static void SteepGroundStillStopsThePlayer()
    {
        const int units = PlanetDensityField.UnitsPerCell;
        var recipe = new PlanetLandformRecipe(1024, 0, 0, new(48, 45 * units), new(96, 0), new(24, 0), 48, 1, 2);
        var field = new PlanetDensityField(new(new Guid("5a1b0a3e-1f0b-4c11-8f0f-2f8f3f0f6a10"), ReferencePlanet.PlanetId, 7,
            PlanetDensityField.GeneratorVersion, PlanetDensityField.TerrainSchemaVersion, 1, recipe.ParameterSha256,
            ReferencePlanet.RadiusMeters), recipe);
        var top = new PlanetVector(0, ReferencePlanet.RadiusMeters + 20, 0);
        var (released, loose, climbed, stops) = (0, 0, 0, 0);
        ConnectedPlanetTests.PublishAsync(field, VolumeStreamingSelection.Select(field.Descriptor, top, East, width: 4).WithFineMeshes(), terrain =>
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing steep collision");
            for (var direction = 0; direction < 16; direction++)
            {
                var (sine, cosine) = Math.SinCos(direction * Math.Tau / 16);
                var hits = new VolumeRayHit[8];
                var above = new PlanetVector(12 * cosine, ReferencePlanet.RadiusMeters + 60, 12 * sine);
                var ray = lease.Raycast(above, above with { Y = above.Y - 80 }, hits);
                Check(ray.Status == VolumeQueryStatus.Contact, "Missing steep ground");
                var state = new PlanetWalkState(hits[0].Position with { Y = hits[0].Position.Y + 1 }, East, default);
                for (var tick = 0; tick < 600; tick++)
                {
                    if (ReferenceWalking.TryPlanMovement(terrain, state, cosine, sine, out _) is not { } draft)
                        break;
                    if (draft.Result.Status == PlanetWalkStatus.Held)
                        stops++;
                    else if (terrain.TryPlanMovement(state, cosine, sine, out _) is { } ordinary &&
                        Length(Subtract(ordinary.Result.State.Position, state.Position)) < 0.0001)
                    {
                        released++;
                        if (!draft.Result.Grounded)
                        {
                            loose++;
                            if (ordinary.Result.Grounded || Length(draft.Result.State.Position) > Length(state.Position) + 0.00001)
                                climbed++;
                        }
                    }
                    state = draft.Result.State;
                }
            }
        }).GetAwaiter().GetResult();
        Console.WriteLine($"Steep ground: {stops} stopped steps, {released} released by the exact step, {loose} of them off walkable ground.");
        Check(stops > 0 && climbed == 0, $"{climbed} released steps led up steep ground, {stops} steps were stopped.");
    }

    /// <summary>Captured places on the natural ground of the default cave world. The plain step stopped the player there in the air
    /// beside a steep edge for good, or on walkable ground for one step with a remainder far below a micrometre. In a dug pit the
    /// second case lasts as well. The first step must already move the player.</summary>
    internal static void SteepEdgesDoNotFreezeThePlayer()
    {
        var planet = new CavePlanet(Planet.Descriptor.WorldId, 42, connected: false);
        foreach (var (name, state, forward, right) in new (string, PlanetWalkState, double, double)[]
        {
            ("steep edge", new(new(4077.691271352348, -43.79078364133358, 27.266392137008722),
                new(-0.010736857279183455, -0.9999423283739994, -0.00024458485454707476), default), 0.6558609974897412, 0.7548816807763729),
            ("walkable ground", new(new(4107.983511906478, -30.64522269403643, 29.959087655214198),
                new(-0.007458092881845125, -0.999972163424517, -0.00022187081166721436),
                new(0.15978679507883348, -0.0011919964879519931, 0.0011653081337930898)), 0.5860912236447687, -0.8102450725345868),
        })
            ConnectedPlanetTests.PublishAsync(planet.Field, CaveTerrain.Select(planet.Descriptor, state.Position, state.Heading), terrain =>
            {
                Check(terrain.TryPlanMovement(state, forward, right, VolumeWalkingPolicy.None, out _, CaveTerrain.Queries) is { } plain &&
                    Length(Subtract(plain.Result.State.Position, state.Position)) < 0.0001, $"The plain step no longer stops at the {name}.");
                var player = state;
                var first = 0d;
                for (var tick = 0; tick < 30; tick++)
                {
                    player = CaveTerrain.TryPlanMovement(terrain, player, forward, right, out var status)?.Result.State
                        ?? throw new InvalidOperationException($"A step at the {name} got no answer ({status}).");
                    if (tick == 0) first = Length(Subtract(player.Position, state.Position));
                }
                var way = Length(Subtract(player.Position, state.Position));
                Console.WriteLine(FormattableString.Invariant($"The player left the {name} by {way:F2} m in 30 steps, {first:F3} m in the first."));
                Check(first > 0.03 && way > 0.3, $"The {name} froze the player.");
            }).GetAwaiter().GetResult();
    }

    /// <summary>The same for the default world with caves, from its start beside the cave mouth.</summary>
    internal static void CaveSurfaceDoesNotHoldThePlayer()
    {
        const int directions = 16;
        var (held, released, loose, climbed, refused) = (0, 0, 0, 0, 0);
        foreach (var seed in new ulong[] { 7, 18, 42 })
        {
            var planet = new CavePlanet(Planet.Descriptor.WorldId, seed, connected: true);
            var confirmed = false;
            foreach (var probe in CaveTerrain.Probes())
            {
                if (confirmed) break;
                ConnectedPlanetTests.PublishAsync(planet.Field, CaveTerrain.Select(planet.Descriptor, probe, CavePlanet.Heading), terrain =>
                {
                    PlanetWalkState? start;
                    using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing cave collision"))
                        start = CaveTerrain.TryConfirm(lease, probe);
                    if (start is not { } spawn) return;
                    confirmed = true;
                    for (var direction = 0; direction < directions; direction++)
                        Walk(terrain, spawn, direction * Math.Tau / directions);
                }).GetAwaiter().GetResult();
            }
            Check(confirmed, $"Cave seed {seed} has no start.");
        }
        Console.WriteLine($"Cave worlds: {held} of {3 * directions} walks ended at a slope or wall, {released} steps released by the exact step, {loose} of them off walkable ground, {refused} refused in the air.");
        Check(released > 0 && climbed == 0 && refused <= 1, $"{refused} walks were refused, {released} steps were released, {climbed} of them led up without ground.");

        void Walk(VolumeStreamingCoordinator terrain, PlanetWalkState state, double angle)
        {
            var (right, forward) = Math.SinCos(angle);
            var exactBefore = false;
            for (var tick = 0; tick < 360; tick++)
            {
                if (CaveTerrain.TryPlanMovement(terrain, state, forward, right, out var status) is not { } draft)
                {
                    // The engine can refuse a step in the air with this status after an ordinary step. The exact step must not add cases.
                    if (status == VolumeQueryStatus.InitialOverlap && !exactBefore)
                        refused++;
                    else
                        Check(status == VolumeQueryStatus.CoverageUnavailable, $"A cave step got no answer ({status}).");
                    return;
                }
                if (draft.Result.Status == PlanetWalkStatus.Held)
                {
                    // Only ground that also stops the exact step may hold the player.
                    var exact = terrain.TryPlanMovement(state, forward, right, VolumeWalkingPolicy.ExactSlide, out _, CaveTerrain.Queries);
                    Check(exact is not { Result: { Grounded: true, Status: PlanetWalkStatus.Moved } }, "Walkable ground held a player in a cave world.");
                    if (draft.Result.State == state)
                    {
                        held++;
                        return;
                    }
                }
                var ordinary = terrain.TryPlanMovement(state, forward, right, VolumeWalkingPolicy.None, out var ordinaryStatus, CaveTerrain.Queries);
                exactBefore = draft.Result.Status == PlanetWalkStatus.Moved && ordinary is { Result.Status: PlanetWalkStatus.Held } &&
                    ordinaryStatus == VolumeQueryStatus.Clear;
                if (exactBefore)
                {
                    released++;
                    if (!draft.Result.Grounded)
                    {
                        // A player who hangs on a steep edge may come loose, but not from walkable ground and never upwards.
                        loose++;
                        if (ordinary!.Result.Grounded || Length(draft.Result.State.Position) > Length(state.Position) + 0.00001)
                            climbed++;
                    }
                }
                state = draft.Result.State;
            }
        }
    }

    private static PlanetWalkState Start(string name, ReferenceViewpoint place)
    {
        var candidate = Planet.FindStart(place.X, place.Z) ?? throw new InvalidOperationException($"The {name} has no ground.");
        PlanetWalkState? start = null;
        Publish(VolumeStreamingSelection.Select(Planet.Descriptor, candidate, East, width: 4).WithFineMeshes(), terrain =>
        {
            Check(!Planet.TryConfirmSpawn(terrain, candidate with { Y = candidate.Y + 1 }, out _), "A start above the ground was accepted.");
            Check(Planet.TryConfirmSpawn(terrain, candidate, out var spawn), $"The {name} is not a safe start.");
            start = new(spawn.Foot, East, default);
        });
        return start!.Value;
    }

    // A ridge is a crest that hides at least 12 m of ground behind it. Farther ground must show again to count as the next.
    private static (int Ridges, double Drop) Look(ReferenceViewpoint place, double yaw)
    {
        const double step = 4;
        var foot = Surface(new(place.X, Math.Sqrt(Square(ReferencePlanet.RadiusMeters) - Square(place.X) - Square(place.Z)), place.Z));
        var up = Unit(foot);
        var east = Unit(Subtract(East, Scale(up, Dot(East, up))));
        var side = new PlanetVector(east.Y * up.Z - east.Z * up.Y, east.Z * up.X - east.X * up.Z, east.X * up.Y - east.Y * up.X);
        var direction = Add(Scale(east, Math.Cos(yaw)), Scale(side, Math.Sin(yaw)));
        var eye = Add(foot, Scale(up, EyeMeters));
        var highest = double.NegativeInfinity;
        var (ridges, drop, hidden, shown) = (0, 0d, 0d, false);
        for (var distance = step; distance <= DrawnMeters; distance += step)
        {
            var ground = Surface(Add(foot, Scale(direction, distance)));
            var offset = Subtract(ground, eye);
            var angle = Dot(offset, up) / Dot(offset, direction);
            if (angle > highest)
            {
                (highest, hidden, shown) = (angle, 0, true);
                drop = Math.Max(drop, Length(foot) - Length(ground));
                continue;
            }
            hidden += step;
            if (!shown || hidden < 12)
                continue;
            shown = false;
            if (distance - hidden >= 30)
                ridges++;
        }
        return (ridges, drop);

        static double Square(double value) => value * value;
    }

    private static PlanetVector Surface(PlanetVector near)
    {
        var up = Unit(near);
        var radius = Planet.Descriptor.RadiusMeters;
        var elevation = 0d;
        for (var pass = 0; pass < 4; pass++)
            elevation = Planet.Field.SampleLandform(Planet.Descriptor.SampleAt(Scale(up, radius + elevation)).Vertex).Elevation /
                (double)PlanetDensityField.UnitsPerCell;
        return Scale(up, radius + elevation);
    }

    private static void Publish(VolumeStreamingSelection selection, Action<VolumeStreamingCoordinator> verify) =>
        ConnectedPlanetTests.PublishAsync(Planet.Field, selection, verify).GetAwaiter().GetResult();

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
