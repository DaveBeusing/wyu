namespace WorldsYetUnseen.Gameplay;

/// <summary>Heights of the natural ground around the origin of an outpost, in metres above that origin and one metre apart.</summary>
public sealed class OutpostGround
{
    /// <summary>The ground is known this far from the origin in both directions.</summary>
    public const int Reach = 18;
    private const int Width = 2 * Reach + 1;
    private readonly float[] _heights = new float[Width * Width];

    /// <param name="height">Height at a place in whole metres.</param>
    public OutpostGround(Func<int, int, double> height)
    {
        ArgumentNullException.ThrowIfNull(height);
        for (var z = -Reach; z <= Reach; z++)
            for (var x = -Reach; x <= Reach; x++)
                _heights[Index(x, z)] = (float)height(x, z);
    }

    private static int Index(int x, int z) => (z + Reach) * Width + x + Reach;

    /// <summary>Height at a place in metres, between the four known ones around it.</summary>
    public double At(double x, double z)
    {
        x = Math.Clamp(x, -Reach, Reach);
        z = Math.Clamp(z, -Reach, Reach);
        var (left, back) = (Math.Min((int)Math.Floor(x), Reach - 1), Math.Min((int)Math.Floor(z), Reach - 1));
        var (u, v) = (x - left, z - back);
        return (_heights[Index(left, back)] * (1 - u) + _heights[Index(left + 1, back)] * u) * (1 - v) +
            (_heights[Index(left, back + 1)] * (1 - u) + _heights[Index(left + 1, back + 1)] * u) * v;
    }

    /// <summary>Lowest and highest known ground that touches an area given in cells of 25 cm.</summary>
    internal (double Low, double High) Range(OutpostArea area)
    {
        var (low, high) = (double.MaxValue, double.MinValue);
        for (var z = Floor(area.MinZ); z <= Floor(area.MaxZ + 3); z++)
            for (var x = Floor(area.MinX); x <= Floor(area.MaxX + 3); x++)
            {
                var height = _heights[Index(Math.Clamp(x, -Reach, Reach), Math.Clamp(z, -Reach, Reach))];
                (low, high) = (Math.Min(low, height), Math.Max(high, height));
            }
        return (low, high);

        static int Floor(int cells) => cells >> 2;
    }
}
