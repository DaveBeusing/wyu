using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Shapes of the parts of a wreck: round hulls with torn edges, a capsule, an engine and burned trees. None leaves its
/// collision box. Props have no normals, so light and soot are part of the vertex colors.</summary>
internal static class WreckModels
{
    internal const int MaximumTriangles = 900;
    private const float Near = 45, Far = 60, Last = 1000;

    // Linear colors.
    private static readonly Vector3 Paint = new(0.40f, 0.40f, 0.38f);
    private static readonly Vector3 Stripe = new(0.38f, 0.13f, 0.045f);
    private static readonly Vector3 Metal = new(0.19f, 0.18f, 0.17f);
    private static readonly Vector3 Lining = new(0.10f, 0.095f, 0.09f);
    private static readonly Vector3 Rust = new(0.12f, 0.062f, 0.038f);
    private static readonly Vector3 Soot = new(0.018f, 0.016f, 0.015f);
    private static readonly Vector3 Shield = new(0.075f, 0.055f, 0.045f);
    private static readonly Vector3 Glass = new(0.015f, 0.02f, 0.025f);
    private static readonly Vector3 Char = new(0.030f, 0.025f, 0.022f);
    private static readonly Vector3 Wood = new(0.11f, 0.075f, 0.05f);

    private static readonly OutpostPartKind[] Kinds =
    [
        OutpostPartKind.HullPanel, OutpostPartKind.HullPlate, OutpostPartKind.Rib, OutpostPartKind.Section, OutpostPartKind.Capsule,
        OutpostPartKind.Engine, OutpostPartKind.Tank, OutpostPartKind.Trunk,
    ];

    internal static int Count => Kinds.Length;

    /// <summary>The shape of a part, or -1 for a part that outposts have too.</summary>
    internal static int Find(OutpostPartKind kind) => Array.IndexOf(Kinds, kind);

    internal static Vector3 Extent(int shape)
    {
        var (x, y, z) = OutpostPart.Size(Kinds[shape]);
        return new Vector3(x, y, z) * (float)(ConstructionGridBounds.CellMeters / 2);
    }

    private static readonly Lazy<(RenderMesh Near, RenderMesh Far)[]> Meshes = new(static () =>
        [.. Kinds.Select(static kind => (Build(kind, near: true), Build(kind, near: false)))]);

    internal static (RenderMesh Near, RenderMesh Far) Get(int shape) => Meshes.Value[shape];

    internal static D3D12PropAsset Asset(uint model, int shape) =>
        new(new(model, 5, Extent(shape).Length() * 1.00001f, Last, Near, Far), Get(shape).Near, Get(shape).Far);

    /// <summary>AABBGGRR. Fire and weather left every part in another state.</summary>
    internal static uint Tint(OutpostPartKind kind, uint id, Vector3 age)
    {
        var hash = id * 0x9E3779B1u;
        var (light, rust) = ((hash >> 24) / 255f, (hash >> 16 & 255) / 255f);
        if (kind == OutpostPartKind.Trunk)
            return ConstructionModels.Pack(new Vector3(0.75f + 0.25f * light) * age);
        return ConstructionModels.Pack(Vector3.Lerp(Vector3.One, new(0.70f, 0.46f, 0.33f), 0.08f + 0.5f * rust * rust) * (0.55f + 0.45f * light) * age);
    }

