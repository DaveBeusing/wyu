using System.Numerics;
using Groundwork.Rendering;

namespace WorldsYetUnseen.Client;

internal sealed partial class ReferenceProps
{
    // Visual recipe only. The canonical placement recipe and ordinary untextured tree stay unchanged.
    internal const int TreeCrownLayers = 3;
    internal static int TreeIndexCount(int sides) => sides * 3 * (TreeCrownLayers + 1);
    internal static int TreePositionCount(int sides) => (sides + 1) * (TreeCrownLayers + 1);

    private static RenderMesh LayeredTree(int sides)
    {
        if (sides is not (4 or 7)) throw new ArgumentOutOfRangeException(nameof(sides));
        var trunk = Cone(.2f, 0, 2.25f, sides);
        var positions = new Vector3[TreePositionCount(sides)];
        var indices = new uint[TreeIndexCount(sides)];
        trunk.Positions.CopyTo(positions);
        trunk.Indices.CopyTo(indices);
        AddCrown(0, 1.23f, 1.0f, 2.8f, new(.06f, -.04f), .12f);
        AddCrown(1, .96f, 1.75f, 3.55f, new(-.07f, .06f), -.09f);
        AddCrown(2, .64f, 2.65f, 4.2f, new(.04f, -.03f), .17f);
        var colors = new uint[positions.Length];
        Array.Fill(colors, 0xff48789bu, 0, trunk.Positions.Length);
        Array.Fill(colors, uint.MaxValue, trunk.Positions.Length, positions.Length - trunk.Positions.Length);
        return RenderMesh.Create(positions, indices, colors);

        void AddCrown(int layer, float radius, float bottom, float top, Vector2 center, float rotation)
        {
            int vertex = (layer + 1) * (sides + 1);
            int index = (layer + 1) * sides * 3;
            positions[vertex + sides] = new(center.X + radius * .12f, top, center.Y);
            for (int side = 0; side < sides; side++)
            {
                float angle = side * MathF.Tau / sides + rotation;
                // The same analytic outline is sampled at both LODs; rotation/scale remain instance-owned.
                float lobe = 1 + .085f * MathF.Sin(3 * angle + layer) + .045f * MathF.Cos(5 * angle - layer);
                float sag = .07f * MathF.Sin(2 * angle + layer);
                positions[vertex + side] = new(center.X + MathF.Cos(angle) * radius * lobe,
                    bottom + sag, center.Y + MathF.Sin(angle) * radius * lobe);
                indices[index + side * 3] = (uint)(vertex + side);
                indices[index + side * 3 + 1] = (uint)(vertex + sides);
                indices[index + side * 3 + 2] = (uint)(vertex + (side + 1) % sides);
            }
        }
    }
}
