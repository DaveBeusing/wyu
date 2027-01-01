using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <param name="Cells">Ore cells in range.</param>
/// <param name="Nearest">Middle of the nearest ore cell, or null without ore.</param>
public readonly record struct OreScan(int Cells, PlanetVector? Nearest);

/// <summary>The scanner of the starting multitool. It finds shallow deposits around the feet.</summary>
public static class OreScanner
{
    public const double ReachMeters = 5;
    public const double ModuleReachMeters = 10;

    public static double ReachOf(InventoryState inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        return inventory.HasScannerModule ? ModuleReachMeters : ReachMeters;
    }

    /// <summary>Looks for every deposit in one pass.</summary>
    /// <param name="depositOf">Index into <paramref name="scans"/> of the natural deposit that a cell still holds, or -1.
    /// Asked only for cells whose middle is in range.</param>
    public static void Scan(PlanetDescriptor planet, PlanetVector foot, double reachMeters, Func<LatticeCoordinate, int> depositOf,
        Span<OreScan> scans)
    {
        ArgumentNullException.ThrowIfNull(planet);
        ArgumentNullException.ThrowIfNull(depositOf);
        scans.Clear();
        Span<double> nearest = stackalloc double[scans.Length];
        nearest.Fill(double.PositiveInfinity);
        var size = planet.CellSizeMeters;
        var origin = planet.SampleAt(foot).Vertex;
        var reach = (int)Math.Ceiling(reachMeters / size) + 1;
        for (var x = -reach; x <= reach; x++)
        for (var y = -reach; y <= reach; y++)
        for (var z = -reach; z <= reach; z++)
        {
            var cell = new LatticeCoordinate(origin.X + x, origin.Y + y, origin.Z + z);
            var middle = new PlanetVector((cell.X + .5) * size, (cell.Y + .5) * size, (cell.Z + .5) * size);
            var (dx, dy, dz) = (middle.X - foot.X, middle.Y - foot.Y, middle.Z - foot.Z);
            var distance = dx * dx + dy * dy + dz * dz;
            if (distance > reachMeters * reachMeters || depositOf(cell) is var deposit && deposit < 0)
                continue;
            ref var scan = ref scans[deposit];
            var closer = distance < nearest[deposit];
            scan = new(scan.Cells + 1, closer ? middle : scan.Nearest);
            if (closer)
                nearest[deposit] = distance;
        }
    }
}
