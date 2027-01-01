using System.Numerics;
using System.Runtime.InteropServices;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

// Small things between the ground cover: what trees and the sea leave behind, and plants that stand alone.
internal static partial class ReferenceFoliage
{
    private const uint FirstDetailKey = 1030;
    // Twigs and narrow leaves get thinner than a pixel sooner than a patch of grass and would flicker in the distance.
    private const float ThinRange = 30;
    // Lichen and moss against the gray of a stone.
    private static readonly Vector3 Lichen = new(0.96f, 1, 0.88f);
    private static readonly Vector3 Bleached = new(0.300f, 0.270f, 0.225f);

    private static readonly Lazy<D3D12PropAsset[]> LazyDetail = new(() =>
        [.. Enumerable.Range(0, (int)ReferenceDetailKind.None).Select(static kind => Piece((ReferenceDetailKind)kind))]);

    /// <summary>The models after the ground cover, in the order of <see cref="ReferenceDetailKind"/>.</summary>
    internal static D3D12PropAsset[] Detail => LazyDetail.Value;

    /// <summary>The far shapes have fewer corners. They are a little wider, so that they cover as much ground in the same light as the near ones.</summary>
    internal static RenderMesh DetailMesh(ReferenceDetailKind kind, int lod)
    {
        var corners = new List<Corner>();
        var near = lod == 0;
        switch (kind)
        {
            case ReferenceDetailKind.Branches: FallenBranches(corners, near); break;
            case ReferenceDetailKind.Stones: SunkStones(corners, near); break;
            case ReferenceDetailKind.YoungSpruce: YoungSpruce(corners, near); break;
            case ReferenceDetailKind.YoungBroadleaf: YoungBroadleaf(corners, near); break;
            case ReferenceDetailKind.Mushrooms: Mushrooms(corners, near); break;
            case ReferenceDetailKind.TallHerbs: TallHerbs(corners, near); break;
            case ReferenceDetailKind.DryShrub: DryShrub(corners, near); break;
            case ReferenceDetailKind.Agave: Agave(corners, near); break;
            case ReferenceDetailKind.Moss: MossCushions(corners, near); break;
            case ReferenceDetailKind.LargeLeaves: LargeLeaves(corners, near); break;
            case ReferenceDetailKind.Seaweed: Seaweed(corners, near); break;
            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }
        // Thin leaves let sunlight through. Dry wood, stones, fleshy leaves and wet seaweed do not.
        var leaf = kind switch
        {
            ReferenceDetailKind.YoungBroadleaf or ReferenceDetailKind.TallHerbs or ReferenceDetailKind.LargeLeaves => Leaf,
            ReferenceDetailKind.YoungSpruce or ReferenceDetailKind.Moss => Needles,
            _ => 0,
        };
        foreach (ref var corner in CollectionsMarshal.AsSpan(corners))
            corner = corner with { Leaf = leaf };
        return Plain(corners);
    }

    /// <summary>Whether a model is a young tree. It stands upright on a slope, the others follow the ground.</summary>
    internal static bool IsUpright(ReferenceDetailKind kind) => kind is ReferenceDetailKind.YoungSpruce or ReferenceDetailKind.YoungBroadleaf;

    /// <summary>Beyond it a model has faded out.</summary>
    internal static float DetailRange(ReferenceDetailKind kind) =>
        kind is ReferenceDetailKind.TallHerbs or ReferenceDetailKind.DryShrub or ReferenceDetailKind.Agave ? ThinRange : CoverRange;

    private static D3D12PropAsset Piece(ReferenceDetailKind kind)
    {
        var (near, far) = (DetailMesh(kind, 0), DetailMesh(kind, 1));
        var reach = 0f;
        foreach (var position in near.Positions)
            reach = MathF.Max(reach, position.Length());
        foreach (var position in far.Positions)
            reach = MathF.Max(reach, position.Length());
        return new(new(FirstDetailKey + (uint)kind, 1, reach * 1.0001f, DetailRange(kind), 10, 13), near, far);
    }

