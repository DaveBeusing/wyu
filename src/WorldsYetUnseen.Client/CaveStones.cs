using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

/// <summary>Shapes of dripstones and loose stones in the cave worlds. The foot of every shape is its origin and
/// +Y points away from the rock it stands on or hangs from. The vertex colors are shares of the instance tint.</summary>
internal static class CaveStones
{
    internal const int Dripstone = 0;
    internal const int Stalagmite = 1;
    internal const int Stones = 2;
    internal const int Boulder = 3;
    internal const int DripstoneNearTriangles = 147;
    internal const int DripstoneFarTriangles = 27;
    internal const int StalagmiteNearTriangles = 81;
    internal const int StalagmiteFarTriangles = 20;
    internal const int StonesNearTriangles = 220;
    internal const int StonesFarTriangles = 60;
    internal const int BoulderNearTriangles = 320;
    internal const int BoulderFarTriangles = 80;
    // Height at scale one, from the rock to the tip.
    internal const float DripstoneLength = 1;
    internal const float StalagmiteHeight = 0.6f;
    // The foot continues into the rock, so that no gap opens on an uneven wall.
    private const float Root = 0.2f;

    /// <summary>Half width, height above the ground and half depth of a boulder at scale one.</summary>
    internal static readonly Vector3 BoulderShape = new(0.55f, 0.75f, 0.5f);

    private static readonly Lazy<D3D12PropAsset[]> LazyAssets = new(() =>
    [
        new(new(1, 1, 1.25f, 44, 12, 16), Spikes(0), Spikes(1)),
        new(new(2, 2, 0.8f, 44, 12, 16), Mound(0), Mound(1)),
        new(new(3, 3, 0.75f, 40, 9, 12), Rubble(0), Rubble(1)),
        new(new(4, 4, 1.1f, 72, 18, 23), Block(0), Block(1)),
    ]);

    internal static D3D12PropAsset[] Assets => LazyAssets.Value;

    // Three hanging spikes of different length on one root.
    private static RenderMesh Spikes(int lod)
    {
        var shape = new Shape();
        Spike(shape, default, 0.15f, DripstoneLength, 1);
        Spike(shape, new(0.22f, 0, 0.07f), 0.09f, 0.52f, 2);
        Spike(shape, new(-0.10f, 0, 0.21f), 0.07f, 0.34f, 3);
        return shape.Build();

        void Spike(Shape into, Vector3 at, float radius, float length, uint seed) => into.Lathe(at, lod == 0
            ? [(-Root, radius * 1.5f), (0.02f, radius * 1.15f), (length * 0.3f, radius * 0.62f), (length * 0.65f, radius * 0.36f)]
            : [(-Root, radius * 1.5f), (length * 0.3f, radius * 0.62f)], length, lod == 0 ? 7 : 3, seed);
    }

    private static RenderMesh Mound(int lod)
    {
        var shape = new Shape();
        shape.Lathe(default, lod == 0
            ? [(-Root, 0.25f), (0.03f, 0.19f), (0.16f, 0.13f), (0.34f, 0.105f), (0.52f, 0.075f)]
            : [(-Root, 0.25f), (0.16f, 0.13f), (0.52f, 0.07f)], StalagmiteHeight, lod == 0 ? 9 : 4, 11);
        return shape.Build();
    }

    private static RenderMesh Rubble(int lod)
    {
        var shape = new Shape();
        shape.Stone(new(0.03f, 0, -0.04f), new(0.17f, 0.12f, 0.14f), lod == 0 ? 1 : 0, 21);
        shape.Stone(new(-0.32f, 0, 0.17f), new(0.11f, 0.08f, 0.13f), lod == 0 ? 1 : 0, 22);
        shape.Stone(new(0.30f, 0, 0.24f), new(0.08f, 0.06f, 0.07f), 0, 23);
        if (lod != 0)
            return shape.Build();
        shape.Stone(new(-0.16f, 0, -0.33f), new(0.06f, 0.045f, 0.05f), 0, 24);
        shape.Stone(new(0.40f, 0, -0.22f), new(0.05f, 0.04f, 0.06f), 0, 25);
        return shape.Build();
    }

    private static RenderMesh Block(int lod)
    {
        var shape = new Shape();
        shape.Stone(default, new(0.62f, 0.52f, 0.55f), lod == 0 ? 2 : 1, 31);
        return shape.Build();
    }

