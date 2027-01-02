using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Optics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Follows the sky of a whole flight without a GPU: ground, ascent, orbit, return, landing and Continue.</summary>
internal static class FlightSkyVerification
{
    // An interactive flight advances this many steps between two pictures.
    private const int StepsPerFrame = 12;
    private const double DegreesPerTick = 360d / 36_000;
    private static readonly VolumeAuroraOptions Options = new(PreviewClouds: true, PreviewCloudLayers: true, PreviewGroundFog: true);

    private readonly record struct Frame(RenderSky Sky, RenderSunlight Light, Vector4 Background, RenderWater? Water);

    internal static void Run()
    {
        foreach (var seed in new ulong[] { 42, 20261111 })
        {
            var planet = new ReferencePlanet(new Guid("8a11e630-9070-4fc7-b38b-44131254ca04"), seed);
            var pad = ProceduralGlobe.Sample(planet.Descriptor, planet.Field.SampleLandform, planet.Field.SampleMaterial,
                Unit(new(0.02, 1, 0.03)), null).Position;
            // Noon and shortly before sunset.
            foreach (var start in new[] { ReferenceWeather.InitialTick, 17_500UL })
                Fly(planet, pad, new(1, 0, 0), start);
        }
    }

    /// <summary>The same flight from a beach of Summit Sea, with the water of each picture. It begins below the surface.</summary>
    internal static void RunSummitSea(ReferencePlanet planet)
    {
        var (pad, heading) = FindBeach(planet);
        // Sunrise, noon, and a sunset within the climb.
        foreach (var start in new[] { FindSun(planet, pad, -.02, rising: true), ReferenceWeather.InitialTick, FindSun(planet, pad, .05, rising: false) })
            Fly(planet, pad, heading, start);
    }

