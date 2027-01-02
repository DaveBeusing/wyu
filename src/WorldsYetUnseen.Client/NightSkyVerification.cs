using System.Numerics;
using Groundwork.Rendering;

namespace WorldsYetUnseen.Client;

internal static class NightSkyVerification
{
    internal static int Run()
    {
        var first = ReferenceNightSky.Create(0, 0);
        Require(first.Catalogue == Environment.GetEnvironmentVariable("WYU_NIGHT_SKY_CATALOGUE") switch
        {
            "1" => RenderCelestialCatalogue.BrightStarsJ2000V1,
            "2" => RenderCelestialCatalogue.BrightStarsJ2000V2,
            _ => RenderCelestialCatalogue.BrightStarsJ2000V3,
        },
            "The night sky did not select the declared catalogue.");
        for (ulong tick = 0; tick < 36_000; tick += 3_000)
        {
            var view = ReferenceNightSky.GalacticPlaneView(Vector3.UnitY, tick, .44f);
            var toCelestial = Quaternion.Conjugate(ReferenceNightSky.Create(tick, 0).CelestialToPlanet);
            Require(Groundwork.Rendering.Celestial.CelestialCoordinates.TryToGalactic(Vector3.Transform(view, toCelestial), out var galactic) &&
                MathF.Abs(galactic.Z) < .001f && view.Y > -.001f && view.Y < MathF.Sin(.44f) + .001f,
                "The measured night view left the galactic plane or its elevation.");
        }
        Require(first == ReferenceNightSky.Create(36_000, 0), "A reference day changed the catalogue orientation.");
        Require(ReferenceNightSky.Create(ulong.MaxValue, .25) ==
            ReferenceNightSky.Create(ulong.MaxValue % 36_000, .25), "Large saved ticks lost celestial phase.");
        Require(ReferenceNightSky.Create(35_999, 1) == first,
            "The walking renderer's inclusive interpolation endpoint must wrap to the next day.");
        var eye = new Groundwork.Voxels.PlanetVector(0, 4097, 0);
        var actual = ReferenceSky.Create(eye, -Vector3.UnitZ, Vector3.UnitY, 1, 42, 35_999, 1, 0);
        if (ReferenceNightSky.Enabled)
            Require(actual.Celestial == ReferenceNightSky.CreateVisible(actual, 35_999, 1), "Actual walking sky input lost its inclusive interpolation endpoint.");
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
        GlobeHorizonVerification.Run();
        VerifyTwilight();
        VerifyCapturePresentation();
        FlightSkyVerification.Run();
        VolumeExploration.VerifyEntryGlow();
        Console.WriteLine("PASS: night-sky reference profile, saved/large ticks, pause, day continuity, a whole flight and invalid time.");
        return 0;
    }

    private static void VerifyTwilight()
    {
        const ulong tick = 1234;
        const double fraction = .25;
        var eye = new Groundwork.Voxels.PlanetVector(0, 4097, 0);
        var authored = ReferenceNightSky.Create(tick, fraction);
        foreach (var (degrees, gain) in new[] { (90f, 0f), (-6f, 0f), (-12f, .5f), (-18f, 1f), (-90f, 1f) })
        {
            float angle = degrees * (MathF.PI / 180);
            var sun = new Vector3(0, MathF.Sin(angle), MathF.Cos(angle));
            var sky = ReferenceSky.Create(eye, -Vector3.UnitZ, Vector3.UnitY, 1, 42, tick, fraction, 0, sun);
            var visible = ReferenceNightSky.CreateVisible(sky, tick, fraction);
            Require(MathF.Abs(visible.StarRadiance - authored.StarRadiance * gain) < .00001f &&
                MathF.Abs(visible.BackgroundRadiance - authored.BackgroundRadiance * gain) < .00001f,
                "Actual-sun twilight did not scale both authored radiances together.");
            Require(visible.CelestialToPlanet == authored.CelestialToPlanet && visible.Catalogue == authored.Catalogue,
                "Twilight changed the celestial frame or catalogue.");
            if (ReferenceNightSky.Enabled)
                Require(sky.Celestial == visible, "Actual sky factory bypassed twilight visibility.");
            var selected = VolumeAuroraProfile.SelectBackground(sky with { Celestial = null }, tick, fraction);
            Require(selected.Celestial == visible &&
                VolumeAuroraProfile.SelectBackground(selected, tick, fraction) == selected,
                "Aurora fallback bypassed or compounded twilight visibility.");
            Require((selected with { Celestial = sky.Celestial }) == sky,
                "Celestial presentation changed other scene lighting or atmospheric inputs.");
            Require(ReferenceNightSky.CreateVisible(sky with { Optical = new(.25f) }, tick, fraction) == visible &&
                ReferenceNightSky.CreateVisible(sky with { Optical = new(4f) }, tick, fraction) == visible,
                "Scene exposure changed authored celestial visibility.");
            Require(ReferenceNightSky.CreateVisible(sky with { Up = Vector3.UnitX }, tick, fraction) == visible,
                "Camera roll was substituted for local horizon-up.");
            var higher = sky with { EyeMeters = new Vector3(0, 8194, 0) };
            Require(ReferenceNightSky.CreateVisible(higher, tick, fraction) == visible,
                "Surface/orbit translation changed celestial visibility at the same solar elevation.");
            var orbital = ReferenceNightSky.CreateVisible(higher, tick, fraction, orbitDemo: true);
            Require(orbital.CelestialToPlanet == ReferenceNightSky.Create(tick, fraction, orbitDemo: true).CelestialToPlanet &&
                orbital.StarRadiance == visible.StarRadiance && orbital.BackgroundRadiance == visible.BackgroundRadiance,
                "Orbit presentation lost its declared frame or local solar-elevation gain.");
            Require(ReferenceNightSky.CreateVisible(sky, tick, fraction) == visible,
                "Paused or restored explicit inputs changed celestial visibility.");
        }
        var basis = ReferenceSky.Create(eye, -Vector3.UnitZ, Vector3.UnitY, 1, 42, tick, fraction, 0);
        foreach (var bad in new[] { Vector3.Zero, new Vector3(float.NaN, 0, 0), new Vector3(float.PositiveInfinity, 0, 0) })
        {
            var hidden = ReferenceNightSky.CreateVisible(basis with { EyeMeters = bad }, tick, fraction);
            Require(hidden.StarRadiance == 0 && hidden.BackgroundRadiance == 0,
                "Invalid celestial elevation invented radiance.");
        }
        var invalidSun = ReferenceNightSky.CreateVisible(basis with { SunDirection = new(float.NaN, 0, 0) }, tick, fraction);
        Require(invalidSun.StarRadiance == 0 && invalidSun.BackgroundRadiance == 0,
            "Invalid sunlight must not restore legacy celestial brightness.");
    }

