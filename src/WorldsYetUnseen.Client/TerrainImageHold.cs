namespace WorldsYetUnseen.Client;

/// <summary>Decides whether the last terrain image may stay in the window while new terrain loads.</summary>
internal static class TerrainImageHold
{
    /// <summary>A walked origin change, a dug hole or a takeoff shows nearly the same place again. A distant destination, a
    /// landing and every load of an R09 session need the mask.</summary>
    /// <param name="distance">Way from the origin of the last image to the new position in meters.</param>
    /// <param name="rebaseDistance">Way after which walking changes the origin, in meters.</param>
    internal static bool Allows(bool lands, bool measured, bool relocates, double distance, double rebaseDistance) =>
        !lands && !measured && !relocates && distance <= 2 * rebaseDistance;
}
