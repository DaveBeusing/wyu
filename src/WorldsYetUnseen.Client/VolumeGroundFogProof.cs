using Groundwork.Rendering;
using Groundwork.Voxels;
using Groundwork.Rendering.Optics;
using System.Numerics;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class VolumeGroundFogProof
{
    internal static void Run()
    {
        Require(!VolumeAuroraOptions.Parse([]).PreviewGroundFog, "Ground fog must default off.");
        var combined = VolumeAuroraOptions.Parse(["--preview-ground-fog", "--preview-clouds", "--preview-tree-cutouts", "--preview-prop-mips"]);
        Require(combined.PreviewGroundFog && combined.PreviewClouds && combined.PreviewTreeCutouts && combined.PreviewPropMips,
            "Combined optical/material options were lost.");
        Require(combined.WalkingPolicy == VolumeWalkingPolicy.None, "Fog changed walking policy.");
        var distant = VolumeAuroraOptions.Parse(["--preview-distant-terrain"]);
        Require(distant.PreviewDistantTerrain && !distant.RequiresForegroundOptics && !combined.PreviewDistantTerrain,
            "Distant terrain must stay a separate start option.");
        foreach (var args in new[] { new[] { "--preview-ground-fog", "--preview-ground-fog" }, new[] { "--preview-ground-fog", "1" } })
        {
            bool rejected = false;
            try { VolumeAuroraOptions.Parse(args); } catch (ArgumentException) { rejected = true; }
            Require(rejected, "Malformed fog options accepted.");
        }
        Require(VolumeGroundFogProfile.TryFootprint(new(16, 4137, 16), 4096, out var request), "North request unavailable.");
        Require((double)(float)request.MinimumU == request.MinimumU && (double)(float)request.MaximumV == request.MaximumV,
            "Chart endpoints must be exactly representable.");
        foreach (var walker in new PlanetVector[] { new(16, 4137, 16), new(20.2, 4137, -36.4), new(-1484, 3780, 716) })
        {
            Require(VolumeGroundFogProfile.TryFootprint(walker, 4096, out var field), "Walker has no fog field.");
            double u = walker.X / walker.Y, v = walker.Z / walker.Y;
            Require(Math.Min(u - field.MinimumU, field.MaximumU - u) * walker.Y >= 28 &&
                Math.Min(v - field.MinimumV, field.MaximumV - v) * walker.Y >= 28, "Fog must surround the walker.");
            for (int side = 0; side <= 16; side++)
                Require(field.MinimumU + (field.MaximumU - field.MinimumU) * side / 16 != 0 &&
                    field.MinimumV + (field.MaximumV - field.MinimumV) * side / 16 != 0,
                    "A cell side on the mesh seam removes the cells next to it.");
        }
        Require(!VolumeGroundFogProfile.TryFootprint(new(4096, 0, 0), 4096, out _) &&
            !VolumeGroundFogProfile.TryFootprint(new(double.NaN, 4096, 0), 4096, out _), "Unsupported chart must remain missing.");
        var planet = new ReferencePlanet(new Guid("8a11e630-9070-4fc7-b38b-44131254ca04"), 42);
        var weather = new ReferenceWeather(planet);
        var position = new PlanetVector(16, 4137, 16);
        const ulong tick = 12345;
        var sky = ReferenceSky.Create(position, Vector3.UnitZ, Vector3.UnitY, 1, 42, tick, 0, 0);
        sky = VolumeAuroraProfile.Apply(sky, 42, tick, 0, new(PreviewGroundFog: true));
        Require(VolumeGroundFogProfile.TryApply(sky, position, tick, 1, weather, out var end) &&
            VolumeGroundFogProfile.TryApply(sky, position, tick + 1, 0, weather, out var carried) && end == carried,
            "Interpolation endpoint one must sample the canonical next weather instant without replacing the saved clock.");
        Require(!VolumeGroundFogProfile.TryApply(sky, position, ulong.MaxValue, 1, weather, out _),
            "Weather tick carry must not overflow.");
        var radial = Vector3.Normalize(sky.EyeMeters);
        Require(VolumeGroundFogProfile.TryApply(sky with { SunDirection = radial }, position, tick, 0, weather, out var day) &&
            VolumeGroundFogProfile.TryApply(sky with { SunDirection = -radial }, position, tick, 0, weather, out var night) &&
            day.GroundFog is { } dayFog && night.GroundFog is { } nightFog &&
            dayFog.Density == nightFog.Density && dayFog.ExtinctionPerMeter == nightFog.ExtinctionPerMeter &&
            dayFog.SourceRadiancePerMeter.X > nightFog.SourceRadiancePerMeter.X,
            "Presentation-only sunlight must change local lighting while retaining the same regional weather density.");
        VerifyLight();
        Require(VolumeGroundFogProfile.TryApply(sky, position, tick, 0, weather, out var regional) &&
            regional.GroundFog is not null, "Automatic fog must use the existing regional recipe.");
        // Ordinary weather must show: over 30 m of ground-level fog, at least a quarter of the view is haze.
        Require(regional.GroundFog is { } haze && 1 - Math.Exp(-haze.Density * haze.ExtinctionPerMeter.X * 30) >= .25,
            "Automatic fog is too thin to see.");
        foreach (var samplePosition in new PlanetVector[] { new(16, 4137, 16), new(4097, 0, 0), new(0, 0, -4097) })
        {
            var sampleSky = ReferenceSky.Create(samplePosition, Vector3.UnitZ, Vector3.UnitY, 1, 42, tick, 0, 0);
            sampleSky = VolumeAuroraProfile.Apply(sampleSky, 42, tick, 0, new(PreviewGroundFog: true));
            Require(VolumeGroundFogProfile.TryApply(sampleSky, samplePosition, tick, 0, weather, out var blended) &&
                blended.GroundFog is { } fog && fog.MountainHazeBlend == weather.EvaluateCloudBiome(samplePosition).Highland / 255f,
                "Fog must consume the canonical biome blend instead of replacing its provider at a midpoint.");
        }
        VerifyDawn(sky, position, weather);
        Require(VolumeGroundFogProfile.TryApply(sky, position, tick, 0, weather, out var dense, fogOverride: true) &&
            dense.GroundFog is { Density: .9f }, "Dense fog override did not reach the native medium.");
        Require(VolumeGroundFogProfile.TryApply(dense, position, tick, 0, weather, out var cleared, fogOverride: false) &&
            cleared.GroundFog is null && cleared == (dense with { GroundFog = null }),
            "Fog off must clear only local fog, retaining the actual sky, clock and optical request.");
        Require(VolumeGroundFogProfile.TryApply(cleared, position, tick, 0, weather, out var reset) &&
            reset == regional, "Fog auto must restore regional weather after an explicit override.");
        Console.WriteLine("PASS: explicit fog option, shared combinations, finite binary north request and unchanged walking policy.");
    }

    // Fog that outshines a white surface beside it looks like a lamp and washes out every shadow behind it.
    private static void VerifyLight()
    {
        for (var step = -200; step <= 200; step++)
        {
            var elevation = step / 200f;
            var (sun, air) = SunlightColor.Evaluate(elevation);
            foreach (var clouds in new[] { 0f, .5f, 1f })
            {
                var fog = VolumeGroundFogProfile.Radiance(elevation, clouds);
                var white = air + sun;
                Require(fog.X > 0 && fog.X < white.X && fog.Y < white.Y && fog.Z < white.Z, $"Fog outshines the light at height {elevation}.");
                Require(Vector3.Distance(fog, VolumeGroundFogProfile.Radiance(elevation + .005f, clouds)) < .02f, $"Fog jumps at height {elevation}.");
            }
        }
        float Bright(float elevation, float clouds) => SunlightColor.Luminance(VolumeGroundFogProfile.Radiance(elevation, clouds));
        Require(Bright(1, 0) > Bright(.1f, 0) && Bright(.1f, 0) > 2 * Bright(-.3f, 0), "Fog must follow the height of the sun.");
        Require(Bright(.5f, 1) < .8f * Bright(.5f, 0), "Fog under clouds must be darker than fog in the sun.");
    }

    // The saved clock brings the mist at sunrise. The presented sun only lights it.
    private static void VerifyDawn(RenderSky sky, PlanetVector position, ReferenceWeather weather)
    {
        foreach (var orbitDemo in new[] { false, true })
        {
            // The reference is the same weather and biome without a morning.
            var up = Vector3.Normalize(sky.EyeMeters);
            float Mist(ulong tick, RenderSky presented)
            {
                Require(VolumeGroundFogProfile.TryApply(presented, position, tick, 0, weather, out var applied, orbitDemo: orbitDemo) &&
                    applied.GroundFog is { }, "Dawn fog unavailable.");
                return applied.GroundFog!.Value.Density;
            }
            float Dawn(ulong tick)
            {
                Vector3 Sun(ulong at) => orbitDemo ? OrbitDemoPreset.SunDirection(at, 0) : ReferenceWeather.SunDirection(at);
                return ReferenceGroundMist.DawnShare(Vector3.Dot(up, Sun(tick)), Vector3.Dot(up, Sun(tick + 9_000)));
            }
            var gained = 0f;
            for (ulong tick = 0; tick < 36_000; tick += 600)
            {
                var expected = ReferenceGroundMist.TryEvaluate(-1, 0, (float)ReferenceCloudWeather.EvaluateCloudiness(
                    weather, position, tick, 0), weather.EvaluateCloudBiome(position), out var still) ? still.Density : float.NaN;
                var density = Mist(tick, sky);
                Require(Dawn(tick) == 0 ? density == expected : density >= expected, $"Ground fog at tick {tick} does not follow the morning.");
                Require(density == Mist(tick, sky with { SunDirection = -sky.SunDirection }), "A lighting preview changed the fog density.");
                gained = Math.Max(gained, density - expected);
            }
            Require(gained > .05f, "No morning gathered mist.");
        }
    }

    internal static void VerifyRestoredClock(PlanetDescriptor original, PlanetDescriptor restored,
        ulong tick, ulong restoredTick, double fraction)
    {
        var weather = new ReferenceWeather(new ReferencePlanet(original.WorldId, original.Seed));
        var resumedWeather = new ReferenceWeather(new ReferencePlanet(restored.WorldId, restored.Seed));
        var radius = original.RadiusMeters + 1;
        PlanetVector[] sites = [new(16, radius, 16), new(radius, 0, 0), new(-radius, 0, 0),
            new(0, 0, radius), new(0, 0, -radius)];
        var expected = sites.Select(site => Sample(weather, site, original.Seed, tick)).ToArray();
        Require(expected.Select(fog => fog.MountainHazeBlend).Distinct().Count() > 1,
            "The restore fixture must include distinct mountain haze blends.");

        for (var index = sites.Length - 1; index >= 0; index--)
            Require(Sample(resumedWeather, sites[index], restored.Seed, restoredTick) == expected[index],
                $"Continue changed the local fog recipe at site {index}.");
        Require(Sample(resumedWeather, sites[^1], restored.Seed, restoredTick) == expected[^1],
            "Revisiting a site changed its fog at the same saved clock.");

        GroundFogProfile Sample(ReferenceWeather source, PlanetVector site, ulong seed, ulong time)
        {
            var sky = ReferenceSky.Create(site, Vector3.UnitZ, Vector3.UnitY, 1, seed, time, fraction, 0);
            sky = VolumeAuroraProfile.Apply(sky, seed, time, fraction, new(PreviewGroundFog: true));
            if (!VolumeGroundFogProfile.TryApply(sky, site, time, fraction, source, out var applied) ||
                applied.GroundFog is not { Shape: GroundFogShape.ValleyMist } fog)
                throw new InvalidOperationException("The saved weather did not derive the Valley Mist profile.");
            return fog;
        }
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
