using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

// Trees of hot land. They stand where a round broadleaf tree would stand, on a trunk of the same width.
internal static partial class ReferenceFoliage
{
    internal const int AcaciaNearTriangles = 1000, AcaciaFarTriangles = 108;
    internal const int PalmNearTriangles = 728, PalmFarTriangles = 96;
    internal const float AcaciaReach = 5.6f, PalmReach = 7.2f;
    private static readonly Vector3 AcaciaColor = new(0.150f, 0.165f, 0.055f);
    private static readonly Vector3 PalmColor = new(0.115f, 0.180f, 0.045f);

    // The color of a tree multiplies its bark too.
    private static readonly Vector3 AcaciaBark = new(0.66f, 0.48f, 1), PalmBark = new(0.95f, 0.50f, 1);

    private static readonly Lazy<D3D12PropAsset[]> LazyWarmTrees = new(() =>
    [
        new(new(1020, 1, AcaciaReach, 128, 24, 30), Acacia(0), Acacia(1)),
        new(new(1021, 1, PalmReach, 128, 24, 30), Palm(0), Palm(1)),
    ]);

    /// <summary>The models after the undergrowth, in the order of <see cref="Gameplay.ReferencePlant"/>.</summary>
    internal static D3D12PropAsset[] WarmTrees => LazyWarmTrees.Value;

    // Flat pads of leaves at the ends of the limbs: middle and radius.
    private static readonly Vector4[] AcaciaPads =
    [
        new(0.15f, 4.30f, 0.10f, 1.25f), new(1.75f, 4.02f, 0.55f, 1.15f), new(-1.45f, 4.12f, 1.10f, 1.20f),
        new(-1.20f, 3.86f, -1.45f, 1.10f), new(0.95f, 3.92f, -1.60f, 1.15f), new(0.35f, 3.80f, 1.95f, 0.95f),
    ];

    /// <summary>A forked trunk below a wide flat crown, as it stands in savannas.</summary>
    internal static RenderMesh Acacia(int lod) => Plain(AcaciaCorners(lod));

    private static List<Corner> AcaciaCorners(int lod)
    {
        var near = lod == 0;
        var corners = new List<Corner>();
        var fork = new Vector3(0.08f, 1.9f, -0.04f);
        var sides = near ? 7 : 3;
        Limb(corners, -Root * Vector3.UnitY, fork, 0.19f, 0.13f, sides, 0, AcaciaBark);
        foreach (var pad in AcaciaPads)
        {
            var end = new Vector3(pad.X * 0.85f, pad.Y - 0.10f, pad.Z * 0.85f);
            var bend = Vector3.Lerp(fork, end, 0.5f) + new Vector3(pad.X, -0.9f, pad.Z) * 0.14f;
            if (near)
            {
                Limb(corners, fork, bend, 0.085f, 0.055f, 4, 0.2f, AcaciaBark);
                Limb(corners, bend, end, 0.055f, 0.02f, 4, 0.3f, AcaciaBark);
            }
            else
                corners.AddRange([Tone(fork - 0.10f * Vector3.UnitY, AcaciaBark * 0.35f), Tone(end, AcaciaBark * 0.3f), Tone(fork + 0.10f * Vector3.UnitY, AcaciaBark * 0.4f)]);
        }

        // Far away a ragged dome closes each pad.
        for (var pad = 0; !near && pad < AcaciaPads.Length; pad++)
            for (var side = 0; side < 8; side++)
                corners.AddRange([Rim(pad, side), Green(new(AcaciaPads[pad].X, AcaciaPads[pad].Y + 0.34f * AcaciaPads[pad].W, AcaciaPads[pad].Z), new(0.58f), Vector3.UnitY), Rim(pad, side + 1)]);

        var wood = corners.Count / 3;
        var leaves = (near ? AcaciaNearTriangles : AcaciaFarTriangles) - wood;
        for (var leaf = 0; leaf < leaves; leaf++)
        {
            var pad = AcaciaPads[leaf % AcaciaPads.Length];
            var seed = (uint)(leaf * 8 + (near ? 110_000 : 120_000));
            var share = (leaf / AcaciaPads.Length + 0.5f) / (leaves / AcaciaPads.Length + 1);
            var outward = Around(leaf * 0.381966f) * MathF.Sqrt(share);
            // Domed above and almost level below.
            var above = Random(seed) < 0.68f;
            var rise = above ? 0.34f * (1 - share) + 0.05f : -0.10f * Random(seed + 1);
            var place = new Vector3(pad.X, pad.Y + rise * pad.W, pad.Z) + outward * (pad.W * (0.92f + 0.16f * Random(seed + 2)));
            var tilt = new Vector3(Random(seed + 3) - 0.5f, 2.2f, Random(seed + 4) - 0.5f) + outward * 0.7f;
            Blade(corners, place, tilt, seed + 5, near ? 0.140f : 0.40f, (near ? 1 : 0.86f) * (above ? 0.70f + 0.30f * (1 - share) : 0.34f) * (0.82f + 0.18f * Random(seed + 2)));
        }
        return corners;

        static Corner Rim(int pad, int side)
        {
            var seed = (uint)(pad * 32 + side % 8 * 2 + 125_000);
            var middle = AcaciaPads[pad];
            var place = new Vector3(middle.X, middle.Y - 0.02f - 0.10f * Random(seed), middle.Z) + Around((side % 8 + 0.6f * Random(seed + 1)) / 8) * (middle.W * (0.72f + 0.34f * Random(seed)));
            return Green(place, new(0.36f), Vector3.Normalize(place - new Vector3(middle.X, middle.Y - 0.7f * middle.W, middle.Z)));
        }
    }

