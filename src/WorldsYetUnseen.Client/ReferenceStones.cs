using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

/// <summary>Rocks and scree of the textured Far Horizon world. Both use the bundled Rock 01 maps, so they need no
/// further texture target. Only the picture changes: prop IDs, models, positions and scales stay those of recipe 1.</summary>
internal static class ReferenceStones
{
    internal const uint ScreeModel = 4;
    internal const float ScreeRadius = 0.9f;
    internal const int NearTriangles = 960;
    internal const int FarTriangles = 120;
    private const int Cuts = 12;
    // Stones rest on the drawn ground instead of standing on its highest point.
    private const float Sink = 0.05f;

    private readonly record struct Stone(float X, float Z, float Width, float Height, float Depth, bool Large);

    private static readonly Stone[] Layout =
    [
        new(0.02f, -0.05f, 0.35f, 0.25f, 0.29f, true),
        new(-0.40f, 0.21f, 0.23f, 0.17f, 0.27f, true),
        new(0.38f, 0.27f, 0.17f, 0.13f, 0.16f, false),
        new(-0.23f, -0.42f, 0.16f, 0.10f, 0.13f, false),
        new(0.45f, -0.28f, 0.12f, 0.09f, 0.14f, false),
        new(0.02f, 0.46f, 0.10f, 0.08f, 0.09f, false),
    ];

    private static readonly Lazy<D3D12PropAsset> LazyBoulder = new(() => Textured(
        new(OrbitDemoPreset.BoulderModel, PropUvMaterials.MaterialKey, 1.35f, 128, 18, 23),
        PropUvMaterials.Boulder(0), PropUvMaterials.Boulder(1)));
    private static readonly Lazy<D3D12PropAsset> LazyScree = new(() => Textured(
        new(ScreeModel, PropUvMaterials.MaterialKey, ScreeRadius, 128, 17, 22), Scree(0), Scree(1)));

    internal static D3D12PropAsset Boulder => LazyBoulder.Value;
    internal static D3D12PropAsset ScreeAsset => LazyScree.Value;

    internal static CookedStaticMesh Scree(int lod) => PropUvMaterials.Generate(
        new(ScreeMesh(lod), new(Vector3.One, 0, .8f, 1, Vector3.Zero, 1), new('0', 64)), lod == 0 ? NearTriangles : FarTriangles);

    /// <summary>Six chipped stones. Both LODs sample the same shapes, so the outline holds when the detail changes.</summary>
    internal static RenderMesh ScreeMesh(int lod)
    {
        if (lod is not (0 or 1)) throw new ArgumentOutOfRangeException(nameof(lod));
        var positions = new List<Vector3>();
        var indices = new List<uint>();
        var colors = new List<uint>();
        Span<Vector4> cuts = stackalloc Vector4[Cuts];
        for (var index = 0; index < Layout.Length; index++)
        {
            var stone = Layout[index];
            var (sphere, triangles) = Icosphere(lod == 1 ? 0 : stone.Large ? 2 : 1);
            for (var cut = 0; cut < Cuts; cut++)
            {
                var seed = (uint)(index * 64 + cut * 4);
                var height = 2 * Random(seed) - 1;
                var (sin, cos) = MathF.SinCos(Random(seed + 1) * MathF.Tau);
                var ring = MathF.Sqrt(1 - height * height);
                cuts[cut] = new(ring * cos, height, ring * sin, 0.46f + 0.3f * Random(seed + 2));
            }
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Random((uint)(index * 64 + 61)) * MathF.Tau);
            var shade = 0.82f + 0.18f * Random((uint)(index * 64 + 62));
            var first = (uint)positions.Count;
            foreach (var point in sphere)
            {
                var chipped = point;
                foreach (var cut in cuts)
                {
                    var normal = new Vector3(cut.X, cut.Y, cut.Z);
                    chipped -= normal * MathF.Max(0, Vector3.Dot(chipped, normal) - cut.W);
                }
                var local = Vector3.Transform(chipped * new Vector3(stone.Width, stone.Height, stone.Depth), turn);
                var position = local + new Vector3(stone.X, 0.45f * stone.Height, stone.Z);
                positions.Add(position);
                // Props cast no shadow by default. Darkening the foot keeps the stones from appearing to float.
                var open = Math.Clamp((position.Y - Sink) / (0.7f * stone.Height), 0, 1);
                colors.Add(Gray(shade * (0.55f + 0.45f * open)));
            }
            foreach (var corner in triangles) indices.Add(first + corner);
        }
        return RenderMesh.Create(positions.ToArray(), indices.ToArray(), colors.ToArray());
    }

    /// <summary>Lays a stone on the ground plane under it. The up direction of the planet leaves gaps on slopes.</summary>
    internal static (Quaternion Rotation, Vector3 Offset) Rest(Vector3 groundNormal, Quaternion spin, float scale) =>
        (Tilt(groundNormal) * spin, groundNormal * (-Sink * scale));

    internal static Quaternion Tilt(Vector3 normal) => normal.Y < -0.9999f
        ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI)
        : Quaternion.Normalize(new Quaternion(Vector3.Cross(Vector3.UnitY, normal), 1 + normal.Y));

    /// <summary>Slightly lighter, darker, warmer or cooler stones. The factor multiplies the Rock 01 albedo.</summary>
    internal static uint Tint(ulong hash)
    {
        var light = 0.80f + 0.14f * ((hash >> 32 & 255) / 255f);
        var warm = 0.06f * ((hash >> 40 & 255) / 127.5f - 1);
        return 0xff000000u | Channel(light * (1 - warm)) << 16 | Channel(light) << 8 | Channel(light * (1 + warm));
    }

    private static D3D12PropAsset Textured(PropModel model, CookedStaticMesh near, CookedStaticMesh far) =>
        new(model, near.Mesh, far.Mesh) { NearAttributes = near.Attributes, FarAttributes = far.Attributes };

    private static uint Gray(float value) => 0xff000000u | Channel(value) * 0x010101u;

    private static uint Channel(float value) => (uint)MathF.Round(Math.Clamp(value, 0, 1) * 255);

    private static float Random(uint value)
    {
        value = (value ^ 0x9e3779b9u) * 0x85ebca6bu;
        value = (value ^ value >> 13) * 0xc2b2ae35u;
        return ((value ^ value >> 16) >> 8) / 16777216f;
    }

    internal static (Vector3[] Points, uint[] Triangles) Icosphere(int subdivisions)
    {
        var t = (1 + MathF.Sqrt(5)) / 2;
        var points = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
            new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (var i = 0; i < points.Count; i++) points[i] = Vector3.Normalize(points[i]);
        // The mapping derives outward normals from this winding, as it does for the Boulder.
        uint[] triangles =
        [
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        ];
        for (var pass = 0; pass < subdivisions; pass++)
        {
            var middles = new Dictionary<(uint, uint), uint>();
            var next = new List<uint>(triangles.Length * 4);
            for (var i = 0; i < triangles.Length; i += 3)
            {
                uint a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                uint ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
                next.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
            }
            triangles = next.ToArray();

            uint Middle(uint a, uint b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (middles.TryGetValue(key, out var known)) return known;
                points.Add(Vector3.Normalize(points[(int)a] + points[(int)b]));
                return middles[key] = (uint)(points.Count - 1);
            }
        }
        return (points.ToArray(), triangles);
    }
}
