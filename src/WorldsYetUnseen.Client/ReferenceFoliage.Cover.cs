using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

// Patches of low growth for worlds whose climate chooses the plants.
internal static partial class ReferenceFoliage
{
    /// <summary>Radius of a patch. Twelve of them on a cell of 64 m² leave few gaps.</summary>
    internal const float CoverRadius = 1.7f;
    /// <summary>Beyond it the cover has faded out.</summary>
    internal const float CoverRange = 42;

    // In the order of the zones: ice, tundra, taiga, steppe, meadow, forest, desert, savanna, rain forest.
    private static readonly Vector3[] ZoneGrass =
    [
        new(0.160f, 0.170f, 0.110f), new(0.175f, 0.165f, 0.070f), new(0.115f, 0.150f, 0.055f), new(0.330f, 0.285f, 0.110f), new(0.165f, 0.215f, 0.058f),
        new(0.110f, 0.165f, 0.045f), new(0.380f, 0.320f, 0.160f), new(0.400f, 0.315f, 0.105f), new(0.085f, 0.165f, 0.035f),
    ];
    private static readonly Vector3 PebbleColor = new(0.205f, 0.190f, 0.170f);
    private static readonly Vector3 FlowerLeaf = new(0.55f, 0.82f, 0.22f);

    // These keys follow those of the undergrowth.
    private const uint FirstCoverKey = 1005;
    private static readonly Lazy<D3D12PropAsset[]> LazyCover = new(() =>
        [.. Enumerable.Range(0, (int)ReferenceCoverKind.None).Select(static kind => Patch((ReferenceCoverKind)kind))]);

    /// <summary>The models of the ground cover, in the order of <see cref="ReferenceCoverKind"/>.</summary>
    internal static D3D12PropAsset[] Cover => LazyCover.Value;

