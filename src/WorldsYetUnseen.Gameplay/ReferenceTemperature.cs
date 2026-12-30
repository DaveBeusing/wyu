using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Air temperature in degrees Celsius. It adds no state: the same place, tick and rain always give the same value.</summary>
public static class ReferenceTemperature
{
    public const string RecipeId = "wyu.temperature.v1";
    /// <summary>The surface of the cave worlds, where the clock of the day stands still.</summary>
    public const double CaveWorldSurface = 14;
    public const double Underground = 12;
    /// <summary>Inside the craft during a flight.</summary>
    public const double Craft = 20;
    public const double LossPerMeter = .1;
    public const double RainLoss = 4;
    // The same depths as the cave sound: nothing changes down to half a metre, all of it from two and a half.
    private const double ShallowDepth = .5;
    private const double FullDepth = 2.5;

    /// <summary>Temperature in the open on Far Horizon.</summary>
    /// <param name="rain">Rain that reaches the player, from 0 (dry or under a roof) to 1.</param>
    public static double Surface(ReferencePlanet planet, ReferenceBiomes biomes, PlanetVector position, ulong tick, double rain)
    {
        ArgumentNullException.ThrowIfNull(planet);
        ArgumentNullException.ThrowIfNull(biomes);
        var radius = Math.Sqrt(position.X * position.X + position.Y * position.Y + position.Z * position.Z);
        if (!double.IsFinite(radius) || radius == 0)
            throw new ArgumentOutOfRangeException(nameof(position));
        if (rain is not (>= 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(rain));
        var sun = ReferenceWeather.SunDirection(tick);
        var elevation = (position.X * sun.X + position.Y * sun.Y + position.Z * sun.Z) / radius;
        return Open(biomes.Evaluate(position), elevation, radius - planet.Descriptor.RadiusMeters, rain);
    }

    /// <param name="sunElevation">From -1 at midnight to 1 at noon.</param>
    public static double Open(ReferenceBiomeBlend biome, double sunElevation, double altitude, double rain)
    {
        double meadow = biome.Meadow / 255d, steppe = biome.Steppe / 255d, highland = biome.Highland / 255d;
        var middle = 16 * meadow + 23 * steppe + 5 * highland;
        var swing = 6 * meadow + 12 * steppe + 7 * highland;
        return middle + swing * sunElevation - LossPerMeter * altitude - RainLoss * rain;
    }

    /// <summary>Goes over to the steady temperature of the ground.</summary>
    /// <param name="depth">Metres below the natural ground, negative above it.</param>
    public static double AtDepth(double surface, double depth) =>
        surface + (Underground - surface) * Math.Clamp((depth - ShallowDepth) / (FullDepth - ShallowDepth), 0, 1);

    /// <summary>Metres below the natural ground of Far Horizon. Reads the landform recipe, never published terrain.</summary>
    public static double Depth(ReferencePlanet planet, PlanetVector position)
    {
        ArgumentNullException.ThrowIfNull(planet);
        return planet.Descriptor.RadiusMeters -
            Math.Sqrt(position.X * position.X + position.Y * position.Y + position.Z * position.Z) +
            planet.Field.SampleLandform(planet.Descriptor.SampleAt(position).Vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;
    }
}
