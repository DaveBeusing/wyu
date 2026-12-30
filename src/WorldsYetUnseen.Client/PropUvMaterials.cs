using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Groundwork.Rendering;
using Groundwork.Rendering.Assets;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;

namespace WorldsYetUnseen.Client;

/// <summary>Versioned, object-local box UV mapping for the existing verified Boulder geometry.</summary>
/// <remarks>This is generated mapping, not restored author UVs. Triangles keep their positions/winding,
/// with duplicated corners so each dominant-plane chart has a complete normal/tangent basis. Version 2 shades across
/// edges below the crease angle; version 1 gave every triangle its own flat normal.</remarks>
internal static class PropUvMaterials
{
    static PropUvMaterials() { }
    internal const int MappingVersion = 2;
    internal const uint MaterialKey = OrbitDemoPreset.BoulderMaterial;
    private const int NearTriangleLimit = 2500;
    private const int FarTriangleLimit = 500;
    private const float Radius = 1.35f;
    // One UV tile spans one metre in object coordinates, unchanged across both LODs and instances.
    private const float UvScale = 1;
    // Neighbours within about 53 degrees share a rounded normal. Sharper edges stay hard.
    private const float CreaseCosine = .6f;
    private static readonly Lazy<CookedStaticMesh> Near = new(() => Generate(OrbitDemoPreset.LoadUnmappedBoulder(0), NearTriangleLimit));
    private static readonly Lazy<CookedStaticMesh> Far = new(() => Generate(OrbitDemoPreset.LoadUnmappedBoulder(1), FarTriangleLimit));

    internal static readonly bool Requested = Environment.GetEnvironmentVariable("WYU_PROP_UV_MATERIALS") == "1";
    internal static readonly bool Enabled = Select(Environment.GetEnvironmentVariable("WYU_PROP_UV_MATERIALS"),
        OrbitDemoPreset.PbrEnabled, OrbitDemoPreset.BoulderEnabled, CookedStaticAsset.UseLegacy);
    internal static bool Select(string? requested, bool pbr, bool boulder, bool legacy) =>
        requested == "1" && pbr && boulder && !legacy;

    // Legacy stone RGB is its untextured base color, not a second factor for Rock 01 albedo.
    internal static uint InstanceTint(in D3D12PropAsset asset, uint legacyTint) =>
        asset.Model.Model == OrbitDemoPreset.BoulderModel && asset.Model.Material == MaterialKey &&
        asset.NearAttributes is not null && asset.FarAttributes is not null ? uint.MaxValue : legacyTint;

