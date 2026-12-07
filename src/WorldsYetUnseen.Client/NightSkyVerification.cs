using System.Numerics;

namespace WorldsYetUnseen.Client;

internal static class NightSkyVerification
{
    internal static int Run()
    {
        var first = ReferenceNightSky.Create(0, 0);
        Require(first == ReferenceNightSky.Create(36_000, 0), "A reference day changed the catalogue orientation.");
        Require(ReferenceNightSky.Create(ulong.MaxValue, .25) ==
            ReferenceNightSky.Create(ulong.MaxValue % 36_000, .25), "Large saved ticks lost celestial phase.");
        Require(ReferenceNightSky.Create(35_999, 1) == first,
            "The walking renderer's inclusive interpolation endpoint must wrap to the next day.");
        var eye = new Groundwork.Voxels.PlanetVector(0, 4097, 0);
        var actual = ReferenceSky.Create(eye, -Vector3.UnitZ, Vector3.UnitY, 1, 42, 35_999, 1, 0);
        if (ReferenceNightSky.Enabled)
            Require(actual.Celestial == first, "Actual walking sky input lost its inclusive interpolation endpoint.");
        var before = ReferenceNightSky.Create(35_999, .99999).CelestialToPlanet;
        Require(MathF.Abs(Quaternion.Dot(first.CelestialToPlanet, before)) > .99999f,
            "The reference day boundary is discontinuous.");
        foreach (var tick in new ulong[] { 0, 9_000, 18_000, 27_000, ulong.MaxValue })
        {
            var sample = ReferenceNightSky.Create(tick, .5);
            Require(MathF.Abs(sample.CelestialToPlanet.LengthSquared() - 1) < .00001f,
                "A celestial orientation is not a unit quaternion.");
            Require(sample.StarRadiance == first.StarRadiance && sample.BackgroundRadiance == first.BackgroundRadiance,
                "Time changes exposure instead of celestial direction.");
            Require(sample == ReferenceNightSky.Create(tick, .5), "Paused time is not deterministic.");
        }
        foreach (var orbit in new[] { false, true })
        {
            var direction = Vector3.Normalize(new Vector3(.2f, .3f, .8f));
            var axis = orbit ? OrbitDemoPreset.SolarAxis : Vector3.UnitX;
            var reference = Vector3.Transform(direction, ReferenceNightSky.Create(0, 0, orbit).CelestialToPlanet);
            var referenceSun = orbit ? OrbitDemoPreset.SunDirection(0, 0) : WorldsYetUnseen.Gameplay.ReferenceWeather.SunDirection(0);
            for (ulong tick = 0; tick < 36_000; tick += 2250)
            {
                var star = Vector3.Transform(direction, ReferenceNightSky.Create(tick, 0, orbit).CelestialToPlanet);
                var sun = orbit ? OrbitDemoPreset.SunDirection(tick, 0) : WorldsYetUnseen.Gameplay.ReferenceWeather.SunDirection(tick);
                Require(MathF.Abs(Vector3.Dot(star, axis) - Vector3.Dot(reference, axis)) < .00001f,
                    "The catalogue drifted off the preset's daily spin axis.");
                Require(MathF.Abs(Vector3.Dot(star, sun) - Vector3.Dot(reference, referenceSun)) < .00001f,
                    "The catalogue and preset sun do not share one daily rotation.");
                var quarter = Quaternion.CreateFromAxisAngle(axis, orbit ? MathF.PI / 2 : -MathF.PI / 2);
                var next = Vector3.Transform(direction, ReferenceNightSky.Create(tick + 9000, 0, orbit).CelestialToPlanet);
                Require(Vector3.Distance(next, Vector3.Transform(star, quarter)) < .00001f,
                    "A quarter day rotates the catalogue about the wrong preset axis.");
            }
        }
        foreach (var fraction in new[] { double.NaN, double.PositiveInfinity, -.1, 1.01 })
        {
            try { ReferenceNightSky.Create(0, fraction); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new InvalidOperationException("Invalid celestial time was admitted.");
        }
        Console.WriteLine("PASS: night-sky reference profile, saved/large ticks, pause, day continuity and invalid time.");
        return 0;
    }

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
