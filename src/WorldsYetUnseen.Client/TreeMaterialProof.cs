using System.Numerics;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;

namespace WorldsYetUnseen.Client;

/// <summary>CPU-only proof entry for the opt-in opaque tree atlas and bounded layered LOD geometry.</summary>
public static class TreeMaterialProof
{
    public static void Run()
    {
        SkyPixels.VerifyMaterialCaptureGeometry();
        GameHost.VerifyMaterialLightingFixtureContract();
        Require(!TreeUvMaterials.Select(null, true) && !TreeUvMaterials.Select("on", true) &&
            !TreeUvMaterials.Select("1", false) && TreeUvMaterials.Select("1", true), "Tree opt-in admission changed.");
        for (int lod = 0; lod < 2; lod++)
        {
            int sides = lod == 0 ? 7 : 4;
            var original = ReferenceProps.UnmappedTree(sides);
            VerifyCrownGeometry(original, sides);
            var generated = TreeUvMaterials.Tree(lod);
            var repeated = TreeUvMaterials.Generate(original, sides);
            var attrs = generated.Attributes ?? throw new InvalidOperationException("Tree attributes are missing.");
            Require(ReferenceEquals(generated, TreeUvMaterials.Tree(lod)) && attrs.VertexCount == generated.Mesh.Positions.Length &&
                attrs.Normals.Length == attrs.VertexCount && attrs.TexCoord0.Length == attrs.VertexCount &&
                attrs.Tangents.Length == attrs.VertexCount && original.Indices.Length == generated.Mesh.Indices.Length,
                "Tree attributes or cached geometry are incomplete.");
            Require(attrs.SourceSha256 == repeated.Attributes!.SourceSha256 && generated.GeometrySha256 == repeated.GeometrySha256,
                "Tree geometry/attribute hashes are not deterministic.");
            for (int vertex = 0; vertex < attrs.VertexCount; vertex++)
            {
                Require(generated.Mesh.Indices[vertex] == vertex && generated.Mesh.Positions[vertex] ==
                    original.Positions[(int)original.Indices[vertex]], "Tree atlas changed triangle positions/winding/LOD bounds.");
                var uv = attrs.TexCoord0[vertex]; var tangent = attrs.Tangents[vertex];
                Require(uv.X >= .0625f && uv.X <= .9375f && uv.Y >= .0625f && uv.Y <= .9375f &&
                    (vertex < sides * 3 ? uv.X <= .4375f : uv.X >= .5625f), "Tree UV chart crosses its atlas region/gutter.");
                Require(MaterialTangentBasis.TryCreate(attrs.Normals[vertex], new(tangent.X, tangent.Y, tangent.Z), tangent.W, out _),
                    "Tree tangent basis is invalid.");
                // The native route applies the same rigid instance rotation to N and T.
                var rotation = Quaternion.CreateFromYawPitchRoll(.7f, 1.1f, -.3f);
                var n = Vector3.Transform(attrs.Normals[vertex], rotation);
                var t = Vector3.Transform(new Vector3(tangent.X, tangent.Y, tangent.Z), rotation);
                Require(MathF.Abs(Vector3.Dot(n, t)) < 1e-5f && MathF.Abs(n.LengthSquared() - 1) < 1e-5f &&
                    MathF.Abs(t.LengthSquared() - 1) < 1e-5f && MathF.Abs(tangent.W) == 1, "Tree rotated TBN is invalid.");
            }
            for (int first = 0; first < attrs.VertexCount; first += 3)
            {
                var d1 = attrs.TexCoord0[first + 1] - attrs.TexCoord0[first];
                var d2 = attrs.TexCoord0[first + 2] - attrs.TexCoord0[first];
                float determinant = d1.X * d2.Y - d1.Y * d2.X;
                Require(MathF.Abs(determinant) > .01f, "Tree UV triangle is degenerate.");
                var e1 = generated.Mesh.Positions[first + 1] - generated.Mesh.Positions[first];
                var e2 = generated.Mesh.Positions[first + 2] - generated.Mesh.Positions[first];
                var expectedBitangent = (e2 * d1.X - e1 * d2.X) / determinant;
                var tangent = attrs.Tangents[first];
                var reconstructedBitangent = tangent.W * Vector3.Cross(attrs.Normals[first], new(tangent.X, tangent.Y, tangent.Z));
                Require(Vector3.Dot(reconstructedBitangent, expectedBitangent) > 0, "Tree TBN handedness disagrees with the UV derivatives.");
            }
        }
        var asset = TreeUvMaterials.Asset();
        Require(asset.Model.Material == 3u && asset.Model.Model == 3u && TreeUvMaterials.InstanceTint(asset, 0xff286933) == uint.MaxValue &&
            TreeUvMaterials.InstanceTint(asset with { FarAttributes = null }, 0xff286933) == 0xff286933 &&
            TreeUvMaterials.InstanceTint(asset with { Model = new(3, 65539, 4.5f, 128, 22, 28) }, 123) == 123,
            "Tree tint or full uint material identity changed.");
        var appearance = OrbitTerrainMaterials.LoadWithPropMaterials(true, true);
        var baseline = OrbitTerrainMaterials.LoadWithPropMaterials(true);
        Require(appearance.Targets.Length == 12 && baseline.Targets.Length == 9 && appearance.PropPalette is { } palette &&
            palette.VisualRevision == 1 && palette.Entries.Length == 2 &&
            !ReferenceEquals(palette.Resolve(3), PropMaterialPalette.MissingMaterial) &&
            ReferenceEquals(palette.Resolve(65539), PropMaterialPalette.MissingMaterial), "Tree palette/target admission changed.");
        for (int index = 0; index < 9; index++)
            Require(appearance.Targets[index] == baseline.Targets[index], "Tree atlas changed an existing target/generation.");
        for (int index = 9; index < 12; index++)
            Require(appearance.Targets[index].Slot.IsProp && appearance.Targets[index].Slot.PropMaterial == 3u &&
                appearance.Targets[index].Sequence == 1, "Tree targets lost their prop domain or immutable slot sequence.");
        TreeAtlas.VerifySourceHashes();
        TreeBarkMaterialProof.VerifyOpaque();
        foreach (var map in TreeAtlas.Maps)
        {
            Require(map.Width == 128 && map.Height == 128 && map.Mips.Length == 8 && map.CanonicalBytes.Length <= 131072,
                "Tree cooked atlas exceeds its bounds.");
            for (int level = 0; level < 8; level++)
            {
                var mip = map.Mips[level]; int size = 128 >> level;
                Require(mip.Width == size && mip.Height == size && mip.RowBytes == size * 4 && mip.ByteLength == size * size * 4,
                    "Tree mip dimensions differ from the bounded full chain.");
                var pixels = map.Payload.Slice(mip.Offset, mip.ByteLength);
                for (int offset = 3; offset < pixels.Length; offset += 4)
                    Require(pixels[offset] == 255, "Opaque tree atlas unexpectedly contains alpha coverage.");
            }
        }
        Console.WriteLine("PASS: layered tree crowns (28/16 triangles), complete deterministic GWVA/TBN, unchanged bounds and 12 atomic material targets.");
    }
    internal static void VerifyCrownGeometry(Groundwork.Rendering.RenderMesh mesh, int sides)
    {
        Require(mesh.Indices.Length == ReferenceProps.TreeIndexCount(sides) &&
            mesh.Positions.Length == ReferenceProps.TreePositionCount(sides), "Layered tree work is not bounded.");
        Require(mesh.Indices.Length / 3 == (sides == 7 ? 28 : 16), "Tree LOD triangle limits changed.");
        float[] tops = [2.8f, 3.55f, 4.2f];
        for (int layer = 0; layer < ReferenceProps.TreeCrownLayers; layer++)
        {
            int first = (layer + 1) * (sides + 1);
            Require(mesh.Positions[first + sides].Y == tops[layer], "LOD crown landmarks disagree.");
            float minimum = float.MaxValue, maximum = float.MinValue;
            for (int side = 0; side < sides; side++)
            {
                var p = mesh.Positions[first + side];
                float radius = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
                minimum = MathF.Min(minimum, radius); maximum = MathF.Max(maximum, radius);
            }
            Require(maximum - minimum > .025f, "Crown whorl lost its asymmetric silhouette.");
        }
        for (int vertex = 0; vertex < mesh.Positions.Length; vertex++)
        {
            var p = mesh.Positions[vertex];
            Require(float.IsFinite(p.LengthSquared()) && p.Y >= 0 && p.LengthSquared() <= 4.5f * 4.5f,
                "Tree geometry escaped its existing model sphere.");
            Require(vertex <= sides ? p.Y <= 2.25f : p.Y >= .9f, "Bark and foliage vertex ranges overlap.");
        }
        for (int triangle = 0; triangle < mesh.Indices.Length; triangle += 3)
        {
            var a = mesh.Positions[(int)mesh.Indices[triangle]];
            var b = mesh.Positions[(int)mesh.Indices[triangle + 1]];
            var c = mesh.Positions[(int)mesh.Indices[triangle + 2]];
            var normal = Vector3.Cross(b - a, c - a);
            Require(normal.LengthSquared() > 1e-8f && float.IsFinite(normal.LengthSquared()), "Tree contains a degenerate triangle.");
            var center = (a + b + c) / 3;
            Require(normal.X * center.X + normal.Z * center.Z > 0, "Tree winding no longer faces outward.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
