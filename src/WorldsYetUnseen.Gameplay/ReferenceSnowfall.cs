using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Where <see cref="ReferenceRain"/> falls as snow and where snow lies on the ground. Both follow from the climate
/// of the place and the sun, so they add no state. A world without a climate has neither.</summary>
public static class ReferenceSnowfall
{
    // From here the snow hides the ground between the blades and stones.
    private const double ClosedCover = .5;
    // Waves keep the beach free, as the ground color shows.
    private const double BeachMeters = 1.6;

    /// <summary>Frozen part of the precipitation: 0 is rain, 1 is snow and values between are sleet.</summary>
    /// <param name="rain">Strength of the precipitation, which cools the air.</param>
    public static double Share(ReferencePlanet planet, PlanetVector position, ulong tick, double rain)
    {
        ArgumentNullException.ThrowIfNull(planet);
        if (planet.Climate is not { } climate)
            return 0;
        var sun = ReferenceWeather.SunDirection(tick);
        var elevation = (position.X * sun.X + position.Y * sun.Y + position.Z * sun.Z) / Radius(position);
        return ReferenceClimate.SnowShare(ReferenceClimate.AirTemperature(climate.Evaluate(position), elevation, rain));
    }

    /// <summary>Whether a step at this place lands on snow.</summary>
    public static bool Covers(ReferencePlanet planet, PlanetVector position)
    {
        ArgumentNullException.ThrowIfNull(planet);
        return planet.Climate is { } climate && Radius(position) - planet.Descriptor.RadiusMeters - climate.WaterLevel(position) > BeachMeters &&
            climate.Evaluate(position).Snow > ClosedCover;
    }

    private static double Radius(PlanetVector position) =>
        Math.Sqrt(position.X * position.X + position.Y * position.Y + position.Z * position.Z);
}
