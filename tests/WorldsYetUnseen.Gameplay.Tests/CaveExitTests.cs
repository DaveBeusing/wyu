using System.Diagnostics;
using System.Numerics;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>WP17 portable cave round trips. The player walks from the start into the deep shaft and climbs back to the
/// surface through the same published terrain windows that the game loads. No renderer is involved.</summary>
internal static class CaveExitTests
{
    private static readonly Guid World = new("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11");
    private const int WalkedTicks = 12 * 60;
    private const int MaximumClimbTicks = 60 * 60;

    /// <summary>Holding W from the start drops the player far below the fixed rope. There must be a way back.</summary>
    internal static void DeepShaftLeadsBackToTheSurface()
    {
        RoundTrip(new CavePlanet(World, CavePlanet.Seed), 1, 0);
        foreach (var seed in new ulong[] { 42, 20261111, ulong.MaxValue })
            RoundTrip(new CavePlanet(World, seed, connected: true), 1, 0);
    }

    /// <summary>Places from random walks where the resting body reports contact in every direction.</summary>
    internal static void TightPlacesLeadBackToTheSurface()
    {
        ClimbOut(new CavePlanet(World, CavePlanet.Seed), new(4056.9973835580504, 27.14731414898807, 34.003086642985956));
        ClimbOut(new CavePlanet(World, 95028, connected: true), new(4123.624538456675, 39.04623633170557, 34.68923277876101));
        ClimbOut(new CavePlanet(World, 23757, connected: true), new(4128.905267629355, 40.84852821832331, 31.675347220199125));
    }

    /// <summary>Terrain in the loaded window can differ from the natural cave. The route must respect that.</summary>
    internal static void ChangedTerrainChangesTheRoute()
    {
        var planet = new CavePlanet(World, CavePlanet.Seed, connected: true);
        var foot = new PlanetVector(4094, 33, 34);
        // Fill the shaft above the player. The natural way straight up is closed, so the climb needs another cave mouth.
        var filled = new FilledShaft(planet.Field, 4108, 4112);
        PlanetVector[] natural = [], changed = [];
        InWindow(planet, planet.Field, foot, (lease, _) => natural = CaveExit.Find(planet.Field, lease, foot));
        InWindow(planet, filled, foot, (lease, _) => changed = CaveExit.Find(planet.Field, lease, foot));
        Check(Crosses(natural), "The natural route does not use the shaft.");
        Check(changed.Length > 0 && !Crosses(changed), "The route ignores filled terrain.");

        static bool InPlug(PlanetVector point) => point.X is > 4107 and < 4113 && Math.Abs(point.Y - 32) < 16 && Math.Abs(point.Z - 32) < 16;
        static bool Crosses(PlanetVector[] route)
        {
            for (var index = 1; index < route.Length; index++)
            for (var part = 0; part <= 64; part++)
                if (InPlug(Add(route[index - 1], Scale(Subtract(route[index], route[index - 1]), part / 64.0))))
                    return true;
            return false;
        }
    }

    /// <summary>The start and the surface around it are not underground, so the climb key does nothing there.</summary>
    internal static void SurfaceIsNotUnderground()
    {
        foreach (var seed in new ulong[] { 42, 20261111, 1, ulong.MaxValue })
        {
            var planet = new CavePlanet(World, seed, connected: true);
            var depth = CaveExit.Depth(planet.Field, Start(planet).Position);
            Check(depth < CaveExit.MinimumDepth, $"Seed {seed}: the start counts as {depth:F2} m underground.");
        }
    }

