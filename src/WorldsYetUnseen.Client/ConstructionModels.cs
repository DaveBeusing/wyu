using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Shapes of blocks, devices and the bed. Every shape fills its collision box and never leaves it.
/// Props have no normals, so the light of each side is part of the vertex colors.</summary>
internal static class ConstructionModels
{
    internal const int BlockTriangles = 60;
    internal const int MaximumNearTriangles = 300;
    internal const int MaximumFarTriangles = 200;
    /// <summary>In the cave worlds sun and lamp light blocks and devices like the rock. The rock is darker than the ground of other
    /// worlds and the light is stronger, so their colors take less of it.</summary>
    internal static readonly Vector3 CaveGain = new(0.45f);
    // Half the width of the joint between two blocks, and its color relative to the side.
    private const float Joint = 0.012f, JointShade = 0.55f;
    // Up to these distances a block shows its joints and a device its small parts.
    private const float BlockNear = 10, BlockFar = 13, DeviceNear = 24, DeviceFar = 30;

    // Linear colors.
    private static readonly Vector3 Steel = new(0.20f, 0.21f, 0.22f);
    private static readonly Vector3 Bright = new(0.40f, 0.40f, 0.38f);
    private static readonly Vector3 Dark = new(0.045f, 0.045f, 0.05f);
    private static readonly Vector3 Wood = new(0.30f, 0.17f, 0.085f);
    private static readonly Vector3 Stone = new(0.30f, 0.29f, 0.27f);
    private static readonly Vector3 Brick = new(0.33f, 0.13f, 0.08f);
    private static readonly Vector3 Amber = new(0.62f, 0.30f, 0.06f);
    private static readonly Vector3 Green = new(0.12f, 0.45f, 0.14f);
    private static readonly Vector3 Blue = new(0.10f, 0.27f, 0.55f);
    // No shape shows whether a device runs, so coils and embers do not glow.
    private static readonly Vector3 Coil = new(0.40f, 0.15f, 0.06f);
    private static readonly Vector3 Ember = new(0.20f, 0.055f, 0.025f);
    private static readonly Vector3 Blanket = new(0.11f, 0.20f, 0.36f);
    private static readonly Vector3 Glass = new(0.74f, 0.66f, 0.48f);
    private static readonly Vector3 Linen = new(0.62f, 0.59f, 0.52f);

    private static readonly ConstructionBlockType[] Types =
    [
        ConstructionBlockType.FuelGenerator, ConstructionBlockType.Battery, ConstructionBlockType.Smelter, ConstructionBlockType.Junction,
        ConstructionBlockType.Workbench, ConstructionBlockType.Heater, ConstructionBlockType.Bed, ConstructionBlockType.WallLamp, ConstructionBlockType.FloorLamp,
    ];

    internal readonly record struct Part(Vector3 Low, Vector3 High, Vector3 Color, bool Detail);

    /// <summary>The shape of one type before it is turned.</summary>
    internal readonly record struct Shape(ConstructionBlockType Type, Vector3 Extent, RenderMesh Near, RenderMesh Far);

    private static readonly Lazy<Shape[]> LazyShapes = new(static () => [.. Types.Select(BuildShape)]);
    // Upright orientations come first, so a shape lies on its side only where its box does.
    private static readonly byte[] Orientations = [.. Enumerable.Range(0, ConstructionOrientation.Count).Select(static code => (byte)code)
        .OrderByDescending(static code => ConstructionOrientation.Transform(code, new(0, 1, 0)).Y)];

    internal static ReadOnlySpan<Shape> Shapes => LazyShapes.Value;

    /// <summary>The shape of a device or a bed and how it is turned in the grid, or -1 for a plain block. The box of a block
    /// tells how it lies, but not which of its ends is which, so both ends get the same direction.</summary>
    internal static int Find(ConstructionBlockType type, Vector3 extent, out Quaternion rotation)
    {
        rotation = Quaternion.Identity;
        var shape = Array.IndexOf(Types, type);
        if (shape < 0)
            return -1;
        return TryTurn(Shapes[shape].Extent, extent, out rotation) ? shape : throw new ArgumentException("No device has this size.", nameof(extent));
    }

