using System.Numerics;
using Groundwork.Rendering;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Checks the shapes of blocks, devices and the bed. It needs no renderer. The collision box stays the truth.</summary>
internal static class ConstructionModelProof
{
    internal static void EveryShapeFillsItsBox()
    {
        foreach (var type in Enum.GetValues<ConstructionBlockType>())
            for (byte orientation = 0; orientation < ConstructionOrientation.Count; orientation++)
            {
                if (!new ConstructionBlock(1, 1, 0, 0, 0, type, orientation).TryGetGridBounds(out var bounds))
                    continue;
                var extent = new Vector3(bounds.MaxX - bounds.MinX, bounds.MaxY - bounds.MinY, bounds.MaxZ - bounds.MinZ) / 8;
                var found = ConstructionModels.Find(type, extent, out var rotation);
                var plain = type is ConstructionBlockType.Cube or ConstructionBlockType.Long or
                    ConstructionBlockType.StoneCube or ConstructionBlockType.StoneLong;
                Check(found >= 0 != plain, $"{type} in orientation {orientation} has the wrong shape.");
                if (plain)
                {
                    var block = ConstructionModels.BeveledBlock(extent);
                    Check(block.Indices.Length == 3 * ConstructionModels.BlockTriangles, "A block changed its triangles.");
                    var volume = CheckMesh(type, block, extent);
                    Check(volume > 0.93f * 8 * extent.X * extent.Y * extent.Z, "The joints take too much of a block.");
                    continue;
                }
                var shape = ConstructionModels.Shapes[found];
                foreach (var mesh in new[] { shape.Near, shape.Far })
                    CheckMesh(type, RenderMesh.Create([.. mesh.Positions.ToArray().Select(position => Vector3.Transform(position, rotation))],
                        mesh.Indices, mesh.Colors), extent);
                Check(!ConstructionOrientation.IsLevel(orientation) || Vector3.Transform(Vector3.UnitY, rotation).Y > 0.99f, $"{type} does not stand upright.");
                CheckFlicker(type, shape.Near);
                Check(shape.Near.Indices.Length <= 3 * ConstructionModels.MaximumNearTriangles &&
                    shape.Far.Indices.Length <= 3 * ConstructionModels.MaximumFarTriangles && shape.Far.Indices.Length <= shape.Near.Indices.Length,
                    $"{type} has {shape.Near.Indices.Length / 3} and {shape.Far.Indices.Length / 3} triangles.");
            }
        Console.WriteLine($"PASS: shapes of devices and the bed, near/far triangles: {string.Join(", ", ConstructionModels.Shapes.ToArray()
            .DistinctBy(static shape => shape.Type).Select(static shape => $"{shape.Type} {shape.Near.Indices.Length / 3}/{shape.Far.Indices.Length / 3}"))}. No renderer.");
    }

    /// <summary>A wall of stone shows its blocks, but no block stands out or turns white.</summary>
    internal static void StoneBlocksAreGrayAndDiffer()
    {
        var tints = Enumerable.Range(1, 200).Select(static id => ConstructionModels.BlockTint(ConstructionBlockType.StoneCube, (uint)id)).ToArray();
        Check(tints.Distinct().Count() > 100, "All stone blocks look the same.");
        foreach (var tint in tints)
        {
            var (red, green, blue) = (tint & 255, tint >> 8 & 255, tint >> 16 & 255);
            Check(tint >> 24 == 255 && green is > 90 and < 130 && Math.Abs((int)red - (int)blue) < 12, $"A stone block has the color {tint:x8}.");
        }
        Check(ConstructionModels.BlockTint(ConstructionBlockType.StoneLong, 7) == ConstructionModels.BlockTint(ConstructionBlockType.StoneLong, 7),
            "A block changed its color.");
    }

    // Inside the box, touching all of its sides, and with every triangle facing outward. Returns the volume of all parts.
    private static float CheckMesh(ConstructionBlockType type, RenderMesh mesh, Vector3 extent)
    {
        var (low, high, volume) = (Vector3.Zero, Vector3.Zero, 0f);
        foreach (var position in mesh.Positions)
            (low, high) = (Vector3.Min(low, position), Vector3.Max(high, position));
        Check(Vector3.Distance(high, extent) < 1e-5f && Vector3.Distance(-low, extent) < 1e-5f, $"{type} reaches from {low} to {high} in a box of {extent}.");
        for (var index = 0; index < mesh.Indices.Length; index += 3)
        {
            var (a, b, c) = (mesh.Positions[(int)mesh.Indices[index]], mesh.Positions[(int)mesh.Indices[index + 1]], mesh.Positions[(int)mesh.Indices[index + 2]]);
            var normal = Vector3.Cross(b - a, c - a);
            Check(normal.Length() > 1e-7f, $"{type} has an empty triangle.");
            volume += Vector3.Dot(a, normal) / 6;
        }
        Check(volume > 0, $"{type} is turned inside out.");
        return volume;
    }

    // Two sides in one plane that overlap would flicker. Every side is a quad of four vertices.
    private static void CheckFlicker(ConstructionBlockType type, RenderMesh mesh)
    {
        var sides = new List<(int Axis, float Plane, Vector3 Low, Vector3 High, uint Color)>();
        for (var quad = 0; quad < mesh.Positions.Length / 4; quad++)
        {
            var corners = mesh.Positions.Slice(quad * 4, 4);
            var (low, high) = (corners[0], corners[0]);
            foreach (var corner in corners)
                (low, high) = (Vector3.Min(low, corner), Vector3.Max(high, corner));
            var axis = (quad % 6 / 2) switch { 0 => 2, 1 => 0, _ => 1 };
            sides.Add((axis * 2 + quad % 2, low[axis], low, high, mesh.Colors[quad * 4]));
        }
        for (var first = 0; first < sides.Count; first++)
            for (var second = 0; second < first; second++)
            {
                var (a, b) = (sides[first], sides[second]);
                if (a.Axis != b.Axis || MathF.Abs(a.Plane - b.Plane) > 1e-4f || a.Color == b.Color)
                    continue;
                var shared = Vector3.Min(a.High, b.High) - Vector3.Max(a.Low, b.Low);
                shared[a.Axis / 2] = 1;
                Check(shared.X < 1e-4f || shared.Y < 1e-4f || shared.Z < 1e-4f, $"{type} has two sides at {a.Plane} that overlap.");
            }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
