using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Optics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class VolumeCloudInteriorProof
{
    internal static void Run()
    {
        var defaults = VolumeAuroraOptions.Parse([]);
        var clouds = VolumeAuroraOptions.Parse(["--preview-clouds"]);
        var interior = VolumeAuroraOptions.Parse(["--preview-clouds", "--preview-cloud-interior"]);
        var fog = VolumeAuroraOptions.Parse(["--preview-ground-fog"]);
        Require(!defaults.PreviewCloudInterior && !defaults.RequiresForegroundOptics &&
            !clouds.RequiresForegroundOptics && interior.RequiresForegroundOptics && fog.RequiresForegroundOptics,
            "Foreground optics must remain exactly the fog-or-cloud-interior startup request.");
        Require(!interior.PreviewGroundFog && interior.WalkingPolicy == VolumeWalkingPolicy.None && !interior.FreeTestWorld,
            "Cloud interior changed fog, walking or save-root policy.");
        foreach (var args in new[]
        {
            new[] { "--preview-cloud-interior" },
            new[] { "--preview-cloud-layers" },
            new[] { "--preview-cloud-interior", "--preview-ground-fog" },
            new[] { "--preview-clouds", "--preview-cloud-interior", "--preview-cloud-interior" },
            new[] { "--preview-clouds", "--preview-cloud-interior", "1" },
            new[] { "--preview-clouds", "--preview-cloud-interior", "--preview-local-edit-reuse" },
            new[] { "--preview-clouds", "--preview-cloud-interior", "--preview-certified-walking", "--preview-exact-walking" },
        })
        {
            bool rejected = false;
            try { VolumeAuroraOptions.Parse(args); } catch (ArgumentException) { rejected = true; }
            Require(rejected, "Malformed or incompatible cloud-interior options accepted.");
        }
        var layered = VolumeAuroraOptions.Parse(["--preview-clouds", "--preview-cloud-layers"]);
        Require(layered.PreviewCloudLayers && layered.RequiresForegroundOptics && !clouds.PreviewCloudLayers,
            "Cloud layers must stay a separate start option and request the foreground.");
        Require(VolumeAuroraOptions.Parse(["--preview-clouds", "--preview-cloud-layers", "--preview-rain"]) == layered with { PreviewRain = true },
            "Rain must stay a separate start option.");
        bool dryRain = false;
        try { VolumeAuroraOptions.Parse(["--preview-clouds", "--preview-rain"]); } catch (ArgumentException) { dryRain = true; }
        Require(dryRain, "Rain without cloud layers was accepted.");
        bool invalidManual = false;
        try { new VolumeAuroraOptions(PreviewCloudInterior: true).RequireHostMode(false); }
        catch (InvalidOperationException) { invalidManual = true; }
        Require(invalidManual, "Manual options bypassed the cloud prerequisite.");
        var combined = VolumeAuroraOptions.Parse(["--free-test-world", "--preview-clouds", "--preview-cloud-interior",
            "--preview-cloud-shape-only", "--preview-ground-fog", "--preview-tree-cutouts", "--preview-prop-mips",
            "--preview-bark-brown", "--preview-local-edit-reuse"]);
        combined.RequireHostMode(true);
        Require(combined.PreviewGroundFog && combined.PreviewCloudInterior && combined.RequiresForegroundOptics &&
            combined.PreviewLocalEditReuse && combined.PreviewBarkBrown, "Combined visual options were lost.");

        var position = new PlanetVector(16, 4137, 16);
        const ulong tick = 12345;
        var basis = ReferenceSky.Create(position, Vector3.UnitZ, Vector3.UnitY, 1, 42, tick, .5, 0);
        var oldSky = VolumeAuroraProfile.Apply(basis, 42, tick, .5, clouds);
        var newSky = VolumeAuroraProfile.Apply(basis, 42, tick, .5, interior);
        Require(oldSky.Optical is { VolumeForeground: false } && newSky.Optical is { VolumeForeground: true, ClearDepthIsSky: true } &&
            newSky == (oldSky with { Optical = newSky.Optical }) && newSky.GroundFog is null,
            "Cloud interior must change only the requested optical path, without inventing fog or changing sky time.");
        var planet = new ReferencePlanet(new Guid("8a11e630-9070-4fc7-b38b-44131254ca04"), 42);
        var weather = new ReferenceWeather(planet);
        Require(VolumeCloudProfile.TryApply(newSky, 42, tick, .5,
            (float)weather.EvaluateCloudiness(position, tick, .5), weather.EvaluateCloudBiome(position),
            CloudLightDensityQuality.Full, out var actual) && actual.GroundFog is null &&
            actual.Clouds is not null && actual.Optical is { VolumeForeground: true },
            "Actual regional clouds must reach the foreground request without a ground-fog request.");
        Require(oldSky.Optical is { Quality: RenderOpticalQuality.ReducedClouds } && newSky.Optical is { Quality: RenderOpticalQuality.ReducedClouds } &&
            VolumeAuroraProfile.Apply(basis, 42, tick, .5, clouds with { PreviewCloudShapeOnly = true }).Optical is { Quality: RenderOpticalQuality.ReducedClouds } &&
            VolumeAuroraProfile.Apply(basis, 42, tick, .5, layered).Optical is { Quality: RenderOpticalQuality.TemporalCloudLayers } &&
            VolumeAuroraProfile.Apply(basis, 42, tick, .5, new()).Optical is { Quality: RenderOpticalQuality.FullResolution128 },
            "Each kind of clouds needs its own fast level, and a sky without clouds keeps the full one.");
        // The layers replace the single cloud, at every hour and on the flight route as well.
        foreach (var hour in new ulong[] { 0, 9_000, 18_000, 27_000 })
        {
            var time = ReferenceSky.Create(position, Vector3.UnitZ, Vector3.UnitY, 1, 42, hour, 0, 0);
            var request = VolumeAuroraProfile.Apply(time, 42, hour, 0, layered);
            var stack = VolumeExploration.PrepareFlightCaptureSky(request, position, 42, (hour, 0), (hour, 0), weather, layered, null);
            Require(stack.Clouds is null && stack.CloudLayers is { } layers && layers.TopAltitudeMeters < 160 &&
                stack.CloudLighting is { } light && light.SunDirection == Vector3.Normalize(stack.SunDirection) &&
                (hour != 27_000 || light.SunRadiance == Vector3.Zero && light.SkyRadiance.X < .2f),
                $"Cloud layers missing or lit wrongly at tick {hour}.");
        }
        var status = VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.ReadyRasterForeground, true, interior);
        Require(status.Contains("cloud prefix coverage may be partial", StringComparison.Ordinal) &&
            !status.Contains("terrain fog", StringComparison.Ordinal), "Cloud-only HUD invented terrain fog coverage.");
        Require(VolumeAuroraProfile.FormatStatus(D3D12OpticalStatus.ReadyRasterForeground, true, fog)
            .Contains("terrain fog coverage may be partial", StringComparison.Ordinal), "Existing fog status changed.");
        Console.WriteLine("PASS: default-off cloud interior routing, option guards, regional cloud-only profile and truthful partial-coverage status; no native admission claimed.");
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}