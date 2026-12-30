using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Points a walking player back to the place where a new game in this world starts. A new game knows
/// the place. A continued one predicts it from the seed, so older saves have it too and nothing is stored.</summary>
internal static class HomeBeacon
{
    /// <summary>Nearer than this the player is at home and the display stays free.</summary>
    internal const double NearMeters = 64;
    internal const double RangeMeters = 1000;

    internal static PlanetVector? Find(ReferencePlanet planet) => planet.PredictSpawn();

    /// <summary>A new cave world tries this place first. The others lie at most 6 m beside it.</summary>
    internal static PlanetVector FindCave() => CavePlanet.SurfaceProbe;

    /// <summary>Text for the display, or null at home.</summary>
    internal static string? Describe(PlanetVector foot, PlanetVector home, Func<PlanetVector> look)
    {
        if (PlanetBearing.Measure(foot, home, look) is not { } bearing || bearing.Distance < NearMeters)
            return null;
        return bearing.Distance > RangeMeters ? "Home beacon out of range"
            : FormattableString.Invariant($"Home beacon {bearing.Distance:0} m\n{bearing.Direction}");
    }
}
