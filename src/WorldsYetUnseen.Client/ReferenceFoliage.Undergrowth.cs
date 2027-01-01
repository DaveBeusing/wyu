using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

// Ferns, bushes, fallen trunks and broadleaf trees for worlds whose climate chooses the plants.
internal static partial class ReferenceFoliage
{
    internal const int FernNearTriangles = 320, FernFarTriangles = 48;
    private const int FernPlants = 4;
    internal const int BushNearTriangles = 150, BushFarTriangles = 40;
    internal const int LogNearTriangles = 41, LogFarTriangles = 12;
    internal const int BroadleafNearTriangles = 1000, BroadleafFarTriangles = 96;
    // Half length and radius of a fallen trunk. Its collision box uses them too.
    internal const float LogReach = 1.2f, LogRadius = 0.17f;
    private static readonly Vector3 FernColor = new(0.105f, 0.175f, 0.050f);
    private static readonly Vector3 BushColor = new(0.095f, 0.145f, 0.050f);
    private static readonly Vector3 LogColor = new(0.150f, 0.120f, 0.090f);
    private static readonly Vector3 LeafColor = new(0.130f, 0.185f, 0.050f);
    private static readonly Vector3 Moss = new(0.62f, 1, 0.45f);

    // The model keys stay clear of the building blocks, which count up from 5 on the same stream.
    private static readonly Lazy<D3D12PropAsset[]> LazyUndergrowth = new(() =>
    [
        new(new(1001, 1, 1.6f, 40, 9, 12), Fern(0), Fern(1)),
        new(new(1002, 1, 0.95f, 80, 12, 16), Bush(0), Bush(1)),
        new(new(1003, 1, 1.35f, 96, 16, 21), Log(0), Log(1)),
        // The same sphere and distances as the spruce.
        new(new(1004, 1, 4.5f, 128, 22, 28), Broadleaf(0), Broadleaf(1)),
    ]);

    /// <summary>The models after the four that every world has, in the order of <see cref="Gameplay.ReferencePlant"/>.</summary>
    internal static D3D12PropAsset[] Undergrowth => LazyUndergrowth.Value;

