using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>The glow in front of a craft.</summary>
/// <param name="Strength">From 0 to 1.</param>
/// <param name="TemperatureKelvin">Heat of the glowing gas.</param>
public readonly record struct EntryGlow(float Strength, float TemperatureKelvin);

/// <summary>How a craft glows while it loses its orbital speed. Picture only: it reads the flight and changes nothing.</summary>
/// <remarks>The flight loses all its speed above the air and then sinks slowly, so a glow that follows the air would never show. The glow
/// follows the energy that the craft loses instead.</remarks>
public static class CraftEntry
{
    public const string RecipeId = "wyu.craft-entry.v1";
    // The strongest braking of a flight takes the square of its orbital speed in this time. That is the full glow.
    private const double FullBrakingSeconds = 22;
    private const float Coolest = 1000, Hottest = 2100;

    /// <param name="thrust">Acceleration by the engines. Gravity does not heat a craft.</param>
    /// <param name="surfaceGravity">Acceleration at <paramref name="planetRadiusMeters"/>.</param>
    public static EntryGlow Glow(PlanetVector position, PlanetVector velocity, PlanetVector thrust, double planetRadiusMeters, double surfaceGravity)
    {
        if (!(planetRadiusMeters >= 1) || !double.IsFinite(planetRadiusMeters))
            throw new ArgumentOutOfRangeException(nameof(planetRadiusMeters));
        if (!(surfaceGravity > 0) || !double.IsFinite(surfaceGravity))
            throw new ArgumentOutOfRangeException(nameof(surfaceGravity));
        var height = Math.Sqrt(Dot(position, position));
        if (!(height >= 1) || !double.IsFinite(height) || !double.IsFinite(Dot(velocity, velocity)) || !double.IsFinite(Dot(thrust, thrust)))
            throw new ArgumentOutOfRangeException(nameof(position));
        // Only the way around the planet counts. Climbing and landing are slow and straight.
        var climb = Dot(velocity, position) / height;
        var lost = climb * Dot(thrust, position) / height - Dot(velocity, thrust);
        var orbit = surfaceGravity * planetRadiusMeters * (planetRadiusMeters / height);
        var strength = (float)Math.Clamp(lost * FullBrakingSeconds / orbit, 0, 1);
        // The heat that matter radiates grows with the fourth power of its temperature.
        return strength < .002f ? default : new(strength, Coolest + (Hottest - Coolest) * MathF.Sqrt(MathF.Sqrt(strength)));
    }

    private static double Dot(PlanetVector a, PlanetVector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}
