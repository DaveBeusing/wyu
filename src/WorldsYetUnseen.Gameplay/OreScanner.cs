using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <param name="Cells">Ore cells in range.</param>
/// <param name="Nearest">Middle of the nearest ore cell, or null without ore.</param>
public readonly record struct OreScan(int Cells, PlanetVector? Nearest);

/// <summary>The scanner of the starting multitool. It finds shallow ore around the feet; upgrades can extend it later.</summary>
public static class OreScanner
{
    public const double ReachMeters = 5;

    /// <param name="holdsOre">Whether a cell still holds natural ore. Asked only for cells whose middle is in range.</param>
    public static OreScan Scan(PlanetDescriptor planet, PlanetVector foot, Func<LatticeCoordinate, bool> holdsOre)
    {
        ArgumentNullException.ThrowIfNull(planet);
        ArgumentNullException.ThrowIfNull(holdsOre);
        var size = planet.CellSizeMeters;
        var origin = planet.SampleAt(foot).Vertex;
        var reach = (int)Math.Ceiling(ReachMeters / size) + 1;
        var cells = 0;
        var nearest = double.PositiveInfinity;
        PlanetVector? place = null;
        for (var x = -reach; x <= reach; x++)
        for (var y = -reach; y <= reach; y++)
        for (var z = -reach; z <= reach; z++)
        {
            var cell = new LatticeCoordinate(origin.X + x, origin.Y + y, origin.Z + z);
            var middle = new PlanetVector((cell.X + .5) * size, (cell.Y + .5) * size, (cell.Z + .5) * size);
            var (dx, dy, dz) = (middle.X - foot.X, middle.Y - foot.Y, middle.Z - foot.Z);
            var distance = dx * dx + dy * dy + dz * dz;
            if (distance > ReachMeters * ReachMeters || !holdsOre(cell))
                continue;
            cells++;
            if (distance < nearest)
                (nearest, place) = (distance, middle);
        }
        return new(cells, place);
    }
}
