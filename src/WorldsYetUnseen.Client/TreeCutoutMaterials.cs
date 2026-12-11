using Groundwork.Rendering.Materials;

namespace WorldsYetUnseen.Client;

/// <summary>Startup-only selection of the existing tree slot's optional alpha-test recipe.</summary>
internal static class TreeCutoutMaterials
{
    static TreeCutoutMaterials() { }
    internal const float Cutoff = .5f;
    internal static readonly bool Requested = Environment.GetEnvironmentVariable("WYU_TREE_CUTOUT_MATERIALS") == "1";
    internal static readonly bool Enabled = Select(Environment.GetEnvironmentVariable("WYU_TREE_CUTOUT_MATERIALS"),
        PropUvMaterials.Enabled, TreeUvMaterials.Enabled);
    internal static bool Select(string? requested, bool propUv, bool treeUv) => requested == "1" && propUv && treeUv;
    internal static PropMaterialPaletteEntry PaletteEntry() => new(TreeUvMaterials.MaterialKey, TreeAtlas.Descriptor())
    { AlphaMaskCutoff = Enabled ? Cutoff : null };
}
