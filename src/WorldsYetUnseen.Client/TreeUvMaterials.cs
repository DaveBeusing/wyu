using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Groundwork.Rendering;
using Groundwork.Rendering.Assets;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;

namespace WorldsYetUnseen.Client;

/// <summary>Versioned opaque bark/crown atlas mapping of the existing tree triangles.</summary>
internal static class TreeUvMaterials
{
    static TreeUvMaterials() { }
    internal const uint ModelKey = 3;
    internal const uint MaterialKey = 3;
    internal const int MappingVersion = 2;
    internal static readonly bool Requested = Environment.GetEnvironmentVariable("WYU_TREE_UV_MATERIALS") == "1";
    internal static readonly bool Enabled = Select(Environment.GetEnvironmentVariable("WYU_TREE_UV_MATERIALS"), PropUvMaterials.Enabled);
    internal static bool Select(string? requested, bool propUvEnabled) => requested == "1" && propUvEnabled;
    private static readonly Lazy<CookedStaticMesh> Near = new(() => Generate(ReferenceProps.UnmappedTree(7), 7));
    private static readonly Lazy<CookedStaticMesh> Far = new(() => Generate(ReferenceProps.UnmappedTree(4), 4));
    internal static CookedStaticMesh Tree(int lod) => lod switch { 0 => Near.Value, 1 => Far.Value, _ => throw new ArgumentOutOfRangeException(nameof(lod)) };
    internal static uint InstanceTint(in D3D12PropAsset asset, uint tint) =>
        asset.Model.Model == ModelKey && asset.Model.Material == MaterialKey &&
        asset.NearAttributes is not null && asset.FarAttributes is not null ? uint.MaxValue : tint;

    internal static D3D12PropAsset Asset()
    {
        var near = Tree(0); var far = Tree(1);
        return new(new(ModelKey, MaterialKey, 4.5f, 128, 22, 28), near.Mesh, far.Mesh)
        { NearAttributes = near.Attributes, FarAttributes = far.Attributes, AlphaMaskRequired = TreeCutoutMaterials.Enabled };
    }

    internal static CookedStaticMesh Generate(RenderMesh source, int sides)
    {
        if (sides is not (4 or 7) || source.Indices.Length != ReferenceProps.TreeIndexCount(sides) || source.Positions.Length != ReferenceProps.TreePositionCount(sides))
            throw new InvalidDataException("Tree recipe geometry is not the admitted trunk and three crown whorls.");
        int count = source.Indices.Length;
        var positions = new Vector3[count]; var indices = new uint[count];
        // Atlas albedo replaces both the vertex and instance legacy color factors.
        var colors = new uint[count]; Array.Fill(colors, uint.MaxValue);
        var bytes = new byte[16 + count * 36];
        "GWVA"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), count);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 7);
        for (int first = 0; first < count; first += 3)
        {
            bool crown = first >= sides * 3;
            // Every facet owns its corners, including the final angular seam and the apex.
            // The same chart scale and atlas region apply to both polygonal LODs.
            float left = crown ? .5625f : .0625f;
            int facet = first / 3 % sides;
            float u0 = left + .375f * facet / sides;
            float u1 = left + .375f * (facet + 1) / sides;
            Vector2 a = new(u0, .9375f), b = new((u0 + u1) * .5f, .0625f), c = new(u1, .9375f);
            var p0 = source.Positions[(int)source.Indices[first]];
            var p1 = source.Positions[(int)source.Indices[first + 1]];
            var p2 = source.Positions[(int)source.Indices[first + 2]];
            var e1 = p1 - p0; var e2 = p2 - p0;
            var cross = Vector3.Cross(e1, e2);
            if (!float.IsFinite(cross.LengthSquared()) || cross.LengthSquared() <= 1e-18f)
                throw new InvalidDataException("Tree atlas rejects degenerate geometry.");
            var normal = Vector3.Normalize(cross);
            var d1 = b - a; var d2 = c - a;
            float det = d1.X * d2.Y - d1.Y * d2.X;
            var tangent = (e1 * d2.Y - e2 * d1.Y) / det;
            var bitangent = (e2 * d1.X - e1 * d2.X) / det;
            float sign = Vector3.Dot(Vector3.Cross(normal, tangent), bitangent) < 0 ? -1 : 1;
            if (!MaterialTangentBasis.TryCreate(normal, tangent, sign, out var basis))
                throw new InvalidDataException("Tree atlas has an invalid tangent basis.");
            for (int corner = 0; corner < 3; corner++)
            {
                int output = first + corner;
                var position = source.Positions[(int)source.Indices[output]];
                if (!float.IsFinite(position.LengthSquared()) || position.LengthSquared() > 4.5f * 4.5f)
                    throw new InvalidDataException("Tree geometry exceeds the existing model bounds.");
                positions[output] = position; indices[output] = (uint)output;
                MemoryMarshal.Write(bytes.AsSpan(16 + output * 12), basis.Normal);
                Vector2 uv = corner == 0 ? a : corner == 1 ? b : c;
                MemoryMarshal.Write(bytes.AsSpan(16 + count * 12 + output * 8), uv);
                MemoryMarshal.Write(bytes.AsSpan(16 + count * 20 + output * 16), new Vector4(basis.Tangent, sign));
            }
        }
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var error = CookedVertexAttributesReader.Read(bytes, digest, count, new(bytes.Length, bytes.Length, count), out var attributes);
        if (error != CookedAssetReadError.None || attributes is null)
            throw new InvalidDataException($"Tree attributes failed GWVA validation ({error}).");
        var mesh = RenderMesh.Create(positions, indices, colors);
        var identity = new byte[positions.Length * 12 + indices.Length * 4];
        MemoryMarshal.AsBytes(mesh.Positions).CopyTo(identity);
        MemoryMarshal.AsBytes(mesh.Indices).CopyTo(identity.AsSpan(positions.Length * 12));
        return new(mesh, new(Vector3.One, 0, .85f, 1, Vector3.Zero, 1), Convert.ToHexStringLower(SHA256.HashData(identity)))
        { Attributes = attributes };
    }
}
