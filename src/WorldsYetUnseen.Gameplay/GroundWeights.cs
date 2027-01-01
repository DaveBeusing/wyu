using System.Runtime.CompilerServices;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Kinds of ground with their own texture, in the order of the texture set.</summary>
public enum GroundKind : byte { Grass, Soil, Rock, Sand, Snow, Gravel }

/// <summary>Parts of the kinds at one place. They sum to one.</summary>
[InlineArray(GroundTextures.Kinds)]
internal struct GroundWeights
{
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

    /// <summary>Row of the two largest parts and of the share of the second one in a table of first, second and steps + 1 shares.</summary>
    internal readonly int Index(int steps)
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
        return (first * GroundTextures.Kinds + second) * (steps + 1) + (int)(share * steps + .5f);
    }
}