    /// <summary>The turn in the grid that gives a box another extent. One that keeps its top up comes first.</summary>
    internal static bool TryTurn(Vector3 from, Vector3 to, out Quaternion rotation)
    {
        rotation = Quaternion.Identity;
        foreach (var orientation in Orientations)
        {
            if (Vector3.Abs(Turn(orientation, from)) != to)
                continue;
            rotation = Rotation(orientation);
            return true;
        }
        return false;
    }

    /// <summary>The shape of a placed block. Only what hangs shows its front where it was turned to.</summary>
    internal static int Find(ConstructionBlock block, Vector3 extent, out Quaternion rotation)
    {
        var shape = Find(block.Type, extent, out rotation);
        if (ConstructionBlocks.TryGet(block.Type, out var definition) && definition.Hangs)
            rotation = Rotation(block.Orientation);
        return shape;
    }

    private static Quaternion Rotation(byte orientation)
    {
        var (x, y, z) = (Turn(orientation, Vector3.UnitX), Turn(orientation, Vector3.UnitY), Turn(orientation, Vector3.UnitZ));
        return Quaternion.CreateFromRotationMatrix(new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
    }

    /// <summary>The shape of a device or a bed that stands as it was made.</summary>
    internal static int FindUpright(ConstructionBlockType type) => Array.IndexOf(Types, type);

    internal static D3D12PropAsset Asset(uint model, in Shape shape, Vector3 gain) =>
        new(new(model, 5, shape.Extent.Length() * 1.00001f, 1000, DeviceNear, DeviceFar), Scale(shape.Near, gain), Scale(shape.Far, gain));

    internal static D3D12PropAsset BlockAsset(uint model, Vector3 extent, RenderMesh plain) =>
        new(new(model, 5, extent.Length() * 1.00001f, 1000, BlockNear, BlockFar), JointedBlock(extent), plain);

    /// <summary>AABBGGRR. Stone blocks are gray like the rocks around them, and no two neighbors look quite the same.</summary>
    internal static uint BlockTint(ConstructionBlockType type, uint id, Vector3 gain)
    {
        var hash = id * 0x9E3779B1u;
        var light = 0.90f + 0.20f * ((hash >> 24) / 255f);
        var warm = 0.03f * ((hash >> 16 & 255) / 127.5f - 1);
        // Blocks from ore in earlier saves stay apart from stone.
        var color = type is ConstructionBlockType.Cube or ConstructionBlockType.Long ? new Vector3(0.50f, 0.36f, 0.27f) : new(0.43f, 0.43f, 0.43f);
        return Pack(color * light * gain * new Vector3(1 + warm, 1, 1 - warm));
    }

    internal static RenderMesh Scale(RenderMesh mesh, Vector3 gain) => gain == Vector3.One ? mesh :
        RenderMesh.Create(mesh.Positions, mesh.Indices, [.. mesh.Colors.ToArray().Select(color => Pack(Unpack(color) * gain))]);

    private static Shape BuildShape(ConstructionBlockType type)
    {
        if (!ConstructionBlocks.TryGet(type, out var size))
            throw new InvalidOperationException("A device has no size.");
        var half = new Vector3(size.SizeX, size.SizeY, size.SizeZ) * (float)(ConstructionGridBounds.CellMeters / 2);
        var parts = Parts(type, half);
        return new(type, half, Build(parts), Build(parts.Where(static part => !part.Detail)));
    }

    private static Vector3 Turn(byte orientation, Vector3 value)
    {
        var turned = ConstructionOrientation.Transform(orientation, new(value.X, value.Y, value.Z));
        return new((float)turned.X, (float)turned.Y, (float)turned.Z);
    }

    private static List<Part> Parts(ConstructionBlockType type, Vector3 h)
    {
        var parts = new List<Part>();
        switch (type)
        {
            case ConstructionBlockType.FuelGenerator:
                Add(-h.X, -h.Y, -h.Z, h.X, -0.30f, h.Z, Dark);
                Add(-0.46f, -0.30f, -0.33f, 0.10f, 0.19f, 0.33f, Steel);
                Add(0.14f, -0.30f, -0.31f, 0.47f, 0.27f, 0.31f, Amber);
                Add(0.10f, -0.20f, -0.20f, 0.14f, 0.10f, 0.20f, Dark);
                Add(-0.42f, 0.19f, 0.10f, -0.32f, h.Y, 0.20f, Dark);
                Add(0.26f, 0.27f, -0.05f, 0.36f, 0.31f, 0.05f, Bright, detail: true);
                for (var fin = 0; fin < 5; fin++)
                    Add(-0.26f + 0.07f * fin, 0.19f, -0.28f, -0.23f + 0.07f * fin, 0.25f, 0.28f, Bright, detail: true);
                for (var slat = 0; slat < 4; slat++)
                    Mirror(-0.40f, -0.20f + 0.09f * slat, 0.33f, 0.04f, -0.15f + 0.09f * slat, 0.345f, Dark);
                break;
            case ConstructionBlockType.Battery:
                Add(-h.X, -h.Y, -h.Z, h.X, -0.31f, h.Z, Dark);
                Add(-0.22f, -0.31f, -0.22f, 0.22f, 0.27f, 0.22f, Steel);
                Add(-0.24f, 0.27f, -0.24f, 0.24f, 0.32f, 0.24f, Dark);
                Add(-0.15f, 0.32f, -0.05f, -0.05f, h.Y, 0.05f, Bright);
                Add(0.05f, 0.32f, -0.05f, 0.15f, h.Y, 0.05f, Amber);
                Around(0.14f, 0.05f, 0.22f, 0.19f, 0.235f, Green, detail: false);
                for (var rib = 0; rib < 3; rib++)
                    Around(0.14f, -0.24f + 0.08f * rib, 0.22f, -0.20f + 0.08f * rib, 0.235f, Dark);
                break;
            case ConstructionBlockType.Smelter:
                Add(-h.X, -h.Y, -h.Z, h.X, -0.43f, h.Z, Dark);
                Add(-0.34f, -0.43f, -0.34f, 0.34f, 0.20f, 0.34f, Brick);
                Add(-0.36f, 0.20f, -0.36f, 0.36f, 0.25f, 0.36f, Steel);
                Add(-0.24f, 0.25f, -0.24f, 0.24f, 0.36f, 0.24f, Steel);
                Add(-0.13f, 0.36f, -0.13f, 0.13f, h.Y, 0.13f, Dark);
                Mirror(-0.17f, -0.32f, 0.34f, 0.17f, -0.05f, 0.35f, Ember, detail: false);
                Mirror(-0.23f, -0.05f, 0.34f, 0.23f, 0.01f, 0.37f, Dark);
                Mirror(-0.23f, -0.38f, 0.34f, 0.23f, -0.32f, 0.37f, Dark);
                Mirror(-0.23f, -0.32f, 0.34f, -0.17f, -0.05f, 0.37f, Dark);
                Mirror(0.17f, -0.32f, 0.34f, 0.23f, -0.05f, 0.37f, Dark);
                for (var bar = 0; bar < 3; bar++)
                    Mirror(-0.10f + 0.085f * bar, -0.32f, 0.35f, -0.07f + 0.085f * bar, -0.05f, 0.36f, Dark);
                break;
            case ConstructionBlockType.Junction:
                Add(-0.105f, -0.105f, -0.105f, 0.105f, 0.105f, 0.105f, Dark);
                Add(-0.07f, -h.Y, -0.07f, 0.07f, h.Y, 0.07f, Blue);
                Around(0.07f, -0.07f, 0.105f, 0.07f, h.X, Blue, detail: false);
                break;
            case ConstructionBlockType.Workbench:
                Add(-0.44f, -h.Y, -0.32f, 0.44f, -0.43f, 0.32f, Dark);
                Add(-0.46f, -0.43f, -0.34f, 0.46f, 0.29f, 0.34f, Steel);
                Add(-h.X, 0.29f, -h.Z, h.X, 0.37f, h.Z, Wood);
                Add(-0.42f, 0.37f, -0.10f, -0.24f, 0.46f, 0.10f, Steel);
                Add(-0.35f, 0.46f, -0.10f, -0.31f, h.Y, 0.10f, Bright);
                Add(0.12f, 0.37f, -0.16f, 0.40f, 0.44f, 0.02f, Amber);
                Add(-0.08f, 0.37f, 0.10f, 0.20f, 0.39f, 0.14f, Bright, detail: true);
                for (var drawer = 0; drawer < 3; drawer++)
                {
                    Mirror(-0.42f, -0.38f + 0.22f * drawer, 0.34f, 0.02f, -0.20f + 0.22f * drawer, 0.355f, Bright);
                    Mirror(-0.27f, -0.27f + 0.22f * drawer, 0.355f, -0.13f, -0.245f + 0.22f * drawer, 0.37f, Dark);
                }
                Mirror(0.07f, -0.38f, 0.34f, 0.42f, 0.24f, 0.355f, Wood);
                break;
            case ConstructionBlockType.Heater:
                Add(-h.X, -h.Y, -h.Z, h.X, -0.32f, h.Z, Dark);
                Add(-0.20f, -0.32f, -0.20f, 0.20f, 0.28f, 0.20f, Dark);
                Add(-0.24f, 0.28f, -0.24f, 0.24f, 0.34f, 0.24f, Bright);
                Add(-0.16f, 0.34f, -0.16f, 0.16f, h.Y, 0.16f, Dark);
                foreach (var x in new[] { -1, 1 })
                    foreach (var z in new[] { -1, 1 })
                        Add(x * 0.21f - 0.03f, -0.33f, z * 0.21f - 0.03f, x * 0.21f + 0.03f, 0.29f, z * 0.21f + 0.03f, Bright);
                for (var coil = 0; coil < 4; coil++)
                    Around(0.18f, -0.24f + 0.125f * coil, 0.20f, -0.18f + 0.125f * coil, 0.215f, Coil, detail: coil % 3 != 0);
                break;
            case ConstructionBlockType.Bed:
                Add(-h.X, -h.Y, -h.Z, h.X, -0.04f, h.Z, Stone);
                Add(-h.X, -0.04f, -h.Z, -0.93f, h.Y, h.Z, Wood);
                Add(0.95f, -0.04f, -h.Z, h.X, 0.20f, h.Z, Wood);
                Add(-0.93f, -0.04f, -0.46f, 0.95f, 0.15f, 0.46f, Linen);
                Add(-0.40f, -0.02f, -0.48f, 0.94f, 0.19f, 0.48f, Blanket);
                Add(-0.50f, 0.00f, -0.475f, -0.40f, 0.195f, 0.475f, Linen, detail: true);
                Add(-0.88f, 0.15f, -0.32f, -0.56f, 0.235f, 0.32f, new(0.72f, 0.70f, 0.64f));
                break;
            case ConstructionBlockType.WallLamp:
                // The plate hangs on the wall and the glass looks along Z.
                Add(-h.X, -h.Y, -h.Z, h.X, h.Y, -0.085f, Steel);
                Add(-0.09f, -0.09f, -0.085f, 0.09f, 0.09f, 0.06f, Glass);
                Add(-0.11f, 0.09f, -0.085f, 0.11f, 0.11f, h.Z, Dark);
                Add(-0.11f, -0.11f, -0.085f, 0.11f, -0.09f, h.Z, Dark);
                Add(-0.11f, -0.09f, -0.085f, -0.09f, 0.09f, 0.085f, Dark);
                Add(0.09f, -0.09f, -0.085f, 0.11f, 0.09f, 0.085f, Dark);
                Add(-0.09f, -0.01f, 0.06f, 0.09f, 0.01f, 0.085f, Dark, detail: true);
                break;
            case ConstructionBlockType.FloorLamp:
                Add(-h.X, -h.Y, -h.Z, h.X, -0.82f, h.Z, Dark);
                Add(-0.02f, -0.85f, -0.02f, 0.02f, 0.62f, 0.02f, Steel);
                Add(-0.06f, -0.82f, -0.06f, 0.06f, -0.76f, 0.06f, Bright, detail: true);
                Add(-h.X, 0.62f, -h.Z, h.X, 0.65f, h.Z, Dark);
                Add(-0.10f, 0.65f, -0.10f, 0.10f, 0.84f, 0.10f, Glass);
                Add(-h.X, 0.84f, -h.Z, h.X, h.Y, h.Z, Dark);
                foreach (var x in new[] { -1, 1 })
                    foreach (var z in new[] { -1, 1 })
                        Add(x * 0.11f - 0.01f, 0.65f, z * 0.11f - 0.01f, x * 0.11f + 0.01f, 0.84f, z * 0.11f + 0.01f, Steel);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type));
        }
        return parts;