    /// <summary>A slender ringed trunk with a crown of hanging fronds.</summary>
    internal static RenderMesh Palm(int lod) => Plain(PalmCorners(lod));

    private static List<Corner> PalmCorners(int lod)
    {
        var near = lod == 0;
        var corners = new List<Corner>();
        // The trunk leans only above the height that stops a player.
        Vector3[] spine = [new(0, -Root, 0), new(0.02f, 1.5f, 0), new(0.10f, 3.1f, 0.04f), new(0.30f, 4.5f, 0.10f), new(0.58f, 5.6f, 0.18f)];
        float[] width = [0.19f, 0.135f, 0.115f, 0.10f, 0.11f];
        for (var part = 0; part + 1 < spine.Length; part++)
            if (near)
                Limb(corners, spine[part], spine[part + 1], width[part], width[part + 1], 6, 0.06f * part, PalmBark);
            else if (part % 2 == 0)
                Limb(corners, spine[part], spine[part + 2], width[part], width[part + 2], 3, 0.06f * part, PalmBark);
        var crown = spine[^1];
        var (fronds, steps) = near ? (17, 10) : (14, 0);
        for (var frond = 0; frond < fronds; frond++)
        {
            var seed = (uint)(frond * 64 + 130_000);
            // Young fronds stand up in the middle, old ones hang at the trunk.
            var age = (frond + 0.5f) / fronds;
            var outward = Around(frond * 0.381966f + 0.04f * Random(seed));
            var aside = new Vector3(-outward.Z, 0, outward.X);
            var rise = 1.05f - 1.35f * age;
            var length = 2.1f * (0.85f + 0.25f * Random(seed + 1));
            var tone = (age > 0.9f ? new Vector3(1.25f, 0.85f, 0.8f) * 0.7f : Vector3.One) * (0.72f + 0.28f * Random(seed + 2));
            for (var step = 0; step < steps; step++)
            {
                var (from, to) = (Rib((float)step / steps), Rib((step + 1f) / steps));
                var along = (step + 0.5f) / steps;
                // Leaflets are longest before the middle and fold down on both sides.
                var wide = 0.62f * MathF.Sin(MathF.PI * (0.12f + 0.80f * along)) * (0.9f + 0.2f * Random(seed + 8 + (uint)step));
                var light = tone * (0.50f + 0.40f * along);
                foreach (var side in (ReadOnlySpan<int>)[-1, 1])
                {
                    var tip = Vector3.Lerp(from, to, 1.5f) + aside * (side * wide) - Vector3.UnitY * (wide * 0.55f);
                    // Two narrow leaflets for each step, so light falls between them.
                    var middle = Vector3.Lerp(from, to, 0.5f);
                    corners.AddRange([Green(from, light * 0.55f, Lit(side)), Green(Vector3.Lerp(from, to, 0.34f), light * 0.55f, Lit(side)), Green(tip - (to - from) * 0.5f, light, Lit(side)),
                        Green(middle, light * 0.55f, Lit(side)), Green(Vector3.Lerp(from, to, 0.84f), light * 0.55f, Lit(side)), Green(tip, light * 0.94f, Lit(side))]);
                }
            }

            // Far away one folded blade has the outline of all leaflets.
            for (var side = -1; !near && side <= 1; side += 2)
            {
                Corner foot = Green(crown, tone * 0.24f, Lit(side)), rib = Green(Rib(0.5f), tone * 0.42f, Lit(side)), end = Green(Rib(1), tone * 0.66f, Lit(side));
                Corner low = Edge(0.30f, 0.33f, 0.46f), high = Edge(0.78f, 0.29f, 0.60f);
                corners.AddRange([foot, rib, low, rib, high, low, rib, end, high]);

                Corner Edge(float share, float wide, float light) => Green(Rib(share) + aside * (side * wide) - Vector3.UnitY * (wide * 0.55f), tone * light, Lit(side));
            }

            // The folded sides of a frond look up and away from its rib.
            Vector3 Lit(int side) => Vector3.Normalize(Vector3.UnitY + aside * (0.7f * side) + outward * 0.3f);

            Vector3 Rib(float share) => crown + outward * (length * (share - 0.10f * share * share)) +
                Vector3.UnitY * (length * (rise * share - (0.55f + 0.45f * age) * share * share));
        }
        return corners;
    }

