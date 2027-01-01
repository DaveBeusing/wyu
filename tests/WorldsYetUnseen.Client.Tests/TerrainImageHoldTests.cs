using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Client.Tests;

internal static class TerrainImageHoldTests
{
    // PlanetLocalFrame.RebaseDistanceMeters. These tests have no engine package.
    private const double Rebase = 12;

    internal static void WalkingAndDiggingKeepTheImage()
    {
        foreach (var distance in new double[] { 0, Rebase, 12.5, 2 * Rebase })
            Require(TerrainImageHold.Allows(false, false, false, distance, Rebase), $"The image must stay after {distance} m.");
    }

    internal static void OtherPlacesNeedTheMask()
    {
        Require(!TerrainImageHold.Allows(true, false, false, 0, Rebase), "A landing keeps the ground image.");
        Require(!TerrainImageHold.Allows(false, true, false, 0, Rebase), "A measured route keeps the image.");
        Require(!TerrainImageHold.Allows(false, false, true, 0, Rebase), "A relocation keeps the image.");
        foreach (var distance in new[] { 24.1, 4096, double.PositiveInfinity, double.NaN })
            Require(!TerrainImageHold.Allows(false, false, false, distance, Rebase), $"The image must not stay after {distance} m.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