    /// <summary>A dug pit under the open sky stays bright. A roof over it, a deep cave and a narrow shaft do not.</summary>
    internal static void OpenPitsKeepTheDaylight()
    {
        var planet = new CavePlanet(World, CavePlanet.Seed);
        const double y = 80, z = 80;
        var pit = Openness(new Pit(planet.Field, y, z, 5, 6, false), 6);
        var narrow = Openness(new Pit(planet.Field, y, z, 1.6, 9, false), 9);
        var roofed = Openness(new Pit(planet.Field, y, z, 5, 6, true), 6);
        Check(pit > 0.99f, $"An open pit is dark ({pit:F2}).");
        Check(narrow is > 0.1f and < 0.7f, $"A narrow shaft has the light of a pit or of a cave ({narrow:F2}).");
        Check(roofed < 0.01f, $"A pit with a roof is bright ({roofed:F2}).");
        var cave = 1f;
        InWindow(planet, planet.Field, new(4094, 33, 34), (lease, _) => cave = Watch(lease, new(4095.6, 33, 34)));
        Check(cave < 0.01f, $"The cave far below is bright ({cave:F2}).");

        var sky = new CaveSky();
        Check(sky.LightDepth(1) == 1 && sky.LightDepth(12) == 12, "Without an open sky the depth itself must decide.");

        float Openness(IPlanetBrickSource field, double deep)
        {
            var ground = CavePlanet.Radius + planet.Field.SampleLandform(planet.Descriptor.SampleAt(new(CavePlanet.Radius, y, z)).Vertex)
                .Elevation / (double)PlanetDensityField.UnitsPerCell;
            var foot = Scale(Unit(new PlanetVector(CavePlanet.Radius, y, z)), ground - deep + 0.1);
            var result = 0f;
            InWindow(planet, field, foot, (lease, _) => result = Watch(lease, Add(foot, Scale(Unit(foot), 1.65))));
            return result;
        }

        float Watch(VolumeStreamingLease lease, PlanetVector eye)
        {
            var sky = new CaveSky();
            var depth = planet.Depth(eye);
            for (var tick = 0; tick < 120; tick++)
            {
                var before = sky.Openness;
                sky.Update(lease, eye, depth);
                Check(Math.Abs(sky.Openness - before) < 0.03f, "The light of a pit jumps.");
            }
            Check(sky.LightDepth(depth) <= depth, "The open sky made a place darker.");
            return sky.Openness;
        }
    }

    /// <summary>Players tell rock from ore by color, and see their own movement by the pattern on it.</summary>
    internal static void RockColorsShowMaterialAndShape()
    {
        ushort[] materials = [CavePlanet.ShallowRock, CavePlanet.MiddleRock, CavePlanet.DeepRock, CavePlanet.Ore, CavePlanet.Coal];
        foreach (var material in materials)
        {
            float low = float.MaxValue, high = 0, previous = 0, jump = 0;
            for (var step = 0; step <= 4000; step++)
            {
                var position = new PlanetVector(4100 + step * 0.013, -30 + step * 0.021, 35 - step * 0.017);
                var color = CavePlanet.Color(position, material);
                Check(color == CavePlanet.Color(position, material) && color >> 24 == 255, "Rock color is not repeatable or not opaque.");
                var red = color!.Value & 255;
                (low, high) = (Math.Min(low, red), Math.Max(high, red));
                jump = Math.Max(jump, step == 0 ? 0 : Math.Abs(red - previous));
                previous = red;
            }
            Check(material == CavePlanet.Coal || high > 1.3f * low, $"Material {material} looks flat ({low} to {high}).");
            Check(jump <= 3, $"Material {material} has a hard step of {jump}.");
        }
        for (var step = 0; step < 4000; step++)
        {
            var position = new PlanetVector(4060 + step * 0.02, 30 - step * 0.03, step * 0.05);
            // Red over blue tells the rocks apart in every light and shade.
            Check(Warmth(position, CavePlanet.Ore) > 3 && Warmth(position, CavePlanet.MiddleRock) < 1, "Ore looks like slate.");
            Check((CavePlanet.Color(position, CavePlanet.Coal)!.Value & 255) < 14, "Coal is not black.");
        }

        static float Warmth(PlanetVector position, ushort material)
        {
            var color = CavePlanet.Color(position, material)!.Value;
            return (color & 255) / (float)Math.Max(1, color >> 16 & 255);
        }
    }

