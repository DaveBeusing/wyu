using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Groups of trees with clearings between them, from the seed and the place alone. Groups are denser than the even
/// placement, so their trees stand where older worlds have none. Only new worlds may use this rule. Otherwise a tree could
/// appear inside something that a player has built.</summary>
internal readonly struct ReferenceGroves(ulong seed, double radius)
{
    // Distance between the values of the noise. A group is about as wide.
    private const double Spacing = 40, DetailSpacing = 15;
    private const double Border = 0.4, Core = 0.58;
    // Single trees stand in clearings too.
    private const double ClearingShare = 0.08;
    // Share of the undergrowth places that become trees inside a group.
    private const double FilledShare = 0.5;

    /// <summary>From 0 in a clearing to 1 inside a group, for a unit direction from the planet center.</summary>
    internal double Density(PlanetVector up)
    {
        var value = 0.75 * Noise(up, radius / Spacing, seed) + 0.25 * Noise(up, radius / DetailSpacing, Mix(seed));
        return Smooth(Math.Clamp((value - Border) / (Core - Border), 0, 1));
    }

    /// <summary>The size of a tree at a candidate, where 1 is the smallest grown tree, or 0 if no tree stands there. A tree
    /// place belongs to trees everywhere, any other place only inside a group.</summary>
    internal float TreeSize(PlanetVector up, ulong hash, bool treePlace)
    {
        // The hash of a candidate already decides its place, turn and tint. Mixing it again keeps this independent.
        var own = Mix(hash ^ 0x67726f7665UL);
        var density = Density(up);
        var share = treePlace ? ClearingShare + (1 - ClearingShare) * density : FilledShare * density;
        if ((own & 0xffff) / 65536d >= share)
            return 0;
        // Young trees stand mostly at the edge of a group, the largest ones inside.
        var age = (own >> 16 & 0xffff) / 65536d;
        var young = 0.55 - 0.3 * density;
        return (float)(age < young ? 0.35 + 0.4 * age / young : 1 + 0.5 * density * (age - young) / (1 - young));
    }

    private static double Noise(PlanetVector up, double scale, ulong seed)
    {
        var (x, y, z) = (up.X * scale, up.Y * scale, up.Z * scale);
        var (x0, y0, z0) = ((long)Math.Floor(x), (long)Math.Floor(y), (long)Math.Floor(z));
        var (u, v, w) = (Smooth(x - x0), Smooth(y - y0), Smooth(z - z0));
        double result = 0;
        for (var corner = 0; corner < 8; corner++)
        {
            var (i, j, k) = (corner & 1, corner >> 1 & 1, corner >> 2);
            var weight = (i == 0 ? 1 - u : u) * (j == 0 ? 1 - v : v) * (k == 0 ? 1 - w : w);
            var hash = Mix(Mix(Mix(seed ^ (ulong)(x0 + i)) ^ (ulong)(y0 + j)) ^ (ulong)(z0 + k));
            result += weight * (hash >> 11) / (1UL << 53);
        }
        return result;
    }

    private static double Smooth(double value) => value * value * (3 - 2 * value);

    private static ulong Mix(ulong value)
    {
        value += 0x9e3779b97f4a7c15UL;
        value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
        value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
        return value ^ (value >> 31);
    }
}
