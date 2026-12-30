using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    /// <summary>The player chose the small hole. It is the only one without a dig module.</summary>
    private bool _smallHole;

    private int DigHalfWidth => ReadInventory() is { } inventory
        ? TerrainDigging.HalfWidthOf(inventory.Items, _smallHole) : TerrainDigging.HalfWidth;

    /// <summary>Names the other size and its key, or nothing without a dig module or a key.</summary>
    private string HoleHint => ReadInventory()?.Items.HasDigModule == true && Keys[GameKey.HoleSize] != InputControl.None
        ? $" · {Keys.Name(GameKey.HoleSize)} {(_smallHole ? "large" : "small")} hole" : "";

    private string SwitchHoleSize()
    {
        if (ReadInventory()?.Items.HasDigModule != true)
            return "Large holes need a dig module.\nMake and fit it at a workbench.";
        _smallHole = !_smallHole;
        var side = 2 * DigHalfWidth + 1;
        return $"{(_smallHole ? "Small" : "Large")} hole: {side} × {side} × {side} points\nAim {AimRange(DigHalfWidth)} m away.";
    }

    /// <summary>Added to a refusal that a small hole may avoid.</summary>
    private string SmallHoleAdvice(int halfWidth) => halfWidth > TerrainDigging.HalfWidth
        ? $"\nA small hole may still work{(Keys[GameKey.HoleSize] == InputControl.None ? "" : $". {Keys.Name(GameKey.HoleSize)} switches")}." : "";

    private static string AimRange(int halfWidth) => FormattableString.Invariant($"{TerrainDigging.NearestAim(halfWidth):0.0}–10");

    /// <summary>Cells that touch the points of one edit.</summary>
    private static int EditCells(int halfWidth) => (2 * halfWidth + 2) * (2 * halfWidth + 2) * (2 * halfWidth + 2);

    private static LatticeCoordinate Corner(LatticeCoordinate center, int offset) =>
        new(center.X + offset, center.Y + offset, center.Z + offset);
}
