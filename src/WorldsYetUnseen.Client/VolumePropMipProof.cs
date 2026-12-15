using Groundwork.Rendering;

namespace WorldsYetUnseen.Client;

// CPU-only startup/recipe proof. No environment selectors, device, world or save are created.
internal static class VolumePropMipProof
{
    internal static void Verify(RenderSky sky, ulong seed, ulong tick, double fraction)
    {
        Require(!VolumeAuroraOptions.Parse([]).PreviewPropMips &&
            !VolumeAuroraOptions.Parse(["--preview-tree-cutouts"]).PreviewPropMips,
            "Prop mip filtering must be an explicit startup option.");
        Require(!VolumeAuroraOptions.Parse([]).PreviewBarkBrown, "Brown bark must default off.");
        var brown = VolumeAuroraOptions.Parse(["--preview-bark-brown", "--preview-tree-cutouts", "--preview-prop-mips"]);
        Require(brown.PreviewBarkBrown && brown.PreviewPropMips && brown.PreviewTreeCutouts,
            "Brown bark lost its explicit compatible material selection.");
        foreach (var malformed in new[] { new[] { "--preview-bark-brown" },
            new[] { "--preview-tree-cutouts", "--preview-bark-brown", "--preview-bark-brown" },
            new[] { "--preview-tree-cutouts", "--preview-bark-brown", "1" } })
        {
            bool rejected = false;
            try { VolumeAuroraOptions.Parse(malformed); } catch (ArgumentException) { rejected = true; }
            Require(rejected, "Malformed or unscoped brown bark selection accepted.");
        }
        var selected = VolumeAuroraOptions.Parse(["--preview-prop-mips", "--preview-tree-cutouts"]);
        Require(selected.PreviewPropMips && selected.PreviewTreeCutouts && selected ==
            VolumeAuroraOptions.Parse(["--preview-tree-cutouts", "--preview-prop-mips"]),
            "Filtered tree selection depends on argument ordering.");
        Require(VolumeTreeMaterialPreview.IsRequested(["--volume-aurora", "--preview-prop-mips", "--preview-tree-cutouts"]),
            "The existing explicit world tree-material route must admit the filtered preview.");
        Require(!VolumeTreeMaterialPreview.IsRequested(["--preview-prop-mips", "--preview-tree-cutouts"]) &&
            !VolumeTreeMaterialPreview.IsRequested(["--spatial-audio-preview", "--preview-prop-mips", "--preview-tree-cutouts"]) &&
            !VolumeTreeMaterialPreview.IsRequested(["--tree-cutout-preview", "--preview-prop-mips"]),
            "Filtered preview escaped its existing volume Aurora startup route.");
        foreach (var invalid in new[] {
            new[] { "--preview-prop-mips" },
            new[] { "--preview-prop-mips", "--preview-clouds" },
            new[] { "--preview-tree-cutouts", "--preview-prop-mips", "--preview-prop-mips" },
            new[] { "--preview-tree-cutouts", "--preview-prop-mips", "1" },
            new[] { "--preview-tree-cutouts", "--preview-prop-mips=1" },
            new[] { "--preview-tree-cutouts", "--preview-prop-mips", "--unknown" } })
        {
            bool rejected = false;
            try { VolumeAuroraOptions.Parse(invalid); } catch (ArgumentException) { rejected = true; }
            Require(rejected, "Malformed or missing-dependency filtered preview was accepted.");
        }
        bool invalidTyped = false;
        try { new VolumeAuroraOptions(PreviewPropMips: true).RequireHostMode(false); }
        catch (InvalidOperationException) { invalidTyped = true; }
        Require(invalidTyped, "Typed startup options bypassed the tree dependency.");
        string[] existing = ["--preview-tree-cutouts", "--preview-clouds", "--preview-cloud-shape-only",
            "--preview-night", "--sky-view", "--free-test-world", "--preview-certified-walking",
            "--preview-activity", "0.6", "--continue", "13790000000000000000000000000001"];
        var baseline = VolumeAuroraOptions.Parse(existing);
        var filtered = VolumeAuroraOptions.Parse(["--preview-prop-mips", .. existing]);
        Require((filtered with { PreviewPropMips = false }) == baseline,
            "Filtered startup changed existing clock/presentation/world options.");
        filtered.RequireHostMode(true); baseline.RequireHostMode(true);
        Require(filtered.WalkingPolicy == baseline.WalkingPolicy &&
            filtered.SelectSaveRoot("ordinary-root", "test-root") == baseline.SelectSaveRoot("ordinary-root", "test-root"),
            "Filtered materials changed the existing walking or root selection policy.");
        Require(VolumeAuroraProfile.Apply(sky, seed, tick, fraction, filtered) ==
            VolumeAuroraProfile.Apply(sky, seed, tick, fraction, baseline),
            "Texture filtering changed the actual saved-clock sky/Aurora recipe.");
        Console.WriteLine("PASS: explicit filtered tree startup, dependency rejection, scoped routing and unchanged clock/root/walking policies.");
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
