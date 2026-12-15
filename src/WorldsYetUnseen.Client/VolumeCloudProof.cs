using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.Optics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class VolumeCloudProof
{
    internal static void Run()
    {
        var options = VolumeAuroraOptions.Parse([]);
        Require(VolumeCloudProfile.FormatConsoleStatus(null, true).Contains("unavailable", StringComparison.Ordinal), "Other modes reported cloud availability.");
        Require(VolumeCloudProfile.FormatConsoleStatus(options, true).StartsWith("Clouds: off", StringComparison.Ordinal), "Disabled preview reported a request.");
        var requested = options with { PreviewClouds = true };
        foreach (var shapeOnly in new[] { false, true })
        foreach (var skyEnabled in new[] { false, true })
        {
            var status = VolumeCloudProfile.FormatConsoleStatus(requested with { PreviewCloudShapeOnly = shapeOnly }, skyEnabled);
            Require(status.Contains(shapeOnly ? "shape-only light" : "full light", StringComparison.Ordinal) &&
                status.Contains(skyEnabled ? "requested" : "sky off", StringComparison.Ordinal) &&
                status.Contains("optical HUD for actual admission", StringComparison.Ordinal) &&
                !status.Contains("certified", StringComparison.Ordinal) && !status.Contains("rendered", StringComparison.Ordinal),
                "Read-only cloud status inferred native admission from flags.");
        }
        foreach (var value in new[] { "on", "off", "auto", "invalid" })
            Require(VolumeCloudProfile.FormatConsoleStatus(requested, true, value).StartsWith("Usage: render clouds (read-only", StringComparison.Ordinal),
                "Cloud console accepted a runtime toggle.");
        Require(!options.PreviewClouds && !options.PreviewCloudShapeOnly, "Clouds must remain opt-in.");
        Require(VolumeAuroraOptions.Parse(["--preview-cloud-shape-only", "--preview-clouds"]) ==
            VolumeAuroraOptions.Parse(["--preview-clouds", "--preview-cloud-shape-only"]), "Cloud options depend on order.");
        foreach (var args in new[] { new[] { "--preview-clouds", "--preview-clouds" },
            new[] { "--preview-clouds", "1" }, new[] { "--preview-cloud-shape-only" },
            new[] { "--preview-clouds", "--preview-cloud-shape-only", "--preview-cloud-shape-only" } })
        {
            bool rejected = false;
            try { VolumeAuroraOptions.Parse(args); } catch (ArgumentException) { rejected = true; }
            Require(rejected, "Invalid cloud preview options accepted.");
        }
        var planet = new ReferencePlanet(Guid.Parse("9d4db206-c923-47d3-b9e3-1c341c244f02"), 42);
        var weather = new ReferenceWeather(planet);
        var point = new PlanetVector(16, 4100, 16);
        const ulong tick = 12345; const double fraction = .5;
        var sky = ReferenceSky.Create(point, Vector3.UnitZ, Vector3.UnitY, 1, 42, tick, fraction, 0);
        sky = VolumeAuroraProfile.Apply(sky, 42, tick, fraction, options with { PreviewActivity = 0 });
        float cloudiness = (float)weather.EvaluateCloudiness(point, tick, fraction);
        var biome = weather.EvaluateCloudBiome(point);
        VerifyPresentationClockEndpoint(sky, weather, point, biome);
        Require(VolumeCloudProfile.TryApply(sky, 42, tick, fraction, cloudiness, biome, CloudLightDensityQuality.Full, out var a), "Valid cloud adapter rejected.");
        Require(VolumeCloudProfile.ValidSky(a) && a.Clouds is { FormationWeights: not null, AdvectionOffsetCells: not null } &&
            a.Aurora == sky.Aurora && a.Optical is { VolumeSky: true, ReferenceBody: false }, "Clouds changed Aurora or admission profile.");
        Require(a.CloudLighting is { LightSampleCount: 4 } && a.Clouds!.Value.IsValid(sky.PlanetRadiusMeters), "Invalid bounded cloud/light profile.");
        Require(VolumeCloudProfile.TryApply(sky, 42, tick, fraction, cloudiness, biome, CloudLightDensityQuality.Full, out var repeated) && a == repeated, "Saved clock cloud recipe changed.");
        var night = sky with { SunDirection = -sky.SunDirection };
        Require(VolumeCloudProfile.TryApply(night, 42, tick, fraction, cloudiness, biome, CloudLightDensityQuality.ShapeOnly, out var dark) &&
            dark.Clouds == a.Clouds && dark.CloudLighting != a.CloudLighting, "Lighting replaced cloud identity/phase.");
        Require(VolumeCloudProfile.TryApply(sky, 42, tick, fraction, 0, biome, CloudLightDensityQuality.Full, out var zero) &&
            zero.Clouds is { Coverage: 0 }, "Zero weather must retain requested cloud transport.");
        Require(!VolumeCloudProfile.TryApply(sky, 42, tick, double.NaN, cloudiness, biome, CloudLightDensityQuality.Full, out _) &&
            !VolumeCloudProfile.TryApply(sky, 42, tick, fraction, float.NaN, biome, CloudLightDensityQuality.Full, out _) &&
            !VolumeCloudProfile.TryApply(sky, 42, tick, fraction, cloudiness, biome, (CloudLightDensityQuality)99, out _), "Invalid cloud inputs accepted.");
        Require(!VolumeCloudProfile.TryApply(sky with { Optical = new(1) { ReferenceBody = true } }, 42, tick, fraction,
            cloudiness, biome, CloudLightDensityQuality.Full, out _), "ReferenceBody authority inherited.");
        Require((float)weather.EvaluateCloudiness(point, tick, fraction) == cloudiness, "Adapter mutated weather.");
        foreach (var invalid in new[] { new PlanetVector(double.NaN, 0, 0), new PlanetVector(0, 0, 0), new PlanetVector(1e9, 0, 0) })
        {
            bool rejected = false;
            try { weather.EvaluateCloudBiome(invalid); } catch (ArgumentOutOfRangeException) { rejected = true; }
            Require(rejected, "Unbounded canonical cloud biome position accepted.");
        }
    }
    private static void VerifyPresentationClockEndpoint(RenderSky sky, ReferenceWeather weather,
        PlanetVector point, ReferenceBiomeBlend biome)
    {
        // Reproduce the actual startup interpolation clamp after 50ms of preparation.
        var clamped = Math.Clamp(.05 * 60, 0, 1);
        Require(clamped == 1, "Camera endpoint reproduction failed.");
        bool strictRejected = false;
        try { weather.EvaluateCloudiness(point, 59, clamped); }
        catch (ArgumentOutOfRangeException) { strictRejected = true; }
        Require(strictRejected, "Weather's canonical fraction guard was weakened.");
        foreach (var originalTick in new[] { 59UL, 35_999UL, ReferenceCloudWeather.AdvectionPeriodTicks - 1, ulong.MaxValue - 1 })
        {
            Require(VolumeCloudProfile.TryNormalizePresentationClock(originalTick, clamped, out var carriedTick, out var carriedFraction) &&
                carriedTick == originalTick + 1 && carriedFraction == 0, "Inclusive camera endpoint was not canonicalized.");
            var density = (float)weather.EvaluateCloudiness(point, carriedTick, carriedFraction);
            Require(VolumeCloudProfile.TryApply(sky, 42, carriedTick, carriedFraction, density, biome,
                CloudLightDensityQuality.Full, out var carried), "Carried camera clock failed cloud admission.");
            Require(VolumeCloudProfile.TryApply(sky, 42, originalTick + 1, 0,
                (float)weather.EvaluateCloudiness(point, originalTick + 1, 0), biome,
                CloudLightDensityQuality.Full, out var expected) && carried.Clouds == expected.Clouds,
                "Clock carry changed cloud weather identity or animation phase.");
        }
        Require(VolumeCloudProfile.TryNormalizePresentationClock(123, .5, out var sameTick, out var sameFraction) &&
            sameTick == 123 && sameFraction == .5, "Ordinary interpolation changed.");
        Require(!VolumeCloudProfile.TryNormalizePresentationClock(ulong.MaxValue, 1, out _, out _),
            "Unrepresentable successor wrapped the saved clock.");
        foreach (var fraction in new[] { double.NaN, double.PositiveInfinity, -.01, 1.01 })
            Require(!VolumeCloudProfile.TryNormalizePresentationClock(0, fraction, out _, out _), "Invalid clock endpoint accepted.");
    }

    // Reuses the existing checkpoint codec proof's decoded seed/tick. This is a CPU recipe
    // roundtrip and canonical coordinate reconstruction, not an installed Save/Continue journey.
    internal static void VerifyRestoredClock(PlanetDescriptor original, PlanetDescriptor restored,
        ulong originalTick, ulong restoredTick, double fraction, RenderSky sky)
    {
        var point = new PlanetVector(sky.EyeMeters.X, sky.EyeMeters.Y, sky.EyeMeters.Z);
        var originalWeather = new ReferenceWeather(new ReferencePlanet(original.WorldId, original.Seed));
        var restoredWeather = new ReferenceWeather(new ReferencePlanet(restored.WorldId, restored.Seed));
        var origin = new PlanetVector(256, 4096, -256);
        var local = new PlanetVector(point.X - origin.X, point.Y - origin.Y, point.Z - origin.Z);
        var reconstructed = new PlanetVector(origin.X + local.X, origin.Y + local.Y, origin.Z + local.Z);
        Require(reconstructed == point, "Canonical cloud footprint changed during coordinate reconstruction.");
        Require(VolumeCloudProfile.TryApply(sky, original.Seed, originalTick, fraction,
            (float)originalWeather.EvaluateCloudiness(point, originalTick, fraction), originalWeather.EvaluateCloudBiome(point),
            CloudLightDensityQuality.Full, out var before), "Original saved-clock cloud recipe rejected.");
        Require(VolumeCloudProfile.TryApply(sky, restored.Seed, restoredTick, fraction,
            (float)restoredWeather.EvaluateCloudiness(reconstructed, restoredTick, fraction), restoredWeather.EvaluateCloudBiome(reconstructed),
            CloudLightDensityQuality.Full, out var after), "Decoded saved-clock cloud recipe rejected.");
        Require(before.Clouds == after.Clouds && before.CloudLighting == after.CloudLighting,
            "Decoded checkpoint clock/seed changed cloud recipe or canonical phase.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