    /// <summary>The brightest color of one piece.</summary>
    /// <param name="ground">Color of the ground below.</param>
    /// <param name="beach">Whether the sea has left it here.</param>
    internal static uint DetailTint(ReferenceDetailKind kind, in ClimateSample climate, Vector3 ground, bool beach, ulong hash)
    {
        var light = 0.82f + 0.18f * ((hash >> 24 & 255) / 255f);
        var own = (hash >> 32 & 255) / 255f;
        var dry = (climate.Weights[(int)ClimateZone.Desert] + 0.6f * climate.Weights[(int)ClimateZone.Savanna] + 0.4f * climate.Weights[(int)ClimateZone.Steppe]) / 255f;
        return Pack(light * (kind switch
        {
            // Sun and salt bleach dead wood.
            ReferenceDetailKind.Branches => Vector3.Lerp(LogColor, Bleached, beach ? 0.9f : dry),
            // Dust and sand lie on a stone.
            ReferenceDetailKind.Stones => Vector3.Lerp(RockColor, Vector3.Min(ground, new(0.34f)), 0.20f),
            ReferenceDetailKind.YoungSpruce => TreeColor * Vector3.Lerp(new(1, 1.12f, 1), new(1.20f, 1.16f, 0.90f), own),
            ReferenceDetailKind.YoungBroadleaf => LeafColor * Vector3.Lerp(new(0.90f, 1.05f, 1), new(1.20f, 1.06f, 0.80f), own),
            ReferenceDetailKind.DryShrub => Vector3.Lerp(new(0.230f, 0.205f, 0.120f), new(0.290f, 0.225f, 0.140f), own),
            ReferenceDetailKind.Agave => Vector3.Lerp(new(0.165f, 0.215f, 0.150f), new(0.200f, 0.220f, 0.110f), own),
            ReferenceDetailKind.Moss => Vector3.Lerp(new(0.095f, 0.132f, 0.042f), new(0.140f, 0.152f, 0.060f), own),
            ReferenceDetailKind.LargeLeaves => Vector3.Lerp(new(0.070f, 0.170f, 0.035f), new(0.115f, 0.190f, 0.040f), own),
            ReferenceDetailKind.Seaweed => new(0.300f, 0.270f, 0.225f),
            // Caps and petals keep their own color, so the mesh holds that of the stems.
            _ => new Vector3(0.32f),
        }));
    }

    /// <summary>Broken branches with their twigs, flat on the ground, and a few dry leaves.</summary>
    private static void FallenBranches(List<Corner> corners, bool near)
    {
        for (var branch = 0; branch < 4; branch++)
        {
            var seed = (uint)(branch * 128 + 200_000);
            var along = Around(0.27f * branch + 0.16f * Random(seed));
            var aside = new Vector3(-along.Z, 0, along.X);
            var middle = Around(Random(seed + 1)) * (0.42f * Random(seed + 2));
            var half = 0.34f + 0.42f * Random(seed + 3);
            var thick = 0.016f + 0.026f * Random(seed + 4);
            // One end rests on the ground and the bend lies a little higher.
            Vector3 foot = middle - along * half + Vector3.UnitY * (thick * 0.5f), tip = middle + along * half + Vector3.UnitY * (0.03f + 0.10f * Random(seed + 5));
            var bend = middle + aside * (0.22f * half * (Random(seed + 6) - 0.5f)) + Vector3.UnitY * (thick + 0.03f);
            if (!near)
            {
                // Thicker than up close, or it would be thinner than a pixel.
                var (wide, high) = (aside * (1.3f * thick), Vector3.UnitY * (2 * thick));
                corners.AddRange([Tone(foot + wide, new(0.55f)), Tone(foot + high, new(0.75f)), Tone(tip, new(0.8f)), Tone(foot - wide, new(0.45f)), Tone(foot + high, new(0.75f)), Tone(tip, new(0.8f))]);
                foreach (var side in (ReadOnlySpan<int>)[-1, 1])
                    corners.AddRange([Tone(middle, new(0.5f)), Tone(middle + high, new(0.6f)), Tone(Vector3.Lerp(middle, tip, 0.75f) + along * 0.2f + aside * (side * 0.27f) + Vector3.UnitY * 0.06f, new(0.75f))]);
                continue;
            }
            Limb(corners, foot, bend, thick, thick * 0.75f, 5, 0.06f, Vector3.One);
            Limb(corners, bend, tip, thick * 0.75f, thick * 0.25f, 4, 0.02f, Vector3.One);
            for (var twig = 0; twig < 6; twig++)
            {
                var own = seed + 16 + (uint)twig * 8;
                var start = Vector3.Lerp(bend, tip, (twig + 0.3f * Random(own)) / 6.5f);
                var side = (twig & 1) == 0 ? 1 : -1;
                var end = start + along * (0.16f + 0.14f * Random(own + 1)) + aside * (side * (0.14f + 0.16f * Random(own + 2))) + Vector3.UnitY * (0.10f * Random(own + 3));
                var wide = Vector3.UnitY * (0.006f + thick * 0.12f);
                var tone = new Vector3(0.55f + 0.35f * Random(own + 4));
                corners.AddRange([Tone(start - wide, tone * 0.7f), Tone(start + wide, tone * 0.8f), Tone(end, tone)]);
                var fork = Vector3.Lerp(start, end, 0.5f);
                corners.AddRange([Tone(fork - wide * 0.6f, tone * 0.7f), Tone(fork + wide * 0.6f, tone * 0.8f),
                    Tone(fork + along * 0.12f + Vector3.UnitY * (0.05f * Random(own + 5)), tone)]);
            }
        }
        for (var leaf = 0; near && leaf < 14; leaf++)
        {
            var seed = (uint)(leaf * 8 + 201_000);
            Blade(corners, CoverPlace(leaf, 14, seed) * 0.42f + Vector3.UnitY * 0.012f, new(0.5f * (Random(seed + 2) - 0.5f), 1, 0.5f * (Random(seed + 3) - 0.5f)),
                seed + 4, 0.030f, 0.65f + 0.35f * Random(seed + 6));
        }
    }

