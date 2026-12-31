using System.Diagnostics;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

/// <summary>What Far Horizon never needed: mountains higher than its whole take-off, water beside the pad and bare shores.</summary>
internal static partial class GameHost
{
    internal static void VerifySummitSea()
    {
        var world = new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678");
        foreach (var seed in new[] { 42UL, 20261110UL })
        {
            var planet = new ReferencePlanet(world, seed, ReferenceWorld.SummitSea);
            var start = planet.PredictSpawn() ?? throw new InvalidOperationException("Summit Sea has no start.");
            Fly(planet, start);
            LookUp(planet, start);
            WatchTheIce(planet, start);
            WatchTheSea(planet, start);
            Console.WriteLine(RunEditProofWorld(world => Task.FromResult(VolumeExploration.VerifyEditClearance(world, planet))));
            using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            LookAtTheLakes(planet, start, budget.Token);
            var (summit, shallow) = FindExtremes(planet);
            LookAtTheRock(planet, start, summit, budget.Token);
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            foreach (var place in new[] { start, summit })
                RunEditProofWorld(proof => VolumeExploration.ProveSummitSeaPad(proof, planet, place, dry: true, cancel.Token));
            RunEditProofWorld(proof => VolumeExploration.ProveSummitSeaPad(proof, planet, shallow, dry: false, cancel.Token));
            Console.WriteLine(RunEditProofWorld(proof => VolumeExploration.ProveDistantProps(proof, planet, slanted: false, cancel.Token)));
            Console.WriteLine(ReferenceProps.VerifyForests(planet, cancel.Token));
        }
    }

    // The whole planned flight, without terrain. The orbit must clear every mountain below it.
    private static void Fly(ReferencePlanet planet, PlanetVector pad)
    {
        var flight = new ProceduralFlight(planet.Descriptor.RadiusMeters, pad, planet.StartHeading(pad));
        var clearance = double.MaxValue;
        while (flight.Phase != ProceduralFlightPhase.Landed)
        {
            var next = flight.Propose();
            if (flight.Phase == ProceduralFlightPhase.FinalApproach && Length(next.Position) <= Length(pad))
                next = next with { Position = pad, Grounded = true };
            var orbiting = flight.Phase == ProceduralFlightPhase.Orbit;
            flight.Accept(next);
            if (orbiting && flight.Tick % 12 == 0)
                clearance = Math.Min(clearance, Length(next.Position) - planet.Descriptor.RadiusMeters - planet.FlightFloor(next.Position));
        }
        if (!flight.CompletedOrbit || flight.Tick > 30_000 || clearance < 100)
            throw new InvalidOperationException($"The flight of seed {planet.Descriptor.Seed} passes {clearance:0} m above the ground in {flight.Tick} steps.");
        Console.WriteLine(FormattableString.Invariant(
            $"PASS: Summit Sea flight seed {planet.Descriptor.Seed}: {flight.Tick / 60} s, at least {clearance:0} m above the ground."));
    }