    private static void Fly(ReferencePlanet planet, PlanetVector pad, PlanetVector heading, ulong start)
    {
        var seed = planet.Descriptor.Seed;
        var weather = new ReferenceWeather(planet);
        var clouds = new ReferenceWeather(planet);
        var flight = new ProceduralFlight(planet.Descriptor.RadiusMeters, pad, heading, planet.OrbitMeters);
        if (planet.HasSea)
            Surface();
        var previous = Look(weather, clouds, Raise(pad, 1.65), null, start);
        var tick = start;
        while (flight.Phase != ProceduralFlightPhase.Landed)
        {
            var phase = flight.Phase;
            for (var step = 0; step < StepsPerFrame && flight.Phase == phase; step++)
            {
                var next = flight.Propose();
                if (phase == ProceduralFlightPhase.FinalApproach && Length(next.Position) <= Length(pad))
                    next = next with { Position = pad, Grounded = true };
                flight.Accept(next);
            }
            var eye = Raise(flight.State.Position, 2.6);
            if (phase is ProceduralFlightPhase.Ascent or ProceduralFlightPhase.Descent or ProceduralFlightPhase.FinalApproach)
                Require(flight.Weather.Cloudiness(clouds, eye, start, 0) == FlightWeather.At(eye).Cloudiness(clouds, eye, start, 0) &&
                    flight.Weather.Biome(clouds, eye) == FlightWeather.At(eye).Biome(clouds, eye),
                    "Above the pad a flight must show the weather at the craft.");
            var now = start + (ulong)flight.Tick;
            var frame = Look(weather, clouds, eye, flight.Weather, now);
            RequireSteady(previous, frame, now - tick, $"seed {seed}, start {start}, {phase}, flight tick {flight.Tick}");
            (previous, tick) = (frame, now);
        }

        Require(flight.CompletedOrbit, "The flight did not reach the orbit.");
        var landed = Look(weather, clouds, Raise(pad, 1.65), null, tick);
        RequireSteady(previous, landed, 0, $"seed {seed}, start {start}, walking after the landing");
        Require(landed == Look(weather, clouds, Raise(pad, 1.65), null, tick) &&
            landed == Look(new(planet), new(planet), Raise(pad, 1.65), null, tick), "Pause or Continue changed the sky.");

        // A swimmer rises at most 2 m in a second. The eye crosses the surface within one picture.
        void Surface()
        {
            const double speed = 2 * StepsPerFrame / 60d;
            var place = Scale(Unit(pad), planet.Descriptor.RadiusMeters);
            var depth = -6d;
            var now = start - 600;
            var below = Look(weather, clouds, Raise(place, depth), null, now);
            Require(below == Look(new(planet), new(planet), Raise(place, depth), null, now), "Continue changed the light below the water.");
            while (now < start)
            {
                now += StepsPerFrame;
                depth = Math.Min(depth + speed, Length(pad) - planet.Descriptor.RadiusMeters + 1.65);
                var frame = Look(weather, clouds, Raise(place, depth), null, now);
                RequireSteady(below, frame, StepsPerFrame, $"seed {seed}, start {start}, {depth:0.0} m above the sea");
                below = frame;
            }
        }

        Frame Look(ReferenceWeather near, ReferenceWeather slow, PlanetVector eye, FlightWeather? shown, ulong now)
        {
            var up = Vector3.Normalize(ProceduralGlobe.Float(eye));
            var forward = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitX));
            var air = ReferenceCloudWeather.EvaluateAtmosphere(near, eye, now);
            var sky = ReferenceSky.Create(eye, forward, up, ProceduralGlobe.FieldOfView, seed, now, 0, air.FogOpacity,
                radius: planet.Descriptor.RadiusMeters, air: planet.AirScale);
            sky = VolumeAuroraProfile.Apply(VolumeAuroraProfile.SelectBackground(sky, now, 0), seed, now, 0, Options);
            var regional = shown ?? FlightWeather.At(eye);
            Require(VolumeCloudProfile.TryApply(sky, seed, now, 0, regional.Cloudiness(slow, eye, now, 0),
                regional.Biome(slow, eye), Options, out sky) &&
                VolumeGroundFogProfile.TryApply(sky, eye, now, 0, slow, out sky, flight: regional), "The flight has no clouds or fog.");
            var camera = ReferenceSunlight.Apply(new VolumeCamera(default, eye, forward, up, ProceduralGlobe.FieldOfView,
                0.08f, 210, air.Tint, air.Sky) { Sky = sky }, now, 0);
            RenderWater? water = planet.HasSea ? ReferenceWater.Create(planet, eye, sky,
                regional.Cloudiness(slow, eye, now, 0), now, 0) : null;
            return new(sky, camera.Sunlight!.Value, air.Sky, water);
        }
    }

    private static void RequireSteady(in Frame before, in Frame after, ulong ticks, string place)
    {
        var turn = 2 * Math.Asin(Math.Min(1, Vector3.Distance(before.Sky.SunDirection, after.Sky.SunDirection) / 2)) * 180 / Math.PI;
        Require(Math.Abs(turn - ticks * DegreesPerTick) < 0.001, $"The sun jumped: {place}.");
        // An orbit turns day into night within about 50 pictures. One of them may change the sun by 8 % of its light at noon.
        Require(Vector3.Distance(before.Light.Direct, after.Light.Direct) < 0.08f * SunlightColor.Evaluate(1).Direct.Length() &&
            Vector3.Distance(before.Light.Ambient, after.Light.Ambient) < 0.08f &&
            Vector4.Distance(before.Background, after.Background) < 0.08f &&
            Math.Abs(before.Sky.Celestial!.Value.StarRadiance - after.Sky.Celestial!.Value.StarRadiance) < 0.1f,
            $"The light or the stars jumped: {place}.");
        var (a, b) = (before.Sky.CloudLayers!.Value, after.Sky.CloudLayers!.Value);
        // The climb on Summit Sea is twice as high in the same time, so it crosses the regions of the weather twice as fast.
        var limit = before.Water is null ? 0.05f : 0.1f;
        Require(Steady(a.Low, b.Low, limit) && Steady(a.Middle, b.Middle, limit) && Steady(a.High, b.High, limit), $"The clouds jumped: {place}.");
        Require(Math.Abs(before.Sky.GroundFog!.Value.Density - after.Sky.GroundFog!.Value.Density) < 0.05f, $"The mist jumped: {place}.");
        if (before.Water is not { } sea || after.Water is not { } next)
            return;
        Require(Vector3.Distance(sea.Zenith, next.Zenith) < 0.06f && Vector3.Distance(sea.Horizon, next.Horizon) < 0.06f &&
            Vector3.Distance(sea.Deep, next.Deep) < 0.004f && Vector3.Distance(sea.Extinction, next.Extinction) < 0.004f &&
            ReferenceEquals(sea.Ice, next.Ice), $"The color of the sea jumped: {place}.");
        Require(Math.Abs(sea.Wind - next.Wind) < 0.015f && Math.Abs(next.Seconds - sea.Seconds - ticks / 60d) < 1e-6,
            $"The waves jumped: {place}.");
    }

    // Visible share of the sky, so a layer that is almost clear may change its other values freely.
    private static bool Steady(CloudLayer a, CloudLayer b, float limit) =>
        Math.Abs(a.Coverage * Math.Min(1, a.OpticalDepth) - b.Coverage * Math.Min(1, b.OpticalDepth)) < limit;

    // From the start down to the first ground that lies less than a metre above the sea, or else the nearest gentle coast.
    internal static (PlanetVector Pad, PlanetVector Heading) FindBeach(ReferencePlanet planet)
    {
        var start = planet.FindSpawnCandidates().First();
        var heading = planet.StartHeading(start);
        for (var distance = 0; distance < 800; distance++)
        {
            var place = Scale(Unit(Add(start, Scale(heading, distance))), planet.Descriptor.RadiusMeters);
            if (planet.GroundHeight(place) is > .3 and < 1 and var height)
                return (Raise(place, height), heading);
        }
        foreach (var coast in VolumeExploration.FindBeaches(planet).Where(static coast => coast.Steepest < .9).OrderBy(coast => Length(Subtract(coast.Land, start))))
            if (planet.GroundHeight(coast.Land) is > .3 and < 1 and var level)
            {
                var (up, water) = (Unit(coast.Land), Subtract(coast.Deep, coast.Land));
                return (Raise(coast.Land, level), Unit(Subtract(water, Scale(up, Dot(water, up)))));
            }
        throw new InvalidOperationException($"No beach lies at the sea of seed {planet.Descriptor.Seed}.");
    }

    // The first step after the first hour of a day at which the sun passes this height, as a sine.
    private static ulong FindSun(ReferencePlanet planet, PlanetVector pad, double height, bool rising)
    {
        var up = Vector3.Normalize(ProceduralGlobe.Float(pad));
        double Sun(ulong tick) => Vector3.Dot(up, ReferenceSky.Create(pad, Vector3.Normalize(Vector3.Cross(up, Vector3.UnitX)), up, 1,
            planet.Descriptor.Seed, tick, 0, 0, radius: planet.Descriptor.RadiusMeters, air: planet.AirScale).SunDirection);
        for (var tick = 3_600UL; tick < 2 * 36_000; tick += 60)
            if (Sun(tick) < height != Sun(tick + 60) < height && Sun(tick) < Sun(tick + 60) == rising)
                return tick;
        throw new InvalidOperationException($"The sun does not pass the beach of seed {planet.Descriptor.Seed}.");
    }

    private static PlanetVector Raise(PlanetVector position, double meters) => Add(position, Scale(Unit(position), meters));

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