    private static RenderMesh Build(OutpostPartKind kind, bool near)
    {
        var mesh = new Mesh(Extent(Array.IndexOf(Kinds, kind)));
        switch (kind)
        {
            case OutpostPartKind.HullPanel:
                mesh.Sheet(new(0, 0.03f, 0), 0.10f, 0.045f, near ? 14 : 7, 0.55f, 11, Paint, Lining);
                foreach (var x in near ? new[] { -0.75f, -0.2f } : [-0.5f])
                    mesh.Box(new(x - 0.03f, -0.12f, -0.72f), new(x + 0.03f, 0.0f, 0.72f), Metal);
                if (near)
                    mesh.Box(new(-0.98f, -0.10f, -0.05f), new(0.1f, 0.01f, 0.05f), Rust);
                break;
            case OutpostPartKind.HullPlate:
                mesh.Sheet(new(0, 0.05f, 0), 0, 0.06f, near ? 10 : 5, 0.45f, 5, Metal, Lining);
                foreach (var z in near ? new[] { -0.36f, 0, 0.36f } : [0])
                    mesh.Box(new(-0.74f, -0.12f, z - 0.04f), new(0.2f, 0.0f, z + 0.04f), Rust);
                break;
            case OutpostPartKind.Rib:
                // Bent in the middle.
                var bend = 0.05f;
                for (var part = 0; part < 4; part++)
                {
                    var (x, y) = (-1.24f + 0.62f * part, bend * (part is 1 or 2 ? 0.6f : -0.6f));
                    if (!near)
                    {
                        mesh.Box(new(x, y - 0.07f, -0.10f), new(x + 0.62f, y + 0.07f, 0.10f), Metal);
                        continue;
                    }
                    mesh.Box(new(x, y - 0.075f, -0.10f), new(x + 0.62f, y - 0.05f, 0.10f), Metal);
                    mesh.Box(new(x, y - 0.05f, -0.02f), new(x + 0.60f, y + 0.05f, 0.02f), Rust);
                    mesh.Box(new(x, y + 0.05f, -0.10f), new(x + (part == 3 ? 0.45f : 0.62f), y + 0.075f, 0.10f), Metal);
                }
                break;
            case OutpostPartKind.Section:
                mesh.Hull(1.23f, 0.09f, near ? 24 : 12, 1.70f, 0.55f, 3, Paint, Lining);
                // A bulkhead behind each opening. Nobody fits in.
                mesh.Disk(-0.95f, 1.15f, near ? 16 : 10, -1, Lining, Soot);
                mesh.Disk(0.95f, 1.15f, near ? 16 : 10, 1, Lining, Soot);
                mesh.Ring(-0.45f, -0.30f, 1.245f, near ? 24 : 12, Stripe);
                mesh.Ring(0.40f, 0.46f, 1.245f, near ? 24 : 12, Metal);
                if (near)
                {
                    foreach (var (y, z) in new[] { (0.35f, 0.5f), (-0.3f, -0.6f), (0.1f, -0.1f), (-0.55f, 0.35f) })
                    {
                        mesh.Box(new(0.95f, y - 0.05f, z - 0.05f), new(1.25f + 0.2f * z, y + 0.02f, z + 0.02f), Rust);
                        mesh.Box(new(-1.15f + 0.2f * y, y, z - 0.03f), new(-0.95f, y + 0.05f, z + 0.03f), Metal);
                    }
                    mesh.Box(new(-0.9f, -0.62f, -1.0f), new(0.9f, -0.55f, 1.0f), Metal);
                }
                break;
            case OutpostPartKind.Capsule:
                var sides = near ? 24 : 12;
                mesh.Cone(new(0, -1.25f, 0), new(0, -1.02f, 0), 0.72f, 1.10f, sides, Shield, Soot, capStart: true);
                mesh.Cone(new(0, -1.02f, 0), new(0, -0.90f, 0), 1.12f, 1.10f, sides, Metal, Metal);
                mesh.Cone(new(0, -0.90f, 0), new(0, 0.05f, 0), 1.06f, 0.78f, sides, Vector3.Lerp(Paint, Soot, 0.75f), Vector3.Lerp(Paint, Rust, 0.35f));
                mesh.Cone(new(0, 0.05f, 0), new(0, 0.15f, 0), 0.80f, 0.77f, sides, Stripe, Stripe);
                mesh.Cone(new(0, 0.15f, 0), new(0, 0.95f, 0), 0.74f, 0.48f, sides, Vector3.Lerp(Paint, Rust, 0.35f), Paint);
                mesh.Cone(new(0, 0.95f, 0), new(0, 1.24f, 0), 0.40f, 0.36f, near ? 16 : 8, Metal, Metal, capEnd: true);
                // An open hatch, scorched panels and two dark windows.
                mesh.Patch(-0.72f, 0.02f, -0.42f, 0.42f, 0.03f, Metal);
                mesh.Patch(-0.66f, -0.04f, -0.36f, 0.36f, 0.05f, Soot);
                if (near)
                    foreach (var (low, high, turn) in new[] { (-0.85f, -0.40f, 2.4f), (-0.60f, -0.05f, 3.6f), (-0.85f, -0.50f, 5.2f) })
                        mesh.Patch(low, high, turn, turn + 0.38f, 0.025f, Rust);
                foreach (var z in new[] { -1, 1 })
                {
                    mesh.Box(new(-0.16f, 0.28f, z * 0.66f - 0.08f), new(0.16f, 0.58f, z * 0.66f + 0.08f), Metal);
                    mesh.Box(new(-0.11f, 0.33f, z * 0.66f - 0.09f), new(0.11f, 0.53f, z * 0.66f + 0.09f), Glass);
                }
                break;
            case OutpostPartKind.Engine:
                var round = near ? 20 : 10;
                mesh.Cone(new(0.72f, 0, 0), new(0.25f, 0, 0), 0.48f, 0.34f, round, Soot, Metal);
                mesh.Cone(new(0.25f, 0, 0), new(-0.05f, 0, 0), 0.34f, 0.15f, round, Metal, Rust);
                mesh.Disk(0.50f, 0.40f, round, 1, Soot, Soot);
                mesh.Cone(new(-0.05f, 0, 0), new(-0.20f, 0, 0), 0.24f, 0.30f, round, Metal, Metal, capStart: true);
                mesh.Cone(new(-0.20f, 0, 0), new(-0.72f, 0, 0), 0.30f, 0.27f, round, Metal, Lining, capEnd: true);
                mesh.Box(new(-0.66f, 0.18f, -0.22f), new(-0.26f, 0.42f, 0.10f), Rust);
                mesh.Box(new(-0.60f, -0.40f, 0.06f), new(-0.10f, -0.24f, 0.24f), Metal);
                if (near)
                    foreach (var (y, z) in new[] { (0.30f, 0.22f), (-0.12f, -0.38f) })
                        mesh.Cone(new(-0.55f, y, z), new(0.20f, y * 0.8f, z * 0.8f), 0.045f, 0.045f, 6, Rust, Metal, capStart: true, capEnd: true);
                break;
            case OutpostPartKind.Tank:
                var around = near ? 18 : 9;
                mesh.Cone(new(-0.86f, 0, 0), new(-0.66f, 0, 0), 0.16f, 0.345f, around, Metal, Paint, capStart: true);
                mesh.Cone(new(-0.66f, 0, 0), new(0.66f, 0, 0), 0.345f, 0.345f, around, Paint, Vector3.Lerp(Paint, Soot, 0.6f));
                mesh.Cone(new(0.66f, 0, 0), new(0.86f, 0, 0), 0.345f, 0.16f, around, Vector3.Lerp(Paint, Soot, 0.6f), Soot, capEnd: true);
                mesh.Ring(-0.48f, -0.40f, 0.365f, around, Metal);
                mesh.Ring(0.38f, 0.46f, 0.365f, around, Rust);
                break;
            case OutpostPartKind.Trunk:
                var bark = near ? 9 : 5;
                mesh.Cone(new(-1.98f, 0, 0), new(-1.55f, -0.01f, 0), 0.122f, 0.105f, bark, Wood, Char, capStart: true);
                mesh.Cone(new(-1.55f, -0.01f, 0), new(0.2f, 0.01f, 0.02f), 0.105f, 0.085f, bark, Char, Char);
                mesh.Cone(new(0.2f, 0.01f, 0.02f), new(1.98f, -0.02f, -0.02f), 0.085f, 0.03f, bark, Char, Soot, capEnd: true);
                if (near)
                    foreach (var (x, z) in new[] { (-0.5f, 0.10f), (0.3f, -0.10f), (0.9f, 0.09f) })
                        mesh.Cone(new(x, 0, 0), new(x + 0.12f, 0.08f, z), 0.03f, 0.012f, 5, Char, Soot, capEnd: true);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
        return mesh.Finish();
    }

    /// <summary>Collects triangles whose order follows the side they show.</summary>
    private sealed class Mesh(Vector3 extent)
    {
        private static readonly bool Swapped = IsSwapped();
        private readonly List<Vector3> _positions = [];
        private readonly List<uint> _colors = [];
        private readonly List<uint> _indices = [];

        private static bool IsSwapped()
        {
            var template = ConstructionVisuals.BuildMesh(Vector3.One);
            var (a, b, c) = (template.Positions[(int)template.Indices[0]], template.Positions[(int)template.Indices[1]], template.Positions[(int)template.Indices[2]]);
            return Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0;
        }

        internal RenderMesh Finish() => RenderMesh.Create([.. _positions], [.. _indices], [.. _colors]);

        // Light from above and a little from the front, as on the sides of a block.
        private static Vector3 Lit(Vector3 color, Vector3 normal) => color * (0.84f + 0.22f * normal.Y + 0.06f * normal.X + 0.05f * normal.Z);

        private uint Add(Vector3 position, Vector3 color, Vector3 normal)
        {
            _positions.Add(Vector3.Clamp(position, -extent, extent));
            _colors.Add(ConstructionModels.Pack(Lit(color, normal)));
            return (uint)_positions.Count - 1;
        }

        private void Triangle(uint a, uint b, uint c, Vector3 normal)
        {
            var (pa, pb, pc) = (_positions[(int)a], _positions[(int)b], _positions[(int)c]);
            var cross = Vector3.Cross(pb - pa, pc - pa);
            if (cross.LengthSquared() < 1e-12f)
                return;
            _indices.AddRange(Vector3.Dot(cross, normal) < 0 != Swapped ? [a, c, b] : [a, b, c]);
        }

        private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 ab, Vector3 cd, Vector3 normal)
        {
            var (i, j, k, l) = (Add(a, ab, normal), Add(b, ab, normal), Add(c, cd, normal), Add(d, cd, normal));
            Triangle(i, j, k, normal);
            Triangle(i, k, l, normal);
        }

        internal void Box(Vector3 low, Vector3 high, Vector3 color)
        {
            for (var side = 0; side < 6; side++)
            {
                var (axis, end) = (side / 2, (side & 1) != 0);
                var normal = Vector3.Zero;
                normal[axis] = end ? 1 : -1;
                var (u, v) = ((axis + 1) % 3, (axis + 2) % 3);
                var corners = new Vector3[4];
                for (var corner = 0; corner < 4; corner++)
                {
                    corners[corner][axis] = end ? high[axis] : low[axis];
                    corners[corner][u] = corner is 1 or 2 ? high[u] : low[u];
                    corners[corner][v] = corner >= 2 ? high[v] : low[v];
                }
                Quad(corners[0], corners[1], corners[2], corners[3], color, color, normal);
            }
        }

        /// <summary>A round side between two circles, with a color at each end.</summary>
        internal void Cone(Vector3 start, Vector3 end, float startRadius, float endRadius, int sides, Vector3 startColor, Vector3 endColor,
            bool capStart = false, bool capEnd = false)
        {
            var axis = Vector3.Normalize(end - start);
            var u = Vector3.Normalize(Vector3.Cross(axis, Math.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
            var v = Vector3.Cross(axis, u);
            var slope = (startRadius - endRadius) / (end - start).Length();
            var (startPaint, endPaint) = (startColor, endColor);
            for (var side = 0; side < sides; side++)
            {
                // Rain and heat left streaks.
                (startColor, endColor) = (startPaint * Streak(side, sides), endPaint * Streak(side, sides));
                var (from, to) = (Around(side), Around(side + 1));
                var normal = Vector3.Normalize((from + to) / 2 + axis * slope);
                var (first, second) = (Vector3.Normalize(from + axis * slope), Vector3.Normalize(to + axis * slope));
                var (a, b, c, d) = (Add(start + from * startRadius, startColor, first), Add(start + to * startRadius, startColor, second),
                    Add(end + to * endRadius, endColor, second), Add(end + from * endRadius, endColor, first));
                Triangle(a, b, c, normal);
                Triangle(a, c, d, normal);
                if (capStart)
                    Triangle(Add(start, startColor, -axis), Add(start + from * startRadius, startColor, -axis), Add(start + to * startRadius, startColor, -axis), -axis);
                if (capEnd)
                    Triangle(Add(end, endColor, axis), Add(end + from * endRadius, endColor, axis), Add(end + to * endRadius, endColor, axis), axis);
            }

            Vector3 Around(int side)
            {
                var (sine, cosine) = MathF.SinCos(side % sides * MathF.Tau / sides);
                return u * cosine + v * sine;
            }
        }

        internal void Disk(float x, float radius, int sides, int way, Vector3 middle, Vector3 edge)
        {
            var normal = new Vector3(way, 0, 0);
            for (var side = 0; side < sides; side++)
            {
                var (from, to) = (Circle(x, radius, side, sides), Circle(x, radius, side + 1, sides));
                Triangle(Add(new(x, 0, 0), middle, normal), Add(from, edge, normal), Add(to, edge, normal), normal);
            }
        }

        /// <summary>A band around a hull along X.</summary>
        internal void Ring(float from, float to, float radius, int sides, Vector3 color) => Cone(new(from, 0, 0), new(to, 0, 0), radius, radius, sides, color, color);

        /// <summary>A pipe along X that is torn at both ends. Soot covers the edges.</summary>
        internal void Hull(float radius, float wall, int sides, float half, float tear, int seed, Vector3 outside, Vector3 inside)
        {
            var inner = radius - wall;
            var (left, right) = (Tears(sides, sides, seed), Tears(sides, sides, seed + 7));
            for (var side = 0; side < sides; side++)
            {
                var (left0, left1) = (-half + tear * left[side], -half + tear * left[side + 1]);
                var (right0, right1) = (half - tear * right[side], half - tear * right[side + 1]);
                var (from, to) = (Circle(0, 1, side, sides), Circle(0, 1, side + 1, sides));
                // Some panels are gone down to the frame.
                var lost = Jag(side, sides, seed + 20) > 0.80f;
                var paint = (lost ? Rust : outside) * Streak(side, sides);
                var normal = Vector3.Normalize(from + to);
                // The middle keeps its paint.
                foreach (var (x0, x1, y0, y1, first, second) in new[]
                {
                    (left0, left1, -0.6f, -0.6f, Soot, paint), (-0.6f, -0.6f, 0.6f, 0.6f, paint, outside * Streak(side + 5, sides)),
                    (0.6f, 0.6f, right0, right1, outside * Streak(side + 5, sides), Soot),
                })
                    Quad(At(x0, from, radius), At(x1, to, radius), At(y1, to, radius), At(y0, from, radius), first, second, normal);
                Quad(At(left0, from, inner), At(left1, to, inner), At(-0.9f, to, inner), At(-0.9f, from, inner), Soot, inside, -normal);
                Quad(At(right0, from, inner), At(right1, to, inner), At(0.9f, to, inner), At(0.9f, from, inner), Soot, inside, -normal);
                Quad(At(left0, from, radius), At(left1, to, radius), At(left1, to, inner), At(left0, from, inner), Rust, Metal, -Vector3.UnitX);
                Quad(At(right0, from, radius), At(right1, to, radius), At(right1, to, inner), At(right0, from, inner), Rust, Metal, Vector3.UnitX);
            }

            static Vector3 At(float x, Vector3 direction, float length) => direction * length + new Vector3(x, 0, 0);
        }

        /// <summary>A piece of skin on the lower cone of the capsule.</summary>
        internal void Patch(float low, float high, float from, float to, float above, Vector3 color)
        {
            const int steps = 4;
            for (var step = 0; step < steps; step++)
            {
                var (a, b) = (from + (to - from) * step / steps, from + (to - from) * (step + 1) / steps);
                var (bottom, top) = (Radius(low), Radius(high));
                var normal = new Vector3(MathF.Cos((a + b) / 2), 0.29f, MathF.Sin((a + b) / 2));
                Quad(At(a, bottom, low), At(b, bottom, low), At(b, top, high), At(a, top, high), color, color, Vector3.Normalize(normal));
            }

            float Radius(float y) => 1.06f - (y + 0.90f) * (1.06f - 0.78f) / 0.95f + above;
            static Vector3 At(float turn, float radius, float y) => new(MathF.Cos(turn) * radius, y, MathF.Sin(turn) * radius);
        }

        private static float Streak(int side, int sides) => 0.72f + 0.36f * Jag(side, sides, sides);

        /// <summary>A sheet along X and Z. Its end towards X is torn, and it may bulge upwards in the middle of Z.</summary>
        internal void Sheet(Vector3 middle, float bulge, float thickness, int strips, float tear, int seed, Vector3 outside, Vector3 inside)
        {
            var (left, width) = (-extent.X + 0.01f, extent.Z - 0.01f);
            var torn = Tears(strips, 1000, seed);
            for (var strip = 0; strip < strips; strip++)
            {
                var (z0, z1) = (-width + 2 * width * strip / strips, -width + 2 * width * (strip + 1) / strips);
                var (right0, right1) = (extent.X - 0.01f - tear * torn[strip], extent.X - 0.01f - tear * torn[strip + 1]);
                var (y0, y1) = (Height(z0), Height(z1));
                var normal = Vector3.Normalize(new(0, 1, (y0 - y1) / (z1 - z0)));
                var down = new Vector3(0, thickness, 0);
                var (a, b) = (middle + new Vector3(left, y0, z0), middle + new Vector3(left, y1, z1));
                var (c, d) = (middle + new Vector3(right1 - 0.35f, y1, z1), middle + new Vector3(right0 - 0.35f, y0, z0));
                // The torn end bends up a little.
                var (e, f) = (middle + new Vector3(right1, y1 + 0.035f * Jag(strip + 1, 1000, seed + 3), z1), middle + new Vector3(right0, y0 + 0.035f * Jag(strip, 1000, seed + 3), z0));
                Quad(a, b, c, d, outside, outside, normal);
                Quad(d, c, e, f, outside, Soot, normal);
                Quad(a - down, b - down, c - down, d - down, inside, inside, -normal);
                Quad(d - down, c - down, e - down, f - down, inside, Soot, -normal);
                Quad(f, e, e - down, f - down, Rust, Metal, Vector3.UnitX);
                Quad(a, b, b - down, a - down, Metal, Metal, -Vector3.UnitX);
                if (strip == 0)
                    Quad(a, f, f - down, a - down, Metal, Metal, -Vector3.UnitZ);
                if (strip == strips - 1)
                    Quad(b, e, e - down, b - down, Metal, Metal, Vector3.UnitZ);
            }

            float Height(float z) => bulge * (1 - z * z / (width * width)) - bulge / 2;
        }

        private static Vector3 Circle(float x, float radius, int side, int sides)
        {
            var (sine, cosine) = MathF.SinCos(side % sides * MathF.Tau / sides);
            return new(x, cosine * radius, sine * radius);
        }

        // The longest tooth is as long as the part was.
        private static float[] Tears(int count, int places, int seed)
        {
            var tears = new float[count + 1];
            for (var place = 0; place <= count; place++)
                tears[place] = Jag(place, places, seed);
            var least = tears.Min();
            return [.. tears.Select(tear => tear - least)];
        }

        // From 0 to 1. Long tears with small teeth in between.
        private static float Jag(int place, int places, int seed)
        {
            place %= places;
            return 0.62f * Noise(place / 3, seed) + 0.38f * Noise(place, seed + 1);

            static float Noise(int at, int seed)
            {
                var hash = (uint)(at * 374761393 + seed * 668265263);
                hash = (hash ^ hash >> 13) * 1274126177u;
                return (hash >> 16 & 255) / 255f;
            }
        }
    }
}