    /// <summary>A patch of ferns of different size. Pairs of leaflets get shorter towards the tip of each frond.</summary>
    internal static RenderMesh Fern(int lod)
    {
        var near = lod == 0;
        var (fronds, pairs) = near ? (8, 5) : (6, 1);
        var corners = new List<Corner>();
        for (var plant = 0; plant < FernPlants; plant++)
        {
            var own = (uint)(plant * 256 + 20_000);
            var turn = plant * 1.55f + 0.5f * Random(own);
            var middle = new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn)) * (0.42f + 0.20f * Random(own + 1));
            var size = 0.62f + 0.38f * Random(own + 2);
            for (var frond = 0; frond < fronds; frond++)
                Frond(middle, size, (frond + 0.6f * (Random(own + 8 + (uint)frond * 4) - 0.5f)) * MathF.Tau / fronds, own + 9 + (uint)frond * 4);
        }
        return Plain(corners);

        void Frond(Vector3 foot, float size, float angle, uint seed)
        {
            var length = 0.72f * size * (0.8f + 0.35f * Random(seed));
            var rise = 1.35f + 0.45f * Random(seed + 1);
            var outward = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var aside = new Vector3(-outward.Z, 0, outward.X);
            var green = Vector3.One * (0.80f + 0.20f * Random(seed + 2));
            for (var pair = 0; pair < pairs; pair++)
            {
                var (from, to) = ((pair + 0.1f) / pairs, MathF.Min(1, (pair + 1.3f) / pairs));
                Vector3 a = At(from), b = At(to);
                var along = (pair + 0.7f) / pairs;
                var width = length * (0.06f + 0.26f * MathF.Sin(MathF.PI * MathF.Pow(along, 0.65f)));
                for (var side = -1; side <= 1; side += 2)
                {
                    var tip = Vector3.Lerp(a, b, 0.8f) + aside * (side * width) - Vector3.UnitY * (0.25f * width);
                    // Dark in the middle of the plant and along the stem.
                    corners.AddRange([new(a, default, green * (0.20f + 0.40f * from), default, Leaf), new(tip, default, green * (0.55f + 0.45f * along), default, Leaf),
                        new(b, default, green * (0.28f + 0.47f * to), default, Leaf)]);
                }
            }

            Vector3 At(float along) => foot + outward * (length * along) + Vector3.UnitY * (length * along * (rise - 1.05f * along) - 0.03f);
        }
    }

    /// <summary>A low dome of leaves around a dark inside.</summary>
    internal static RenderMesh Bush(int lod)
    {
        var near = lod == 0;
        var leaves = near ? BushNearTriangles : BushFarTriangles;
        var corners = new List<Corner>();
        for (var leaf = 0; leaf < leaves; leaf++)
        {
            var seed = (uint)(leaf * 8 + 30_000);
            // Even heights and the golden angle spread the leaves over the dome.
            var height = (leaf + 0.5f) / leaves;
            var ring = MathF.Sqrt(1 - height * height);
            var angle = leaf * 2.39996f;
            var outward = new Vector3(ring * MathF.Cos(angle), height, ring * MathF.Sin(angle));
            // Three humps instead of a ball.
            var depth = (0.62f + 0.38f * Random(seed)) * (0.88f + 0.12f * MathF.Cos(3 * angle));
            var place = outward * new Vector3(0.60f, 0.62f, 0.60f) * depth + Vector3.UnitY * 0.02f;
            var across = Vector3.Normalize(Vector3.Cross(outward, new(Random(seed + 1) - 0.5f, 0.3f + Random(seed + 2), Random(seed + 3) - 0.5f)));
            var along = Vector3.Normalize(Vector3.Cross(across, outward) + outward * 0.7f);
            var size = (near ? 0.105f : 0.20f) * (0.8f + 0.4f * Random(seed + 4));
            var light = Vector3.One * Math.Clamp((0.30f + 0.62f * place.Y / 0.6f) * (0.45f + 0.65f * depth) + 0.14f * Random(seed + 5), 0.12f, 1);
            corners.AddRange([new(place - across * size - along * (0.5f * size), default, light * 0.65f, default, Leaf),
                new(place + across * size - along * (0.5f * size), default, light * 0.65f, default, Leaf), new(place + along * (1.3f * size), default, light, default, Leaf)]);
        }
        return Plain(corners);
    }

    // Middle and radius of the round parts of a crown. Together they are as wide and as high as a spruce.
    private static readonly Vector4[] CrownParts =
    [
        new(0, 2.60f, 0, 0.72f), new(0.12f, 3.62f, 0.05f, 0.52f), new(-0.42f, 3.22f, -0.38f, 0.54f), new(0.62f, 3.02f, -0.36f, 0.50f),
        new(0.30f, 3.00f, 0.66f, 0.52f), new(-0.72f, 2.70f, 0.34f, 0.54f), new(0.86f, 2.28f, 0.26f, 0.48f), new(0.10f, 2.18f, -0.84f, 0.50f),
        new(-0.70f, 2.08f, -0.46f, 0.48f), new(-0.22f, 2.05f, 0.80f, 0.48f),
    ];

    // The leaves hide the inside of a far crown almost completely, so the smallest closed shape is enough.
    private static readonly Vector3[] Octahedron = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
    private static readonly uint[] OctahedronTriangles = [0, 2, 4, 4, 2, 1, 1, 2, 5, 5, 2, 0, 0, 4, 3, 4, 1, 3, 1, 5, 3, 5, 0, 3];

    /// <summary>A tree with a round crown of leaves around a dark inside. Far away fewer and larger leaves keep the outline.</summary>
    internal static RenderMesh Broadleaf(int lod) => Plain(BroadleafCorners(lod));

    private static List<Corner> BroadleafCorners(int lod)
    {
        var near = lod == 0;
        var middle = new Vector3(0, 2.6f, 0);
        var corners = new List<Corner>();
        var sides = near ? 7 : 3;
        for (var side = 0; side < sides; side++)
        {
            Corner foot0 = Wood(side, -Root, 0.19f), foot1 = Wood(side + 1, -Root, 0.19f), top0 = Wood(side, 2, 0.11f), top1 = Wood(side + 1, 2, 0.11f);
            corners.AddRange([foot0, top0, foot1, foot1, top0, top1]);
        }

        var (points, triangles) = near ? ReferenceStones.Icosphere(1) : (Octahedron, OctahedronTriangles);
        var shell = new Corner[points.Length];
        for (var index = 0; index < points.Length; index++)
        {
            var reach = Reach(points[index]) * (near ? 0.86f : 1);
            var place = middle + points[index] * reach;
            shell[index] = new(place, default, Vector3.One * 0.6f * Light(place, reach), default, Leaf);
        }
        foreach (var index in triangles)
            corners.Add(shell[index]);

        var leaves = near ? BroadleafNearTriangles - 80 - 14 : BroadleafFarTriangles - 8 - 6;
        for (var leaf = 0; leaf < leaves; leaf++)
        {
            var seed = (uint)(leaf * 8 + 51_000);
            // Even heights and the golden angle spread the leaves over the crown.
            var height = 1 - 2 * (leaf + 0.5f) / leaves;
            var ring = MathF.Sqrt(1 - height * height);
            var outward = new Vector3(ring * MathF.Cos(leaf * 2.39996f), height, ring * MathF.Sin(leaf * 2.39996f));
            var reach = Reach(outward) * ((near ? 0.80f : 0.78f) + 0.26f * Random(seed));
            var place = middle + outward * reach;
            var across = Vector3.Normalize(Vector3.Cross(outward, new(Random(seed + 1) - 0.5f, Random(seed + 2) - 0.5f, Random(seed + 3) - 0.5f)));
            var along = Vector3.Normalize(Vector3.Cross(across, outward) + outward * (0.2f + 0.8f * Random(seed + 6)));
            var size = (near ? 0.100f : 0.320f) * (0.7f + 0.6f * Random(seed + 4));
            var light = Vector3.One * Math.Clamp(Light(place, reach) + 0.20f * (Random(seed + 5) - 0.5f), 0.12f, 1);
            corners.AddRange([new(place - across * size - along * (0.6f * size), default, light * 0.7f, default, Leaf),
                new(place + across * size - along * (0.6f * size), default, light * 0.7f, default, Leaf), new(place + along * (1.3f * size), default, light, default, Leaf)]);
        }
        return corners;

        Corner Wood(int side, float height, float radius)
        {
            var (sin, cos) = MathF.SinCos(side % sides * MathF.Tau / sides);
            return new(new(cos * radius, height, sin * radius), new(cos, 0, sin), Bark * (0.70f + 0.18f * cos - (height > 1 ? 0.35f : 0)), new((float)side / sides, height));
        }

        // Dark below and between the round parts.
        static float Light(Vector3 place, float reach) =>
            Math.Clamp((0.42f + 0.50f * (place.Y - 1.6f) / 2.4f) * (0.95f * reach - 0.05f), 0.12f, 1);

        // The outermost surface of all parts, seen from the middle of the crown.
        float Reach(Vector3 direction)
        {
            var reach = 0f;
            foreach (var part in CrownParts)
            {
                var offset = new Vector3(part.X, part.Y, part.Z) - middle;
                var along = Vector3.Dot(offset, direction);
                var room = part.W * part.W - offset.LengthSquared() + along * along;
                if (room > 0)
                    reach = MathF.Max(reach, along + MathF.Sqrt(room));
            }
            return reach;
        }
    }

    /// <summary>A broken trunk along the X axis with moss on top. It lies partly in the ground.</summary>
    internal static RenderMesh Log(int lod) => Plain(LogCorners(lod));

    private static List<Corner> LogCorners(int lod)
    {
        var near = lod == 0;
        var sides = near ? 9 : 4;
        var corners = new List<Corner>();
        for (var side = 0; side < sides; side++)
        {
            Corner thick0 = At(side, -1), thick1 = At(side + 1, -1), thin0 = At(side, 1), thin1 = At(side + 1, 1);
            corners.AddRange([thick0, thin0, thick1, thick1, thin0, thin1]);
            // Pale wood where the trunk broke.
            var pale = new Vector3(1, 0.86f, 0.66f);
            corners.AddRange([thick0 with { Color = pale * 0.8f, Normal = default }, thick1 with { Color = pale * 0.8f, Normal = default }, new(new(-LogReach + 0.05f, LogRadius * 0.45f, 0), default, pale * 0.55f, default)]);
            if (near)
                corners.AddRange([thin1 with { Color = pale * 0.7f, Normal = default }, thin0 with { Color = pale * 0.7f, Normal = default }, new(new(LogReach - 0.05f, LogRadius * 0.45f, 0), default, pale * 0.5f, default)]);
        }
        // Stumps of branches.
        for (var stump = 0; near && stump < 5; stump++)
        {
            var seed = (uint)(stump * 8 + 40_000);
            var x = -0.75f + 0.38f * stump;
            var lean = (stump & 1) == 0 ? 0.9f : -0.8f;
            var tip = new Vector3(x + 0.10f, LogRadius * 0.45f, 0) + Vector3.Normalize(new(0.25f, 1, lean)) * (0.26f + 0.16f * Random(seed));
            var foot = new Vector3(x, LogRadius * 0.9f, lean * LogRadius * 0.5f);
            corners.AddRange([new(foot - Vector3.UnitX * 0.035f, default, Vector3.One * 0.4f, default), new(foot + Vector3.UnitX * 0.035f, default, Vector3.One * 0.4f, default),
                new(tip, default, Vector3.One * 0.75f, default)]);
        }
        return corners;

        Corner At(int side, int end)
        {
            var around = (float)side / sides;
            side %= sides;
            var (sin, cos) = MathF.SinCos((side + 0.5f) * MathF.Tau / sides);
            var jagged = 0.10f * Random((uint)(side + 40_100 + 50 * end));
            var radius = LogRadius * (end < 0 ? 1 : 0.72f);
            var color = Vector3.One * (0.42f + 0.30f * sin + 0.05f * cos);
            if (sin > 0.5f)
                color = Vector3.Lerp(color, Moss * 0.85f, 0.75f);
            var x = end * (LogReach - jagged);
            return new(new(x, LogRadius * 0.45f + radius * sin, radius * cos), new(0, sin, cos), color, new(around, x));
        }
    }
}