    // Color of bark over the color of leaves, like the other trees.
    private static void Limb(List<Corner> corners, Vector3 from, Vector3 to, float thick, float thin, int sides, float dark, Vector3 bark)
    {
        var axis = Vector3.Normalize(to - from);
        var right = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.X) < 0.8f ? Vector3.UnitX : Vector3.UnitZ));
        var ahead = Vector3.Cross(axis, right);
        for (var side = 0; side < sides; side++)
        {
            Corner low0 = At(side, from, thick), low1 = At(side + 1, from, thick), high0 = At(side, to, thin), high1 = At(side + 1, to, thin);
            corners.AddRange([low0, high0, low1, low1, high0, high1]);
        }

        Corner At(int side, Vector3 middle, float radius)
        {
            var (sin, cos) = MathF.SinCos(side % sides * MathF.Tau / sides);
            var out0 = right * cos + ahead * sin;
            // Less than one repeat around a limb leaves one seam, which keeps the cracks as wide as on the trunk.
            return Tone(middle + out0 * radius, bark * (0.72f + 0.16f * out0.X + 0.10f * out0.Y - dark)) with
                { Normal = out0, Uv = new((thick > 0.1f ? 1 : 0.4f) * side / sides, Vector3.Dot(middle, axis)) };
        }
    }

    private static void Blade(List<Corner> corners, Vector3 place, Vector3 facing, uint seed, float size, float light)
    {
        var along = Vector3.Normalize(Vector3.Cross(facing, Around(Random(seed))));
        var across = Vector3.Normalize(Vector3.Cross(facing, along));
        var normal = Vector3.Normalize(facing);
        size *= 0.75f + 0.5f * Random(seed + 1);
        corners.AddRange([Green(place - across * size - along * (0.6f * size), new(light * 0.8f), normal),
            Green(place + across * size - along * (0.6f * size), new(light * 0.8f), normal), Green(place + along * (1.3f * size), new(light), normal)]);
    }
}
