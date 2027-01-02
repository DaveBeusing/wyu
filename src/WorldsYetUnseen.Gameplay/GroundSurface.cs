using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Exact heights of the generated ground around one place. It remembers the vertices that it asked for, and only one thread
/// may use it.</summary>
internal sealed class GroundSurface(ReferencePlanet planet)
{
    private readonly double _radius = planet.Descriptor.RadiusMeters;
    private readonly Dictionary<LatticeCoordinate, double> _known = new(4096);

    /// <summary>Height above the reference radius in one direction from the planet centre. The mesh crosses the cells between the
    /// heights of their corners, so this follows it closely.</summary>
    internal double Height(PlanetVector direction)
    {
        var height = planet.DistantHeight(ConstructionMath.Scale(direction, _radius));
        for (var pass = 0; pass < 2; pass++)
        {
            var point = ConstructionMath.Scale(direction, _radius + height);
            var (x, y, z) = (Math.Floor(point.X), Math.Floor(point.Y), Math.Floor(point.Z));
            var (u, v, w) = (point.X - x, point.Y - y, point.Z - z);
            height = 0;
            for (var corner = 0; corner < 8; corner++)
            {
                var (i, j, k) = (corner & 1, corner >> 1 & 1, corner >> 2);
                var share = (i == 0 ? 1 - u : u) * (j == 0 ? 1 - v : v) * (k == 0 ? 1 - w : w);
                if (share == 0)
                    continue;
                var vertex = new LatticeCoordinate((long)x + i, (long)y + j, (long)z + k);
                if (!_known.TryGetValue(vertex, out var elevation))
                    _known[vertex] = elevation = planet.Field.SampleLandform(vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;
                height += share * elevation;
            }
        }
        return height;
    }
}
