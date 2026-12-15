using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

// Associations follow the lifetime of already loaded meshes, not a process-wide
// inventory. A world projects only its actual immutable decorative bindings.
internal static class WorldInspectionAssetCatalog
{
    private static readonly ConditionalWeakTable<RenderMesh, WorldInspectionAsset> Entries = new();
    internal static void Record(RenderMesh mesh, WorldInspectionAsset metadata) => Entries.GetValue(mesh, _ => metadata);
    internal static void Copy(RenderMesh source, RenderMesh target)
    {
        if (Entries.TryGetValue(source, out var metadata)) Record(target, metadata);
    }

    internal static WorldInspectionAssets Read(ReadOnlySpan<D3D12PropAsset> bindings)
    {
        if (bindings.Length > 16) return new("metadata-limit", [], null);
        var known = new Dictionary<string, WorldInspectionAsset>(StringComparer.Ordinal);
        var missing = false;
        foreach (var binding in bindings)
        {
            Add(binding.Near); Add(binding.Far);
        }
        if (known.Count > 16) return new("metadata-limit", [], bindings.Length);
        return known.Count == 0 ? new("unavailable", [], bindings.Length) :
            new(missing ? "partial" : "available", known.Values.OrderBy(x => x.ManifestSha256, StringComparer.Ordinal).ToImmutableArray(), bindings.Length);
        void Add(RenderMesh mesh)
        {
            if (mesh is not null && Entries.TryGetValue(mesh, out var metadata)) known.TryAdd(metadata.ManifestSha256, metadata);
            else missing = true;
        }
    }

    internal static string Describe(WorldInspectionAssets snapshot)
    {
        if (snapshot.Entries.IsEmpty) return $"Current decorative manifest metadata {snapshot.State}.\nInspection does not load asset bundles.";
        return string.Join('\n', snapshot.Entries.Take(4).Select(asset =>
            $"Manifest {asset.ManifestSha256[..16]}\nGeometry {asset.GeometrySha256[..16]} · {asset.Triangles} triangles\nAttributes {(asset.VertexAttributes ? "yes" : "no")} · maps {asset.TextureMaps}")) +
            $"\nScope: current decorative bindings ({snapshot.State})." +
            (snapshot.Entries.Length > 4 ? $"\nAll {snapshot.Entries.Length} manifests are in fixture export." : "");
    }
}
