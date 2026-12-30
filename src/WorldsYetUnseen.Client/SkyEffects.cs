namespace WorldsYetUnseen.Client;

internal enum NightSkyEffect { Off, Stars, Aurora }
/// <summary>Low uses coarser cloud light than High. Layers replaces the single cloud layer by up to three.</summary>
internal enum CloudEffect { Off, Low, High, Layers }

/// <summary>The sky and terrain effects a player saved. All are off by default. They change the picture only.</summary>
internal readonly record struct SkyEffects(NightSkyEffect NightSky = NightSkyEffect.Off, CloudEffect Clouds = CloudEffect.Off,
    bool GroundFog = false, bool DistantHills = false)
{
    internal bool Any => this != default;
    internal bool IsValid => Enum.IsDefined(NightSky) && Enum.IsDefined(Clouds);

    /// <summary>What a world shows. The other effects are drawn together with the stars.</summary>
    internal SkyEffects Shown => Any && NightSky == NightSkyEffect.Off ? this with { NightSky = NightSkyEffect.Stars } : this;

    internal string Describe()
    {
        var shown = Shown;
        string?[] names =
        [
            shown.NightSky switch { NightSkyEffect.Stars => "stars", NightSkyEffect.Aurora => "stars and aurora", _ => null },
            shown.Clouds switch
            {
                CloudEffect.Low => "clouds (low quality)",
                CloudEffect.High => "clouds (high quality)",
                CloudEffect.Layers => "cloud layers",
                _ => null,
            },
            shown.GroundFog ? "ground fog" : null,
            shown.DistantHills ? "distant hills" : null,
        ];
        return shown.Any ? string.Join(", ", names.Where(static name => name is not null)) : "none";
    }
}
