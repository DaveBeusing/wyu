using Groundwork.Voxels;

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
        foreach (var args in new[] { new[] { "--preview-ground-fog", "--preview-ground-fog" }, new[] { "--preview-ground-fog", "1" } })
        {
            bool rejected = false;
            try { VolumeAuroraOptions.Parse(args); } catch (ArgumentException) { rejected = true; }
            Require(rejected, "Malformed fog options accepted.");
        }
        Require(VolumeGroundFogProfile.TryFootprint(new(16, 4137, 16), 4096, out var request), "North request unavailable.");
        Require((double)(float)request.MinimumU == request.MinimumU && (double)(float)request.MaximumV == request.MaximumV,
            "Chart endpoints must be exactly representable.");
        Require(!VolumeGroundFogProfile.TryFootprint(new(4096, 0, 0), 4096, out _) &&
            !VolumeGroundFogProfile.TryFootprint(new(double.NaN, 4096, 0), 4096, out _), "Unsupported chart must remain missing.");
        Console.WriteLine("PASS: explicit fog option, shared combinations, finite binary north request and unchanged walking policy.");
    }
    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