    private static void VerifyCapturePresentation()
    {
        var actualClock = (Tick: 12345UL, Fraction: 1d);
        var visualClock = VolumeExploration.FlightPresentationClock(actualClock, 27000);
        Require(visualClock == (27000UL, 0d) &&
            VolumeExploration.FlightPresentationClock(actualClock, null) == actualClock,
            "Flight presentation must retain preview time without replacing the actual clock.");
        var planet = new WorldsYetUnseen.Gameplay.ReferencePlanet(new Guid("8a11e630-9070-4fc7-b38b-44131254ca04"), 42);
        var weather = new WorldsYetUnseen.Gameplay.ReferenceWeather(planet);
        var eye = new Groundwork.Voxels.PlanetVector(16, 4137, 16);
        var options = new VolumeAuroraOptions(PreviewClouds: true, PreviewCloudShapeOnly: true, PreviewGroundFog: true);
        var basis = ReferenceSky.Create(eye, Vector3.UnitZ, Vector3.UnitY, 1, 42,
            visualClock.Tick, visualClock.Fraction, 0, Vector3.UnitY);
        basis = VolumeAuroraProfile.SelectBackground(basis, visualClock.Tick, visualClock.Fraction);
        basis = VolumeAuroraProfile.Apply(basis, 42, actualClock.Tick, actualClock.Fraction, options);
        var day = VolumeExploration.PrepareFlightCaptureSky(basis, eye, 42, visualClock, actualClock, weather, options, null);
        var night = VolumeExploration.PrepareFlightCaptureSky(day with
            { SunDirection = -Vector3.Normalize(day.EyeMeters), SunRadiance = 0 },
            eye, 42, visualClock, actualClock, weather, options, null);
        Require(VolumeCloudProfile.ValidSky(day) && VolumeCloudProfile.ValidSky(night),
            "Controlled capture sun must not leave stale cloud lighting or invalid sky inputs.");
        Require(day.Clouds is not null && night.Clouds == day.Clouds &&
            night.CloudLighting is { } light && light.SunDirection == Vector3.Normalize(night.SunDirection) && light.SunRadiance == Vector3.Zero,
            "Capture changed canonical cloud weather or retained the previous solar lighting.");
        Require(day.GroundFog is { } dayFog && night.GroundFog is { } nightFog &&
            dayFog.Density == nightFog.Density && dayFog.ExtinctionPerMeter == nightFog.ExtinctionPerMeter &&
            dayFog.SourceRadiancePerMeter.X > nightFog.SourceRadiancePerMeter.X,
            "Capture must retain regional fog density while deriving lighting from its final sun.");
        Require(day.Celestial is { StarRadiance: 0 } && night.Celestial is { StarRadiance: 1, BackgroundRadiance: 1 } &&
            night.Aurora == day.Aurora,
            "Controlled celestial night must rebuild full-night gain without changing actual Aurora time.");
        var advanced = VolumeExploration.PrepareFlightCaptureSky(night, eye, 42, visualClock,
            (actualClock.Tick + 1, actualClock.Fraction), weather, options, null);
        Require(advanced.Clouds is { } advancedCloud && night.Clouds is { } pausedCloud &&
            advancedCloud.SimulationTimeSeconds > pausedCloud.SimulationTimeSeconds && advanced.Celestial == night.Celestial,
            "Capture cloud animation must use actual weather time while catalogue presentation keeps its selected clock.");
        var invalidClock = VolumeExploration.PrepareFlightCaptureSky(night, eye, 42, visualClock,
            (actualClock.Tick, double.NaN), weather, options, null);
        Require(invalidClock.Clouds is null && invalidClock.CloudLighting is null && invalidClock.GroundFog is null,
            "Invalid actual weather time must not retain stale capture media or invent a clock.");
        Require(VolumeExploration.PrepareFlightCaptureSky(night, eye, 42, visualClock, actualClock, weather, options, null) == night,
            "Repeated capture presentation compounded an existing visibility gain.");
    }

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }
}