    /// <summary>A player sees at once where a passage has its floor and its ceiling, whatever rock it leads through.</summary>
    internal static void CaveFloorsAndCeilingsDiffer()
    {
        ushort[] rocks = [CavePlanet.ShallowRock, CavePlanet.MiddleRock, CavePlanet.DeepRock];
        var nearest = float.MaxValue;
        var ground = Vector3.Zero;
        for (var step = 0; step < 2000; step++)
        {
            var position = new PlanetVector(4060 + step * 0.02, 30 - step * 0.03, step * 0.05);
            var up = Vector3.Normalize(new((float)position.X, (float)position.Y, (float)position.Z));
            var side = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitZ));
            foreach (var rock in rocks)
            {
                var (floor, wall, ceiling) = (Green(up, rock), Green(side, rock), Green(-up, rock));
                Check(floor > 1.15f * wall && wall > 1.5f * ceiling, $"Rock {rock} has the floor {floor}, the wall {wall} and the ceiling {ceiling}.");
                Check(CavePlanet.Color(position, side, rock) == CavePlanet.Color(position, rock), "A wall is not bare rock.");
            }
            foreach (var find in new[] { CavePlanet.Ore, CavePlanet.Coal })
            {
                Check(CavePlanet.Color(position, up, find) == CavePlanet.Color(position, find), $"Dust hides material {find} on a floor.");
                foreach (var rock in rocks)
                    nearest = Math.Min(nearest, Vector3.Distance(Seen(up, find), Seen(up, rock)));
            }

            // From the floor over the wall to the ceiling in steps of one degree.
            var previous = Green(up, CavePlanet.MiddleRock);
            for (var degree = 1; degree <= 180 && step % 20 == 0; degree++)
            {
                var (sine, cosine) = MathF.SinCos(degree * MathF.PI / 180);
                var next = Green(up * cosine + side * sine, CavePlanet.MiddleRock);
                Check(Math.Abs(next - previous) <= 4, $"The color jumps from {previous} to {next} at {degree} degrees.");
                previous = next;
            }

            ground += Linear(CavePlanet.Color(position, up, CavePlanet.ShallowRock)!.Value) / 2000;

            float Green(Vector3 normal, ushort material) => CavePlanet.Color(position, normal, material)!.Value >> 8 & 255;

