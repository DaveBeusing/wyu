using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Groundwork.Rendering;
using Groundwork.Rendering.Assets;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;
using Groundwork.Rendering.Materials;

namespace WorldsYetUnseen.Client;

/// <summary>Shapes and colors of grass, trees and plain stones in Far Horizon. Only the picture changes: prop IDs, places,
/// scales, model spheres and LOD distances stay those of recipe 1. All colors are linear light.</summary>
internal static partial class ReferenceFoliage
{
    internal const int GrassNearTriangles = 180;
    internal const int GrassFarTriangles = 18;
    internal const int RockNearTriangles = 496;
    internal const int RockFarTriangles = 80;
    internal const int TreeNearTriangles = 442;
    internal const int TreeFarTriangles = 90;
    private const float TreeTop = 4.25f;
    private const float CrownBottom = 0.95f;
    private const float CrownRadius = 1.3f;
    private const int Whorls = 12;
    // Plants stand upright, so on a slope one side of the foot hangs above the ground.
    private const float Root = 0.25f;

    // The instance tint is the brightest color of a plant and the mesh holds shares of it. A new tint therefore recolors a plant.
    private static readonly Vector3 GrassColor = new(0.20f, 0.23f, 0.075f);
    private static readonly Vector3 TreeColor = new(0.105f, 0.155f, 0.060f);
    private static readonly Vector3 RockColor = new(0.215f, 0.205f, 0.190f);
    private static readonly Vector3 ScreeColor = new(0.190f, 0.172f, 0.150f);
    private static readonly Vector3 Bark = new(0.90f, 0.40f, 0.68f);
    private static readonly Vector3 DryBlade = new(1, 0.80f, 0.85f);
    // The needle atlas is a saturated green. Less green and blue bring it closer to the plain tree.
    private static readonly Vector3 AtlasNeedles = new(1, 0.74f, 0.70f);

    // Opaque texels of the needle atlas. The core must not have holes.
    internal static readonly Vector2 SolidNeedles = new(77.0f / 128, 68.0f / 128);
    internal const float SolidNeedlesExtent = 2.5f / 128;

    // Leaves let sunlight through: 0 is wood or stone, 1 a thin leaf. The opacity of an opaque vertex color tells the engine.
    private const float Leaf = 1, Needles = 0.5f;

    internal readonly record struct Corner(Vector3 Position, Vector3 Normal, Vector3 Color, Vector2 Uv, float Leaf = 0);

    private static readonly Lazy<D3D12PropAsset> LazyTexturedTree = new(CreateTexturedTree);

    /// <summary>The tree of the textured world, with the bark and needle maps that this world already loads.</summary>
    internal static D3D12PropAsset TexturedTree => LazyTexturedTree.Value;

    /// <summary>The color of one placed prop: 0 grass, 1 rock, 2 tree, 3 scree, 4 fern, 5 bush, 6 fallen trunk, 7 broadleaf tree.</summary>
    internal static uint Tint(int kind, ulong hash)
    {
        var light = 0.78f + 0.22f * ((hash >> 32 & 255) / 255f);
        var dry = (hash >> 40 & 255) / 255f;
        return kind switch
        {
            0 => Pack(GrassColor * light * Vector3.Lerp(Vector3.One, new(1.12f, 0.90f, 0.85f), dry)),
            1 => Pack(RockColor * light),
            2 => Pack(TreeColor * light * Vector3.Lerp(new(0.92f, 1, 1.05f), new(1.08f, 0.96f, 0.85f), dry)),
            3 => Pack(ScreeColor * light),
            4 => Pack(FernColor * light * Vector3.Lerp(Vector3.One, new(1.15f, 0.95f, 0.85f), dry)),
            5 => Pack(BushColor * light * Vector3.Lerp(Vector3.One, new(1.12f, 0.96f, 0.85f), dry)),
            6 => Pack(LogColor * light),
            (int)ReferencePlant.Acacia => Pack(AcaciaColor * light * Vector3.Lerp(new(0.90f, 1, 1), new(1.06f, 1, 0.80f), dry)),
            (int)ReferencePlant.Palm => Pack(PalmColor * light * Vector3.Lerp(new(0.90f, 1, 1), new(1.20f, 1, 0.80f), dry)),
            _ => Pack(LeafColor * light * Vector3.Lerp(new(0.86f, 0.98f, 1.05f), new(1.18f, 1, 0.75f), dry)),
        };
    }

