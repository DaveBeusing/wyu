using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

/// <summary>Connects the saved sky effects to the options of a world session.</summary>
internal static class SkyEffectsMode
{
    internal const string OtherWorld = "This world type has no sky effects. Open a Far Horizon or Summit Sea world";
    internal const string Import = "This world was just imported. Open it again to see them";
    internal const string TestMode = "This test mode uses its own sky";

    /// <summary>Options for the opened world, or null with the reason why the chosen effects stay off.</summary>
    internal static (VolumeAuroraOptions? Options, string? Reason) Select(SkyEffects effects, bool farHorizon, bool needsImport,
        bool testMode, bool freeTestWorld)
    {
        if (!effects.Any) return (null, null);
        if (testMode) return (null, TestMode);
        if (!farHorizon) return (null, OtherWorld);
        return needsImport ? (null, Import) : (ToOptions(effects, freeTestWorld), null);
    }

    internal static VolumeAuroraOptions ToOptions(SkyEffects effects, bool freeTestWorld) => new(
        PreviewActivity: effects.NightSky == NightSkyEffect.Aurora ? null : 0, FreeTestWorld: freeTestWorld,
        PreviewClouds: effects.Clouds != CloudEffect.Off, PreviewCloudShapeOnly: effects.Clouds == CloudEffect.Low,
        PreviewCloudLayers: effects.Clouds == CloudEffect.Layers, PreviewGroundFog: effects.GroundFog,
        PreviewDistantTerrain: effects.DistantHills, PreviewRain: effects.RainFalls, PreviewPropShadows: effects.PropShadows);

    internal static SkyEffects FromOptions(VolumeAuroraOptions options) => new(
        options.PreviewActivity == 0 ? NightSkyEffect.Stars : NightSkyEffect.Aurora,
        !options.PreviewClouds ? CloudEffect.Off : options.PreviewCloudLayers ? CloudEffect.Layers :
            options.PreviewCloudShapeOnly ? CloudEffect.Low : CloudEffect.High,
        options.PreviewGroundFog, options.PreviewDistantTerrain, options.PreviewRain, options.PreviewPropShadows);

    /// <summary>The effects of this session and whether the renderer draws them.</summary>
    /// <param name="status">The last observed optical status, or null before the first one.</param>
    internal static string Describe(VolumeAuroraOptions? options, string? reason, bool skyEnabled, bool sceneColor,
        D3D12OpticalStatus? status, string? statusReason)
    {
        if (options is null)
            return reason is null ? "Active now: none" : $"Not active: {reason}";
        var effects = FromOptions(options);
        if (!skyEnabled)
            return effects.DescribeGround() is { } ground ? $"Active now: {ground}. The sky is switched off in the console"
                : "Not active: The sky is switched off in the console";
        var active = $"Active now: {effects.Describe()}";
        if (effects.Clouds == CloudEffect.Layers && !sceneColor)
            return $"{active}. Cloud layers{(effects.Rain ? " and rain" : "")} are not drawn without scene color output";
        // Stars, hills and shadows do not use the optical pass that this status describes.
        if (effects is { NightSky: not NightSkyEffect.Aurora, Clouds: CloudEffect.Off, GroundFog: false })
            return active;
        return status switch
        {
            null => $"Chosen: {effects.Describe()}. Waiting for the renderer",
            D3D12OpticalStatus.ReadyRasterForeground or D3D12OpticalStatus.ReadyRasterSky => active,
            D3D12OpticalStatus.Disabled => $"{active}. This view has no clouds, aurora or fog to draw",
            _ => $"Chosen: {effects.Describe()}. Clouds, aurora and fog are not drawn: {statusReason ?? status.ToString()}",
        };
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>True when the player's settings chose the effects. Their status then stays out of the ordinary view.</summary>
    internal bool SkyEffectsFromSettings { get; init; }
    /// <summary>Why the chosen effects are off in this world.</summary>
    internal string? SkyEffectsReason { get; init; }
    internal Func<D3D12Renderer?>? CurrentRenderer { get; init; }

    private string ReadSkyEffectsStatus()
    {
        D3D12OpticalStatus? status = null;
        string? reason = null;
        if (volumeAurora is not null && CurrentRenderer?.Invoke() is { } renderer &&
            renderer.TryReadResourceDiagnostics(out var snapshot) && snapshot.FrameSequence != 0 && snapshot.DrawFence != 0)
            (status, reason) = (snapshot.OpticalStatus, snapshot.VolumeOpticalReason.ToString());
        var text = SkyEffectsMode.Describe(volumeAurora, SkyEffectsReason, RenderSkyEnabled,
            SceneColor is not null, status, reason);
        if (RainEnabled && _audio is null)
            text += ". Rain is silent without the audio preview";
        return volumeAurora is null || SkyEffectsFromSettings ? text : $"{text}. Chosen by start options";
    }
}