    // The hills are drawn with a coarse mesh. The shore of every drawn lake must still stand above its water.
    private static void LookAtTheLakes(ReferencePlanet planet, PlanetVector start, CancellationToken token)
    {
        var radius = planet.Descriptor.RadiusMeters;
        var around = new PlanetLake[12];
        var lowest = double.MaxValue;
        var (drawn, left) = (0, 0);
        foreach (var lake in around.AsSpan(0, planet.FindLakes(start, 12_000, around)))
        foreach (var (range, away) in new[] { (400d, 0d), (400d, 280d), (800d, 660d), (800d, 780d) })
        {
            var axis = new PlanetVector(lake.X, lake.Y, lake.Z);
            var side = Unit(new(axis.Y, -axis.X, 0));
            var foot = Scale(Unit(Add(Scale(axis, radius), Scale(side, away))), radius);
            foot = Scale(Unit(foot), radius + planet.GroundHeight(foot));
            var hills = PlanetDistantTerrain.Build(planet.Field, VolumeStreamingSelection.Select(planet.Descriptor, foot, Unit(side)), range, token);
            var found = new PlanetLake[RenderLakes.Maximum];
            var visible = found.AsSpan(0, VolumeExploration.FindDrawnLakes(planet, hills, found));
            // The last distance lies at the edge of the hills.
            if (visible.Contains(lake) != (away < 700))
                throw new InvalidOperationException($"A lake {away} m away {(away < 700 ? "is missing" : "hangs over the globe")} on hills of {range} m.");
            left += away < 700 ? 0 : 1;
            var half = hills.Width * PlanetDescriptor.BrickEdge / 2d;
            var corner = hills.Minimum.Vertex(0, 0, 0);
            bool InWindow(PlanetVector place) => Math.Abs(place.X - corner.X - half) < half + 2 &&
                Math.Abs(place.Y - corner.Y - half) < half + 2 && Math.Abs(place.Z - corner.Z - half) < half + 2;
            foreach (var other in visible)
            {
                drawn++;
                var up = new PlanetVector(other.X, other.Y, other.Z);
                var east = Unit(new(up.Y, -up.X, 0));
                var north = new PlanetVector(up.Y * east.Z - up.Z * east.Y, up.Z * east.X - up.X * east.Z, up.X * east.Y - up.Y * east.X);
                for (var turn = 0; turn < 24; turn++)
                {
                    var (sine, cosine) = Math.SinCos(turn * Math.Tau / 24);
                    var ray = Unit(Add(Scale(up, radius), Add(Scale(east, cosine * other.RadiusCells), Scale(north, sine * other.RadiusCells))));
                    var water = Scale(ray, radius + other.LevelCells);
                    // The terrain window has the exact ground, which another check covers.
                    if (InWindow(water) || InWindow(Scale(ray, radius + planet.GroundHeight(water))))
                        continue;
                    lowest = Math.Min(lowest, MeshHeight(hills.Mesh, ray) - radius - other.LevelCells);
                }
            }
        }
        if (!(lowest > .5))
            throw new InvalidOperationException($"The water of a lake ends {-lowest:0.0} m above the drawn hills.");
        Console.WriteLine(FormattableString.Invariant(
            $"PASS: lakes of seed {planet.Descriptor.Seed}: {drawn} drawn, their shores at least {lowest:0.0} m above the water on the drawn hills, {left} at the edge left out."));

        // Distance from the planet center to the mesh along a direction, or not a number where the mesh has a hole.
        static double MeshHeight(PlanetVolumeMesh mesh, PlanetVector ray)
        {
            PlanetVector At(in VolumeVertex vertex) =>
                new(mesh.Origin.X + (double)vertex.Position.X, mesh.Origin.Y + (double)vertex.Position.Y, mesh.Origin.Z + (double)vertex.Position.Z);
            static double Volume(PlanetVector a, PlanetVector b, PlanetVector c) =>
                a.X * (b.Y * c.Z - b.Z * c.Y) + a.Y * (b.Z * c.X - b.X * c.Z) + a.Z * (b.X * c.Y - b.Y * c.X);
            foreach (ref readonly var triangle in mesh.Triangles)
            {
                PlanetVector a = At(triangle.A), b = At(triangle.B), c = At(triangle.C);
                double u = Volume(ray, b, c), v = Volume(a, ray, c), w = Volume(a, b, ray), all = Volume(a, b, c);
                if (u * all >= -1e-9 && v * all >= -1e-9 && w * all >= -1e-9 && u + v + w != 0)
                    return all / (u + v + w);
            }
            return double.NaN;
        }
    }