    internal static CookedStaticMesh Boulder(int lod) => lod switch
    {
        0 => Near.Value,
        1 => Far.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(lod)),
    };

    internal static CookedStaticMesh Generate(CookedStaticMesh source, int triangleLimit)
    {
        var mesh = source.Mesh;
        if (triangleLimit is <= 0 or > NearTriangleLimit || mesh.Indices.IsEmpty || mesh.Indices.Length % 3 != 0 ||
            mesh.Indices.Length / 3 > triangleLimit)
            throw new InvalidDataException("Prop UV mapping exceeds its triangle admission.");
        int count = mesh.Indices.Length;
        var positions = new Vector3[count];
        var indices = new uint[count];
        var colors = mesh.Colors.IsEmpty ? [] : new uint[count];
        var sidecar = new byte[checked(16 + count * 36)];
        "GWVA"u8.CopyTo(sidecar);
        BinaryPrimitives.WriteUInt32LittleEndian(sidecar.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(sidecar.AsSpan(8), count);
        BinaryPrimitives.WriteUInt32LittleEndian(sidecar.AsSpan(12), 7);
        var normals = CornerNormals();
        for (int first = 0; first < count; first += 3)
        {
            var a = Position(first); var b = Position(first + 1); var c = Position(first + 2);
            var e1 = b - a; var e2 = c - a;
            var cross = Vector3.Cross(e1, e2);
            var normal = Vector3.Normalize(cross);
            var dominant = Vector3.Abs(normal);
            var uAxis = dominant.X >= dominant.Y && dominant.X >= dominant.Z ? Vector3.UnitZ : Vector3.UnitX;
            var vAxis = dominant.Y > dominant.X && dominant.Y >= dominant.Z ? Vector3.UnitZ : Vector3.UnitY;
            var uvA = Uv(a); var uvB = Uv(b); var uvC = Uv(c);
            var d1 = uvB - uvA; var d2 = uvC - uvA;
            var determinant = d1.X * d2.Y - d1.Y * d2.X;
            if (!float.IsFinite(determinant) || determinant == 0)
                throw new InvalidDataException("Prop UV mapping rejects a degenerate projection.");
            var tangent = (e1 * d2.Y - e2 * d1.Y) / determinant;
            var bitangent = (e2 * d1.X - e1 * d2.X) / determinant;
            float handedness = Vector3.Dot(Vector3.Cross(normal, tangent), bitangent) < 0 ? -1 : 1;
            for (int corner = 0; corner < 3; corner++)
            {
                int output = first + corner;
                if (!MaterialTangentBasis.TryCreate(normals[output], tangent, handedness, out var basis))
                    throw new InvalidDataException("Prop UV mapping produced an invalid tangent basis.");
                positions[output] = Position(output);
                indices[output] = (uint)output;
                if (colors.Length != 0) colors[output] = mesh.Colors[(int)mesh.Indices[output]];
                MemoryMarshal.Write(sidecar.AsSpan(16 + output * 12), basis.Normal);
                MemoryMarshal.Write(sidecar.AsSpan(16 + count * 12 + output * 8), Uv(positions[output]));
                MemoryMarshal.Write(sidecar.AsSpan(16 + count * 20 + output * 16), new Vector4(basis.Tangent, handedness));
            }
            Vector2 Uv(Vector3 position) => new(Vector3.Dot(position, uAxis) * UvScale + .5f,
                Vector3.Dot(position, vAxis) * UvScale + .5f);
        }
        var error = CookedVertexAttributesReader.Read(sidecar, Convert.ToHexStringLower(SHA256.HashData(sidecar)), count,
            new(16 + 3 * triangleLimit * 36, 3 * triangleLimit * 36, 3 * triangleLimit), out var attributes);
        if (error != CookedAssetReadError.None || attributes is null || attributes.Normals.Length != count ||
            attributes.TexCoord0.Length != count || attributes.Tangents.Length != count)
            throw new InvalidDataException($"Generated prop UV attributes failed validation ({error}).");
        var generated = RenderMesh.Create(positions, indices, colors);
        return source with { Mesh = generated, Attributes = attributes, GeometrySha256 = GeometryDigest(generated) };

        // Weighting by the corner angle keeps the result independent of how a face is split into triangles.
        Vector3[] CornerNormals()
        {
            var faces = new Vector3[count / 3];
            var around = new Dictionary<Vector3, List<(int Face, float Angle)>>(mesh.Positions.Length);
            for (int first = 0; first < count; first += 3)
            {
                var a = Position(first); var b = Position(first + 1); var c = Position(first + 2);
                var cross = Vector3.Cross(b - a, c - a);
                if (!float.IsFinite(cross.LengthSquared()) || cross.LengthSquared() <= 1e-18f)
                    throw new InvalidDataException("Prop UV mapping rejects a degenerate triangle.");
                faces[first / 3] = Vector3.Normalize(cross);
                Add(a, b, c); Add(b, c, a); Add(c, a, b);

                void Add(Vector3 corner, Vector3 next, Vector3 previous)
                {
                    if (!around.TryGetValue(corner, out var list)) around.Add(corner, list = []);
                    var cosine = Vector3.Dot(Vector3.Normalize(next - corner), Vector3.Normalize(previous - corner));
                    list.Add((first / 3, MathF.Acos(Math.Clamp(cosine, -1, 1))));
                }
            }
            var result = new Vector3[count];
            for (int corner = 0; corner < count; corner++)
            {
                var own = faces[corner / 3];
                var sum = Vector3.Zero;
                foreach (var (face, angle) in around[Position(corner)])
                    if (Vector3.Dot(own, faces[face]) >= CreaseCosine) sum += faces[face] * angle;
                result[corner] = Vector3.Normalize(sum);
            }
            return result;
        }

        Vector3 Position(int index)
        {
            var value = mesh.Positions[(int)mesh.Indices[index]];
            if (!float.IsFinite(value.LengthSquared()) || value.LengthSquared() > Radius * Radius)
                throw new InvalidDataException("Prop UV mapping exceeds the verified render radius.");
            return value;
        }
    }

    private static string GeometryDigest(RenderMesh mesh)
    {
        var bytes = new byte[checked(16 + mesh.Positions.Length * 12 + mesh.Indices.Length * 4)];
        "WORB"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), mesh.Positions.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), mesh.Indices.Length);
        MemoryMarshal.AsBytes(mesh.Positions).CopyTo(bytes.AsSpan(16));
        MemoryMarshal.AsBytes(mesh.Indices).CopyTo(bytes.AsSpan(16 + mesh.Positions.Length * 12));
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