    private sealed class Shape
    {
        private readonly List<Vector3> _positions = [];
        private readonly List<uint> _indices = [];
        private readonly List<uint> _colors = [];

        // Rings around the Y axis that end in a tip. A little noise keeps the shape from looking turned.
        internal void Lathe(Vector3 at, ReadOnlySpan<(float Height, float Radius)> rings, float tip, int sides, uint seed)
        {
            var first = (uint)_positions.Count;
            for (var ring = 0; ring < rings.Length; ring++)
                for (var side = 0; side < sides; side++)
                {
                    var (sin, cos) = MathF.SinCos((side + 0.5f * (ring & 1)) * MathF.Tau / sides);
                    var radius = rings[ring].Radius * (0.86f + 0.28f * Random(seed * 1024 + (uint)(ring * 32 + side)));
                    Add(at + new Vector3(cos * radius, rings[ring].Height, sin * radius), new(cos, 0.15f, sin),
                        ring == 0 ? 0.7f : 1);
                }
            Add(at + new Vector3(0, tip, 0), Vector3.UnitY, 1);
            var last = first + (uint)(rings.Length * sides);
            for (var ring = 0; ring < rings.Length; ring++)
                for (var side = 0; side < sides; side++)
                {
                    var next = (side + 1) % sides;
                    var (a, b) = (Corner(ring, side), Corner(ring, next));
                    if (ring + 1 == rings.Length)
                    {
                        _indices.AddRange([a, last, b]);
                        continue;
                    }
                    var (c, d) = (Corner(ring + 1, side), Corner(ring + 1, next));
                    _indices.AddRange([a, c, b, b, c, d]);
                }

            uint Corner(int ring, int side) => first + (uint)(ring * sides + side);
        }

        // A sphere with flat cuts. Its lowest third lies in the ground.
        internal void Stone(Vector3 at, Vector3 size, int detail, uint seed)
        {
            const int cuts = 10;
            Span<Vector4> planes = stackalloc Vector4[cuts];
            for (var cut = 0; cut < cuts; cut++)
            {
                var key = seed * 1024 + (uint)cut * 4;
                var height = 2 * Random(key) - 1;
                var (sin, cos) = MathF.SinCos(Random(key + 1) * MathF.Tau);
                var ring = MathF.Sqrt(1 - height * height);
                planes[cut] = new(ring * cos, height, ring * sin, 0.55f + 0.3f * Random(key + 2));
            }
            var (sphere, triangles) = ReferenceStones.Icosphere(detail);
            // Every triangle has its own corners, so the cuts keep sharp edges.
            for (var corner = 0; corner < triangles.Length; corner += 3)
            {
                Span<Vector3> points = [default, default, default];
                for (var index = 0; index < 3; index++)
                {
                    var point = sphere[triangles[corner + index]];
                    foreach (var plane in planes)
                    {
                        var normal = new Vector3(plane.X, plane.Y, plane.Z);
                        point -= normal * MathF.Max(0, Vector3.Dot(point, normal) - plane.W);
                    }
                    points[index] = at + point * size + new Vector3(0, 0.45f * size.Y, 0);
                }
                var face = Vector3.Cross(points[1] - points[0], points[2] - points[0]);
                face = face.LengthSquared() > 1e-14f ? Vector3.Normalize(face) : Vector3.UnitY;
                foreach (var point in points)
                {
                    _indices.Add((uint)_positions.Count);
                    // Props cast no shadow. A darker foot keeps the stone from floating.
                    Add(point, face, 0.6f + 0.4f * Math.Clamp(point.Y / size.Y * 1.6f, 0, 1));
                }
            }
        }

        // Props without maps get no direct light, so the mesh holds the shading.
        private void Add(Vector3 position, Vector3 normal, float open)
        {
            _positions.Add(position);
            var light = open * (0.78f + 0.20f * normal.Y + 0.16f * normal.X + 0.12f * normal.Z);
            _colors.Add(0xff000000u | (uint)MathF.Round(Math.Clamp(light, 0, 1) * 255) * 0x010101u);
        }

        internal RenderMesh Build() => RenderMesh.Create(_positions.ToArray(), _indices.ToArray(), _colors.ToArray());
    }

    private static float Random(uint value)
    {
        value = (value ^ 0x9e3779b9u) * 0x85ebca6bu;
        value = (value ^ value >> 13) * 0xc2b2ae35u;
        return ((value ^ value >> 16) >> 8) / 16777216f;
    }
}
