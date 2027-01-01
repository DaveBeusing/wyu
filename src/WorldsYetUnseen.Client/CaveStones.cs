using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Shapes of dripstones and loose stones in the cave worlds. The foot of every shape is its origin and
/// +Y points away from the rock it stands on or hangs from. The vertex colors are shares of the instance tint.</summary>
internal static class CaveStones
{
    internal const int Dripstone = 0;
    internal const int Stalagmite = 1;
    internal const int Stones = 2;
    internal const int Boulder = 3;
    // These follow the rock: slate breaks into slabs, basalt into blocks. Water builds pools.
    internal const int Slabs = 4;
    internal const int Scree = 5;
    internal const int Pool = 6;
    internal const int Plates = 7;
    internal const int DripstoneNearTriangles = 189;
    internal const int DripstoneFarTriangles = 27;
    internal const int StalagmiteNearTriangles = 81;
    internal const int StalagmiteFarTriangles = 20;
    internal const int StonesNearTriangles = 220;
    internal const int StonesFarTriangles = 60;
    internal const int BoulderNearTriangles = 320;
    internal const int BoulderFarTriangles = 80;
    internal const int SlabsNearTriangles = 120;
    internal const int SlabsFarTriangles = 38;
    internal const int ScreeNearTriangles = 320;
    internal const int ScreeFarTriangles = 60;
    internal const int PoolNearTriangles = 100;
    internal const int PoolFarTriangles = 24;
    internal const int PlatesNearTriangles = 110;
    internal const int PlatesFarTriangles = 32;
    // Height at scale one, from the rock to the tip.
    internal const float DripstoneLength = 1;
    internal const float StalagmiteHeight = 0.6f;
    // The foot continues into the rock, so that no gap opens on an uneven wall.
    private const float Root = 0.2f;
    // Metres that one repeat of the texture takes around a dripstone and along it.
    private const float StreakWidth = 0.8f, StreakLength = 2.4f;

    // At scale one: the radius of the water and the ground above its foot that still leaves it whole.
    internal const float WaterRadius = 0.6f;
    internal const float WaterRise = 0.08f;