    internal static RenderMesh CoverMesh(ReferenceCoverKind kind, int lod) => kind switch
    {
        ReferenceCoverKind.Turf => Turf(lod),
        ReferenceCoverKind.TallGrass => TallGrass(lod),
        ReferenceCoverKind.Flowers => Flowers(lod, false),
        ReferenceCoverKind.Bellflowers => Flowers(lod, true),
        ReferenceCoverKind.Heath => Heath(lod),
        ReferenceCoverKind.ForestFloor => ForestFloor(lod),
        ReferenceCoverKind.Pebbles => Pebbles(lod),
        ReferenceCoverKind.Reeds => Reeds(lod),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static D3D12PropAsset Patch(ReferenceCoverKind kind)
    {
        var (near, far) = (CoverMesh(kind, 0), CoverMesh(kind, 1));
        var reach = 0f;
        foreach (var position in near.Positions)
            reach = MathF.Max(reach, position.Length());
        foreach (var position in far.Positions)
            reach = MathF.Max(reach, position.Length());
        return new(new(FirstCoverKey + (uint)kind, 1, reach * 1.0001f, CoverRange, 10, 13), near, far);
    }

    /// <summary>Color of one patch. Grass takes most of it from the ground below. Gaps between the blades and blades thinner
    /// than a pixel then keep the color of the meadow, near and far.</summary>
    internal static uint CoverTint(ReferenceCoverKind kind, in ClimateSample climate, uint ground, ulong hash)
    {
        var light = 0.84f + 0.16f * ((hash >> 24 & 255) / 255f);
        if (kind == ReferenceCoverKind.Pebbles)
            return Pack(PebbleColor * light);
        var grass = Vector3.Zero;
        for (var zone = 0; zone < ZoneGrass.Length; zone++)
            grass += climate.Weights[zone] / 255f * ZoneGrass[zone];
        var dry = (hash >> 16 & 255) / 255f;
        return Pack(kind switch
        {
            // Petals keep their own color, so the mesh holds that of the leaves.
            ReferenceCoverKind.Flowers or ReferenceCoverKind.Bellflowers or ReferenceCoverKind.Heath => new Vector3(0.30f) * light,
            ReferenceCoverKind.ForestFloor => Vector3.Lerp(grass, new(0.150f, 0.120f, 0.055f), 0.35f * dry) * light,
            ReferenceCoverKind.Reeds => Vector3.Lerp(new(0.150f, 0.190f, 0.065f), new(0.240f, 0.200f, 0.090f), dry) * light,
            _ => Vector3.Lerp(grass, new Vector3(ground & 255, ground >> 8 & 255, ground >> 16 & 255) / 255, 0.7f) *
                (1.30f * light) * Vector3.Lerp(new(0.94f, 1.02f, 1), new(1.10f, 0.96f, 0.86f), dry),
        });
    }

    /// <summary>Short blades over the whole patch. Neighbouring patches close to a meadow.</summary>
    private static RenderMesh Turf(int lod)
    {
        var corners = new List<Corner>();
        Blades(corners, lod == 0 ? 720 : 150, 60_000, lod == 0 ? 0.0075f : 0.024f, 0.12f, 0.22f, lod == 0, Vector3.One);
        return Plain(corners);
    }

    private static RenderMesh TallGrass(int lod)
    {
        var near = lod == 0;
        var corners = new List<Corner>();
        Blades(corners, near ? 520 : 130, 64_000, near ? 0.0070f : 0.022f, 0.38f, 0.46f, near, Vector3.One);
        // Seed heads above the blades.
        for (var stem = 0; stem < (near ? 26 : 8); stem++)
        {
            var seed = (uint)(stem * 8 + 66_000);
            var foot = CoverPlace(stem, near ? 26 : 8, seed);
            var height = 0.72f + 0.34f * Random(seed + 2);
            var lean = Around(Random(seed + 3)) * 0.14f;
            var aside = Around(Random(seed + 4)) * (near ? 0.010f : 0.026f);
            Vector3 low = foot + lean * 0.7f + Vector3.UnitY * (height * 0.76f), high = foot + lean * 1.3f + Vector3.UnitY * height;
            var pale = new Vector3(1, 0.88f, 0.80f);
            corners.AddRange([Tone(foot - Vector3.UnitY * 0.06f, pale * 0.3f), Tone(low - aside * 0.5f, pale * 0.7f), Tone(low + aside * 0.5f, pale * 0.7f),
                Tone(low - aside, pale * 0.8f), Tone(low + aside, pale * 0.8f), Tone(high, pale)]);
        }
        return Plain(corners);
    }

    private static RenderMesh Flowers(int lod, bool blue)
    {
        var near = lod == 0;
        var corners = new List<Corner>();
        Blades(corners, near ? 480 : 110, blue ? 72_000u : 68_000u, near ? 0.0065f : 0.030f, 0.13f, 0.20f, near, FlowerLeaf);
        var count = near ? 44 : 26;
        for (var stem = 0; stem < count; stem++)
        {
            var seed = (uint)(stem * 8 + (blue ? 76_000 : 75_000));
            var foot = CoverPlace(stem, count, seed);
            var height = 0.22f + 0.20f * Random(seed + 2);
            var head = foot + Around(Random(seed + 3)) * 0.06f + Vector3.UnitY * height;
            var hue = Random(seed + 4);
            var petal = blue ? Vector3.Lerp(new(0.42f, 0.30f, 1), new(0.85f, 0.40f, 0.95f), hue)
                : hue < 0.55f ? new Vector3(1, 0.78f, 0.10f) : new Vector3(1, 0.97f, 0.90f);
            var size = (near ? 0.034f : 0.060f) * (0.8f + 0.5f * Random(seed + 5));
            if (near)
            {
                var side = Around(Random(seed + 6)) * 0.005f;
                corners.AddRange([Tone(foot - side, FlowerLeaf * 0.3f), Tone(foot + side, FlowerLeaf * 0.3f), Tone(head, FlowerLeaf * 0.8f)]);
            }
            // Two crossed triangles, tilted to the light. They read as petals from every side.
            for (var half = 0; half < (near ? 2 : 1); half++)
                for (var corner = 0; corner < 3; corner++)
                {
                    var turn = Around(Random(seed + 7) + (corner + 0.5f * half) / 3);
                    corners.Add(Tone(head + turn * size + Vector3.UnitY * (size * (blue ? -0.7f : 0.35f) * (corner == 0 ? 1 : 0.3f)), petal * (half == 0 ? 1 : 0.86f)));
                }
        }
        return Plain(corners);
    }

    /// <summary>Cushions of small shrubs with a purple bloom, as they cover cold ground.</summary>
    private static RenderMesh Heath(int lod)
    {
        var near = lod == 0;
        var (shrubs, leaves) = near ? (16, 56) : (14, 12);
        var corners = new List<Corner>();
        for (var shrub = 0; shrub < shrubs; shrub++)
        {
            var own = (uint)(shrub * 512 + 80_000);
            var foot = CoverPlace(shrub, shrubs, own);
            var size = 0.17f + 0.16f * Random(own + 2);
            var bloom = Random(own + 3);
            for (var leaf = 0; leaf < leaves; leaf++)
            {
                var seed = own + 8 + (uint)leaf * 8;
                var height = (leaf + 0.5f) / leaves;
                var ring = MathF.Sqrt(1 - height * height);
                var outward = new Vector3(ring * MathF.Cos(leaf * 2.39996f), 0.72f * height, ring * MathF.Sin(leaf * 2.39996f));
                var place = foot + outward * size * (0.8f + 0.3f * Random(seed));
                var across = Around(Random(seed + 1)) * (size * (near ? 0.075f : 0.17f));
                var along = (outward + Vector3.UnitY * 0.6f) * (size * (near ? 0.24f : 0.40f));
                var color = Random(seed + 2) < 0.45f * bloom ? new Vector3(0.58f, 0.30f, 0.44f) : Vector3.Lerp(new(0.34f, 0.40f, 0.15f), new(0.52f, 0.34f, 0.17f), Random(seed + 3));
                color *= 0.45f + 0.55f * height;
                corners.AddRange([Tone(place - across - along * 0.4f, color * 0.55f), Tone(place + across - along * 0.4f, color * 0.55f), Tone(place + along, color)]);
            }
        }
        return Plain(corners);
    }

    /// <summary>Low broad leaves and fallen twigs in the shade of trees.</summary>
    private static RenderMesh ForestFloor(int lod)
    {
        var near = lod == 0;
        var count = near ? 120 : 44;
        var corners = new List<Corner>();
        for (var leaf = 0; leaf < count; leaf++)
        {
            var seed = (uint)(leaf * 8 + 90_000);
            var foot = CoverPlace(leaf, count, seed);
            var outward = Around(Random(seed + 2));
            var aside = new Vector3(-outward.Z, 0, outward.X);
            var length = (near ? 0.13f : 0.22f) * (0.7f + 0.7f * Random(seed + 3));
            var rise = 0.02f + 0.15f * Random(seed + 4);
            var fallen = Random(seed + 5) < 0.28f;
            if (fallen)
                rise = 0.012f;
            var color = (fallen ? new Vector3(1, 0.62f, 0.50f) : new Vector3(0.62f, 0.90f, 0.62f)) * (0.55f + 0.45f * Random(seed + 6));
            Vector3 root = foot + Vector3.UnitY * rise, tip = root + outward * length + Vector3.UnitY * (fallen ? 0.005f : 0.25f * length);
            var wide = Vector3.Lerp(root, tip, 0.45f) + Vector3.UnitY * (fallen ? 0.008f : 0.12f * length);
            corners.AddRange([Tone(root, color * 0.5f), Tone(wide - aside * (0.34f * length), color * 0.85f), Tone(tip, color),
                Tone(root, color * 0.5f), Tone(tip, color), Tone(wide + aside * (0.34f * length), color * 0.72f)]);
        }
        Blades(corners, near ? 90 : 20, 91_000, near ? 0.0065f : 0.03f, 0.12f, 0.20f, near, new(0.75f, 0.95f, 0.75f));
        return Plain(corners);
    }

    /// <summary>Small stones, half sunk into the ground.</summary>
    private static RenderMesh Pebbles(int lod)
    {
        var near = lod == 0;
        var (stones, sides) = near ? (34, 5) : (13, 3);
        var corners = new List<Corner>();
        for (var stone = 0; stone < stones; stone++)
        {
            var seed = (uint)(stone * 16 + 95_000);
            var foot = CoverPlace(stone, stones, seed);
            // Many small ones and a few large ones.
            var size = 0.022f + 0.085f * MathF.Pow(Random(seed + 2), 3) + (near ? 0 : 0.02f);
            var top = foot + Vector3.UnitY * (size * (0.45f + 0.35f * Random(seed + 3)));
            var tone = Vector3.Lerp(new(1, 0.97f, 0.93f), new(0.86f, 0.90f, 1), Random(seed + 4)) * (0.55f + 0.45f * Random(seed + 5));
            for (var side = 0; side < sides; side++)
            {
                Vector3 a = Edge(side), b = Edge(side + 1);
                var light = 0.66f + 0.24f * MathF.Cos((side + 0.5f) * MathF.Tau / sides);
                corners.AddRange([Tone(a, tone * (0.6f * light)), Tone(top, tone), Tone(b, tone * (0.6f * light))]);
            }

            Vector3 Edge(int side) => foot + Around((side % sides + 0.3f * Random(seed + 6 + (uint)(side % sides))) / sides) * size - Vector3.UnitY * 0.01f;
        }
        return Plain(corners);
    }

    /// <summary>Stalks at the edge of a lake, some with a brown head.</summary>
    private static RenderMesh Reeds(int lod)
    {
        var near = lod == 0;
        var count = near ? 96 : 36;
        var corners = new List<Corner>();
        Blades(corners, count, 98_000, near ? 0.009f : 0.026f, 0.85f, 0.75f, near, Vector3.One, 0.45f);
        for (var stem = 0; stem < (near ? 14 : 6); stem++)
        {
            var seed = (uint)(stem * 8 + 99_000);
            var foot = CoverPlace(stem, 14, seed);
            var height = 1.15f + 0.45f * Random(seed + 2);
            var aside = Around(Random(seed + 3)) * (near ? 0.022f : 0.034f);
            Vector3 low = foot + Vector3.UnitY * height, high = low + Vector3.UnitY * 0.17f;
            var (stalk, brown) = (new Vector3(0.8f, 0.85f, 0.7f), new Vector3(0.62f, 0.30f, 0.30f));
            corners.AddRange([Tone(foot - Vector3.UnitY * 0.3f, stalk * 0.3f), Tone(low - aside * 0.3f, stalk * 0.8f), Tone(low + aside * 0.3f, stalk * 0.8f),
                Tone(low - aside, brown * 0.8f), Tone(high, brown), Tone(low + aside, brown * 0.8f)]);
        }
        return Plain(corners);
    }

    // Blades with their own lean. Up close every third has a bend, the others are single triangles.
    private static void Blades(List<Corner> corners, int count, uint first, float width, float low, float range, bool bent, Vector3 color, float slant = 1)
    {
        for (var blade = 0; blade < count; blade++)
        {
            var seed = first + (uint)blade * 8;
            var foot = CoverPlace(blade, count, seed);
            var height = low + range * Random(seed + 2);
            var lean = Around(Random(seed + 3)) * (slant * height * (0.12f + 0.42f * Random(seed + 4)));
            var side = Around(Random(seed + 5)) * (width * (0.75f + 0.5f * Random(seed + 6)));
            var own = color * (Random(seed + 7) < 0.16f ? DryBlade : new Vector3(0.90f, 0.95f, 0.84f) * (0.74f + 0.3f * Random(seed + 6)));
            var root = foot - Vector3.UnitY * 0.06f;
            var tip = foot + lean + Vector3.UnitY * height;
            if (!bent || blade % 3 != 0)
            {
                corners.AddRange([Tone(root - side, own * 0.42f), Tone(root + side, own * 0.42f), Tone(tip, own)]);
                continue;
            }
            var middle = foot + lean * 0.30f + Vector3.UnitY * (0.58f * height);
            corners.AddRange([Tone(root - side, own * 0.40f), Tone(root + side, own * 0.40f), Tone(middle + side * 0.7f, own * 0.74f),
                Tone(root - side, own * 0.40f), Tone(middle + side * 0.7f, own * 0.74f), Tone(middle - side * 0.7f, own * 0.74f),
                Tone(middle - side * 0.7f, own * 0.74f), Tone(middle + side * 0.7f, own * 0.74f), Tone(tip, own)]);
        }
    }

    // The golden angle spreads the feet evenly, and the rim is ragged so that no circle shows.
    private static Vector3 CoverPlace(int index, int count, uint seed) =>
        Around(index * 0.381966f + 0.08f * Random(seed)) * (CoverRadius * MathF.Sqrt((index + 0.5f) / count) * (0.84f + 0.16f * Random(seed + 1)));

    private static Vector3 Around(float turn)
    {
        var (sin, cos) = MathF.SinCos(turn * MathF.Tau);
        return new(cos, 0, sin);
    }

    private static Corner Tone(Vector3 place, Vector3 color) => new(place, default, Vector3.Clamp(color, Vector3.Zero, Vector3.One), default);
}
