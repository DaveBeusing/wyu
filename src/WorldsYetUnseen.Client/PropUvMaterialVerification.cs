using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using Groundwork.Rendering;
using Groundwork.Rendering.Assets;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;

namespace WorldsYetUnseen.Client;

internal static class PropUvMaterialVerification
{
    internal static void Run()
    {
        Require(!PropUvMaterials.Select(null, true, true, false) && !PropUvMaterials.Select("on", true, true, false) &&
            !PropUvMaterials.Select("1", false, true, false) && !PropUvMaterials.Select("1", true, false, false) &&
            !PropUvMaterials.Select("1", true, true, true) && PropUvMaterials.Select("1", true, true, false),
            "Prop UV materials require the exact opt-in and compatible Orbit PBR/Boulder/cooked selectors.");
        for (int lod = 0; lod < 2; lod++)
        {
            var source = OrbitDemoPreset.LoadUnmappedBoulder(lod);
            var generated = PropUvMaterials.Boulder(lod);
            Require(ReferenceEquals(generated, PropUvMaterials.Boulder(lod)), "Generated prop UV assets must be cached.");
            var attributes = generated.Attributes ?? throw new InvalidOperationException("Generated prop attributes are absent.");
            Require(attributes.VertexCount == generated.Mesh.Positions.Length &&
                attributes.Normals.Length == attributes.VertexCount && attributes.TexCoord0.Length == attributes.VertexCount &&
                attributes.Tangents.Length == attributes.VertexCount, "Generated prop attributes are incomplete.");
            Require(generated.Mesh.Indices.Length == source.Mesh.Indices.Length &&
                generated.Mesh.Positions.Length == source.Mesh.Indices.Length &&
                generated.GeometrySha256 != source.GeometrySha256, "Generated prop topology must preserve triangles with chart-local corners.");
            long upload = generated.Mesh.Positions.Length * (16L + 36) + generated.Mesh.Indices.Length * 4L;
            Require(upload < D3D12PropCells.MaximumUploadBytes - 16 * ReferenceProps.RenderCellCapacity * ReferenceProps.RenderInstancesPerCell,
                "Generated prop mesh exceeds the existing whole-mesh upload slice.");
            for (int vertex = 0; vertex < generated.Mesh.Positions.Length; vertex++)
            {
                Require(generated.Mesh.Indices[vertex] == vertex && generated.Mesh.Positions[vertex] ==
                    source.Mesh.Positions[(int)source.Mesh.Indices[vertex]], "Generated UV mapping changed triangle positions or winding.");
                var tangent = attributes.Tangents[vertex];
                Require(MaterialTangentBasis.TryCreate(attributes.Normals[vertex], new(tangent.X, tangent.Y, tangent.Z), tangent.W, out var basis) &&
                    MathF.Abs(Vector3.Dot(basis.Normal, basis.Tangent)) < 1e-5f &&
                    float.IsFinite(attributes.TexCoord0[vertex].LengthSquared()), "Generated prop UV tangent basis is invalid.");
            }
            for (int first = 0; first < generated.Mesh.Positions.Length; first += 3)
            {
                var edge1 = attributes.TexCoord0[first + 1] - attributes.TexCoord0[first];
                var edge2 = attributes.TexCoord0[first + 2] - attributes.TexCoord0[first];
                Require(edge1.X * edge2.Y - edge1.Y * edge2.X != 0, "Generated prop UV triangle is degenerate.");
            }
            var repeated = PropUvMaterials.Generate(source, lod == 0 ? 2500 : 500);
            Require(generated.GeometrySha256 == repeated.GeometrySha256 && attributes.SourceSha256 == repeated.Attributes!.SourceSha256,
                "Generated prop mapping must have deterministic geometry and attribute identities.");
        }
        var malformed = new byte[16 + 3 * 36];
        "GWVA"u8.CopyTo(malformed);
        BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(8), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(malformed.AsSpan(12), 7);
        Require(CookedVertexAttributesReader.Read(malformed, Convert.ToHexStringLower(SHA256.HashData(malformed)),
            3, new(malformed.Length, malformed.Length, 3), out _) == CookedAssetReadError.InvalidData,
            "Complete attribute flags must not admit zero normals or tangents.");
        var near = PropUvMaterials.Boulder(0);
        var far = PropUvMaterials.Boulder(1);
        var asset = new D3D12PropAsset(new(OrbitDemoPreset.BoulderModel, PropUvMaterials.MaterialKey, 1.35f, 128, 18, 23),
            near.Mesh, far.Mesh) { NearAttributes = near.Attributes, FarAttributes = far.Attributes };
        const uint stoneBaseColor = 0xff8d8e99;
        Require(PropUvMaterials.InstanceTint(asset, stoneBaseColor) == uint.MaxValue,
            "An attributed Boulder must sample Rock 01 albedo without multiplying the old stone base color.");
        Require(PropUvMaterials.InstanceTint(asset with { NearAttributes = null, FarAttributes = null }, stoneBaseColor) == stoneBaseColor &&
            PropUvMaterials.InstanceTint(asset with { FarAttributes = null }, stoneBaseColor) == stoneBaseColor &&
            PropUvMaterials.InstanceTint(asset with { NearAttributes = null }, stoneBaseColor) == stoneBaseColor &&
            PropUvMaterials.InstanceTint(asset with { Model = new(3, PropUvMaterials.MaterialKey, 1.35f, 128, 18, 23) }, stoneBaseColor) == stoneBaseColor &&
            PropUvMaterials.InstanceTint(asset with { Model = new(OrbitDemoPreset.BoulderModel, 65538, 1.35f, 128, 18, 23) }, stoneBaseColor) == stoneBaseColor,
            "Legacy, incomplete and other prop models must retain their original instance tint.");
        var descriptor = new PbrMaterialDescriptor(Vector3.One, 0, .8f, 1, Vector3.Zero, 1);
        var palette = new PropMaterialPalette(1, [new(0, descriptor), new(65537, descriptor), new(uint.MaxValue, descriptor)]);
        Require(ReferenceEquals(descriptor, palette.Resolve(0)) && ReferenceEquals(descriptor, palette.Resolve(65537)) &&
            ReferenceEquals(descriptor, palette.Resolve(uint.MaxValue)) && ReferenceEquals(PropMaterialPalette.MissingMaterial, palette.Resolve(1)),
            "Prop material keys must preserve their full unsigned domain.");
        var bad = new CookedStaticMesh(RenderMesh.Create([Vector3.Zero, Vector3.UnitX, Vector3.UnitX], [0, 1, 2]), descriptor, new('0', 64));
        ExpectRejected(() => PropUvMaterials.Generate(bad, 1));
        ExpectRejected(() => PropUvMaterials.Generate(OrbitDemoPreset.LoadUnmappedBoulder(0), 1));
        Console.WriteLine("PASS: opt-in prop UV mapping v2, both checked LOD bases, deterministic identities, full uint materials and bounded rejection.");
        ReferenceStonesVerification.Run();
        ReferenceFoliageVerification.Run();
    }

    private static void ExpectRejected(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Malformed prop UV mapping was accepted.");
    }
    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