        void Add(float x0, float y0, float z0, float x1, float y1, float z1, Vector3 color, bool detail = false) =>
            parts.Add(new(new(x0, y0, z0), new(x1, y1, z1), color, detail));

        // The same part in front and at the back.
        void Mirror(float x0, float y0, float z0, float x1, float y1, float z1, Vector3 color, bool detail = true)
        {
            Add(x0, y0, z0, x1, y1, z1, color, detail);
            Add(-x1, y0, -z1, -x0, y1, -z0, color, detail);
        }

        // The same part on all four sides.
        void Around(float side, float y0, float inner, float y1, float outer, Vector3 color, bool detail = true)
        {
            Mirror(-side, y0, inner, side, y1, outer, color, detail);
            Add(inner, y0, -side, outer, y1, side, color, detail);
            Add(-outer, y0, -side, -inner, y1, side, color, detail);
        }
    }

    internal static RenderMesh Build(IEnumerable<Part> parts)
    {
        var template = ConstructionVisuals.BuildMesh(new(0.125f));
        var positions = new List<Vector3>();
        var colors = new List<uint>();
        var indices = new List<uint>();
        foreach (var part in parts)
        {
            var (center, scale) = ((part.Low + part.High) / 2, (part.High - part.Low) * 4);
            var first = (uint)positions.Count;
            for (var vertex = 0; vertex < template.Positions.Length; vertex++)
            {
                positions.Add(center + template.Positions[vertex] * scale);
                colors.Add(Pack(part.Color * SideLight(vertex / 4)));
            }
            foreach (var index in template.Indices)
                indices.Add(first + index);
        }
        return RenderMesh.Create([.. positions], [.. indices], [.. colors]);
    }

    // The sides of the block template: back, front, left, right, bottom and top.
    private static float SideLight(int side) => side switch { 0 => 0.78f, 1 => 0.90f, 2 => 0.82f, 3 => 0.94f, 4 => 0.60f, _ => 1.06f };

    /// <summary>A block with a dark rim on every side, so that a wall shows its blocks. The rim lies in the side itself:
    /// cut edges would leave a hole through the wall wherever four blocks meet.</summary>
    internal static RenderMesh JointedBlock(Vector3 extent)
    {
        var plain = ConstructionVisuals.BuildMesh(extent);
        var positions = new List<Vector3>();
        var colors = new List<uint>();
        var indices = new List<uint>();
        for (var side = 0; side < 6; side++)
        {
            var outer = plain.Positions.Slice(side * 4, 4);
            var inner = new Vector3[4];
            for (var corner = 0; corner < 4; corner++)
            {
                var inset = outer[corner] - Joint * new Vector3(MathF.Sign(outer[corner].X), MathF.Sign(outer[corner].Y), MathF.Sign(outer[corner].Z));
                inner[corner] = (side / 2) switch { 0 => inset with { Z = outer[corner].Z }, 1 => inset with { X = outer[corner].X }, _ => inset with { Y = outer[corner].Y } };
            }
            var face = (uint)positions.Count;
            Add(inner, plain.Colors[side * 4]);
            // Dirt and shade gather in the joints.
            var rim = Pack(Unpack(plain.Colors[side * 4]) * JointShade);
            Add(inner, rim);
            Add(outer, rim);
            // The template lists the corners of a side in the order of its outline.
            indices.AddRange([face, face + 1, face + 2, face, face + 2, face + 3]);
            for (var corner = 0u; corner < 4; corner++)
            {
                var next = (corner + 1) % 4;
                indices.AddRange([face + 8 + corner, face + 8 + next, face + 4 + next, face + 8 + corner, face + 4 + next, face + 4 + corner]);
            }
        }
        return RenderMesh.Create([.. positions], [.. indices], [.. colors]);

        void Add(ReadOnlySpan<Vector3> corners, uint color)
        {
            foreach (var corner in corners)
            {
                positions.Add(corner);
                colors.Add(color);
            }
        }
    }

    internal static Vector3 Unpack(uint color) => new Vector3(color & 255, color >> 8 & 255, color >> 16 & 255) / 255;

    internal static uint Pack(Vector3 color) => 0xff000000u | Channel(color.X) | Channel(color.Y) << 8 | Channel(color.Z) << 16;

    private static uint Channel(float value) => (uint)(Math.Clamp(value, 0, 1) * 255 + 0.5f);
}
