namespace WorldsYetUnseen.Client;

internal enum NightSkyEffect { Off, Stars, Aurora }
/// <summary>Low uses coarser cloud light than High. Layers replaces the single cloud layer by up to three.</summary>
internal enum CloudEffect { Off, Low, High, Layers }

/// <summary>The sky and terrain effects a player saved. All are off by default. They change the picture and the sound only.</summary>
internal readonly record struct SkyEffects(NightSkyEffect NightSky = NightSkyEffect.Off, CloudEffect Clouds = CloudEffect.Off,
    bool GroundFog = false, bool DistantHills = false, bool Rain = false, bool PropShadows = false)
{
    /// <summary>Rain alone shows nothing, because it falls from the cloud layers.</summary>
    internal bool Any => this with { Rain = false } != default;
    internal bool RainFalls => Rain && Clouds == CloudEffect.Layers;
    internal bool IsValid => Enum.IsDefined(NightSky) && Enum.IsDefined(Clouds);

    /// <summary>What a world shows. The other effects are drawn together with the stars, and rain needs cloud layers.</summary>
    internal SkyEffects Shown => this with
    {
        NightSky = Any && NightSky == NightSkyEffect.Off ? NightSkyEffect.Stars : NightSky,
        Rain = RainFalls,
    };

    /// <summary>The effects that stay without the sky, or null without one.</summary>
    internal string? DescribeGround() => (DistantHills, PropShadows) switch
    {
        (true, true) => "distant hills, tree and rock shadows",
        (true, false) => "distant hills",
        (false, true) => "tree and rock shadows",
        _ => null,
    };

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
            shown.DescribeGround(),
            shown.Rain ? "rain (sound only)" : null,
        ];
        return shown.Any ? string.Join(", ", names.Where(static name => name is not null)) : "none";
    }
}
