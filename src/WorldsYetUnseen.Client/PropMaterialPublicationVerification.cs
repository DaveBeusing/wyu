using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal static class PropMaterialPublicationVerification
{
    internal static void Run()
    {
        Verify(false);
        Verify(true);
        Require(OrbitTerrainMaterials.MapCount == (PropUvMaterials.Enabled ? 9 : 6),
            "Startup material target count must preserve the default six and explicit UV nine.");
        Console.WriteLine("PASS: six/nine shared material targets, atomic revisions, numeric toggle, pressure preservation and domain isolation.");
    }

    private static void Verify(bool uv)
    {
        var materials = OrbitTerrainMaterials.LoadWithPropMaterials(uv);
        var targets = materials.Targets.ToArray();
        Require(targets.Length == (uv ? 9 : 6) && targets.Count(target => target.Slot.IsProp) == (uv ? 3 : 0),
            "Unexpected terrain/prop texture target count.");
        Require(targets.Select(target => target.Slot).Distinct().Count() == targets.Length,
            "Prop and terrain material domains must never alias.");
        Require(uv ? materials.PropPalette?.Resolve(PropUvMaterials.MaterialKey) is { Metallic: 0, Roughness: .8f } :
            materials.PropPalette is null, "The mapped rock must use its declared nonmetallic material, not the geometry wrapper's glTF default.");
        if (uv)
            Require(targets.Where(target => target.Slot.IsProp).All(target =>
                target.Slot.PropMaterial == PropUvMaterials.MaterialKey && target.Slot.Material == 0),
                "Prop map targets must use the canonical full-width domain adapter.");
        var stream = materials.CreateStream(pressure: true);
        var view = new D3D12TextureView(Guid.NewGuid(), new(1, 1, PlanetLocalFrame.Create(default)), 1, 1);
        Require(materials.Publish(stream, view, false, null, true) == OrbitTerrainMaterials.Scheduling.Retry,
            "The complete appearance must schedule its bounded first-use maps.");
        var initial = stream.ReadUsage();
        Require(initial.Handoffs == targets.Length && initial.Descriptors == targets.Length && initial.Workers == 0,
            "Every ready map must retain exactly one charged descriptor and handoff.");
        Require(materials.Publish(stream, view, false, null, true) == OrbitTerrainMaterials.Scheduling.Retry &&
            stream.ReadUsage() == initial, "Repeated preparation must coalesce the exact same targets.");
        var extra = new D3D12TextureTarget(new(ushort.MaxValue, MaterialTextureSemantic.BaseColor), 1,
            targets[0].Reference);
        Require(materials.PublishPressureTarget(stream, view, extra) && stream.ReadUsage() == initial &&
            materials.Publish(stream, view, false, null, true) == OrbitTerrainMaterials.Scheduling.Retry &&
            stream.ReadUsage() == initial, "Independent pressure publication must preserve every prop and terrain target.");
        Require(materials.PublishPressureTarget(stream, view, null) && stream.ReadUsage() == initial,
            "Removing independent pressure must preserve all production materials.");
        Require(materials.PublishPalette(stream, view, materials.CreatePalette(4, false), false),
            "A numeric appearance cut must atomically disable both texture domains.");
        Require(stream.ReadUsage() == default, "Unsubmitted ready maps must return their credits on numeric replacement.");
        Require(materials.Publish(stream, view, false, materials.CreatePalette(5, true), true) == OrbitTerrainMaterials.Scheduling.Retry &&
            stream.ReadUsage() == initial, "Re-enabling maps must restore the bounded complete cut.");
        Require(!materials.PublishPalette(stream, view, materials.CreatePalette(4, false), false) &&
            stream.ReadUsage() == initial, "A stale appearance cannot erase the current terrain/prop cut.");
        Require(!materials.PublishPalette(stream, view with { World = Guid.NewGuid() }, null, true),
            "An unrelated world must not inherit texture authority.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
