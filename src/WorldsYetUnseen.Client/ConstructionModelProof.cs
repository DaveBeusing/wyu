using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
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
                    var block = ConstructionModels.JointedBlock(extent);
                    Check(block.Indices.Length == 3 * ConstructionModels.BlockTriangles, "A block changed its triangles.");
                    var volume = CheckMesh(type, block, extent);
                    Check(MathF.Abs(volume / (8 * extent.X * extent.Y * extent.Z) - 1) < 1e-4f, "A block does not fill its box.");
                    continue;
                }
                var shape = ConstructionModels.Shapes[found];
                foreach (var mesh in new[] { shape.Near, shape.Far })
                    CheckMesh(type, RenderMesh.Create([.. mesh.Positions.ToArray().Select(position => Vector3.Transform(position, rotation))],
                        mesh.Indices, mesh.Colors), extent);
                Check(!ConstructionOrientation.IsLevel(orientation) || Vector3.Transform(Vector3.UnitY, rotation).Y > 0.99f, $"{type} does not stand upright.");
                if (ConstructionBlocks.TryGet(type, out var definition) && definition.Hangs)
                {
                    var front = ConstructionOrientation.Transform(orientation, new(0, 0, 1));
                    _ = ConstructionModels.Find(new ConstructionBlock(1, 1, 0, 0, 0, type, orientation), extent, out var turned);
                    Check(Vector3.Distance(Vector3.Transform(Vector3.UnitZ, turned), new((float)front.X, (float)front.Y, (float)front.Z)) < 1e-4f, $"{type} shows its front somewhere else.");
                }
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
        var tints = Enumerable.Range(1, 200).Select(static id => ConstructionModels.BlockTint(ConstructionBlockType.StoneCube, (uint)id, Vector3.One)).ToArray();
        Check(tints.Distinct().Count() > 100, "All stone blocks look the same.");
        foreach (var tint in tints)
        {
            var (red, green, blue) = (tint & 255, tint >> 8 & 255, tint >> 16 & 255);
            Check(tint >> 24 == 255 && green is > 90 and < 130 && Math.Abs((int)red - (int)blue) < 12, $"A stone block has the color {tint:x8}.");
        }
        Check(ConstructionModels.BlockTint(ConstructionBlockType.StoneLong, 7, Vector3.One) == ConstructionModels.BlockTint(ConstructionBlockType.StoneLong, 7, Vector3.One),
            "A block changed its color.");
    }

    /// <summary>No ray passes where four blocks of a wall meet, whether it runs straight or slanted.</summary>
    internal static void WallsAreTight()
    {
        foreach (var extent in new Vector3[] { new(0.125f), new(0.25f, 0.125f, 0.125f), new(0.125f, 0.25f, 0.125f), new(0.125f, 0.125f, 0.25f) })
            for (var axis = 0; axis < 3; axis++)
            {
                var (along, right, up) = axis switch
                {
                    0 => (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ),
                    1 => (Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX),
                    _ => (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY),
                };
                var block = ConstructionModels.JointedBlock(extent);
                foreach (var slant in new[] { 0, 0.02f, 0.3f })
                    for (var x = -20; x <= 20; x++)
                        for (var y = -20; y <= 20; y++)
                        {
                            // Steps of 1.5 mm around the line where the four blocks meet, never on a seam itself.
                            var target = right * (0.0015f * x + 0.0004f) + up * (0.0015f * y + 0.0007f);
                            var ray = Vector3.Normalize(along + slant * (right + 0.7f * up));
                            var hit = false;
                            foreach (var (a, b) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) })
                                hit |= Hits(block, target - ray - extent * (a * right + b * up), ray);
                            Check(hit, $"A wall of blocks {extent} has a hole at {target}.");
                        }
            }
    }

    /// <summary>Underground the lamp lights the rock but not the blocks. Their colors make up for it and stay in range above the ground.</summary>
    internal static void BlocksMatchTheRockOfCaves()
    {
        var block = ConstructionVisuals.BuildMesh(new(0.125f)).Colors.ToArray().Average(static color => Luminance(ConstructionModels.Unpack(color))) *
            Enumerable.Range(1, 200).Average(static id => Luminance(ConstructionModels.Unpack(ConstructionModels.BlockTint(ConstructionBlockType.StoneCube, (uint)id, ConstructionModels.CaveGain))));
        foreach (var depth in new[] { -2, 20 })
        {
            var gray = Lit(Light(depth)) * ConstructionModels.CaveGain;
            Check(MathF.Max(gray.X, MathF.Max(gray.Y, gray.Z)) < 1.15f * MathF.Min(gray.X, MathF.Min(gray.Y, gray.Z)), $"Gray blocks are not gray at a depth of {depth} m.");
        }
        foreach (var shape in ConstructionModels.Shapes)
        {
            var dimmed = ConstructionModels.Scale(shape.Near, ConstructionModels.CaveGain).Colors.ToArray();
            // Two dark tones may meet in eight bits.
            Check(dimmed.Distinct().Count() > 0.9f * shape.Near.Colors.ToArray().Distinct().Count(), $"{shape.Type} loses its shading in caves.");
        }
        var ratios = new List<string>();
        foreach (var (depth, material) in new[] { (-2, CavePlanet.ShallowRock), (6, CavePlanet.ShallowRock), (6, CavePlanet.MiddleRock), (20, CavePlanet.DeepRock) })
        {
            var sun = Light(depth);
            var rock = Enumerable.Range(0, 400).Average(step => Luminance(ConstructionModels.Unpack(CavePlanet.Color(new(CavePlanet.Radius - depth, step * 0.37, step * 0.21), material)!.Value)));
            var ratio = block * Luminance(Lit(sun)) / (rock * Luminance(Lit(sun)));
            ratios.Add(FormattableString.Invariant($"{depth} m {ratio:F2}"));
            Check(ratio is > 0.65f and < 1.4f, $"A stone block at a depth of {depth} m is {ratio:F2} times as bright as the rock.");
        }
        Console.WriteLine($"PASS: brightness of stone blocks relative to lit rock by depth: {string.Join(", ", ratios)}. No renderer.");

        // Sun and lamp meet level ground or a wall ahead at about this angle.
        static Vector3 Lit(RenderSunlight light) => light.Ambient + 0.8f * light.Direct;
        static RenderSunlight Light(double depth) => CaveLight.Apply(new VolumeCamera(default, new(CavePlanet.Radius, 0, 0), Vector3.UnitY, Vector3.UnitX,
            1, 0.08f, 150, Vector4.One, Vector4.One), depth).Sunlight!.Value;
        static float Luminance(Vector3 color) => Vector3.Dot(color, new(0.2126f, 0.7152f, 0.0722f));
    }

    private static bool Hits(RenderMesh mesh, Vector3 origin, Vector3 ray)
    {
        for (var index = 0; index < mesh.Indices.Length; index += 3)
        {
            var corner = mesh.Positions[(int)mesh.Indices[index]];
            var (first, second) = (mesh.Positions[(int)mesh.Indices[index + 1]] - corner, mesh.Positions[(int)mesh.Indices[index + 2]] - corner);
            var cross = Vector3.Cross(ray, second);
            var area = Vector3.Dot(first, cross);
            // Only a side that faces the eye is drawn.
            if (area < 1e-9f)
                continue;
            var offset = origin - corner;
            var u = Vector3.Dot(offset, cross) / area;
            var v = Vector3.Dot(ray, Vector3.Cross(offset, first)) / area;
            if (u >= 0 && v >= 0 && u + v <= 1)
                return true;
        }
        return false;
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
    internal static void CheckFlicker(object type, RenderMesh mesh)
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
