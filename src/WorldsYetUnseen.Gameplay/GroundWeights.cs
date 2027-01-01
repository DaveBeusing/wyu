using System.Runtime.CompilerServices;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Kinds of ground with their own texture, in the order of the texture set.</summary>
public enum GroundKind : byte { Grass, Soil, Rock, Sand, Snow, Gravel }

/// <summary>Parts of the kinds at one place. They sum to one.</summary>
[InlineArray(GroundTextures.Kinds)]
internal struct GroundWeights
{
    private const int Steps = 16;
    private float _first;

    internal GroundWeights(float grass = 0, float soil = 0, float rock = 0, float sand = 0, float snow = 0, float gravel = 0)
    {
        this[(int)GroundKind.Grass] = grass;
        this[(int)GroundKind.Soil] = soil;
        this[(int)GroundKind.Rock] = rock;
        this[(int)GroundKind.Sand] = sand;
        this[(int)GroundKind.Snow] = snow;
        this[(int)GroundKind.Gravel] = gravel;
    }

    internal void Add(in GroundWeights other, float share)
    {
        for (var kind = 0; kind < GroundTextures.Kinds; kind++)
            this[kind] += other[kind] * share;
    }

    /// <summary>Lays one kind over the others.</summary>
    internal void Cover(GroundKind kind, double share)
    {
        for (var index = 0; index < GroundTextures.Kinds; index++)
            this[index] *= (float)(1 - share);
        this[(int)kind] += (float)share;
    }

    /// <summary>Top bytes of a ground color for every pair of kinds and every step of their share. See <see cref="Index"/>.</summary>
    internal static byte[] CreateTable(Func<int, int, float, byte> blend)
    {
        var table = new byte[GroundTextures.Kinds * GroundTextures.Kinds * (Steps + 1)];
        for (var index = 0; index < table.Length; index++)
            table[index] = blend(index / (GroundTextures.Kinds * (Steps + 1)), index / (Steps + 1) % GroundTextures.Kinds,
                index % (Steps + 1) / (float)Steps);
        return table;
    }

    /// <summary>Place of the two largest parts and of the share of the second one in the table.</summary>
    internal readonly int Index()
    {
        int first = 0, second = 1;
        if (this[1] > this[0])
            (first, second) = (1, 0);
        for (var kind = 2; kind < GroundTextures.Kinds; kind++)
            if (this[kind] > this[first])
                (first, second) = (kind, first);
            else if (this[kind] > this[second])
                second = kind;
        var share = this[second] / (this[first] + this[second]);
        return (first * GroundTextures.Kinds + second) * (Steps + 1) + (int)(share * Steps + .5f);
    }
}