    /// <summary>A clump of bent blades, dark at the root and lighter at the tip. Props are drawn from both sides.</summary>
    internal static RenderMesh Grass(int lod)
    {
        var near = lod == 0;
        var blades = near ? 60 : 18;
        var corners = new List<Corner>();
        for (var blade = 0; blade < blades; blade++)
        {
            var seed = (uint)(blade * 16 + (near ? 1000 : 2000));
            // The golden angle spreads the roots evenly.
            var angle = blade * 2.39996f + 0.5f * Random(seed);
            var outward = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var distance = MathF.Sqrt((blade + 0.5f) / blades);
            var facing = angle + MathF.PI / 2 + 1.6f * (Random(seed + 1) - 0.5f);
            var side = new Vector3(MathF.Cos(facing), 0, MathF.Sin(facing)) *
                ((near ? 0.012f : 0.034f) * (0.75f + 0.5f * Random(seed + 2)));
            var height = 0.24f + 0.28f * Random(seed + 3) * (1.15f - 0.5f * distance);
            var root = outward * (0.30f * distance);
            var bend = outward * (height * (0.16f + 0.38f * distance * Random(seed + 4)));
            var middle = root + bend * 0.32f + Vector3.UnitY * (0.60f * height);
            var tip = root + bend + Vector3.UnitY * height;
            root -= Vector3.UnitY * 0.06f;
            var color = Random(seed + 5) < 0.22f ? DryBlade : new Vector3(0.62f, 0.80f, 0.60f) * (0.85f + 0.3f * Random(seed + 6));
            var (dark, half) = (color * 0.28f, color * 0.72f);
            if (near)
            {
                var narrow = side * 0.8f;
                Blade(root - side, root + side, middle + narrow, dark, dark, half);
                Blade(root - side, middle + narrow, middle - narrow, dark, half, half);
                Blade(middle - narrow, middle + narrow, tip, half, half, color);
            }
            else
                Blade(root - side, root + side, tip, dark, dark, color);
        }
        return Plain(corners);

        void Blade(Vector3 a, Vector3 b, Vector3 c, Vector3 colorA, Vector3 colorB, Vector3 colorC) =>
            corners.AddRange([new(a, default, colorA, default, Leaf), new(b, default, colorB, default, Leaf), new(c, default, colorC, default, Leaf)]);
    }

    /// <summary>A spruce without texture maps. It has no normals, so light from above is part of the vertex colors.</summary>
    internal static RenderMesh Tree(int lod) => Plain(Spruce(lod, textured: false));

    /// <summary>The models with wood and the corners of both of their meshes. Wood has normals and coordinates for bark: one repeat around
    /// a trunk and one for each metre along it.</summary>
    internal static (D3D12PropAsset Asset, Func<int, List<Corner>> Corners, bool Outlines)[] Wood(D3D12PropAsset spruce) =>
    [
        (spruce, static lod => Spruce(lod, textured: false), true), (Undergrowth[2], LogCorners, false), (Undergrowth[3], BroadleafCorners, true),
        (WarmTrees[0], AcaciaCorners, false), (WarmTrees[1], PalmCorners, false),
    ];

    /// <summary>A rock without texture maps: the Boulder 01 shape with light from above in the vertex colors unless the sun lights it. Without maps
    /// the coarse Boulder is enough up close, and far away a wrapped sphere keeps its outline.</summary>
    internal static RenderMesh Rock(int lod)
    {
        var boulder = OrbitDemoPreset.LoadUnmappedBoulder(1).Mesh;
        return Shaded(lod == 0 ? boulder : Wrap(boulder));
    }

