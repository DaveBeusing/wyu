namespace WorldsYetUnseen.Gameplay;

/// <summary>The holes of the multitool. A hole is a cube of terrain points around its middle.</summary>
public static class TerrainDigging
{
    /// <summary>Points from the middle of a small hole to its side: 3 x 3 x 3 points.</summary>
    public const int HalfWidth = 1;

    /// <summary>The same for a large hole of the dig module: 5 x 5 x 5 points.</summary>
    public const int ModuleHalfWidth = 2;

    public static int HalfWidthOf(InventoryState inventory, bool preferSmall)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        return inventory.HasDigModule && !preferSmall ? ModuleHalfWidth : HalfWidth;
    }

    /// <summary>Points in a hole, which is also the most stone that it gives.</summary>
    public static int Points(int halfWidth) => Cube(2 * halfWidth + 1);

    /// <summary>The nearest distance to dig at in meters. A larger hole needs more, so that it does not reach the feet.</summary>
    public static double NearestAim(int halfWidth) => 2.5 + halfWidth;

    private static int Cube(int side) => side * side * side;
}
