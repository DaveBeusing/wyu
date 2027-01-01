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

    private readonly record struct Frame(RenderSky Sky, RenderSunlight Light, Vector4 Background);

    internal static void Run()
    {
        foreach (var seed in new ulong[] { 42, 20261111 })
        // Noon and shortly before sunset.
        foreach (var start in new[] { ReferenceWeather.InitialTick, 17_500UL })
            Fly(seed, start);
    }

    private static void Fly(ulong seed, ulong start)
    {
        var planet = new ReferencePlanet(new Guid("8a11e630-9070-4fc7-b38b-44131254ca04"), seed);
        var weather = new ReferenceWeather(planet);
        var clouds = new ReferenceWeather(planet);
        var pad = ProceduralGlobe.Sample(planet.Descriptor, planet.Field.SampleLandform, planet.Field.SampleMaterial,
            Unit(new(0.02, 1, 0.03)), null).Position;
        var flight = new ProceduralFlight(planet.Descriptor.RadiusMeters, pad, new(1, 0, 0));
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
                Require(Length(Subtract(VolumeExploration.WeatherPosition(eye, pad), eye)) < 0.01,
                    "Above the pad a flight must show the weather at the craft.");
            var now = start + (ulong)flight.Tick;
            var frame = Look(weather, clouds, eye, pad, now);
            RequireSteady(previous, frame, now - tick, $"seed {seed}, start {start}, {phase}, flight tick {flight.Tick}");
            (previous, tick) = (frame, now);
        }

        Require(flight.CompletedOrbit, "The flight did not reach the orbit.");
        var landed = Look(weather, clouds, Raise(pad, 1.65), null, tick);
        RequireSteady(previous, landed, 0, $"seed {seed}, start {start}, walking after the landing");
        Require(landed == Look(weather, clouds, Raise(pad, 1.65), null, tick) &&
            landed == Look(new(planet), new(planet), Raise(pad, 1.65), null, tick), "Pause or Continue changed the sky.");

        Frame Look(ReferenceWeather near, ReferenceWeather slow, PlanetVector eye, PlanetVector? flightPad, ulong now)
        {
            var up = Vector3.Normalize(ProceduralGlobe.Float(eye));
            var forward = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitX));
            var air = near.Evaluate(eye, now);
            var sky = ReferenceSky.Create(eye, forward, up, ProceduralGlobe.FieldOfView, seed, now, 0, air.FogOpacity);
            sky = VolumeAuroraProfile.Apply(VolumeAuroraProfile.SelectBackground(sky, now, 0), seed, now, 0, Options);
            var place = VolumeExploration.WeatherPosition(eye, flightPad);
            Require(VolumeCloudProfile.TryApply(sky, seed, now, 0, (float)ReferenceCloudWeather.EvaluateCloudiness(slow, place, now, 0),
                slow.EvaluateCloudBiome(place), Options, out sky) &&
                VolumeGroundFogProfile.TryApply(sky, place, now, 0, slow, out sky), "The flight has no clouds or fog.");
            var camera = ReferenceSunlight.Apply(new VolumeCamera(default, eye, forward, up, ProceduralGlobe.FieldOfView,
                0.08f, 210, air.Tint, air.Sky) { Sky = sky }, now, 0);
            return new(sky, camera.Sunlight!.Value, air.Sky);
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
        Require(Steady(a.Low, b.Low) && Steady(a.Middle, b.Middle) && Steady(a.High, b.High), $"The clouds jumped: {place}.");
        Require(Math.Abs(before.Sky.GroundFog!.Value.Density - after.Sky.GroundFog!.Value.Density) < 0.05f, $"The mist jumped: {place}.");
    }

    // Visible share of the sky, so a layer that is almost clear may change its other values freely.
    private static bool Steady(CloudLayer a, CloudLayer b) =>
        Math.Abs(a.Coverage * Math.Min(1, a.OpticalDepth) - b.Coverage * Math.Min(1, b.OpticalDepth)) < 0.05f;

    private static PlanetVector Raise(PlanetVector position, double meters) => Add(position, Scale(Unit(position), meters));

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