    // Moves every corner of a small sphere outward to the last surface of the source.
    private static RenderMesh Wrap(RenderMesh source)
    {
        var (low, high) = Bounds(source.Positions);
        var center = (low + high) / 2;
        var (points, triangles) = ReferenceStones.Icosphere(1);
        for (var index = 0; index < points.Length; index++)
        {
            var reach = 0f;
            for (var first = 0; first < source.Indices.Length; first += 3)
                reach = MathF.Max(reach, Reach(center, points[index], source.Positions[(int)source.Indices[first]],
                    source.Positions[(int)source.Indices[first + 1]], source.Positions[(int)source.Indices[first + 2]]));
            points[index] *= reach;
        }
        // The few corners miss the outermost tips. Stretch them, so the rock keeps its size when its detail changes.
        var (smallLow, smallHigh) = Bounds(points);
        for (var index = 0; index < points.Length; index++)
            points[index] = low + (points[index] - smallLow) * (high - low) / (smallHigh - smallLow);
        return RenderMesh.Create(points, triangles);
    }

    internal static (Vector3 Low, Vector3 High) Bounds(ReadOnlySpan<Vector3> positions)
    {
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var position in positions)
            (low, high) = (Vector3.Min(low, position), Vector3.Max(high, position));
        return (low, high);
    }

    // Distance along a unit ray to a triangle from either side, or 0.
    private static float Reach(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 e1 = b - a, e2 = c - a, p = Vector3.Cross(direction, e2), t = origin - a;
        var area = Vector3.Dot(e1, p);
        if (MathF.Abs(area) < 1e-12f)
            return 0;
        var q = Vector3.Cross(t, e1);
        var (u, v) = (Vector3.Dot(t, p) / area, Vector3.Dot(direction, q) / area);
        const float edge = -1e-4f;
        return u < edge || v < edge || u + v > 1 - edge ? 0 : MathF.Max(0, Vector3.Dot(e2, q) / area);
    }

    internal static RenderMesh Scree(int lod) => Shaded(ReferenceStones.ScreeMesh(lod));

    /// <summary>Light of a face of a plain stone. The sun of the engine lights the faces itself, so they all get the value of a level top then.</summary>
    internal static float StoneLight(Vector3 normal, bool sunlit) => sunlit ? 0.92f : 0.62f + 0.30f * normal.Y + 0.08f * normal.X;

    private static RenderMesh Shaded(RenderMesh source)
    {
        var corners = new List<Corner>(source.Indices.Length);
        for (var first = 0; first < source.Indices.Length; first += 3)
        {
            var a = source.Positions[(int)source.Indices[first]];
            var b = source.Positions[(int)source.Indices[first + 1]];
            var c = source.Positions[(int)source.Indices[first + 2]];
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            // One side is lighter as well. Without it a stone looks flat from every direction.
            var light = StoneLight(normal, ReferenceSunlight.Props);
            for (var corner = 0; corner < 3; corner++)
            {
                var index = (int)source.Indices[first + corner];
                var own = source.Colors.IsEmpty ? 1 : (source.Colors[index] & 255) / 255f;
                corners.Add(new(source.Positions[index], default, new(own * light), default));
            }
        }
        return Plain(corners);
    }

    // Whorls of single drooping branches around dark skirts. Far away only the skirts are left. Both LODs fill the same outline.
    private static List<Corner> Spruce(int lod, bool textured)
    {
        if (lod is not (0 or 1)) throw new ArgumentOutOfRangeException(nameof(lod));
        var near = lod == 0;
        var corners = new List<Corner>();
        var needles = textured ? AtlasNeedles : Vector3.One;
        Trunk(near ? 7 : 3);
        Skirts();
        // Far away the needle map is too fine for a few large branches. The skirts alone are the crown there.
        for (var whorl = 0; near && whorl < Whorls; whorl++)
        {
            var branches = whorl < 4 ? 9 : whorl < 8 ? 8 : 6;
            var share = (whorl + 0.15f) / Whorls;
            for (var branch = 0; branch < branches; branch++)
            {
                var seed = (uint)(whorl * 256 + branch * 8 + 3000);
                var angle = (branch + 0.5f * (whorl & 1) + 0.45f * (Random(seed) - 0.5f)) * MathF.Tau / branches + whorl * 0.7f;
                Action<float, float, float, int, float> grow = textured ? Branch : Bough;
                grow(share + 0.03f * (Random(seed + 1) - 0.5f), angle, 0.84f + 0.24f * Random(seed + 2), branches,
                    0.82f + 0.18f * Random(seed + 3));
            }
        }
        return corners;

        void Trunk(int sides)
        {
            for (var side = 0; side < sides; side++)
            {
                var (u0, u1) = ((float)side / sides, (side + 1f) / sides);
                Corner foot0 = At(u0, -Root, 0.19f), foot1 = At(u1, -Root, 0.19f), top0 = At(u0, 2.6f, 0.07f), top1 = At(u1, 2.6f, 0.07f);
                corners.AddRange([foot0, top0, foot1, foot1, top0, top1]);
            }

            Corner At(float around, float height, float radius)
            {
                var (sin, cos) = MathF.SinCos(around * MathF.Tau);
                var color = (textured ? Vector3.One : Bark) * (0.70f + 0.18f * cos - (height > 1 ? 0.35f : 0));
                return new(new(cos * radius, height, sin * radius), new(cos, 0, sin), color,
                    textured ? new(0.0625f + 0.375f * around, 0.9375f - 0.875f * (height + Root) / (2.6f + Root)) : new(around, height));
            }
        }

        // Jagged cones on top of each other. Up close they are the dark inside behind the branches, far away the whole crown.
        void Skirts()
        {
            var (count, spikes, wide) = near ? (6, 5, textured ? 0.50f : 0.62f) : (7, 6, textured ? 1.04f : 1.08f);
            var uneven = !near && !textured;
            // A plain far crown has to look grown without branches, so its spikes differ in length and height.
            // Sun and needle map change the branches more than the skirts. This keeps the crown as bright when its detail changes.
            var tone = near ? 1 : textured ? 0.72f : 1.13f;
            for (var skirt = 0; skirt < count; skirt++)
            {
                var share = (skirt + 0.05f) / count;
                // The bare tip above the last branches is only a thin shoot.
                var reach = Reach(share) * (near && skirt == count - 1 ? 0.6f * wide : wide);
                var hem = CrownHeight(share) - reach * 0.12f;
                var peak = skirt == count - 1 ? TreeTop : CrownHeight((skirt + 1.5f) / count);
                var apex = new Corner(new(0, peak, 0), Vector3.UnitY, needles * (near ? 0.16f : 0.26f * tone),
                    textured ? SolidNeedles - new Vector2(0, SolidNeedlesExtent) : default, Needles);
                for (var side = 0; side < 2 * spikes; side++)
                {
                    var (left, right) = (At(side), At(side + 1));
                    // With one upright normal for all sides, a whole far crown shines when the sun stands behind it.
                    var around = (left.Normal + right.Normal) with { Y = 0 };
                    corners.AddRange([left, near ? apex : apex with { Normal = Vector3.Normalize(Vector3.Normalize(around) + 5 * Vector3.UnitY) }, right]);
                }

                Corner At(int side)
                {
                    var corner = side % (2 * spikes);
                    var seed = (uint)(skirt * 64 + corner * 2 + (near ? 5000 : 7000));
                    var spike = (corner & 1) == 0;
                    var (sin, cos) = MathF.SinCos((corner + 0.5f * (Random(seed) - 0.5f)) * MathF.PI / spikes + skirt * 1.1f);
                    var radius = reach * (uneven ? spike ? 0.74f + 0.38f * Random(seed + 1) : 0.50f : spike ? 0.84f + 0.24f * Random(seed + 1) : 0.58f);
                    // The gaps between the spikes lie higher, so the hem hangs like branches.
                    var height = hem + (spike ? uneven ? reach * 0.34f * (Random(seed + 65) - 0.6f) : 0 : reach * 0.16f);
                    var color = near ? spike ? 0.26f : 0.16f : spike ? 0.70f + 0.18f * Random(seed + 1) : 0.44f;
                    return new(new(cos * radius, height, sin * radius), Vector3.Normalize(new(cos, 0.7f, sin)), needles * (color * tone),
                        textured ? SolidNeedles + new Vector2((side & 1) == 0 ? -SolidNeedlesExtent : SolidNeedlesExtent, SolidNeedlesExtent) : default, Needles);
                }
            }
        }

        static float Reach(float share) => CrownRadius * MathF.Pow(1 - share, 0.85f);

        static float CrownHeight(float share) => CrownBottom + (TreeTop - 0.35f - CrownBottom) * share;

        // Without a map the twigs are part of the shape: they point forward from both sides of a hanging bough.
        void Bough(float share, float angle, float length, int branches, float shade)
        {
            var outward = Around(angle / MathF.Tau);
            var aside = new Vector3(-outward.Z, 0, outward.X);
            var reach = Reach(share) * length + 0.12f;
            var foot = CrownHeight(share) + reach * 0.34f;
            var width = reach * 2.6f / branches;
            Twig(0.05f, 0.30f, Along(1), 0.52f, 1, 0.60f);
            Twig(0.08f, 0.65f, Along(0.62f) + Side(-1), 0.62f, 0.90f, 0.60f);
            Twig(0.08f, 0.65f, Along(0.62f) + Side(1), 0.62f, 0.90f, -0.60f);
            var hand = (branches + (int)(angle * 7) & 1) * 2 - 1;
            Twig(0.48f, 0.72f, Along(0.90f) + 0.62f * Side(hand), 0.75f, 0.96f, 0);

            void Twig(float from, float to, Vector3 tip, float inside, float outside, float broad)
            {
                // What starts at the trunk is broad at its foot, because thin feet flicker while the player walks. Twigs on both sides mirror each other.
                var spread = aside * (broad * width);
                corners.AddRange([At(Along(from) - spread, inside * 0.75f) with { Uv = TwigOutline.Left }, At(Along(to) + spread, inside) with { Uv = TwigOutline.Right },
                    At(tip, outside) with { Uv = TwigOutline.Tip }]);
            }

            Corner At(Vector3 place, float tone) => Green(place, new(shade * tone), Vector3.Normalize(outward + 0.8f * Vector3.UnitY)) with { Leaf = Needles };

            Vector3 Side(int hand) => aside * (hand * width * 1.15f) - Vector3.UnitY * (0.30f * width);

            Vector3 Along(float way) => outward * (reach * way) + Vector3.UnitY * (foot + reach * way * (0.45f * share - 0.66f + 0.16f * way));
        }

        void Branch(float share, float angle, float length, int branches, float shade)
        {
            var outward = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            var aside = new Vector3(-outward.Z, 0, outward.X);
            var reach = Reach(share) * length + 0.06f;
            var height = CrownHeight(share);
            var width = reach * 2.6f / branches;
            // The upper branches rise, the lower ones hang.
            var root = Vector3.UnitY * (height + reach * 0.40f);
            // The sun already shades a mapped branch.
            var (inside, edge) = textured ? (0.45f, 0.85f) : (0.25f, 0.62f);
            var tip = outward * reach + Vector3.UnitY * (height - reach * (0.16f - 0.35f * share));
            var ridge = Vector3.Lerp(root, tip, 0.55f);
            var drop = Vector3.UnitY * (reach * 0.10f);
            var left = ridge - aside * width - drop;
            var right = ridge + aside * width - drop;
            var top = needles * shade;
            var up = Vector3.Normalize(outward * 0.7f + Vector3.UnitY);
            Corner innerTop = new(root, up, top * inside, new(0.75f, 0.9375f), Needles), outerTop = new(tip, up, top, new(0.75f, 0.0625f), Needles);
            Corner leftTop = new(left, Vector3.Normalize(up - aside * 0.5f), top * edge, new(0.5625f, 0.45f), Needles);
            Corner rightTop = new(right, Vector3.Normalize(up + aside * 0.5f), top * edge, new(0.9375f, 0.45f), Needles);
            corners.AddRange([innerTop, outerTop, leftTop, innerTop, rightTop, outerTop]);
            var inner = innerTop with { Position = root - Vector3.UnitY * (reach * 0.32f) };
            corners.AddRange([Below(inner), Below(leftTop), Below(outerTop), Below(inner), Below(outerTop), Below(rightTop)]);

            Corner Below(Corner corner) => corner with
            {
                Normal = Vector3.Normalize(outward * 0.6f - Vector3.UnitY),
                Color = corner.Color * 0.38f,
            };
        }
    }

    private static RenderMesh Plain(List<Corner> corners)
    {
        // Corners with the same place and color are uploaded once.
        var known = new Dictionary<(Vector3, uint), uint>();
        var positions = new List<Vector3>();
        var colors = new List<uint>();
        var indices = new uint[corners.Count];
        for (var index = 0; index < indices.Length; index++)
        {
            var key = (corners[index].Position, Pack(corners[index].Color, corners[index].Leaf));
            if (!known.TryGetValue(key, out var vertex))
            {
                known.Add(key, vertex = (uint)positions.Count);
                positions.Add(key.Position);
                colors.Add(key.Item2);
            }
            indices[index] = vertex;
        }
        return RenderMesh.Create(positions.ToArray(), indices, colors.ToArray());
    }

    private static D3D12PropAsset CreateTexturedTree()
    {
        var plain = TreeUvMaterials.Asset();
        var (near, nearAttributes) = Mapped(Spruce(0, textured: true));
        var (far, farAttributes) = Mapped(Spruce(1, textured: true));
        return plain with { Near = near, Far = far, NearAttributes = nearAttributes, FarAttributes = farAttributes };
    }

    private static (RenderMesh Mesh, CookedVertexAttributes Attributes) Mapped(List<Corner> corners)
    {
        var count = corners.Count;
        var positions = new Vector3[count];
        var indices = new uint[count];
        var colors = new uint[count];
        var bytes = new byte[16 + count * 36];
        "GWVA"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), count);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 7);
        for (var first = 0; first < count; first += 3)
        {
            Corner a = corners[first], b = corners[first + 1], c = corners[first + 2];
            Vector3 e1 = b.Position - a.Position, e2 = c.Position - a.Position;
            Vector2 d1 = b.Uv - a.Uv, d2 = c.Uv - a.Uv;
            var area = d1.X * d2.Y - d1.Y * d2.X;
            var tangent = (e1 * d2.Y - e2 * d1.Y) / area;
            var bitangent = (e2 * d1.X - e1 * d2.X) / area;
            for (var index = first; index < first + 3; index++)
            {
                var corner = corners[index];
                var sign = Vector3.Dot(Vector3.Cross(corner.Normal, tangent), bitangent) < 0 ? -1 : 1;
                if (!MaterialTangentBasis.TryCreate(corner.Normal, tangent, sign, out var basis))
                    throw new InvalidDataException("A tree corner has no valid tangent basis.");
                positions[index] = corner.Position;
                indices[index] = (uint)index;
                colors[index] = Pack(corner.Color);
                MemoryMarshal.Write(bytes.AsSpan(16 + index * 12), basis.Normal);
                MemoryMarshal.Write(bytes.AsSpan(16 + count * 12 + index * 8), corner.Uv);
                MemoryMarshal.Write(bytes.AsSpan(16 + count * 20 + index * 16), new Vector4(basis.Tangent, sign));
            }
        }
        var error = CookedVertexAttributesReader.Read(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)), count,
            new(bytes.Length, bytes.Length, count), out var attributes);
        if (error != CookedAssetReadError.None || attributes is null)
            throw new InvalidDataException($"Tree attributes failed validation ({error}).");
        return (RenderMesh.Create(positions, indices, colors), attributes);
    }

    internal static uint Pack(Vector3 color, float leaf = 0) => Channel(1 - leaf) << 24 | Channel(color.Z) << 16 | Channel(color.Y) << 8 | Channel(color.X);

    private static uint Channel(float value) => (uint)MathF.Round(Math.Clamp(value, 0, 1) * 255);

    private static float Random(uint value)
    {
        value = (value ^ 0x9e3779b9u) * 0x85ebca6bu;
        value = (value ^ value >> 13) * 0xc2b2ae35u;
        return ((value ^ value >> 16) >> 8) / 16777216f;
    }
}