    /// <summary>A few rounded stones, half in the ground and with lichen on top.</summary>
    private static void SunkStones(List<Corner> corners, bool near)
    {
        var (points, triangles) = near ? ReferenceStones.Icosphere(1) : (Octahedron, OctahedronTriangles);
        for (var stone = 0; stone < 6; stone++)
        {
            var seed = (uint)(stone * 128 + 210_000);
            // One is large, the others lie around it.
            var size = stone == 0 ? 0.27f : 0.07f + 0.11f * Random(seed);
            var place = stone == 0 ? default : Around((stone + 0.6f * Random(seed + 1)) / 5) * (0.36f + 0.50f * Random(seed + 2));
            var shape = new Vector3(0.85f + 0.3f * Random(seed + 3), 0.50f + 0.25f * Random(seed + 4), 0.75f + 0.3f * Random(seed + 5)) * size;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Tau * Random(seed + 6));
            var body = new Vector3[points.Length];
            for (var index = 0; index < points.Length; index++)
                body[index] = place + Vector3.UnitY * (0.25f * shape.Y) + Vector3.Transform(points[index] * shape * (near ? 0.86f + 0.20f * Random(seed + 8 + (uint)index) : 1.16f), turn);
            for (var first = 0; first < triangles.Length; first += 3)
            {
                Vector3 a = body[triangles[first]], b = body[triangles[first + 1]], c = body[triangles[first + 2]];
                // No one sees what lies in the ground.
                if (MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) < 0)
                    continue;
                var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                var color = new Vector3(StoneLight(normal, ReferenceSunlight.Props) * (near ? 1 : 1.07f) * (0.86f + 0.14f * Random(seed + 90 + (uint)stone)));
                for (var corner = 0; corner < 3; corner++)
                {
                    var index = triangles[first + corner];
                    var old = near && body[index].Y > 0.5f * shape.Y && Random(seed + 60 + index) < 0.4f;
                    corners.Add(Tone(body[index], color * (old ? Lichen : Vector3.One) * Foot(body[index])));
                }
            }