    // The same rule colors the ground, the hills around it and those hills seen in flight.
    private static void LookAtTheRock(ReferencePlanet planet, PlanetVector start, PlanetVector summit, CancellationToken token)
    {
        var biomes = new ReferenceBiomes(planet);
        var (plain, mountain) = (Rock(start), Rock(summit));
        if (plain > .25 || mountain is < .1 or > .6 || mountain < plain)
            throw new InvalidOperationException($"Rock covers {plain:P1} of the ground at the start and {mountain:P1} at the summit.");
        LookFromSpace();
        var watch = Stopwatch.StartNew();
        const int count = 200_000;
        var up = Unit(summit);
        for (var index = 0; index < count; index++)
            _ = biomes.Color(new(summit.X + index % 400, summit.Y + index / 400, summit.Z), new((float)up.X, (float)up.Y, (float)up.Z + index % 7 * .1f), 1);
        Console.WriteLine(FormattableString.Invariant(
            $"PASS: rock of seed {planet.Descriptor.Seed} on {plain:P1} of the ground at the start and {mountain:P1} at the summit, {watch.Elapsed.TotalNanoseconds / count:0} ns for each new vertex."));

        // Around the summit, the globe has the mean color of the slopes that it is too coarse to show.
        void LookFromSpace()
        {
            const double half = 400;
            var radius = planet.Descriptor.RadiusMeters;
            var width = ProceduralGlobe.CellWidth(planet.Descriptor);
            var axis = Unit(summit);
            var east = Unit(new(axis.Y, -axis.X, 0));
            var north = new PlanetVector(axis.Y * east.Z - axis.Z * east.Y, axis.Z * east.X - axis.X * east.Z, axis.X * east.Y - axis.Y * east.X);
            var hills = PlanetDistantTerrain.Build(planet.Field, VolumeStreamingSelection.Select(planet.Descriptor, summit, east), 800, token);
            var origin = hills.Mesh.Origin;
            var (near, globe, plain) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);
            var all = 0f;
            foreach (ref readonly var triangle in hills.Mesh.Triangles)
            {
                var vertex = triangle.A;
                var place = new PlanetVector(origin.X + (double)vertex.Position.X, origin.Y + (double)vertex.Position.Y, origin.Z + (double)vertex.Position.Z);
                if (Math.Abs(Dot(place, east)) > half || Math.Abs(Dot(place, north)) > half)
                    continue;
                // The area as seen from above.
                var area = MathF.Abs(Vector3.Dot(Vector3.Cross(triangle.B.Position - vertex.Position, triangle.C.Position - vertex.Position), ProceduralGlobe.Float(axis)));
                near += area * Channels(biomes.Color(place, vertex.Normal, vertex.Material));
                all += area;
            }
            const int edge = 8;
            for (var index = 0; index < edge * edge; index++)
            {
                var direction = Unit(Add(Scale(axis, radius), Add(Scale(east, ((index % edge + .5) / edge * 2 - 1) * half),
                    Scale(north, ((index / edge + .5) / edge * 2 - 1) * half))));
                var sample = ProceduralGlobe.Sample(planet.Descriptor, planet.SampleDistantLandform, planet.Field.SampleMaterial, direction, biomes, width);
                globe += Channels(sample.Color) / (edge * edge);
                plain += Channels(biomes.Color(sample.Position, sample.Material)) / (edge * edge);
            }
            near /= all;
            var (with, without) = (Vector3.Distance(near, globe), Vector3.Distance(near, plain));
            if (!(with < 12 && with < without))
                throw new InvalidOperationException($"The globe differs from the ground around the summit by {with:0.0} of 255 steps, {without:0.0} without its slopes.");
            Console.WriteLine(FormattableString.Invariant(
                $"PASS: globe of seed {planet.Descriptor.Seed} differs from the ground around the summit by {with:0.0} of 255 steps, {without:0.0} without its slopes."));

            static Vector3 Channels(uint color) => new(color & 255, color >> 8 & 255, color >> 16 & 255);
        }

