using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.Optics;

namespace WorldsYetUnseen.Client;

/// <summary>Skylight on the ground below cloud layers. Clouds turn part of the sunlight into soft light from the whole sky:
/// white clouds brighten the shade, and a closed deck makes it gray. The renderer takes the direct sunlight away where a cloud
/// shades the ground, so this never touches it.</summary>
internal static class CloudySkylight
{
    // Light that droplets turn by a small angle still counts as direct, as in the shade that the renderer draws: 1 - 0.85².
    private const float DirectLoss = 0.2775f;
    // Two-stream transmission of a cloud that absorbs nothing: 0.75 * (1 - 0.85).
    private const float DiffuseLoss = 0.1125f;

    /// <param name="sky">With its cloud layers. Without them the light stays as it is.</param>
    internal static RenderSunlight Apply(RenderSunlight light, in RenderSky sky)
    {
        if (sky.CloudLayers is not { } layers)
            return light;
        // Shares of the light that pass all layers straight on, and in any way.
        var (straight, passed) = (1f, 1f);
        for (var index = 0; index < CloudLayers.MaximumLayers; index++)
            if (layers[index] is { IsPresent: true } layer)
            {
                straight *= 1 - layer.Coverage * (1 - MathF.Exp(-DirectLoss * layer.OpticalDepth));
                passed *= 1 - layer.Coverage * (1 - 1 / (1 + DiffuseLoss * layer.OpticalDepth));
            }
        var altitude = sky.EyeMeters.Length() - sky.PlanetRadiusMeters;
        var below = 1 - Smooth(layers.BaseAltitudeMeters, layers.TopAltitudeMeters, altitude);
        var elevation = Math.Max(0, Vector3.Dot(Vector3.Normalize(sky.EyeMeters), light.Direction));
        var cloudy = light.Ambient * passed + light.Direct * (Math.Max(0, passed - straight) * elevation);
        // The picture has no exposure that follows the weather. The ground below a storm therefore keeps the brightness of
        // clear shade, and only its color turns gray.
        var (clear, now) = (SunlightColor.Luminance(light.Ambient), SunlightColor.Luminance(cloudy));
        if (now < clear)
            cloudy *= clear / Math.Max(now, 1e-6f);
        return light with { Ambient = Vector3.Lerp(light.Ambient, cloudy, below) };
    }

    private static float Smooth(float start, float end, float value)
    {
        var t = Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal static void Verify()
    {
        const float radius = 4096;
        var (direct, ambient) = SunlightColor.Evaluate(0.8f);
        var noon = new RenderSunlight(Vector3.Normalize(new(0.6f, 0.8f, 0)), direct, ambient);
        var clear = SunlightColor.Luminance(ambient);
        Require(Apply(noon, Sky(null, 2)) == noon, "A clear sky changed its light.");
        Require(Near(Apply(noon, Sky(Layers(0, 20), 2)), noon), "Layers without clouds changed the light.");
        var fair = Apply(noon, Sky(Layers(0.3f, 15), 2));
        var deck = Apply(noon, Sky(Layers(1, 20), 2));
        var storm = Apply(noon, Sky(Layers(1, 200), 2));
        Require(fair.Direct == direct && deck.Direct == direct && storm.Direct == direct, "Clouds dimmed the sunlight twice.");
        Require(SunlightColor.Luminance(fair.Ambient) is var bright && bright > 1.05f * clear && bright < 2 * clear, "White clouds must brighten the shade a little.");
        Require(Blue(deck.Ambient) < 0.9f * Blue(ambient), "Light below a deck must lose its blue.");
        Require(SunlightColor.Luminance(storm.Ambient) > 0.999f * clear && SunlightColor.Luminance(deck.Ambient) < 0.5f * SunlightColor.Luminance(direct),
            "Light below a deck must be softer than sunlight, but not darker than clear shade.");
        Require(Near(Apply(noon, Sky(Layers(1, 20), 400)), noon), "Clouds below the camera changed the light above them.");
        var (none, dark) = SunlightColor.Evaluate(-1);
        var night = new RenderSunlight(-Vector3.UnitY, none, dark);
        Require(Near(Apply(night, Sky(Layers(1, 20), 2)), night), "Clouds changed the light of the night.");

        // Weather, sun and altitude move slowly. No step of theirs may show.
        for (var step = 0; step < 1000; step++)
        {
            Steady(Sky(Layers(step / 1000f, 20), 2), Sky(Layers((step + 1) / 1000f, 20), 2));
            Steady(Sky(Layers(0.7f, step / 40f), 2), Sky(Layers(0.7f, (step + 1) / 40f), 2));
            Steady(Sky(Layers(0.7f, 20), step / 5f), Sky(Layers(0.7f, 20), (step + 1) / 5f));
        }

        void Steady(RenderSky before, RenderSky after) => Require(
            Vector3.Distance(Apply(noon, before).Ambient, Apply(noon, after).Ambient) < 0.01f, "The light below clouds jumped.");

        static CloudLayers Layers(float coverage, float depth) => new(7, Vector3.UnitX, new(90, 30, coverage, depth, 55, 0.5f, 0, 0), default, default);

        static RenderSky Sky(CloudLayers? layers, float altitude) =>
            new(new(0, radius + altitude, 0), Vector3.UnitX, Vector3.UnitY, 1, radius, radius + 150, 40, 14, new(0.0012f), new(0.002f),
                new(0.0014f), new(0.0024f), Vector3.Normalize(new(0.6f, 0.8f, 0)), 16, 0.009f, 7) { CloudLayers = layers };

        static bool Near(RenderSunlight one, RenderSunlight other) => one.Direct == other.Direct && Vector3.Distance(one.Ambient, other.Ambient) < 1e-5f;
        static float Blue(Vector3 color) => color.Z / color.X;

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
