namespace WorldsYetUnseen.Gameplay;

/// <summary>Loudness of the two engine sounds in the cabin from 0 to 1.</summary>
public readonly record struct EngineMix(float Rumble, float Roar);

/// <summary>What an engine gives off at some thrust and height. Picture and sound read the same values. Flight does not.</summary>
public static class CraftExhaust
{
    public const string RecipeId = "wyu.craft-exhaust.v1";
    private const float ReferenceRadius = 4096, OrbitMeters = 160;

    /// <summary>Pressure of the air from 1 at the sea to 0 in orbit. It follows the same squeezed heights as the clouds: what is
    /// the top of a thundercloud in the sky has the pressure of 11.5 km.</summary>
    /// <param name="altitudeMeters">Height above the reference radius in the game.</param>
    public static float AirPressure(double altitudeMeters, double planetRadiusMeters)
    {
        if (!double.IsFinite(altitudeMeters))
            throw new ArgumentOutOfRangeException(nameof(altitudeMeters));
        if (!(planetRadiusMeters >= 1) || !double.IsFinite(planetRadiusMeters))
            throw new ArgumentOutOfRangeException(nameof(planetRadiusMeters));
        var top = OrbitMeters * (float)(planetRadiusMeters / ReferenceRadius);
        var altitude = (float)Math.Clamp(altitudeMeters, 0, top);
        // The last air leaves over the third of the way below the orbit.
        return MathF.Exp(-ReferenceCloudLayers.RealAltitude(altitude, (float)planetRadiusMeters) / 8_400) * Smooth(3 * (1 - altitude / top));
    }

    /// <summary>A crew hears its engine through the hull at any height. The roar outside needs air.</summary>
    /// <param name="throttle">Share of the full thrust.</param>
    public static EngineMix Sound(float throttle, float airPressure)
    {
        if (throttle is not (>= 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(throttle));
        if (airPressure is not (>= 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(airPressure));
        // Hovering already takes a third of the thrust and must sound like work.
        var power = MathF.Sqrt(throttle);
        return new(.75f * power, power * power * (.35f + .65f * power) * MathF.Sqrt(airPressure));
    }

    private static float Smooth(float value) { float t = Math.Clamp(value, 0, 1); return t * t * (3 - 2 * t); }
}
