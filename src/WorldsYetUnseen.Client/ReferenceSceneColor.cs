using System.Globalization;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

// Startup selection of the engine's linear scene color output. On by default; only the brightness comes from the settings.
internal static class ReferenceSceneColor
{
    private const float MaximumExposure = 64;
    // Clouds and fog draw up to this size. Larger windows enlarge the scene, so the sky stays complete and GPU time bounded.
    private const int MaximumScenePixels = 1920 * 1080;
    private static readonly Lazy<D3D12SceneColorOutput?> Selected = new(() => Parse(
        Environment.GetEnvironmentVariable("WYU_SCENE_COLOR"), Environment.GetEnvironmentVariable("WYU_SCENE_EXPOSURE"),
        Environment.GetEnvironmentVariable("WYU_SCENE_SMOOTH_EDGES"),
        Environment.GetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE") == "1" ||
            Environment.GetEnvironmentVariable("GROUNDWORK_SKY_SCATTERING_ATLAS") == "1",
        Environment.GetEnvironmentVariable("WYU_SCENE_TEMPORAL")));

    internal static D3D12SceneColorOutput? Requested => Selected.Value;

    /// <summary>The output for a brightness from the settings, in percent. An exposure from the start options stays in use.</summary>
    internal static D3D12SceneColorOutput? ForBrightness(int brightness) => ForBrightness(Requested, ExplicitExposure, brightness);

    internal static D3D12SceneColorOutput? ForBrightness(D3D12SceneColorOutput? output, bool explicitExposure, int brightness) =>
        output is { } selected && !explicitExposure ? selected with { Exposure = brightness / 100f } : output;

    /// <summary>Why the brightness setting has no effect, or null when it works.</summary>
    internal static string? BrightnessNote => Requested is null ? "needs scene color" : ExplicitExposure ? "set by start option" : null;

    private static bool ExplicitExposure => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WYU_SCENE_EXPOSURE"));

    internal static string Describe(D3D12SceneColorOutput? selected) => selected is { } output
        ? string.Create(CultureInfo.InvariantCulture,
            $"Scene color: on (exposure {output.Exposure:0.###}, edges {(output.SmoothEdges ? "on" : "off")}, steady {(output.TemporalAntialiasing ? "on" : "off")}).")
        : "Scene color: off.";

    // The precomputed sky routes write display values, so asking for one keeps the display route unless scene color is explicit.
    internal static D3D12SceneColorOutput? Parse(string? request, string? exposure, string? smoothEdges = null,
        bool precomputedSky = false, string? temporal = null)
    {
        var enabled = request switch
        {
            null or "" => !precomputedSky,
            "1" => true,
            "0" => false,
            _ => throw new InvalidOperationException("WYU_SCENE_COLOR must be 0 or 1."),
        };
        if (!enabled)
            return null;
        var filter = smoothEdges switch
        {
            null or "" or "1" => true,
            "0" => false,
            _ => throw new InvalidOperationException("WYU_SCENE_SMOOTH_EDGES must be 0 or 1."),
        };
        // Off until the owner has compared the picture in motion.
        var steady = temporal switch
        {
            null or "" or "0" => false,
            "1" => true,
            _ => throw new InvalidOperationException("WYU_SCENE_TEMPORAL must be 0 or 1."),
        };
        var value = 1f;
        if (!string.IsNullOrEmpty(exposure) &&
            (!float.TryParse(exposure, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) ||
                value is not (> 0 and <= MaximumExposure)))
            throw new InvalidOperationException("WYU_SCENE_EXPOSURE must be a number above 0 and at most 64, for example 0.8.");
        return Output(value, filter, steady);
    }

    private static D3D12SceneColorOutput Output(float exposure = 1, bool smoothEdges = true, bool temporal = false) =>
        new(exposure, smoothEdges, MaximumScenePixels) { TemporalAntialiasing = temporal };

    internal static void Verify()
    {
        Require(Parse(null, null) == Output() && Parse("", "2") == Output(2) &&
            Parse(null, null, "0") == Output(1, false),
            "Scene color output must be the default and keep its exposure and edge settings.");
        Require(Parse("0", null) is null && Parse("0", "invalid", "invalid") is null && Parse("0", null, "1") is null,
            "WYU_SCENE_COLOR=0 must select the display route regardless of the other settings.");
        Require(Parse(null, null, null, true) is null && Parse("", null, null, true) is null && Parse("0", null, null, true) is null &&
            Parse("1", null, null, true) == Output(),
            "A precomputed sky must keep the display route unless scene color is explicit.");
        Require(Parse("1", null) == Output() && Parse("1", "0.8") == Output(0.8f) &&
            Parse("1", "64")?.Exposure == MaximumExposure, "Scene color output lost its requested exposure.");
        Require(Parse("1", null, "0") == Output(1, false) &&
            Parse("1", "0.8", "0") == Output(0.8f, false) &&
            Parse("1", "0.8", "1") == Parse("1", "0.8", "") &&
            Parse("1", "0.8", "1") == Parse("1", "0.8"),
            "Edge filtering must be independently selectable without changing exposure or its default.");
        Require(Parse(null, null, temporal: "1") == Output(temporal: true) && Parse(null, null, temporal: "0") == Output() &&
            Parse(null, null, temporal: "") == Output() && Parse("0", null, temporal: "1") is null &&
            Parse("1", "0.8", "0", temporal: "1") == Output(0.8f, false, true),
            "Steady geometry must be off by default and selectable without changing the other settings.");
        Require(ForBrightness(Output(temporal: true), false, 50) == Output(0.5f, temporal: true), "Brightness turned steady geometry off.");
        var standard = Output(1, false);
        Require(ForBrightness(standard, false, 100) == standard && ForBrightness(standard, false, 50) == Output(0.5f, false) &&
            ForBrightness(standard, false, 200) == Output(2, false),
            "Brightness must scale the exposure only and keep the standard picture at 100 percent.");
        Require(ForBrightness(Output(0.8f), true, 200) == Output(0.8f) &&
            ForBrightness(null, false, 200) is null, "Brightness replaced a start option or enabled scene color.");
        foreach (var request in new[] { "on", "off", "2", "true", " 1", "0 " })
        {
            try { _ = Parse(request, null); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException($"Scene color output accepted the invalid request {request}.");
        }
        foreach (var filter in new[] { "on", "off", "2", "-1", "true", " 0", "0 " })
        {
            try { _ = Parse("1", null, filter); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException($"Scene color output accepted the invalid edge setting {filter}.");
        }
        foreach (var temporal in new[] { "on", "off", "2", "-1", "true", " 1", "0 " })
        {
            try { _ = Parse("1", null, temporal: temporal); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException($"Scene color output accepted the invalid steady geometry setting {temporal}.");
        }
        foreach (var exposure in new[] { "0", "-1", "65", "0,8", "NaN", "Infinity", "bright" })
        {
            try { _ = Parse("1", exposure); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException($"Scene color output accepted the invalid exposure {exposure}.");
        }

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
