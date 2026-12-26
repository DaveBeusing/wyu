using Groundwork.Voxels;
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
        var reuseFog = VolumeAuroraOptions.Parse(["--free-test-world", "--preview-local-edit-reuse", "--preview-ground-fog"]);
        Require(reuseFog.PreviewLocalEditReuse && reuseFog.PreviewGroundFog && reuseFog.FreeTestWorld,
            "Fog and local-edit reuse options must survive their shared named-argument integration.");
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
        Require(VolumeGroundFogProfile.TryApply(sky, position, tick, 0, weather, out var dense, fogOverride: true) &&
            dense.GroundFog is { Density: .9f }, "Dense fog override did not reach the native medium.");
        Require(VolumeGroundFogProfile.TryApply(dense, position, tick, 0, weather, out var cleared, fogOverride: false) &&
            cleared.GroundFog is null && cleared == (dense with { GroundFog = null }),
            "Fog off must clear only local fog, retaining the actual sky, clock and optical request.");
        Require(VolumeGroundFogProfile.TryApply(cleared, position, tick, 0, weather, out var reset) &&
            reset == regional, "Fog auto must restore regional weather after an explicit override.");
        Console.WriteLine("PASS: explicit fog option, shared combinations, finite binary north request and unchanged walking policy.");
    }
    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
