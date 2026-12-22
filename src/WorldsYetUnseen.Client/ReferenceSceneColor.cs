using System.Globalization;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

// Unqualified startup preview of the engine's linear scene color output. Never saved.
internal static class ReferenceSceneColor
{
    private const float MaximumExposure = 64;
    private static readonly Lazy<D3D12SceneColorOutput?> Selected = new(() => Parse(
        Environment.GetEnvironmentVariable("WYU_SCENE_COLOR"), Environment.GetEnvironmentVariable("WYU_SCENE_EXPOSURE")));

    internal static D3D12SceneColorOutput? Requested => Selected.Value;

    internal static string Status => Requested is { } output
        ? string.Create(CultureInfo.InvariantCulture, $"Scene color: on (preview, exposure {output.Exposure:0.###}).")
        : "Scene color: off.";

    internal static D3D12SceneColorOutput? Parse(string? request, string? exposure)
    {
        if (request != "1")
            return null;
        if (string.IsNullOrEmpty(exposure))
            return new();
        if (!float.TryParse(exposure, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ||
            value is not (> 0 and <= MaximumExposure))
            throw new InvalidOperationException("WYU_SCENE_EXPOSURE must be a number above 0 and at most 64, for example 0.8.");
        return new(value);
    }

    internal static void Verify()
    {
        Require(Parse(null, null) is null && Parse("", "2") is null && Parse("on", null) is null && Parse("0", null) is null,
            "Scene color output must stay an explicit startup selection.");
        Require(Parse("1", null) == new D3D12SceneColorOutput() && Parse("1", "0.8") == new D3D12SceneColorOutput(0.8f) &&
            Parse("1", "64")?.Exposure == MaximumExposure, "Scene color output lost its requested exposure.");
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
