using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>How wet open ground is after the rain of the last minutes. It follows from the weather, so no save holds it.</summary>
public static class ReferenceWetGround
{
    /// <summary>Full rain soaks dry ground in this time.</summary>
    public const float SoakSeconds = 40;
    /// <summary>Soaked ground is dry this long after the rain.</summary>
    public const float DrySeconds = 240;
    private const int TicksPerSecond = 60;
    private const ulong StepTicks = 10 * TicksPerSecond;
    // Light rain can hold a level for longer than dry weather, so the look back takes twice the time that ground needs to dry.
    private const int Steps = (int)(2 * DrySeconds) / 10;

    /// <summary>Wetness from 0 to 1 after this rain. Drizzle below a sixth of full rain dries as fast as it falls.</summary>
    /// <param name="rain">Strength of the liquid part, from 0 to 1.</param>
    public static float Step(float wet, float rain, ulong ticks) =>
        Math.Clamp(wet + (rain / SoakSeconds - 1 / DrySeconds) * ticks / TicksPerSecond, 0, 1);

    /// <summary>Reads the weather of the last eight minutes. Meant for the first look at a place, such as after a landing.</summary>
    public static float Evaluate(ReferenceWeather weather, ReferencePlanet planet, PlanetVector position, ulong tick)
    {
        ArgumentNullException.ThrowIfNull(weather);
        ArgumentNullException.ThrowIfNull(planet);
        var wet = 0f;
        for (ulong steps = Steps; steps > 0; steps--)
            if (tick >= steps * StepTicks)
                wet = Step(wet, Rain(weather, planet, position, tick - steps * StepTicks), StepTicks);
        return wet;
    }

    /// <summary>Strength of the liquid part of the precipitation.</summary>
    public static float Rain(ReferenceWeather weather, ReferencePlanet planet, PlanetVector position, ulong tick)
    {
        ArgumentNullException.ThrowIfNull(planet);
        var strength = ReferenceRain.Strength(weather, planet.Descriptor, position, tick, 0);
        return strength > 0 ? strength * (1 - (float)ReferenceSnowfall.Share(planet, position, tick, strength)) : 0;
    }
}