            // The dark foot joins a stone to the ground.
            float Foot(Vector3 point) => 0.55f + 0.45f * Math.Clamp(point.Y / (0.6f * shape.Y), 0, 1);
        }
    }

    private static void YoungSpruce(List<Corner> corners, bool near)
    {
        Tree(default, 1.05f, 220_000);
        Tree(new(0.52f, 0, 0.30f), 0.56f, 221_000);

        void Tree(Vector3 foot, float height, uint first)
        {
            var (whorls, branches) = near ? (8, 9) : (4, 5);
            for (var whorl = 0; whorl < whorls; whorl++)
            {
                var share = (whorl + 0.2f) / whorls;
                var low = foot + Vector3.UnitY * (height * (0.06f + 0.80f * share));
                var reach = height * 0.40f * MathF.Pow(1 - share, 0.8f) + 0.03f;
                for (var branch = 0; branch < branches; branch++)
                {
                    var seed = first + (uint)(whorl * 64 + branch * 4);
                    var outward = Around((branch + 0.5f * (whorl & 1) + 0.4f * Random(seed)) / branches);
                    var aside = new Vector3(-outward.Z, 0, outward.X) * (reach * (near ? 0.20f : 0.31f));
                    var tip = low + outward * (reach * (0.85f + 0.25f * Random(seed + 1))) + Vector3.UnitY * (height * 0.035f);
                    var ridge = Vector3.Lerp(low, tip, 0.55f) + Vector3.UnitY * (height * 0.045f);
                    var tone = Vector3.One * (0.66f + 0.34f * Random(seed + 2));
                    Vector3 root = low + Vector3.UnitY * (height * 0.05f), drop = Vector3.UnitY * (reach * 0.10f);
                    if (near)
                        corners.AddRange([Tone(root, tone * 0.35f), Tone(ridge - aside - drop, tone * 0.70f), Tone(tip, tone),
                            Tone(root, tone * 0.35f), Tone(tip, tone), Tone(ridge + aside - drop, tone * 0.80f)]);
                    else
                        corners.AddRange([Tone(root + Vector3.UnitY * (height * 0.16f), tone * 0.48f), Tone(tip - aside, tone * 0.84f), Tone(tip + aside, tone * 0.84f)]);
                }
            }
            // Stem and leading shoot.
            for (var side = 0; side < 2; side++)
            {
                var wide = Around(0.25f * side) * (height * 0.014f);
                corners.AddRange([Tone(foot - wide - Vector3.UnitY * 0.12f, Bark * 0.5f), Tone(foot + wide - Vector3.UnitY * 0.12f, Bark * 0.5f), Tone(foot + Vector3.UnitY * height, Vector3.One * 0.9f)]);
            }
        }
    }

    private static void YoungBroadleaf(List<Corner> corners, bool near)
    {
        for (var stem = 0; stem < 4; stem++)
        {
            var seed = (uint)(stem * 512 + 230_000);
            var foot = stem == 0 ? default : Around(stem / 3f + 0.1f * Random(seed)) * (0.10f + 0.20f * Random(seed + 1));
            var height = stem == 0 ? 1.15f : 0.55f + 0.30f * Random(seed + 2);
            var top = foot + Around(Random(seed + 3)) * (0.14f * height) + Vector3.UnitY * height;
            if (near)
                Limb(corners, foot - Vector3.UnitY * 0.12f, top, 0.012f * height, 0.003f, 4, 0.2f, Bark);
            else
                corners.AddRange([Tone(foot - new Vector3(0.012f, 0.12f, 0), Bark * 0.5f), Tone(foot - new Vector3(-0.012f, 0.12f, 0), Bark * 0.5f), Tone(top, Bark * 0.6f)]);
            var leaves = near ? stem == 0 ? 64 : 34 : stem == 0 ? 14 : 8;
            for (var leaf = 0; leaf < leaves; leaf++)
            {
                var own = seed + 16 + (uint)leaf * 6;
                var share = (leaf + 0.5f) / leaves;
                var outward = Around(leaf * 0.381966f);
                // Widest below the middle of the crown.
                var reach = height * 0.30f * MathF.Sin(MathF.PI * (0.16f + 0.80f * share)) * (0.35f + 0.65f * Random(own));
                var place = Vector3.Lerp(foot, top, 0.24f + 0.76f * share) + outward * reach;
                Blade(corners, place, Vector3.UnitY * 1.1f + outward * (0.9f * Random(own + 1)) + Around(Random(own + 2)) * 0.5f, own + 3,
                    (near ? 0.042f : 0.094f) * (0.7f + 0.3f * height), 0.45f + 0.35f * share + 0.20f * Random(own + 5));
            }
        }
    }

    /// <summary>A group of brown caps and some red ones with pale spots.</summary>
    private static void Mushrooms(List<Corner> corners, bool near)
    {
        const int count = 9;
        for (var index = 0; index < count; index++)
        {
            var seed = (uint)(index * 32 + 240_000);
            var foot = CoverPlace(index, count, seed) * 0.26f;
            var height = 0.05f + 0.11f * Random(seed + 2);
            var cap = height * (0.45f + 0.35f * Random(seed + 3)) * (near ? 1 : 1.35f);
            var red = index % 4 == 1;
            var color = red ? new Vector3(1, 0.10f, 0.05f) : Vector3.Lerp(new(0.50f, 0.28f, 0.14f), new(0.85f, 0.62f, 0.36f), Random(seed + 4));
            var (rim, top) = (foot + Vector3.UnitY * (height * 0.80f), foot + Vector3.UnitY * (height * 1.12f));
            var sides = near ? 7 : 3;
            if (near)
                Limb(corners, foot - Vector3.UnitY * 0.02f, rim + Vector3.UnitY * (height * 0.12f), cap * 0.24f, cap * 0.18f, 4, 0.1f, new(1, 0.92f, 0.78f));
            else
                corners.AddRange([Tone(foot - Vector3.UnitX * (cap * 0.24f), new(0.7f)), Tone(foot + Vector3.UnitX * (cap * 0.24f), new(0.7f)), Tone(top, new(0.8f))]);
            for (var side = 0; side < sides; side++)
            {
                Vector3 a = Around((float)side / sides), b = Around((side + 1f) / sides);
                Vector3 shoulder = Vector3.UnitY * (height * 0.74f) + foot;
                if (!near)
                {
                    corners.AddRange([Tone(rim + a * cap, color * 0.7f), Tone(top, color), Tone(rim + b * cap, color * 0.7f)]);
                    continue;
                }
                Vector3 a1 = shoulder + Vector3.UnitY * (height * 0.28f) + a * (cap * 0.62f), b1 = shoulder + Vector3.UnitY * (height * 0.28f) + b * (cap * 0.62f);
                corners.AddRange([Tone(shoulder + a * cap, color * 0.62f), Tone(a1, color * 0.9f), Tone(shoulder + b * cap, color * 0.62f),
                    Tone(shoulder + b * cap, color * 0.62f), Tone(a1, color * 0.9f), Tone(b1, color * 0.9f), Tone(a1, color * 0.9f), Tone(top, color), Tone(b1, color * 0.9f),
                    // The pale side below.
                    Tone(shoulder + a * (cap * 0.97f), new Vector3(0.55f, 0.48f, 0.38f)), Tone(shoulder + b * (cap * 0.97f), new Vector3(0.55f, 0.48f, 0.38f)), Tone(rim, new Vector3(0.25f, 0.22f, 0.18f))]);
                if (red)
                {
                    var spot = Vector3.Lerp(a1, shoulder + b * cap, 0.35f) + (a + b + Vector3.UnitY) * (cap * 0.03f);
                    corners.AddRange([Tone(spot - a * (cap * 0.10f), Vector3.One), Tone(spot + b * (cap * 0.10f), Vector3.One), Tone(spot + Vector3.UnitY * (cap * 0.14f), Vector3.One)]);
                }
            }
        }
    }

    /// <summary>Stems with broad leaves below and flat white heads above the grass.</summary>
    private static void TallHerbs(List<Corner> corners, bool near)
    {
        const int count = 9;
        for (var stem = 0; stem < count; stem++)
        {
            var seed = (uint)(stem * 128 + 250_000);
            var foot = CoverPlace(stem, count, seed) * 0.46f;
            var height = 0.50f + 0.50f * Random(seed + 2);
            var head = foot + Around(Random(seed + 3)) * (0.12f * height) + Vector3.UnitY * height;
            var side = Around(Random(seed + 4)) * (near ? 0.006f : 0.012f);
            corners.AddRange([Tone(foot - side - Vector3.UnitY * 0.05f, FlowerLeaf * 0.35f), Tone(foot + side - Vector3.UnitY * 0.05f, FlowerLeaf * 0.35f), Tone(head, FlowerLeaf * 0.8f)]);
            for (var leaf = 0; leaf < (near ? 7 : 3); leaf++)
            {
                var own = seed + 8 + (uint)leaf * 4;
                var outward = Around(leaf * 0.381966f + Random(seed + 5));
                var wide = new Vector3(-outward.Z, 0, outward.X);
                var share = leaf / (near ? 7f : 3f);
                var length = (0.24f - 0.12f * share) * (0.8f + 0.4f * Random(own));
                var root = Vector3.Lerp(foot, head, 0.04f + 0.60f * share);
                var tip = root + outward * length + Vector3.UnitY * (length * (0.55f - 0.5f * Random(own + 1)));
                var middle = Vector3.Lerp(root, tip, 0.5f) + Vector3.UnitY * (length * 0.18f);
                var tone = FlowerLeaf * (0.58f + 0.30f * Random(own + 2));
                wide *= length * (near ? 0.24f : 0.42f);
                corners.AddRange([Tone(root, tone * 0.5f), Tone(middle - wide, tone), Tone(tip, tone), Tone(root, tone * 0.5f), Tone(tip, tone), Tone(middle + wide, tone * 0.82f)]);
            }
            // Many small flowers make one flat head. Some stems are still green.
            var bloom = Random(seed + 6) < 0.25f ? FlowerLeaf : Vector3.Lerp(Vector3.One, new(0.95f, 0.72f, 0.80f), Random(seed + 7));
            var flowers = near ? 12 : 2;
            for (var flower = 0; flower < flowers; flower++)
            {
                var own = seed + 64 + (uint)flower * 4;
                var spread = near ? 0.080f * MathF.Sqrt((flower + 0.5f) / flowers) : 0.01f;
                var size = near ? 0.024f : 0.075f;
                var place = head + Around(flower * 0.381966f) * spread + Vector3.UnitY * (0.035f - 7 * spread * spread);
                var turn = Random(own) + 0.5f * flower / flowers;
                corners.AddRange([Tone(place + Around(turn) * size, bloom), Tone(place + Around(turn + 0.33f) * size, bloom * 0.86f), Tone(place + Around(turn + 0.67f) * size + Vector3.UnitY * (size * (near ? 0.9f : 0.5f)), bloom * 0.94f)]);
            }
        }
    }

    /// <summary>A low tangle of bare twigs with a few gray leaves.</summary>
    private static void DryShrub(List<Corner> corners, bool near)
    {
        var (boughs, twigs) = near ? (22, 6) : (14, 1);
        for (var bough = 0; bough < boughs; bough++)
        {
            var seed = (uint)(bough * 64 + 260_000);
            var outward = Around(bough * 0.381966f + 0.05f * Random(seed));
            var share = (bough + 0.5f) / boughs;
            var length = 0.46f + 0.22f * Random(seed + 1);
            var tip = outward * (length * (0.30f + 0.70f * share)) + Vector3.UnitY * (length * (1.05f - 0.75f * share));
            var bend = tip * 0.5f + Vector3.UnitY * (0.06f * length);
            var wide = new Vector3(-outward.Z, 0, outward.X) * (near ? 0.007f : 0.022f);
            var root = outward * 0.04f - Vector3.UnitY * 0.05f;
            corners.AddRange([Tone(root - wide, new(0.35f)), Tone(root + wide, new(0.35f)), Tone(bend, new(0.55f)), Tone(bend - wide * 0.7f, new(0.50f)), Tone(bend + wide * 0.7f, new(0.50f)), Tone(tip, new(0.85f))]);
            for (var twig = 0; twig < twigs; twig++)
            {
                var own = seed + 8 + (uint)twig * 8;
                var start = Vector3.Lerp(bend, tip, twig / (float)twigs);
                var end = start + Vector3.Normalize(outward * 0.5f + Around(Random(own)) + Vector3.UnitY * (0.3f + 0.9f * Random(own + 1))) * (length * (0.16f + 0.18f * Random(own + 2)));
                corners.AddRange([Tone(start - wide * 0.5f, new(0.50f)), Tone(start + wide * 0.5f, new(0.50f)), Tone(end, new(0.90f))]);
                if (near || Random(own + 3) < 0.6f)
                    Blade(corners, end, outward + Vector3.UnitY + Around(Random(own + 4)), own + 5, near ? 0.018f : 0.062f, 0.80f + 0.20f * Random(own + 3));
            }
        }
    }

    /// <summary>A rosette of thick pointed leaves.</summary>
    private static void Agave(List<Corner> corners, bool near)
    {
        const int leaves = 26;
        for (var leaf = 0; leaf < leaves; leaf++)
        {
            var seed = (uint)(leaf * 8 + 270_000);
            // The youngest stand upright in the middle.
            var age = (leaf + 0.5f) / leaves;
            var outward = Around(leaf * 0.381966f + 0.03f * Random(seed));
            var aside = new Vector3(-outward.Z, 0, outward.X);
            var length = (0.42f + 0.20f * age) * (0.88f + 0.24f * Random(seed + 1));
            var steep = 1.35f - 1.10f * age;
            var (sin, cos) = MathF.SinCos(steep);
            var root = outward * (0.02f + 0.07f * age) - Vector3.UnitY * 0.03f;
            var along = outward * cos + Vector3.UnitY * sin;
            var tip = root + along * length + Vector3.UnitY * (0.04f * age);
            var belly = root + along * (0.42f * length) - Vector3.UnitY * (0.020f + 0.035f * cos);
            var wide = aside * ((0.050f + 0.018f * age) * (near ? 1 : 1.25f));
            var lift = Vector3.UnitY * (0.045f * cos) - outward * (0.045f * sin);
            var tone = new Vector3(0.66f + 0.30f * Random(seed + 2)) * (age > 0.92f ? new Vector3(1, 0.72f, 0.60f) : Vector3.One);
            if (near)
                corners.AddRange([Tone(root, tone * 0.35f), Tone(belly - wide + lift, tone * 0.95f), Tone(belly, tone * 0.62f), Tone(belly, tone * 0.62f), Tone(belly - wide + lift, tone * 0.95f), Tone(tip, tone * 0.85f),
                    Tone(root, tone * 0.35f), Tone(belly, tone * 0.62f), Tone(belly + wide + lift, tone * 0.85f), Tone(belly, tone * 0.62f), Tone(tip, tone * 0.85f), Tone(belly + wide + lift, tone * 0.85f)]);
            else
                corners.AddRange([Tone(root, tone * 0.44f), Tone(belly - wide + lift, tone * 0.92f), Tone(tip, tone * 0.90f), Tone(root, tone * 0.44f), Tone(tip, tone * 0.90f), Tone(belly + wide + lift, tone * 0.82f)]);
        }
    }

    /// <summary>Soft cushions that grow into each other, some of them pale lichen.</summary>
    private static void MossCushions(List<Corner> corners, bool near)
    {
        const int count = 13;
        var sides = near ? 8 : 4;
        for (var cushion = 0; cushion < count; cushion++)
        {
            var seed = (uint)(cushion * 64 + 280_000);
            var foot = CoverPlace(cushion, count, seed) * 0.40f - Vector3.UnitY * 0.015f;
            var size = (0.10f + 0.17f * Random(seed + 2)) * (near ? 1 : 1.16f);
            var height = size * (0.38f + 0.20f * Random(seed + 3));
            var color = Random(seed + 4) < 0.22f ? new Vector3(1, 0.98f, 1) : Vector3.Lerp(new(0.62f, 0.80f, 0.55f), new(0.86f, 0.92f, 0.62f), Random(seed + 5));
            var top = foot + Vector3.UnitY * height;
            for (var side = 0; side < sides; side++)
            {
                var (low0, low1) = (Ring(side, 1, 0), Ring(side + 1, 1, 0));
                if (!near)
                {
                    corners.AddRange([Tone(low0, color * 0.49f), Tone(top, color * 0.90f), Tone(low1, color * 0.49f)]);
                    continue;
                }
                var (high0, high1) = (Ring(side, 0.70f, 0.66f), Ring(side + 1, 0.70f, 0.66f));
                // Alternate tones read as the fine growth of the moss.
                var tone = color * (0.80f + 0.20f * Random(seed + 24 + (uint)side));
                corners.AddRange([Tone(low0, tone * 0.35f), Tone(high0, tone * 0.82f), Tone(low1, tone * 0.35f), Tone(low1, tone * 0.35f), Tone(high0, tone * 0.82f), Tone(high1, tone * 0.82f),
                    Tone(high0, tone * 0.82f), Tone(top, tone), Tone(high1, tone * 0.82f)]);
            }

            Vector3 Ring(int side, float wide, float rise) => foot + Around((side % sides) / (float)sides) * (size * wide * (0.82f + 0.30f * Random(seed + 8 + (uint)(side % sides)))) + Vector3.UnitY * (height * rise);
        }
    }

    /// <summary>Large folded leaves on long stalks, as they grow in the shade of a rain forest.</summary>
    private static void LargeLeaves(List<Corner> corners, bool near)
    {
        const int leaves = 12;
        // Half widths of a heart-shaped leaf along its rib.
        ReadOnlySpan<(float Along, float Wide)> outline = near ? [(-0.16f, 0.20f), (0.10f, 0.36f), (0.42f, 0.30f), (0.74f, 0.14f), (1, 0)] : [(0.12f, 0.39f), (1, 0)];
        for (var leaf = 0; leaf < leaves; leaf++)
        {
            var seed = (uint)(leaf * 8 + 290_000);
            var age = (leaf + 0.5f) / leaves;
            var outward = Around(leaf * 0.381966f + 0.06f * Random(seed));
            var aside = new Vector3(-outward.Z, 0, outward.X);
            var length = 0.40f + 0.24f * Random(seed + 1);
            var joint = outward * (0.10f + 0.34f * age) + Vector3.UnitY * (0.95f - 0.62f * age + 0.12f * Random(seed + 2));
            var (root, wide) = (outward * 0.03f - Vector3.UnitY * 0.06f, aside * 0.010f);
            corners.AddRange([Tone(root - wide, new(0.40f)), Tone(root + wide, new(0.40f)), Tone(joint, new(0.60f))]);
            var tone = new Vector3(0.66f + 0.34f * Random(seed + 3));
            var previous = joint;
            var (left, right) = (joint, joint);
            foreach (var (along, width) in outline)
            {
                // The rib bends down and both halves rise beside it.
                var rib = joint + outward * (length * along) - Vector3.UnitY * (length * (0.10f * along + 0.55f * along * along));
                var (nextLeft, nextRight) = (rib - aside * (width * length) + Vector3.UnitY * (0.30f * width * length), rib + aside * (width * length) + Vector3.UnitY * (0.30f * width * length));
                corners.AddRange([Tone(previous, tone * 0.55f), Tone(left == previous ? nextLeft : left, tone * 0.90f), Tone(rib, tone * 0.60f),
                    Tone(previous, tone * 0.55f), Tone(rib, tone * 0.60f), Tone(right == previous ? nextRight : right, tone * 0.76f)]);
                if (width > 0 && left != previous)
                    corners.AddRange([Tone(rib, tone * 0.60f), Tone(left, tone * 0.90f), Tone(nextLeft, tone * 0.94f), Tone(rib, tone * 0.60f), Tone(nextRight, tone * 0.80f), Tone(right, tone * 0.76f)]);
                (previous, left, right) = (rib, nextLeft, nextRight);
            }
        }
    }

    /// <summary>Dark ribbons of seaweed along a line, with pale shells between them.</summary>
    private static void Seaweed(List<Corner> corners, bool near)
    {
        var ribbons = near ? 46 : 20;
        for (var ribbon = 0; ribbon < ribbons; ribbon++)
        {
            var seed = (uint)(ribbon * 16 + 300_000);
            var x = (2 * (ribbon + 0.5f) / ribbons - 1) * 1.25f;
            var place = new Vector3(x, 0.012f + 0.035f * Random(seed), 0.16f * MathF.Sin(2.6f * x) + 0.26f * (Random(seed + 1) - 0.5f));
            var along = Around(Random(seed + 2));
            var aside = new Vector3(-along.Z, 0, along.X) * ((near ? 0.030f : 0.068f) * (0.7f + 0.6f * Random(seed + 3)));
            var color = Vector3.Lerp(new(0.20f, 0.15f, 0.07f), new(0.20f, 0.26f, 0.10f), Random(seed + 4)) * (0.7f + 0.5f * Random(seed + 5));
            var steps = near ? 4 : 1;
            var step = (0.24f + 0.20f * Random(seed + 6)) / steps;
            for (var part = 0; part < steps; part++)
            {
                Vector3 from = Crest(part), to = Crest(part + 1);
                corners.AddRange([Tone(from - aside, color * 0.7f), Tone(from + aside, color), Tone(to - aside, color), Tone(to - aside, color), Tone(from + aside, color), Tone(to + aside, color * 1.2f)]);
            }

            Vector3 Crest(int part) => place + along * (part * step) + aside * (near ? 1.4f * MathF.Sin(2.1f * part + ribbon) : 0) + Vector3.UnitY * ((part & 1) * 0.022f);
        }
        for (var shell = 0; shell < (near ? 16 : 7); shell++)
        {
            var seed = (uint)(shell * 8 + 310_000);
            var foot = new Vector3(2.5f * (Random(seed) - 0.5f), 0, 0.8f * (Random(seed + 1) - 0.5f));
            var size = (near ? 0.022f : 0.030f) * (0.7f + 0.8f * Random(seed + 2));
            var color = Vector3.Lerp(new(1, 0.96f, 0.90f), new(0.95f, 0.66f, 0.55f), Random(seed + 3));
            var top = foot + Vector3.UnitY * (size * 0.6f);
            for (var side = 0; side < (near ? 5 : 3); side++)
            {
                var sides = near ? 5f : 3f;
                corners.AddRange([Tone(foot + Around(side / sides) * size, color * 0.7f), Tone(top, color), Tone(foot + Around((side + 1) / sides) * size, color * 0.7f)]);
            }
        }
    }
}
