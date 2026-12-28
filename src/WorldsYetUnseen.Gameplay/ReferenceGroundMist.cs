using System.Numerics;

namespace WorldsYetUnseen.Gameplay;

public readonly record struct GroundMistRecipe(float Density, float DawnMist, float MaximumHeightMeters, float MountainHazeBlend);

/// <summary>Game-owned ground fog recipe from regional weather, biome and the local time of day.
/// Moist lowland gathers mist before sunrise and loses it during the morning; dry ground stays clear.</summary>
public static class ReferenceGroundMist
{
    public const string RecipeId = "wyu.ground-mist.v2";
    public const float MaximumDensity = .9f;
    public const ulong QuarterDayTicks = 9_000;
    // Lower values would hide the ordinary daytime haze in a dry region.
    private const float DaytimeShare = .7f;

    /// <param name="elevation">Sine of the solar elevation at the saved clock.</param>
    /// <param name="laterElevation">The same value a quarter day later. It is positive from midnight to noon and
    /// shrinks towards the poles of the solar axis, where morning and evening are the same.</param>
    /// <param name="cloudiness">Regional cloudiness, 0 to 1.</param>
    /// <param name="biome">Regional biome blend.</param>
    /// <param name="recipe">The recipe, or default when an input is invalid.</param>
    public static bool TryEvaluate(float elevation, float laterElevation, float cloudiness,
        ReferenceBiomeBlend biome, out GroundMistRecipe recipe)
    {
        recipe = default;
        if (elevation is not (>= -1.0001f and <= 1.0001f) || laterElevation is not (>= -1.0001f and <= 1.0001f) ||
            cloudiness is not (>= 0 and <= 1) || biome.Meadow + biome.Steppe + biome.Highland != 255) return false;
        float meadow = biome.Meadow / 255f, highland = biome.Highland / 255f;
        float daytime = DaytimeShare * (.35f + .65f * cloudiness) * (.6f + .4f * meadow);
        float moisture = Smooth(.15f, .75f, .5f * (cloudiness + meadow));
        float dawn = DawnShare(elevation, laterElevation) * moisture;
        recipe = new(daytime + (MaximumDensity - daytime) * dawn, dawn, 12 + 20 * highland, highland);
        return true;
    }

    /// <summary>Zero in the evening and at midnight, one just after sunrise, zero again well before noon.</summary>
    public static float DawnShare(float elevation, float laterElevation) =>
        Smooth(-.6f, .05f, elevation) * (1 - Smooth(.05f, .55f, elevation)) * Smooth(0, .5f, laterElevation);

    private static float Smooth(float start, float end, float value)
    {
        float t = Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
