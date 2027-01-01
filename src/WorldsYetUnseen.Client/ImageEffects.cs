namespace WorldsYetUnseen.Client;

/// <summary>The picture effects a player saved. All are off at first, because their GPU time and look in the game are not
/// approved. They change the picture only.</summary>
/// <param name="AmbientShade">Darker corners and contact lines.</param>
/// <param name="PlantLight">Light from sky and ground on plants and stones, and sunlight through leaves.</param>
/// <param name="PlantShadows">Plants and stones stand in the shadows of hills and of each other.</param>
/// <param name="CloudShadows">Cloud layers shade the ground. They need <see cref="CloudEffect.Layers"/>.</param>
/// <param name="CaveLight">The head lamp fades with the distance, and cave walls show beds, cracks and veins.</param>
/// <param name="SeaWaves">Waves with height instead of a smooth sea.</param>
/// <param name="Ground">Real ground instead of a plain color. See <see cref="ReferenceGround"/>.</param>
/// <param name="SteadyDetail">Anti-aliasing over several frames against flicker.</param>
/// <param name="SoftDetail">Plants and stones blend from their far to their near model.</param>
/// <param name="Surfaces">Stone and bark on stones, trees and fallen trunks. See <see cref="ReferenceSurfaces"/>.</param>
/// <param name="WetGround">Rain makes the ground dark and shiny, with puddles. It dries after the shower.</param>
/// <param name="SeabedLight">Waves draw lines of sunlight on shallow ground. They need <see cref="SeaWaves"/>.</param>
/// <param name="Exposure">The picture follows the brightness like an eye, with glow and without bands. Start option only.</param>
/// <param name="BouncedLight">Light from the ground around and darker caves. Start option only.</param>
/// <param name="Cliffs">Ribs, ledges and broken faces on distant walls. Start option only.</param>
/// <param name="Leaves">Near trees show single leaves and needles, and crowns get soft light. Needs <see cref="Surfaces"/>.
/// Start option only.</param>
/// <param name="HiddenProps">Does not draw plants and stones behind hills. The picture stays the same. Start option only.</param>
internal readonly partial record struct ImageEffects(bool AmbientShade = false, bool PlantLight = false, bool PlantShadows = false,
    bool CloudShadows = false, bool CaveLight = false, bool SeaWaves = false, bool Ground = false, bool SteadyDetail = false,
    bool SoftDetail = false, bool Surfaces = false, bool WetGround = false,
    bool SeabedLight = false, bool Exposure = false, bool BouncedLight = false, bool Cliffs = false, bool HiddenProps = false,
    bool Leaves = false)
{
    internal const string Option = "WYU_IMAGE_EFFECTS";
    private static readonly ImageEffects? Chosen = Parse(Environment.GetEnvironmentVariable(Option));

    /// <summary>Every effect except shadows on plants, which cost too much in a dense forest, and wet ground and sunlight on the
    /// seabed, whose GPU time is not measured yet.</summary>
    internal static ImageEffects High => new(true, true, false, true, true, true, true, true, true, true);

    /// <summary>The start option replaces the settings.</summary>
    internal static bool SetByOption => Chosen.HasValue;
    /// <summary>What the game draws: the start option, or else these settings.</summary>
    internal ImageEffects Shown => Chosen ?? this;

    /// <summary>The effects that the renderer and the models take once, when a world opens.</summary>
    internal ImageEffects AtOpening => new(Ground: Ground, SteadyDetail: SteadyDetail, SoftDetail: SoftDetail, Surfaces: Surfaces,
        BouncedLight: BouncedLight, HiddenProps: HiddenProps, Leaves: Leaves);

    internal string Quality => this == default ? "Standard" : this == High ? "High" : "Custom";

    /// <summary>"high", "off" or names with commas, such as "ambientShade,seaWaves". Null without the option.</summary>
    internal static ImageEffects? Parse(string? option)
    {
        switch (option)
        {
            case null or "": return null;
            case "high": return High;
            case "off": return default(ImageEffects);
        }
        var effects = default(ImageEffects);
        foreach (var name in option.Split(',', StringSplitOptions.TrimEntries))
            effects = name switch
            {
                "ambientShade" => effects with { AmbientShade = true },
                "plantLight" => effects with { PlantLight = true },
                "plantShadows" => effects with { PlantShadows = true },
                "cloudShadows" => effects with { CloudShadows = true },
                "caveLight" => effects with { CaveLight = true },
                "seaWaves" => effects with { SeaWaves = true },
                "groundTextures" => effects with { Ground = true },
                "steadyDetail" => effects with { SteadyDetail = true },
                "softDetail" => effects with { SoftDetail = true },
                "stoneBark" => effects with { Surfaces = true },
                "wetGround" => effects with { WetGround = true },
                "seabedLight" => effects with { SeabedLight = true },
                "autoExposure" => effects with { Exposure = true },
                "bouncedLight" => effects with { BouncedLight = true },
                "rockWalls" => effects with { Cliffs = true },
                "hiddenProps" => effects with { HiddenProps = true },
                "leafOutlines" => effects with { Leaves = true },
                _ => throw new InvalidOperationException($"{Option} must be high, off or names of effects with commas, but holds \"{name}\"."),
            };
        return effects;
    }
}
