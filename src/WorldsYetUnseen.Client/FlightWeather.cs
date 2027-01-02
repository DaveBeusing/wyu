using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>The weather a flight shows. One recipe covers every visible cloud, and an orbit crosses a weather region within a
/// few frames. A flight therefore keeps the weather above its pad, and a flight to another place mixes that of both.</summary>
/// <remarks>The weather of the places in between would move the whole cloud field by up to two cells in every frame, because
/// its pattern depends on the share of cirrus. The height of the craft does not count either. A climb would cross a region every 256 m.</remarks>
internal readonly record struct FlightWeather(PlanetVector Pad, PlanetVector Landing, double Part)
{
    /// <summary>The weather at the eye of a walker.</summary>
    internal static FlightWeather At(PlanetVector eye) => new(eye, eye, 0);

    internal float Cloudiness(ReferenceWeather weather, ulong tick, double fraction)
    {
        var pad = Part < 1 ? ReferenceCloudWeather.EvaluateCloudiness(weather, Pad, tick, fraction) : 0;
        var landing = Part > 0 ? ReferenceCloudWeather.EvaluateCloudiness(weather, Landing, tick, fraction) : 0;
        return (float)(pad * (1 - Part) + landing * Part);
    }

    internal ReferenceBiomeBlend Biome(ReferenceWeather weather)
    {
        if (Part <= 0) return weather.EvaluateCloudBiome(Pad);
        var landing = weather.EvaluateCloudBiome(Landing);
        if (Part >= 1) return landing;
        var pad = weather.EvaluateCloudBiome(Pad);
        var meadow = Mix(pad.Meadow, landing.Meadow);
        var steppe = Math.Min(Mix(pad.Steppe, landing.Steppe), 255 - meadow);
        return new(Part < .5 ? pad.Dominant : landing.Dominant, (byte)meadow, (byte)steppe, (byte)(255 - meadow - steppe));
    }

    private int Mix(byte from, byte to) => (int)Math.Round(from + (to - from) * Part);
}
