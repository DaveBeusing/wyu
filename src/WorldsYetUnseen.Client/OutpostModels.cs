using System.Numerics;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.ConstructionModels;

namespace WorldsYetUnseen.Client;

/// <summary>Shapes that only old outposts have: a wall panel, a plate for floors, roofs, low walls and ramps, and a crate.
/// Like blocks they fill their collision box and never leave it.</summary>
internal static class OutpostModels
{
    internal const int Count = 3;
    private const int Wall = 0, Plate = 1, Crate = 2;

    // Linear colors. Paint is pale where it still holds.
    private static readonly Vector3 Paint = new(0.44f, 0.43f, 0.39f);
    private static readonly Vector3 Faded = new(0.42f, 0.17f, 0.06f);
    private static readonly Vector3 Frame = new(0.16f, 0.15f, 0.14f);
    private static readonly Vector3 Rust = new(0.20f, 0.085f, 0.04f);
    private static readonly Vector3 Deck = new(0.24f, 0.235f, 0.225f);
    private static readonly Vector3 Gap = new(0.05f, 0.045f, 0.04f);
    private static readonly Vector3 Box = new(0.17f, 0.20f, 0.13f);

    private static readonly Lazy<Shape[]> Shapes = new(static () => [.. Enumerable.Range(0, Count).Select(static shape =>
    {
        var parts = Parts(shape);
        return new Shape(default, Extent(shape), Build(parts), Build(parts.Where(static part => !part.Detail)));
    })]);

    internal static D3D12PropAsset Asset(uint model, int shape) => ConstructionModels.Asset(model, Shapes.Value[shape], Vector3.One);

    internal static Shape Get(int shape) => Shapes.Value[shape];

    private static Vector3 Extent(int shape) => shape switch
    {
        Wall => new(0.5f, 1.25f, 0.125f),
        Plate => new(0.5f, 0.125f, 0.5f),
        _ => new(0.375f, 0.25f, 0.25f),
    };

    /// <summary>The own shape of a part and how it lies in it, or -1 for a part that looks like a block.</summary>
    internal static int Find(OutpostPartKind kind, out Quaternion turn)
    {
        // A low wall is a plate on its edge.
        turn = kind == OutpostPartKind.HalfWall ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2) : Quaternion.Identity;
        return kind switch
        {
            OutpostPartKind.Wall => Wall,
            OutpostPartKind.Plate or OutpostPartKind.HalfWall or OutpostPartKind.Ramp => Plate,
            OutpostPartKind.Crate => Crate,
            _ => -1,
        };
    }

    /// <summary>Quarter turns of a part in the frame of its outpost.</summary>
    internal static Quaternion Turn(int quarters) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, quarters * MathF.PI / 2);

    /// <summary>AABBGGRR. Sun, rain and rust left every part in another state.</summary>
    internal static uint Tint(OutpostPartKind kind, uint id, bool searched, Vector3 age)
    {
        var hash = id * 0x9E3779B1u;
        var (light, rust) = (0.72f + 0.28f * ((hash >> 24) / 255f), (hash >> 16 & 255) / 255f);
        // Most parts only look worn, some are brown.
        rust = 0.10f + 0.55f * rust * rust * rust;
        var color = Vector3.Lerp(Vector3.One, new(0.72f, 0.44f, 0.30f), rust) * light;
        if (kind == OutpostPartKind.Beam)
            color *= new Vector3(0.34f, 0.31f, 0.28f);
        return Pack((searched ? color * 0.45f : color) * age);
    }

    private static List<Part> Parts(int shape)
    {
        var parts = new List<Part>();
        var h = Extent(shape);
        switch (shape)
        {
            case Wall:
                const float side = 0.497f;
                // Only the core ends at the sides, so no two colors share a face where the next panel is missing.
                Add(-h.X, -1.245f, -0.085f, h.X, 1.245f, 0.085f, Paint);
                Both(-side, -h.Y, side, -1.02f, h.Z, Rust);
                Both(-side, 1.13f, side, h.Y, h.Z, Frame);
                Both(-side, -1.02f, -0.44f, 1.13f, 0.115f, Frame);
                Both(-0.44f, 0.16f, side, 0.30f, 0.092f, Faded);
                Both(-0.44f, -0.30f, side, -0.26f, 0.105f, Frame);
                Both(-0.44f, 0.70f, side, 0.715f, 0.088f, Gap, detail: true);
                Both(-0.30f, -0.90f, -0.27f, -0.38f, 0.098f, Gap, detail: true);
                Both(0.02f, -0.90f, 0.05f, -0.38f, 0.098f, Gap, detail: true);
                Both(0.34f, -0.90f, 0.37f, -0.38f, 0.098f, Gap, detail: true);
                Both(-0.38f, 1.04f, -0.34f, 1.08f, 0.10f, Frame, detail: true);
                Both(0.40f, 1.04f, 0.44f, 1.08f, 0.10f, Frame, detail: true);
                break;
            case Plate:
                Add(-h.X, -0.115f, -h.Z, h.X, 0.105f, h.Z, Gap);
                foreach (var x in new[] { -0.49f, 0.01f })
                    foreach (var z in new[] { -0.49f, 0.01f })
                    {
                        Add(x, 0.105f, z, x + 0.48f, h.Y, z + 0.48f, Deck);
                        Add(x, -h.Y, z, x + 0.48f, -0.115f, z + 0.48f, Deck * 0.9f);
                    }
                break;
            default:
                Add(-h.X, -h.Y, -h.Z, h.X, -0.20f, h.Z, Frame);
                Add(-0.355f, -0.21f, -0.23f, 0.355f, 0.115f, 0.23f, Box);
                Add(-h.X, 0.11f, -0.246f, h.X, 0.14f, 0.246f, Frame);
                Add(-0.365f, 0.135f, -0.24f, 0.365f, h.Y, 0.24f, Box * 1.25f);
                foreach (var x in new[] { -h.X, 0.315f })
                    foreach (var z in new[] { -h.Z, 0.19f })
                        Add(x, -0.205f, z, x + 0.06f, 0.1125f, z + 0.06f, Frame);
                Both(-0.05f, 0.04f, 0.05f, 0.19f, h.Z, Faded, detail: true);
                Both(-0.25f, -0.10f, 0.25f, 0.00f, 0.235f, Paint, detail: true);
                break;
        }
        return parts;

        void Add(float x0, float y0, float z0, float x1, float y1, float z1, Vector3 color, bool detail = false) =>
            parts.Add(new(new(x0, y0, z0), new(x1, y1, z1), color, detail));

        // The same part on the front and the back of a core.
        void Both(float x0, float y0, float x1, float y1, float reach, Vector3 color, bool detail = false) =>
            Add(x0, y0, -reach, x1, y1, reach, color, detail);
    }
}
