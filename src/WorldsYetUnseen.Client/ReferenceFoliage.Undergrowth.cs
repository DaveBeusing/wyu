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
                    corners.AddRange([new(a, default, green * (0.20f + 0.40f * from), default), new(tip, default, green * (0.55f + 0.45f * along), default),
                        new(b, default, green * (0.28f + 0.47f * to), default)]);
                }
            }

            Vector3 At(float along) => foot + outward * (length * along) + Vector3.UnitY * (length * along * (rise - 1.05f * along) - 0.03f);
        }
    }

    /// <summary>A low dome of leaves around a dark inside.</summary>
    internal static RenderMesh Bush(int lod)
    {
        var near = lod == 0;
        var corners = new List<Corner>();
        if (near)
            Shells(corners, BushClumps, 40, 0.86f, 0.7f, Light);
        else
            Sprays(corners, BushClumps, 1.08f, 33_300, Light);
        Leaves(corners, BushClumps, (near ? BushNearTriangles : BushFarTriangles) - corners.Count / 3, near ? 0.125f : 0.22f, 30_000, Light);
        return Plain(corners);

        static float Light(Vector3 place, float up) => (0.72f + 0.28f * up) * Math.Clamp(0.36f + 1.05f * place.Y, 0.2f, 1);
    }

    private static readonly Clump[] BushClumps =
    [
        new(new(0.02f, 0.26f, 0), new(0.36f, 0.34f, 0.36f)), new(new(0.27f, 0.20f, 0.14f), new(0.29f, 0.24f, 0.29f)),
        new(new(-0.26f, 0.22f, 0.16f), new(0.29f, 0.26f, 0.29f)), new(new(-0.04f, 0.19f, -0.29f), new(0.30f, 0.24f, 0.28f)),
    ];

    // The round parts of a crown. Together they are as wide and as high as a spruce.
    private static readonly Clump[] BroadleafClumps =
    [
        new(new(0.05f, 2.75f, 0), new(0.74f, 0.70f, 0.74f)), new(new(0.10f, 3.66f, 0.05f), new(0.56f, 0.46f, 0.56f)),
        new(new(-0.48f, 3.24f, -0.40f), new(0.56f, 0.46f, 0.56f)), new(new(0.62f, 3.10f, -0.40f), new(0.54f, 0.44f, 0.54f)),
        new(new(0.30f, 3.06f, 0.68f), new(0.56f, 0.44f, 0.56f)), new(new(-0.76f, 2.72f, 0.36f), new(0.56f, 0.42f, 0.56f)),
        new(new(0.84f, 2.36f, 0.28f), new(0.54f, 0.40f, 0.54f)), new(new(0.12f, 2.28f, -0.86f), new(0.54f, 0.42f, 0.54f)),
        new(new(-0.74f, 2.12f, -0.48f), new(0.52f, 0.40f, 0.52f)), new(new(-0.24f, 2.06f, 0.82f), new(0.52f, 0.40f, 0.52f)),
    ];

    /// <summary>A tree whose limbs carry round clumps of leaves. Far away fewer and larger leaves cover the same clumps.</summary>
    internal static RenderMesh Broadleaf(int lod) => Plain(BroadleafCorners(lod));

    private static List<Corner> BroadleafCorners(int lod)
    {
        var near = lod == 0;
        var corners = new List<Corner>();
        var sides = near ? 7 : 3;
        for (var side = 0; side < sides; side++)
        {
            Corner foot0 = Wood(side, -Root, 0.19f), foot1 = Wood(side + 1, -Root, 0.19f), top0 = Wood(side, 2, 0.11f), top1 = Wood(side + 1, 2, 0.11f);
            corners.AddRange([foot0, top0, foot1, foot1, top0, top1]);
        }
        if (near)
        {
            // The lowest clumps hang free, so their limbs are seen from below.
            var branches = new SwayBranch[BroadleafClumps.Length];
            for (var own = 0; own < branches.Length; own++)
            {
                var (root, tip) = (new Vector3(0, own < 5 ? 2 : 1.55f, 0), BroadleafClumps[own].Middle);
                branches[own] = SwayBranch.Reaching(root, tip, 0.9f);
                var first = corners.Count;
                if (own >= 5)
                    Limb(corners, root, tip, 0.06f, 0.03f, 3, 0.35f, Bark);
                Hang(corners, first, branches[own]);
            }
            Shells(corners, BroadleafClumps, 110, 0.84f, 0.7f, Light, branches);
            Leaves(corners, BroadleafClumps, BroadleafNearTriangles - corners.Count / 3, 0.15f, 51_000, Light, branches);
        }
        else
        {
            Sprays(corners, BroadleafClumps, 1.20f, 54_000, Light);
            Leaves(corners, BroadleafClumps.AsSpan(1), BroadleafFarTriangles - corners.Count / 3, 0.30f, 53_000, Light);
        }
        return corners;

        Corner Wood(int side, float height, float radius)
        {
            var (sin, cos) = MathF.SinCos(side % sides * MathF.Tau / sides);
            return new(new(cos * radius, height, sin * radius), default, Bark * (0.70f + 0.18f * cos - (height > 1 ? 0.35f : 0)), default);
        }

        // Dark below each clump and towards the middle and the foot of the crown.
        static float Light(Vector3 place, float up) => (0.66f + 0.30f * up) *
            Math.Clamp(0.30f + 0.28f * (place.Y - 1.6f) + 0.30f * MathF.Sqrt(place.X * place.X + place.Z * place.Z), 0.25f, 1);
    }

    /// <summary>A broken trunk along the X axis with moss on top. It lies partly in the ground.</summary>
    internal static RenderMesh Log(int lod)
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
            corners.AddRange([thick0 with { Color = pale * 0.8f }, thick1 with { Color = pale * 0.8f }, new(new(-LogReach + 0.05f, LogRadius * 0.45f, 0), default, pale * 0.55f, default)]);
            if (near)
                corners.AddRange([thin1 with { Color = pale * 0.7f }, thin0 with { Color = pale * 0.7f }, new(new(LogReach - 0.05f, LogRadius * 0.45f, 0), default, pale * 0.5f, default)]);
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
        return Plain(corners);

        Corner At(int side, int end)
        {
            side %= sides;
            var (sin, cos) = MathF.SinCos((side + 0.5f) * MathF.Tau / sides);
            var jagged = 0.10f * Random((uint)(side + 40_100 + 50 * end));
            var radius = LogRadius * (end < 0 ? 1 : 0.72f);
            var color = Vector3.One * (0.42f + 0.30f * sin + 0.05f * cos);
            if (sin > 0.5f)
                color = Vector3.Lerp(color, Moss * 0.85f, 0.75f);
            return new(new(end * (LogReach - jagged), LogRadius * 0.45f + radius * sin, radius * cos), default, color, default);
        }
    }
}
