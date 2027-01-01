using System.Numerics;
using Groundwork.Rendering;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

// Crowns are made of boughs or of rounded clumps of leaves. The leaves lie along the surface of their clump, so the light of the sun
// runs softly around it, and each clump is light above and dark below.
internal static partial class ReferenceFoliage
{
    /// <summary>A rounded part of a crown.</summary>
    private readonly record struct Clump(Vector3 Middle, Vector3 Radius)
    {
        // 1 on the surface, less inside.
        internal float Depth(Vector3 place) => ((place - Middle) / Radius).Length();

        // The direction away from the surface, so that light runs around the whole clump.
        internal Vector3 Normal(Vector3 place) => Vector3.Normalize((place - Middle) / (Radius * Radius));
    }

    // Each leaf and each twig hangs at the middle between its two feet.
    private static readonly (Vector2 Left, Vector2 Right, Vector2 Tip) LeafOutline = GroundTextures.Outline(needles: false), TwigOutline = GroundTextures.Outline(needles: true);

    /// <summary>Covers clumps with leaves. Leaves inside of another clump would never be seen and are left out.</summary>
    private static void Leaves(List<Corner> corners, ReadOnlySpan<Clump> clumps, int count, float size, uint seeds, Func<Vector3, float, float> light)
    {
        // Large leaves lie closer to the clump, so that they do not stick out of it.
        var lift = MathF.Min(0.55f, 0.08f / size);
        for (uint candidate = 0; count > 0; candidate++)
        {
            var own = (int)(candidate % (uint)clumps.Length);
            var clump = clumps[own];
            var seed = seeds + candidate * 8;
            // Two steps without a common measure spread any number of leaves evenly.
            var step = candidate / (uint)clumps.Length + 0.5f + own * 0.37f;
            var height = 1 - 2 * Share(step * 0.7548777f);
            var outward = Around(step * 0.5698403f) * MathF.Sqrt(1 - height * height) + Vector3.UnitY * height;
            var place = clump.Middle + outward * clump.Radius * (1.08f - 0.10f * lift - 0.18f * Random(seed));
            var hidden = place.Y < 0.5f * size;
            for (var other = 0; other < clumps.Length; other++)
                hidden |= other != own && clumps[other].Depth(place) < 0.86f;
            if (hidden)
                continue;
            count--;
            var normal = Vector3.Normalize(outward / clump.Radius);
            // Leaves hang a little and point in every direction otherwise.
            var aim = new Vector3(Random(seed + 1) - 0.5f, Random(seed + 2) - 0.75f, Random(seed + 3) - 0.5f);
            var across = Vector3.Normalize(Vector3.Cross(normal, aim));
            var along = Vector3.Normalize(Vector3.Cross(across, normal) + normal * (lift * Random(seed + 4)));
            across = Vector3.Normalize(across + normal * (0.5f * (Random(seed + 5) - 0.5f)));
            var length = size * (0.7f + 0.6f * Random(seed + 6));
            var tone = light(place, normal.Y) * (0.90f + 0.20f * Random(seed + 7));
            corners.AddRange([At(place - across * (0.62f * length) - along * (0.6f * length), 0.84f, LeafOutline.Left),
                At(place + across * (0.62f * length) - along * (0.6f * length), 0.84f, LeafOutline.Right), At(place + along * length, 1, LeafOutline.Tip)]);

            Corner At(Vector3 corner, float share, Vector2 uv) => Green(corner, new(tone * share), clump.Normal(corner)) with { Uv = uv };
        }

        static float Share(float value) => value - MathF.Floor(value);
    }

    /// <summary>The dark inside of the clumps, seen between their leaves. Of all their faces only those farthest out of the other clumps are kept.</summary>
    private static void Shells(List<Corner> corners, ReadOnlySpan<Clump> clumps, int count, float share, float tone, Func<Vector3, float, float> light)
    {
        var (points, triangles) = ReferenceStones.Icosphere(0);
        var faces = new List<(float Free, Corner A, Corner B, Corner C)>();
        for (var own = 0; own < clumps.Length; own++)
        {
            var clump = clumps[own];
            var turn = Quaternion.CreateFromYawPitchRoll(own * 1.9f, own * 0.7f, 0);
            for (var first = 0; first < triangles.Length; first += 3)
            {
                Corner a = At(0), b = At(1), c = At(2);
                var middle = (a.Position + b.Position + c.Position) / 3;
                var free = float.MaxValue;
                for (var other = 0; other < clumps.Length; other++)
                    if (other != own)
                        free = MathF.Min(free, clumps[other].Depth(middle));
                faces.Add((free, a, b, c));

                Corner At(int corner)
                {
                    var outward = Vector3.Transform(points[triangles[first + corner]], turn);
                    var place = clump.Middle + outward * clump.Radius * share;
                    return Green(place, new(tone * light(place, outward.Y)), clump.Normal(place));
                }
            }
        }
        // The order among equal faces is fixed, so the same mesh comes out each time.
        foreach (var (_, a, b, c) in faces.OrderByDescending(static face => face.Free).Take(count))
            corners.AddRange([a, b, c]);
    }

    // The smallest closed shape.
    private static readonly Vector3[] Octahedron = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
    private static readonly uint[] OctahedronTriangles = [0, 2, 4, 4, 2, 1, 1, 2, 5, 5, 2, 0, 0, 4, 3, 4, 1, 3, 1, 5, 3, 5, 0, 3];

    /// <summary>Each clump as a few large sprays of leaves that overlap like scales, for a crown far away.</summary>
    private static void Sprays(List<Corner> corners, ReadOnlySpan<Clump> clumps, float share, uint seeds, Func<Vector3, float, float> light)
    {
        for (var own = 0; own < clumps.Length; own++)
        {
            var clump = clumps[own];
            var turn = Quaternion.CreateFromYawPitchRoll(own * 1.9f, 0.35f, 0.25f);
            for (var face = 0; face < OctahedronTriangles.Length; face += 3)
            {
                var middle = Vector3.Normalize(Octahedron[OctahedronTriangles[face]] + Octahedron[OctahedronTriangles[face + 1]] + Octahedron[OctahedronTriangles[face + 2]]);
                var twist = Quaternion.CreateFromAxisAngle(middle, 1.1f * (Random(seeds + (uint)(own * 32 + face)) - 0.5f));
                for (var corner = 0; corner < 3; corner++)
                {
                    var outward = Vector3.Transform(Vector3.Transform(Octahedron[OctahedronTriangles[face + corner]], twist), turn);
                    var reach = share * (0.86f + 0.28f * Random(seeds + (uint)(own * 32 + face + corner)));
                    var place = clump.Middle + outward * clump.Radius * reach;
                    corners.Add(Green(place, new((0.70f + 0.20f * reach / share) * light(place, outward.Y)), clump.Normal(place)));
                }
            }
        }
    }
}
