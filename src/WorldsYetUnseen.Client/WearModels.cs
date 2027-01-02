using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>What lies on old buildings: a ragged mat for dust, snow, leaves, moss and vines, and a heap that the wind left at a wall.
/// Both are white with shade between their lumps, because every patch has its own color.</summary>
internal static class WearModels
{
    internal const int Count = 2;
    private const int Mat = 0, Heap = 1;
    private const float Near = 16, Far = 22, Range = 300;

    private static readonly Lazy<(RenderMesh Near, RenderMesh Far)[]> Meshes = new(static () => [(BuildMat(9), BuildMat(4)), (BuildHeap(10, 5), BuildHeap(5, 3))]);

    internal static (RenderMesh Near, RenderMesh Far) Get(int shape) => Meshes.Value[shape];

    internal static int Find(WearKind kind) => kind switch
    {
        WearKind.Layer or WearKind.Growth => Mat,
        WearKind.Drift => Heap,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    internal static D3D12PropAsset Asset(uint model, int shape)
    {
        var (near, far) = Get(shape);
        var reach = 0f;
        foreach (var mesh in new[] { near, far })
            foreach (var position in mesh.Positions)
                reach = MathF.Max(reach, position.Length());
        return new(new(model, 5, reach * 1.00001f, Range, Near, Far), near, far);
    }

    // One square metre along X and Z. The rim reaches into the surface, so it never floats, and its outline is torn.
    private static RenderMesh BuildMat(int edge)
    {
        var positions = new Vector3[(edge + 1) * (edge + 1)];
        for (var z = 0; z <= edge; z++)
            for (var x = 0; x <= edge; x++)
            {
                var (u, v) = (2f * x / edge - 1, 2f * z / edge - 1);
                // Round the corners off and tear the rim.
                var rim = MathF.Max(MathF.Abs(u), MathF.Abs(v));
                var corner = MathF.Min(MathF.Abs(u), MathF.Abs(v));
                var pull = rim > .99f ? 1 - .12f * Noise(x, z, 1) : 1;
                var round = 1 - .10f * corner * corner;
                var height = rim > .99f ? -.020f : .016f + .030f * Noise(x, z, 2) * (1 - rim * rim * .6f);
                positions[z * (edge + 1) + x] = new(.56f * u * pull * round, height, .56f * v * pull * round);
            }
        return Grid(positions, edge, edge, static point => point.Y < 0 ? .62f : .80f + 4.2f * (point.Y - .016f));
    }

    // One metre along X with its back at Z = 0. It rises to the wall and ends flat on both sides.
    private static RenderMesh BuildHeap(int length, int depth)
    {
        var positions = new Vector3[(length + 1) * (depth + 1)];
        for (var z = 0; z <= depth; z++)
            for (var x = 0; x <= length; x++)
            {
                var (u, v) = (2f * x / length - 1, (float)z / depth);
                var side = 1 - u * u;
                var height = .36f * side * (1 - v) * (1 - v) * (.86f + .28f * Noise(x, z, 3));
                var reach = .20f + .62f * MathF.Sqrt(side) * (.9f + .2f * Noise(x, 0, 4));
                positions[z * (length + 1) + x] = new(.68f * u, z == depth || x == 0 || x == length ? -.03f : height, reach * v);
            }
        return Grid(positions, length, depth, static point => .74f + .8f * MathF.Max(0, point.Y));
    }

    private static RenderMesh Grid(Vector3[] positions, int width, int depth, Func<Vector3, float> light)
    {
        var indices = new List<uint>(width * depth * 6);
        for (var z = 0; z < depth; z++)
            for (var x = 0; x < width; x++)
            {
                var (a, b) = ((uint)(z * (width + 1) + x), (uint)((z + 1) * (width + 1) + x));
                // The same order as the top of a block.
                if (TopIsSwapped)
                    indices.AddRange([a, a + 1, b, a + 1, b + 1, b]);
                else
                    indices.AddRange([a, b, a + 1, a + 1, b, b + 1]);
            }
        return RenderMesh.Create(positions, [.. indices], [.. positions.Select(point => ConstructionModels.Pack(new Vector3(light(point))))]);
    }

    private static readonly bool TopIsSwapped = IsTopSwapped();

    private static bool IsTopSwapped()
    {
        var template = ConstructionVisuals.BuildMesh(Vector3.One);
        var (a, b, c) = (template.Positions[(int)template.Indices[0]], template.Positions[(int)template.Indices[1]], template.Positions[(int)template.Indices[2]]);
        return Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0;
    }

    private static float Noise(int x, int z, int seed)
    {
        var hash = (uint)(x * 374761393 + z * 668265263 + seed * 1274126177);
        hash = (hash ^ hash >> 13) * 1274126177u;
        return ((hash ^ hash >> 16) & 255) / 255f;
    }
}