    /// <summary>At scale one, how far a form reaches beside its foot and how deep the ground may lie there.</summary>
    internal static (float Reach, float Drop) Footing(int kind) => kind switch
    {
        Slabs => (0.75f, 0.17f),
        Scree => (0.65f, 0.08f),
        Pool => (0.9f, 0.18f),
        Plates => (0.95f, 0.25f),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Half width, height above the ground and half depth of a boulder at scale one.</summary>
    internal static readonly Vector3 BoulderShape = new(0.55f, 0.75f, 0.5f);

    // Blocks and machines on the same stream count their models from 5.
    private const uint FirstLateModel = 101;

    private static readonly Lazy<D3D12PropAsset[]> LazyAssets = new(() =>
    [
        new(new(1, 1, 1.25f, 44, 11, 14), Spikes(0).Build(), Spikes(1).Build()),
        new(new(2, 2, 0.8f, 44, 12, 16), Mound(0).Build(), Mound(1).Build()),
        new(new(3, 3, 0.75f, 40, 9, 12), Rubble(0).Build(), Rubble(1).Build()),
        new(new(4, 4, 1.1f, 72, 18, 23), Block(0).Build(), Block(1).Build()),
        new(new(FirstLateModel, 5, 1.1f, 40, 9, 12), Breakdown(0).Build(), Breakdown(1).Build()),
        new(new(FirstLateModel + 1, 5, 1.2f, 40, 9, 12), Heap(0).Build(), Heap(1).Build()),
        new(new(FirstLateModel + 2, 5, 1.2f, 36, 9, 12), Basin(0).Build(), Basin(1).Build()),
        new(new(FirstLateModel + 3, 5, 1.2f, 32, 7, 9), Floor(0).Build(), Floor(1).Build()),
    ]);

    internal static D3D12PropAsset[] Assets => LazyAssets.Value;

    private static readonly Lazy<D3D12PropAsset[]> LazyTextured = new(() =>
    {
        ReadOnlySpan<Func<int, Shape>> shapes = [Spikes, Mound, Rubble, Block, Breakdown, Heap, Basin, Floor];
        var still = GroundTextures.FindEven(GroundTextures.Create(GroundKind.Rock));
        var textured = new D3D12PropAsset[shapes.Length];
        for (var kind = 0; kind < shapes.Length; kind++)
            textured[kind] = ReferenceSurfaces.Textured(Assets[kind], ReferenceSurfaces.Stone, shapes[kind](0).Corners(0, still), shapes[kind](1).Corners(1, still));
        return textured;
    });

    /// <summary>The same models with the stone texture of <see cref="ReferenceSurfaces"/>. Water stays smooth.</summary>
    internal static D3D12PropAsset[] Textured => LazyTextured.Value;

    // Three hanging spikes of different length on one root.
    private static Shape Spikes(int lod)
    {
        var shape = new Shape();
        Spike(shape, default, 0.15f, DripstoneLength, 1);
        Spike(shape, new(0.22f, 0, 0.07f), 0.09f, 0.52f, 2);
        Spike(shape, new(-0.10f, 0, 0.21f), 0.07f, 0.34f, 3);
        return shape;

        void Spike(Shape into, Vector3 at, float radius, float length, uint seed) => into.Lathe(at, lod == 0
            ? [(-Root, radius * 1.6f), (0.02f, radius * 1.2f), (length * 0.24f, radius * 0.66f), (length * 0.62f, radius * 0.38f)]
            : [(-Root, radius * 1.5f), (length * 0.3f, radius * 0.62f)], length, lod == 0 ? 9 : 3, seed);
    }

    private static Shape Mound(int lod)
    {
        var shape = new Shape();
        shape.Lathe(default, lod == 0
            ? [(-Root, 0.25f), (0.04f, 0.18f), (0.20f, 0.125f), (0.41f, 0.085f), (0.56f, 0.04f)]
            : [(-Root, 0.25f), (0.16f, 0.13f), (0.54f, 0.045f)], StalagmiteHeight, lod == 0 ? 9 : 4, 11);
        return shape;
    }

    private static Shape Rubble(int lod)
    {
        var shape = new Shape();
        shape.Stone(new(0.03f, 0, -0.04f), new(0.17f, 0.12f, 0.14f), lod == 0 ? 1 : 0, 21);
        shape.Stone(new(-0.32f, 0, 0.17f), new(0.11f, 0.08f, 0.13f), lod == 0 ? 1 : 0, 22);
        shape.Stone(new(0.30f, 0, 0.24f), new(0.08f, 0.06f, 0.07f), 0, 23);
        if (lod != 0)
            return shape;
        shape.Stone(new(-0.16f, 0, -0.33f), new(0.06f, 0.045f, 0.05f), 0, 24);
        shape.Stone(new(0.40f, 0, -0.22f), new(0.05f, 0.04f, 0.06f), 0, 25);
        return shape;
    }

    private static Shape Block(int lod)
    {
        var shape = new Shape();
        shape.Stone(default, new(0.62f, 0.52f, 0.55f), lod == 0 ? 2 : 1, 31);
        return shape;
    }

    // Slabs that broke off a ceiling and lie across each other.
    private static Shape Breakdown(int lod)
    {
        var shape = new Shape();
        var full = lod == 0;
        shape.Plate(new(0, 0.05f, 0), 0.50f, 0.11f, new(0.10f, 1, 0.06f), 7, full, 41);
        shape.Plate(new(-0.42f, 0.10f, 0.25f), 0.34f, 0.09f, new(0.45f, 1, -0.22f), 6, full, 42);
        shape.Plate(new(0.38f, 0.07f, 0.34f), 0.27f, 0.07f, new(-0.30f, 1, -0.25f), 6, full, 43);
        if (!full)
            return shape;
        shape.Plate(new(0.10f, 0.02f, -0.60f), 0.19f, 0.06f, new(0.1f, 1, 0.3f), 5, true, 44);
        return shape;
    }

    // Blocks that gathered at the foot of a wall.
    private static Shape Heap(int lod)
    {
        var shape = new Shape();
        var detail = lod == 0 ? 1 : 0;
        shape.Stone(new(0, 0, 0.05f), new(0.30f, 0.27f, 0.25f), detail, 51);
        shape.Stone(new(-0.46f, 0, -0.10f), new(0.24f, 0.19f, 0.27f), detail, 52);
        shape.Stone(new(0.42f, 0, -0.22f), new(0.21f, 0.18f, 0.18f), detail, 53);
        if (lod != 0)
            return shape;
        shape.Stone(new(0.10f, 0, 0.55f), new(0.14f, 0.11f, 0.17f), 0, 54);
        shape.Stone(new(-0.30f, 0, 0.45f), new(0.11f, 0.09f, 0.10f), 0, 55);
        shape.Stone(new(0.55f, 0, 0.28f), new(0.10f, 0.08f, 0.12f), 0, 56);
        shape.Stone(new(-0.75f, 0, 0.28f), new(0.08f, 0.06f, 0.07f), 0, 57);
        return shape;
    }

    // A basin of lime around still water.
    private static Shape Basin(int lod)
    {
        var shape = new Shape();
        shape.Ring(0.62f, lod == 0 ? 20 : 8, lod == 0);
        return shape;
    }

    // Broken rock that shows through the dust of a floor.
    private static Shape Floor(int lod)
    {
        var shape = new Shape();
        var full = lod == 0;
        shape.Plate(new(0, -0.03f, 0), 0.46f, 0.08f, new(0.05f, 1, -0.04f), 7, full, 91);
        shape.Plate(new(0.62f, -0.04f, 0.30f), 0.33f, 0.09f, new(-0.07f, 1, 0.05f), 5, full, 92);
        if (!full)
        {
            shape.Plate(new(-0.48f, -0.04f, 0.50f), 0.30f, 0.08f, new(0.04f, 1, 0.08f), 4, false, 93);
            return shape;
        }
        shape.Plate(new(-0.48f, -0.04f, 0.50f), 0.30f, 0.08f, new(0.04f, 1, 0.08f), 6, true, 93);
        shape.Plate(new(-0.28f, -0.03f, -0.66f), 0.20f, 0.07f, new(0.08f, 1, 0.02f), 4, true, 94);
        return shape;
    }

    private sealed class Shape
    {
        private readonly List<Vector3> _positions = [];
        private readonly List<uint> _indices = [];
        private readonly List<uint> _colors = [];
        // Places on the texture of everything that is round. All other faces take theirs from their place and direction.
        private readonly Dictionary<uint, Vector2> _around = [];
        private uint _water = uint.MaxValue;

        // Rings around the Y axis that end in a tip. A little noise keeps the shape from looking turned.
        internal void Lathe(Vector3 at, ReadOnlySpan<(float Height, float Radius)> rings, float tip, int sides, uint seed)
        {
            var first = (uint)_positions.Count;
            var half = (sides + 1) / 2;
            var width = MathF.PI * rings[0].Radius / StreakWidth;
            for (var ring = 0; ring < rings.Length; ring++)
                for (var side = 0; side < sides; side++)
                {
                    var (sin, cos) = MathF.SinCos((side + 0.5f * (ring & 1)) * MathF.Tau / sides);
                    var radius = rings[ring].Radius * (0.86f + 0.28f * Random(seed * 1024 + (uint)(ring * 32 + side)));
                    // Up one half and back down the other, so the texture meets itself without a seam.
                    var turn = side <= half ? side / (float)half : (sides - side) / (float)(sides - half);
                    _around.Add((uint)_positions.Count, Streak(turn, rings[ring].Height));
                    Add(at + new Vector3(cos * radius, rings[ring].Height, sin * radius), new(cos, 0.15f, sin),
                        ring == 0 ? 0.7f : 1);
                }
            _around.Add((uint)_positions.Count, Streak(0.5f, tip));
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

            // Lime runs down. The long way along the axis turns the cracks into streaks.
            Vector2 Streak(float turn, float height) => new(turn * width, height / StreakLength);
        }

        // A flat stone with an uneven outline and, near the eye, a worn edge. Its lower side lies in the ground.
        internal void Plate(Vector3 at, float radius, float height, Vector3 up, int sides, bool worn, uint seed)
        {
            up = Vector3.Normalize(up);
            var side = Vector3.Normalize(Vector3.Cross(up, Vector3.UnitZ));
            var other = Vector3.Cross(side, up);
            Span<Vector3> edge = stackalloc Vector3[sides];
            for (var index = 0; index < sides; index++)
            {
                var (sin, cos) = MathF.SinCos((index + 0.55f * Random(seed * 1024 + (uint)index)) * MathF.Tau / sides);
                edge[index] = (side * cos + other * sin) * radius * (0.72f + 0.5f * Random(seed * 1024 + 64 + (uint)index));
            }
            // Broken rock is never quite flat, and no two faces look the same.
            var middle = at + up * (height * 1.18f);
            for (var index = 0; index < sides; index++)
                edge[index] += up * (height * 0.3f * (Random(seed * 1024 + 128 + (uint)index) - 0.5f));
            for (var index = 0; index < sides; index++)
            {
                var (from, to) = (edge[index], edge[(index + 1) % sides]);
                var (top, shoulder) = (worn ? 0.9f : 1, worn ? 0.72f : 1);
                var (a, b) = (at + from * top + up * height, at + to * top + up * height);
                Face(middle, a, b, 1);
                var (c, d) = (at + from + up * height * shoulder, at + to + up * height * shoulder);
                if (worn)
                {
                    Face(a, c, b, 1);
                    Face(b, c, d, 1);
                }
                var (e, f) = (at + from * 1.04f - up * 0.28f, at + to * 1.04f - up * 0.28f);
                Face(c, e, d, 0.75f);
                // Far away one corner of the lower edge is enough.
                if (worn)
                    Face(d, e, f, 0.75f);
            }

            void Face(Vector3 a, Vector3 b, Vector3 c, float open)
            {
                var normal = Vector3.Cross(b - a, c - a);
                normal = normal.LengthSquared() > 1e-14f ? Vector3.Normalize(normal) : up;
                if (Vector3.Dot(normal, (a + b + c) / 3 - at) < 0)
                    ((b, c), normal) = ((c, b), -normal);
                open *= 0.8f + 0.2f * Random(seed * 1024 + 192 + (uint)_indices.Count);
                foreach (var point in new[] { a, b, c })
                {
                    _indices.Add((uint)_positions.Count);
                    Add(point, normal, open);
                }
            }
        }

        // A low rim with still, dark water inside.
        internal void Ring(float radius, int sides, bool near)
        {
            ReadOnlySpan<(float Out, float Height)> profile = near ? [(0.86f, 0.01f), (1, 0.06f), (1.5f, -0.20f)] : [(0.95f, 0.05f), (1.5f, -0.20f)];
            var first = (uint)_positions.Count;
            for (var side = 0; side < sides; side++)
            {
                var (sin, cos) = MathF.SinCos(side * MathF.Tau / sides);
                var reach = Shore(side);
                foreach (var (part, height) in profile)
                    Add(new(cos * reach * part, height, sin * reach * part), Vector3.UnitY, height > 0.04f ? 1 : 0.85f);
            }
            var step = (uint)profile.Length;
            var center = _water = (uint)_positions.Count;
            _positions.Add(new(0, Water, 0));
            _colors.Add(WaterColor);
            for (var side = 0; side < sides; side++)
            {
                var (sin, cos) = MathF.SinCos(side * MathF.Tau / sides);
                var reach = Shore(side) * 0.97f;
                _positions.Add(new(cos * reach, Water, sin * reach));
                _colors.Add(WaterColor);
            }
            for (uint side = 0; side < sides; side++)
            {
                var next = (side + 1) % (uint)sides;
                for (uint ring = 0; ring + 1 < step; ring++)
                {
                    var (a, b) = (first + side * step + ring, first + next * step + ring);
                    _indices.AddRange([a, b, a + 1, a + 1, b, b + 1]);
                }
                _indices.AddRange([center, center + 1 + next, center + 1 + side]);
            }

            // A soft outline without corners.
            float Shore(int side)
            {
                var turn = side * MathF.Tau / sides;
                return radius * (1 + 0.13f * MathF.Sin(2 * turn + 0.7f) + 0.08f * MathF.Sin(3 * turn + 2.1f) + 0.03f * MathF.Sin(5 * turn));
            }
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

        // The light comes from sun and lamp. The mesh holds only what the sky or the ceiling would add.
        private void Add(Vector3 position, Vector3 normal, float open)
        {
            _positions.Add(position);
            var light = open * (0.90f + 0.10f * normal.Y);
            _colors.Add(0xff000000u | (uint)MathF.Round(Math.Clamp(light, 0, 1) * 255) * 0x010101u);
        }

        internal RenderMesh Build() => RenderMesh.Create(_positions.ToArray(), _indices.ToArray(), _colors.ToArray());

        /// <summary>Every corner with its normal and its place on the texture. Water stays at the one place that changes nothing.</summary>
        internal List<ReferenceFoliage.Corner> Corners(int lod, Vector2 still)
        {
            // Up close dripstones have no edges. Far away their few sides meet too sharply to look round.
            var corners = ReferenceSurfaces.StoneCorners(Build(), lod != 0 ? ReferenceSurfaces.FarEdge : _around.Count > 0 ? 0 : ReferenceSurfaces.NearEdge,
                ReferenceSurfaces.CaveMeters);
            for (var index = 0; index < corners.Count; index++)
                if (_around.TryGetValue(_indices[index], out var place))
                    corners[index] = corners[index] with { Uv = place };
                else if (_indices[index] >= _water)
                    corners[index] = corners[index] with { Uv = still, Normal = Vector3.UnitY };
            return corners;
        }
    }

    // Water shows the dark of the cave. Its color is a share of the lime around it, AABBGGRR.
    private const float Water = 0.03f;
    private const uint WaterColor = 0xff4a3c24;

    private static float Random(uint value)
    {
        value = (value ^ 0x9e3779b9u) * 0x85ebca6bu;
        value = (value ^ value >> 13) * 0xc2b2ae35u;
        return ((value ^ value >> 16) >> 8) / 16777216f;
    }
}
