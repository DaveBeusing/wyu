using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Client.Tests;

internal static class TerrainImageHoldTests
{
    internal static void WalkingAndDiggingKeepTheImage()
    {
        foreach (var distance in new double[] { 0, 64, 70, 128 })
            Require(TerrainImageHold.Allows(false, false, false, distance, 64), $"The image must stay after {distance} m.");
    }

    internal static void OtherPlacesNeedTheMask()
    {
        Require(!TerrainImageHold.Allows(true, false, false, 0, 64), "A landing keeps the ground image.");
        Require(!TerrainImageHold.Allows(false, true, false, 0, 64), "A measured route keeps the image.");
        Require(!TerrainImageHold.Allows(false, false, true, 0, 64), "A relocation keeps the image.");
        foreach (var distance in new[] { 128.1, 4096, double.PositiveInfinity, double.NaN })
            Require(!TerrainImageHold.Allows(false, false, false, distance, 64), $"The image must not stay after {distance} m.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