        // Part of the area within 800 m that is more rock than anything else.
        double Rock(PlanetVector foot)
        {
            var hills = PlanetDistantTerrain.Build(planet.Field,
                VolumeStreamingSelection.Select(planet.Descriptor, foot, Unit(new(foot.Y, -foot.X, 0))), 800, token);
            var origin = hills.Mesh.Origin;
            double rock = 0, all = 0;
            foreach (ref readonly var triangle in hills.Mesh.Triangles)
            {
                var vertex = triangle.A;
                var place = new PlanetVector(origin.X + (double)vertex.Position.X, origin.Y + (double)vertex.Position.Y, origin.Z + (double)vertex.Position.Z);
                var level = Dot(Unit(place), new(vertex.Normal.X, vertex.Normal.Y, vertex.Normal.Z));
                var area = (double)Vector3.Cross(triangle.B.Position - vertex.Position, triangle.C.Position - vertex.Position).Length();
                all += area;
                rock += level < .83 ? area : 0;
                var color = biomes.Color(place, vertex.Normal, vertex.Material);
                var flat = biomes.Color(place, vertex.Material);
                if (level > .901 && color != flat || level < .6 && (color & 0xff) - (long)(color >> 16 & 0xff) is < 0 or > 24)
                    throw new InvalidOperationException($"Ground with a level of {level:0.00} has the color {color:x8}.");
            }
            return rock / all;
        }
    }

    // Clouds, mist and the scattering of the air have limits that were chosen on the smaller planet.
    private static void LookUp(ReferencePlanet planet, PlanetVector start)
    {
        var options = VolumeAuroraOptions.Parse(["--preview-clouds", "--preview-ground-fog", "--preview-cloud-layers"]);
        var weather = new ReferenceWeather(planet);
        var up = Unit(start);
        var look = planet.StartHeading(start);
        foreach (var height in new[] { 1.65, 60, 310 })
            for (var tick = 0UL; tick < 36_000; tick += 3_000)
            {
                var eye = Add(start, Scale(up, height));
                var sky = ReferenceSky.Create(eye, ProceduralGlobe.Float(look), ProceduralGlobe.Float(up), 1, planet.Descriptor.Seed, tick, 0, 0,
                    radius: planet.Descriptor.RadiusMeters) with { Celestial = null };
                sky = VolumeAuroraProfile.Apply(VolumeAuroraProfile.SelectBackground(sky, tick, 0), planet.Descriptor.Seed, tick, 0, options);
                sky = VolumeExploration.PrepareFlightCaptureSky(sky, eye, planet.Descriptor.Seed, (tick, 0), (tick, 0), weather, options, null);
                if (!VolumeCloudProfile.ValidSky(sky) || sky.CloudLayers is null || height < 2 && sky.GroundFog is null)
                    throw new InvalidOperationException($"The sky of seed {planet.Descriptor.Seed} at {height} m and step {tick} lacks clouds or mist.");
            }
    }

    // The sea follows the day and the height without a jump, and it stands still with the clock.
    private static void WatchTheSea(ReferencePlanet planet, PlanetVector start)
    {
        // On the meridian where the clock starts at noon. A start lies up to 45 degrees beside it.
        var up = Unit(new(start.X, Math.Sqrt(start.Y * start.Y + start.Z * start.Z), 0));

        RenderWater At(double height, ulong tick, double fraction = 0, float clouds = .2f)
        {
            var eye = Scale(up, planet.Descriptor.RadiusMeters + height);
            var sky = ReferenceSky.Create(eye, Vector3.UnitZ, ProceduralGlobe.Float(up), 1, planet.Descriptor.Seed,
                tick, fraction, 0, radius: planet.Descriptor.RadiusMeters);
            return ReferenceWater.Create(planet, eye, sky, clouds, tick, fraction);
        }

        static float Light(Vector3 color) => (color.X + color.Y + color.Z) / 3;
        var (noon, dusk, night) = (At(2, 9_000), At(2, 18_000), At(2, 27_000));
        Check(Light(noon.Deep) > 2 * Light(dusk.Deep) && Light(dusk.Deep) > 10 * Light(night.Deep), "The sea does not follow the daylight.");
        Check(noon.Zenith.Z > 1.3f * noon.Zenith.X && dusk.Horizon.X > 1.3f * dusk.Horizon.Z, "The sea reflects no blue noon or no red evening.");
        var overcast = At(2, 9_000, clouds: 1);
        Check(overcast.Zenith.Z / overcast.Zenith.X < .8f * noon.Zenith.Z / noon.Zenith.X && overcast.Wind > noon.Wind, "Clouds change neither sky nor wind.");
        Check(At(2, 9_000) == noon && At(2, 9_000, .5).Seconds > noon.Seconds, "The sea moves while the clock stands or stands while it runs.");

        // The switch to the globe happens at one height, and the climb takes 24 seconds.
        var (previous, jump) = (noon, 0f);
        for (var height = 2.5; height <= 320; height += .5)
        {
            var next = At(height, 9_000);
            jump = MathF.Max(jump, MathF.Max(Largest(next.Deep - previous.Deep), MathF.Max(Largest(next.Zenith - previous.Zenith),
                MathF.Max(Largest(next.Horizon - previous.Horizon), Largest(next.Extinction - previous.Extinction)))));
            previous = next;
        }
        for (var tick = 0UL; tick < 36_000; tick += 10)
            jump = MathF.Max(jump, Largest(At(2, tick + 10).Horizon - At(2, tick).Horizon));
        Check(jump < .02f, $"The sea changes by {jump} within one frame.");
        var started = Stopwatch.GetTimestamp();
        for (var tick = 0UL; tick < 2_000; tick++)
            _ = At(2, tick);
        Console.WriteLine(FormattableString.Invariant(
            $"PASS: Summit Sea water seed {planet.Descriptor.Seed}: largest step {jump:0.0000}, {Stopwatch.GetElapsedTime(started).TotalMicroseconds / 2_000:0.0} us for each frame."));

        static float Largest(Vector3 change) => MathF.Max(MathF.Abs(change.X), MathF.Max(MathF.Abs(change.Y), MathF.Abs(change.Z)));
    }

    // Ice lies only on water that freezes, at both poles, and never where the player starts.
    private static void WatchTheIce(ReferencePlanet planet, PlanetVector start)
    {
        var climate = planet.Climate!;
        var started = Stopwatch.GetTimestamp();
        var ice = ReferenceWater.Ice(climate);
        var spent = Stopwatch.GetElapsedTime(started);
        Check(ReferenceWater.Ice(climate) == ice, "The ice is computed again.");
        double lowest = 1, highest = 0, warmest = double.MinValue;
        for (var longitude = 0; longitude < RenderIce.Longitudes; longitude++)
        foreach (var side in new[] { 1, -1 })
        {
            var edge = climate.IceEdge(sine => Place(longitude, side * sine));
            (lowest, highest) = (Math.Min(lowest, edge), Math.Max(highest, edge));
            Check(climate.SeaLevelTemperature(Place(longitude, side * (edge - .01))) > ReferenceClimate.IceStart, "The ice ends too early.");
            for (var sine = edge; sine <= 1; sine += .01)
                warmest = Math.Max(warmest, climate.SeaLevelTemperature(Place(longitude, side * sine)));
        }
        Check(lowest > .6 && highest < .98 && warmest < 1, $"Ice starts between the sines {lowest:0.00} and {highest:0.00}, up to {warmest:0.0} degrees.");
        Check(Math.Abs(Unit(start).X) < lowest - .1, "Ice lies at the start.");

        // The globe of a flight has a tint in place of sunlight. Its ice must stay as bright as in the near view.
        var pole = Scale(new(1, 0, 0), planet.Descriptor.RadiusMeters + 300);
        var sky = ReferenceSky.Create(pole, Vector3.UnitZ, Vector3.UnitX, 1, planet.Descriptor.Seed, 0, 0, 0, radius: planet.Descriptor.RadiusMeters);
        var camera = new VolumeCamera(default, pole, Vector3.UnitZ, Vector3.UnitX, ProceduralGlobe.FieldOfView, .1f, 100_000, Vector4.One, default)
            { Sky = sky, Water = ReferenceWater.Create(planet, pole, sky, 0, 0, 0) };
        var near = ReferenceSunlight.Apply(camera, 0, 0).Sunlight!.Value;
        var globe = ProceduralGlobe.Frame(1, ReferenceSunlight.OnGlobe(camera, near)).Scene!.Value;
        Check(globe.Sunlight is null && globe.Water is { Ice: not null } sea && sea.Sunlight == near && near.Ambient.X > 0, "The ice over the globe is dark.");

        int lakes = 0, closed = 0;
        Span<PlanetLake> found = stackalloc PlanetLake[8];
        for (var index = 0; index < 4_000; index++)
        {
            var x = (2 * index + 1) / 4_000d - 1;
            var ring = Math.Sqrt(1 - x * x);
            var up = new PlanetVector(x, ring * Math.Cos(index * 2.399963229728653), ring * Math.Sin(index * 2.399963229728653));
            foreach (var lake in found[..planet.FindLakes(Scale(up, planet.Descriptor.RadiusMeters), 60, found)])
            {
                var share = climate.LakeIce(lake);
                var ground = climate.Evaluate(Scale(new(lake.X, lake.Y, lake.Z), planet.Descriptor.RadiusMeters + lake.LevelCells + 2));
                Check(share < .99 || ground.Snow > .6, $"A closed lake lies in ground with {ground.Snow:0.00} snow.");
                Check(share > 0 || ground.Temperature > ReferenceClimate.IceStart - 2, "An open lake lies in the frost.");
                (lakes, closed) = (lakes + 1, closed + (share > .99 ? 1 : 0));
            }
        }
        Console.WriteLine(FormattableString.Invariant(
            $"PASS: ice of seed {planet.Descriptor.Seed} from {Math.Asin(lowest) * 180 / Math.PI:0} to {Math.Asin(highest) * 180 / Math.PI:0} degrees of latitude, {closed} of {lakes} visits to lakes found them closed, {spent.TotalMilliseconds:0.0} ms once."));

        static PlanetVector Place(int longitude, double sine)
        {
            var place = RenderIce.Direction(new(1, 0, 0), longitude, sine);
            return new(place.X, place.Y, place.Z);
        }
    }

    // Level ground high in the mountains, and level sea floor that a player can stand on.
    private static (PlanetVector Summit, PlanetVector Shallow) FindExtremes(ReferencePlanet planet)
    {
        PlanetVector? summit = null, shallow = null;
        var highest = 90d;
        for (var index = 0; index < 60_000; index++)
        {
            var x = (2 * index + 1) / 60_000d - 1;
            var ring = Math.Sqrt(1 - x * x);
            var up = new PlanetVector(x, ring * Math.Cos(index * 2.399963229728653), ring * Math.Sin(index * 2.399963229728653));
            var radius = planet.Descriptor.RadiusMeters;
            var rough = planet.DistantHeight(Scale(up, radius));
            if (rough <= highest - 4 && (shallow is not null || rough is not (> -4 and < 2)))
                continue;
            var place = Scale(up, radius + planet.GroundHeight(Scale(up, radius)));
            var height = planet.GroundHeight(place);
            if (height <= highest && (shallow is not null || height is not (> -1.4 and < -.6)) || !Level())
                continue;
            if (height > highest)
                (summit, highest) = (place, height);
            else
                shallow ??= place;

            bool Level()
            {
                var axis = Unit(new(0, -up.Z, up.Y));
                var other = new PlanetVector(axis.Y * up.Z - axis.Z * up.Y, axis.Z * up.X - axis.X * up.Z, axis.X * up.Y - axis.Y * up.X);
                for (var turn = 0; turn < 8; turn++)
                {
                    var (sine, cosine) = Math.SinCos(turn * Math.Tau / 8);
                    if (Math.Abs(planet.GroundHeight(Add(place, Add(Scale(axis, 6 * cosine), Scale(other, 6 * sine)))) - height) > (height < 0 ? .3 : 1.5))
                        return false;
                }
                return true;
            }
        }
        return (summit ?? throw new InvalidOperationException("No level summit."), shallow ?? throw new InvalidOperationException("No level shallow."));
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<string> ProveSummitSeaPad(WorldSafetyPorts world, ReferencePlanet planet, PlanetVector place, bool dry,
        CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var heading = planet.StartHeading(place);
        var selection = exploration.SelectTerrain(LandingFootprint.CoverageCenter(planet.Descriptor, place, exploration.FlightFloor(place)),
            heading, supportCells: LandingFootprint.SupportCells);
        _ = await exploration.PublishPropProofTerrain(terrain, planet, place, selection, 1, token).ConfigureAwait(false);
        exploration._selection = selection;
        var reasons = new List<string>();
        foreach (var anchor in LandingFootprint.Anchors(new PlanetWalkState(place, heading, default)))
        {
            if (!exploration.TryFlightPad(terrain, anchor, out var pad, out _, out var blocked, out var status) && dry)
            {
                reasons.Add(blocked);
                continue;
            }
            Require(dry ? Math.Abs(Length(pad) - Length(place)) < 5 : status == TakeoffStatus.InWater,
                $"The pad at {Length(place) - planet.Descriptor.RadiusMeters:0} m is wrong ({status}).");
            return "";
        }
        throw new InvalidOperationException($"No pad at {Length(place) - planet.Descriptor.RadiusMeters:0} m: {string.Join(", ", reasons)}.");
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>The fast look at edited cells must give the answer of the exact one, also on the steepest ground.</summary>
    internal static string VerifyEditClearance(WorldSafetyPorts world, ReferencePlanet planet)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        var random = new Random(4);
        var radius = planet.Descriptor.RadiusMeters;
        var peaks = Enumerable.Range(0, 4_000).Select(_ => Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5)))
            .OrderByDescending(direction => planet.DistantHeight(Scale(direction, radius))).Take(6).ToArray();
        var spent = TimeSpan.Zero;
        var (cells, above) = (0, 0);
        foreach (var peak in peaks)
        {
            var middle = Scale(peak, radius + planet.FlightFloor(Scale(peak, radius)) + LandingFootprint.OuterHeight - 8);
            var (known, floor) = (default(PlanetVector), double.NegativeInfinity);
            // Around the limit itself, and one block of cells as a brush leaves it.
            foreach (var lift in new[] { 0, -LandingFootprint.OuterHeight })
            for (var index = 0; index < 4_096; index++)
            {
                var vertex = Add(middle, new((index & 15) - 8, (index >> 4 & 15) - 8, (index >> 8) - 8));
                vertex = Add(vertex, Scale(peak, lift));
                var started = Stopwatch.GetTimestamp();
                var fast = Length(vertex) > radius + LandingFootprint.OuterHeight - 8 && exploration.IsAboveClearance(vertex, ref known, ref floor);
                spent += lift == 0 ? default : Stopwatch.GetElapsedTime(started);
                if (fast != Length(vertex) > exploration.FlightBoundary(vertex) - 8)
                    throw new InvalidOperationException($"The clearance of the edited cell {vertex} differs.");
                (cells, above) = (cells + 1, above + (fast ? 1 : 0));
            }
        }
        if (above == 0 || above == cells)
            throw new InvalidOperationException("The clearance check met one side of the limit only.");
        return FormattableString.Invariant(
            $"PASS: clearance of {cells} edited cells on the summits of seed {planet.Descriptor.Seed}, {spent.TotalMicroseconds / (cells / 2):0.00} us for each cell close to the ground.");
    }
}