            // The color as the eye tells it apart (CIELAB), in the light of the lamp straight ahead.
            Vector3 Seen(Vector3 normal, ushort material)
            {
                var color = Linear(CavePlanet.Color(position, normal, material)!.Value) * new Vector3(1.60f, 1.52f, 1.39f);
                var x = Curve(Vector3.Dot(color, new(0.4124f, 0.3576f, 0.1805f)) / 0.9505f);
                var y = Curve(Vector3.Dot(color, new(0.2126f, 0.7152f, 0.0722f)));
                var z = Curve(Vector3.Dot(color, new(0.0193f, 0.1192f, 0.9505f)) / 1.089f);
                return new(116 * y - 16, 500 * (x - y), 200 * (y - z));
            }
        }
        Check(nearest > 20, $"Ore or coal is only {nearest:F1} away from the rock of a floor.");
        // 1.5 is the light of the sun and the sky on level ground, which the globe has in its colors.
        var globe = Linear(CavePlanet.GlobeColor(CavePlanet.ShallowRock)) / 1.5f;
        Check(Vector3.Distance(globe, ground) < 0.05f * ground.Length(), $"The globe has the ground {globe}, the cave window {ground}.");

        static Vector3 Linear(uint color) => new Vector3(color & 255, color >> 8 & 255, color >> 16 & 255) / 255;
        static float Curve(float value) => value > 0.008856f ? MathF.Cbrt(value) : 7.787f * value + 16f / 116;
    }

    /// <summary>Ore runs out into the slate around it, but a player still tells each piece of it from slate.</summary>
    internal static void OreRunsIntoTheRockAroundIt()
    {
        var planet = new CavePlanet(Guid.NewGuid(), CavePlanet.Seed, coal: true);
        var again = new CavePlanet(Guid.NewGuid(), CavePlanet.Seed, coal: true);
        var (borders, hard, soft, pure, weakest) = (0, 0f, 0f, 0, float.MaxValue);
        var (coal, brightestCoal, reddestCoal, reddestSlate) = (0, 0f, 0f, 0f);
        for (var y = -40; y < 40; y++)
            for (var z = -40; z < 40; z++)
                for (var x = (long)CavePlanet.Radius - 40; x < (long)CavePlanet.Radius - 20; x += 4)
                {
                    var (here, next) = (planet.Descriptor.SampleAt(new(x, y, z)), planet.Descriptor.SampleAt(new(x, y + 1, z)));
                    if (planet.Field.SampleDensity(here.Vertex) >= 0 || planet.Field.SampleDensity(next.Vertex) >= 0)
                        continue;
                    var (rock, other) = (planet.Field.SampleMaterial(here.Vertex), planet.Field.SampleMaterial(next.Vertex));
                    var (place, beside) = (new PlanetVector(x, y, z), new PlanetVector(x, y + 1, z));
                    var color = planet.Surface(place, Vector3.UnitZ, rock)!.Value;
                    Check(color == planet.Surface(place, Vector3.UnitZ, rock) && color == again.Surface(place, Vector3.UnitZ, rock) && color >> 24 == 255,
                        "The color of a place changed.");
                    if (rock is CavePlanet.ShallowRock or CavePlanet.DeepRock)
                        Check(Between(color, CavePlanet.Color(place, Vector3.UnitZ, rock)!.Value, place), "Basalt took the color of ore.");
                    var warmth = (color & 255) / (float)Math.Max(1, color >> 16 & 255);
                    if (rock == CavePlanet.MiddleRock)
                        reddestSlate = Math.Max(reddestSlate, warmth);
                    if (rock == CavePlanet.Coal)
                    {
                        coal++;
                        reddestCoal = Math.Max(reddestCoal, warmth);
                        brightestCoal = Math.Max(brightestCoal, (color >> 8 & 255) / (float)(CavePlanet.Color(place, Vector3.UnitZ, CavePlanet.MiddleRock)!.Value >> 8 & 255));
                    }
                    if (rock == CavePlanet.Ore)
                    {
                        weakest = Math.Min(weakest, warmth);
                        pure += color == CavePlanet.Color(place, Vector3.UnitZ, rock) ? 1 : 0;
                    }
                    if ((rock, other) is not ((CavePlanet.Ore, CavePlanet.MiddleRock) or (CavePlanet.MiddleRock, CavePlanet.Ore)))
                        continue;
                    borders++;
                    hard += Step(CavePlanet.Color(place, Vector3.UnitZ, rock)!.Value, CavePlanet.Color(beside, Vector3.UnitZ, other)!.Value);
                    soft += Step(color, planet.Surface(beside, Vector3.UnitZ, other)!.Value);
                }
        Check(borders > 100 && soft < 0.65f * hard, $"{borders} borders of ore have steps of {soft / borders:F1} instead of {hard / borders:F1}.");
        // Pure slate has less red than blue, pure ore more than five times as much.
        Check(pure > 100 && weakest > 2, $"{pure} pieces of ore have their full color, and the weakest has {weakest:F2} times as much red as blue.");
        Check(reddestSlate < 1.6f, $"Slate has up to {reddestSlate:F2} times as much red as blue and looks like ore.");
        Check(coal > 100 && reddestCoal < 1.4f && brightestCoal < 0.45f,
            $"{coal} pieces of coal have up to {reddestCoal:F2} times as much red as blue and {brightestCoal:F2} times the brightness of slate.");

        // Basalt and the slate beside it mix, and nothing else.
        static bool Between(uint color, uint basalt, PlanetVector place)
        {
            var slate = CavePlanet.Color(place, Vector3.UnitZ, CavePlanet.MiddleRock)!.Value;
            var other = CavePlanet.Color(place, Vector3.UnitZ, basalt == CavePlanet.Color(place, Vector3.UnitZ, CavePlanet.DeepRock) ? CavePlanet.ShallowRock : CavePlanet.DeepRock)!.Value;
            return Enumerable.Range(0, 3).All(channel =>
            {
                int Value(uint from) => (int)(from >> 8 * channel & 255);
                return Value(color) >= Math.Min(Value(basalt), Math.Min(Value(slate), Value(other))) - 1 &&
                    Value(color) <= Math.Max(Value(basalt), Math.Max(Value(slate), Value(other))) + 1;
            });
        }

        static float Step(uint a, uint b) => Math.Abs((int)(a & 255) - (int)(b & 255)) + Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255));
    }

    /// <summary>Basalt and slate change over some metres instead of in the steps of the lattice.</summary>
    internal static void RocksRunIntoEachOther()
    {
        var planet = new CavePlanet(Guid.NewGuid(), CavePlanet.Seed, coal: true);
        var (borders, hard, soft) = (0, 0f, 0f);
        for (var y = -60; y < 60; y += 3)
            for (var z = -60; z < 60; z += 3)
                for (var x = (long)CavePlanet.Radius - 110; x < (long)CavePlanet.Radius - 4; x++)
                {
                    var (place, above) = (new PlanetVector(x, y, z), new PlanetVector(x + 1, y, z));
                    var (rock, other) = (planet.Field.SampleMaterial(new(x, y, z)), planet.Field.SampleMaterial(new(x + 1, y, z)));
                    if (rock == other || rock is CavePlanet.Ore or CavePlanet.Coal || other is CavePlanet.Ore or CavePlanet.Coal)
                        continue;
                    borders++;
                    hard += Step(CavePlanet.Color(place, Vector3.UnitZ, rock)!.Value, CavePlanet.Color(above, Vector3.UnitZ, other)!.Value);
                    soft += Step(planet.Surface(place, Vector3.UnitZ, rock)!.Value, planet.Surface(above, Vector3.UnitZ, other)!.Value);
                }
        Check(borders > 100 && soft < 0.65f * hard, $"{borders} borders of basalt have steps of {soft / borders:F1} instead of {hard / borders:F1}.");

        static float Step(uint a, uint b) => Enumerable.Range(0, 3).Sum(channel => Math.Abs((int)(a >> 8 * channel & 255) - (int)(b >> 8 * channel & 255)));
    }

    /// <summary>Rock and gravel come on top of the cave colors and leave them alone. Without ground textures the byte stays full.</summary>
    internal static void CaveGroundsShowRockAndDust()
    {
        var (plain, textured) = (new CavePlanet(World, CavePlanet.Seed, coal: true), new CavePlanet(World, CavePlanet.Seed, coal: true));
        textured.ShowGroundKinds((first, second, share) =>
        {
            Check((GroundKind)first == GroundKind.Rock && (GroundKind)second == GroundKind.Gravel, "A cave has other grounds than rock and gravel.");
            return (byte)(16 * share + .5f);
        });
        var (ore, dusty) = (0, 0);
        foreach (var rock in new[] { CavePlanet.ShallowRock, CavePlanet.MiddleRock, CavePlanet.DeepRock, CavePlanet.Ore, CavePlanet.Coal })
            for (var index = 0; index < 400; index++)
            {
                var place = new PlanetVector(CavePlanet.Radius - 10 - index % 60, index * 7 % 50 - 25, index * 13 % 50 - 25);
                Check(Top(place, Vector3.UnitY, rock) == 0 && Top(place, -Vector3.UnitX, rock) == 0, "A wall or a ceiling has gravel.");
                var floor = Top(place, Vector3.UnitX, rock);
                if (rock is CavePlanet.Ore or CavePlanet.Coal)
                    ore = Math.Max(ore, floor);
                else
                    dusty += floor >= 9 ? 1 : 0;
            }
        Check(ore <= 4, $"Dust covers {ore} sixteenths of ore or coal.");
        // Slate beside ore takes up to a third of its color and has less dust.
        Check(dusty == 1200, $"Only {dusty} of 1200 places on the floor are dusty.");

        // A world that opens again without the textures reads the byte as the strength of the fine structure.
        textured.ShowGroundKinds(null);
        var wall = new PlanetVector(CavePlanet.Radius - 20, 3, 4);
        Check(textured.Surface(wall, Vector3.UnitY, CavePlanet.DeepRock) == plain.Surface(wall, Vector3.UnitY, CavePlanet.DeepRock),
            "A wall without textures lost its fine structure.");

        int Top(PlanetVector place, Vector3 normal, ushort rock)
        {
            var (color, old) = (textured.Surface(place, normal, rock)!.Value, plain.Surface(place, normal, rock)!.Value);
            Check((color & 0xffffff) == (old & 0xffffff) && old >> 24 == 255, "The kinds of ground changed a cave color.");
            return (int)(color >> 24);
        }
    }

    private static void RoundTrip(CavePlanet planet, double forward, double right)
    {
        var state = Start(planet);
        for (var tick = 0; tick < WalkedTicks;)
            InWindow(planet, planet.Field, state.Position, (_, terrain) =>
            {
                var frame = PlanetLocalFrame.Create(state.Position);
                while (tick < WalkedTicks && !frame.TryRebase(state.Position, out PlanetLocalFrame _))
                {
                    var draft = CaveTerrain.TryPlanMovement(terrain, state, forward, right, out var status)
                        ?? throw new InvalidOperationException($"{Name(planet)}: the way down held at tick {tick} ({status}).");
                    state = draft.Result.State;
                    tick++;
                }
            });
        var depth = CaveExit.Depth(planet.Field, state.Position);
        Check(depth > 25, $"{Name(planet)}: the walk ended only {depth:F1} m deep and does not cover the shaft.");
        ClimbOut(planet, state.Position);
    }

    // Only the position is known here, as after Continue. Each step uses the climbing query of the game.
    private static void ClimbOut(CavePlanet planet, PlanetVector foot)
    {
        var name = Name(planet);
        var state = new PlanetWalkState(foot, CavePlanet.Heading, default);
        PlanetVector[] route = [];
        var elapsed = TimeSpan.Zero;
        InWindow(planet, planet.Field, foot, (lease, _) =>
        {
            var started = Stopwatch.GetTimestamp();
            route = CaveExit.Find(planet.Field, lease, foot);
            elapsed = Stopwatch.GetElapsedTime(started);
        });
        Check(route.Length > 0, $"{name}: no way to the surface from {foot}.");

        var ticks = 0;
        for (var waypoint = 0; waypoint < route.Length;)
            InWindow(planet, planet.Field, state.Position, (_, terrain) =>
            {
                var frame = PlanetLocalFrame.Create(state.Position);
                while (waypoint < route.Length && !frame.TryRebase(state.Position, out PlanetLocalFrame _))
                {
                    var remaining = Subtract(route[waypoint], state.Position);
                    var distance = Length(remaining);
                    if (distance <= 0.000001)
                    {
                        waypoint++;
                        continue;
                    }
                    Check(++ticks <= MaximumClimbTicks, $"{name}: the climb does not end.");
                    var draft = terrain.TryPlanCaveClimb(state, Scale(remaining, Math.Min(1, 0.12 / distance)), out var status, CaveTerrain.Queries);
                    if (draft?.Result.Status != PlanetWalkStatus.Moved)
                        throw new InvalidOperationException($"{name}: the climb is blocked at waypoint {waypoint} of {route.Length} ({status}).");
                    state = draft.Result.State;
                }
            });
        var grounded = false;
        InWindow(planet, planet.Field, state.Position, (_, terrain) =>
        {
            for (var tick = 0; tick < 120 && !grounded; tick++)
            {
                var draft = CaveTerrain.TryPlanMovement(terrain, state, 0, 0, out var status)
                    ?? throw new InvalidOperationException($"{name}: the landing held ({status}).");
                state = draft.Result.State;
                grounded = draft.Result.Grounded;
            }
        });
        var depth = CaveExit.Depth(planet.Field, state.Position);
        Check(grounded && Math.Abs(depth) < 1, $"{name}: the climb ended {depth:F2} m below the surface, grounded {grounded}.");
        Console.WriteLine(FormattableString.Invariant(
            $"{name}: back from {CaveExit.Depth(planet.Field, foot):F1} m in {ticks / 60.0:F1} s over {route.Length} points, search {elapsed.TotalMilliseconds:F1} ms"));
    }

    private static string Name(CavePlanet planet) => $"V{planet.Descriptor.GeneratorVersion} seed {planet.Descriptor.Seed}";

    private static PlanetWalkState Start(CavePlanet planet)
    {
        PlanetWalkState? start = null;
        foreach (var probe in CaveTerrain.Probes())
        {
            InWindow(planet, planet.Field, probe, (lease, _) => start = CaveTerrain.TryConfirm(lease, probe));
            if (start is not null)
                break;
        }
        return start ?? throw new InvalidOperationException($"{Name(planet)}: no confirmed start.");
    }

    // The game loads a new window whenever the player leaves the rebase distance.
    private static void InWindow(CavePlanet planet, IPlanetBrickSource source, PlanetVector position,
        Action<VolumeStreamingLease, VolumeStreamingCoordinator> run) =>
        ConnectedPlanetTests.PublishAsync(source, CaveTerrain.Select(planet.Descriptor, position, CavePlanet.Heading), terrain =>
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing cave collision");
            run(lease, terrain);
        }).GetAwaiter().GetResult();

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    /// <summary>The natural cave with solid rock between two heights of the shaft.</summary>
    /// <summary>A round pit from the ground down, with an optional roof of two cells.</summary>
    private sealed class Pit(PlanetGeologyField natural, double y, double z, double radius, double deep, bool roof) : IPlanetBrickSource
    {
        public PlanetDescriptor Descriptor => natural.Descriptor;
        public ushort SampleMaterial(LatticeCoordinate cell) => natural.SampleMaterial(cell);
        public long SampleDensity(LatticeCoordinate vertex)
        {
            var density = natural.SampleDensity(vertex);
            var away = Math.Sqrt((vertex.Y - y) * (vertex.Y - y) + (vertex.Z - z) * (vertex.Z - z));
            var height = Math.Sqrt((double)vertex.X * vertex.X + vertex.Y * vertex.Y + vertex.Z * vertex.Z) - CavePlanet.Radius -
                natural.SampleLandform(vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;
            if (away > radius + 1 || roof && height > -2.5)
                return density;
            var free = Math.Min(radius - away, height + deep);
            return Math.Max(density, (long)(free * PlanetDensityField.UnitsPerCell));
        }
    }

    private sealed class FilledShaft(PlanetGeologyField natural, long from, long to) : IPlanetBrickSource
    {
        public PlanetDescriptor Descriptor => natural.Descriptor;
        public long SampleDensity(LatticeCoordinate vertex) => vertex.X >= from && vertex.X <= to
            ? Math.Min(natural.SampleDensity(vertex), -4 * PlanetDensityField.UnitsPerCell) : natural.SampleDensity(vertex);
        public ushort SampleMaterial(LatticeCoordinate cell) => natural.SampleMaterial(cell);
    }
}
