using System.IO.Compression;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Height maps of real massifs for the mountains of Summit Sea. See Assets/Relief/README.md for their source.</summary>
internal static class ReferenceReliefs
{
    private const int Edge = 448, SpacingCells = 8, UnusedBits = 3;
    // The order is part of the recipe.
    private static readonly string[] Names = ["teton", "shuksan", "yosemite", "whitney", "glacier"];
    private static readonly Lazy<PlanetReliefMap[]> Maps = new(static () => [.. Names.AsParallel().AsOrdered().Select(Read)]);

    /// <summary>The maps, read once when the first world with them opens.</summary>
    internal static IReadOnlyList<PlanetReliefMap> All => Maps.Value;

    private static PlanetReliefMap Read(string name)
    {
        using var file = typeof(ReferenceReliefs).Assembly.GetManifestResourceStream($"WorldsYetUnseen.Gameplay.Assets.Relief.{name}.relief.br")
            ?? throw new InvalidOperationException($"The relief map {name} is missing.");
        using var stream = new BrotliStream(file, CompressionMode.Decompress);
        const int count = Edge * Edge;
        var bytes = new byte[2 * count];
        stream.ReadExactly(bytes);
        var heights = new ushort[count];
        for (var row = 0; row < Edge; row++)
        for (var column = 0; column < Edge; column++)
        {
            var index = row * Edge + column;
            var code = bytes[index] | bytes[count + index] << 8;
            var left = column > 0 ? heights[index - 1] : 0;
            var above = row > 0 ? heights[index - Edge] : 0;
            var diagonal = row > 0 && column > 0 ? heights[index - Edge - 1] : 0;
            heights[index] = (ushort)((code >> 1 ^ -(code & 1)) + left + above - diagonal);
        }
        foreach (ref var height in heights.AsSpan())
            height <<= UnusedBits;
        return new(Edge, SpacingCells, heights);
    }
}
