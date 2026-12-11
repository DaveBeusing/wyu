using System.Globalization;
using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Startup-only visual opt-in. It never advances or replaces the saved world clock.</summary>
internal sealed record VolumeAuroraOptions(float? PreviewActivity = null)
{
    internal static VolumeAuroraOptions Parse(string[] args)
    {
        if (args.Length == 0) return new();
        if (args is ["--preview-activity", var value] &&
            float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var activity) &&
            float.IsFinite(activity) && activity is >= 0 and <= 1)
            return new(activity);
        throw new ArgumentException("Usage: WorldsYetUnseen.Client --volume-aurora [--preview-activity 0..1]");
    }
}

internal static class VolumeAuroraProfile
{
    internal const int SelectionWidth = 8;
    internal const long MeshBudgetBytes = 32 * 1024 * 1024;
    internal const float BaseAltitudeMeters = 128;
    internal const float ThicknessMeters = 96;
    // Magnetic north is tilted forty degrees from the reference world's positive-Y spawn pole.
    internal static readonly Quaternion MagneticToPlanet = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 40 / 180);

    internal static VolumeStreamingSelection Select(PlanetDescriptor descriptor, PlanetVector position,
        PlanetVector heading, int supportCells) =>
        VolumeStreamingSelection.Select(descriptor, position, heading,
            width: SelectionWidth, supportCells: supportCells).WithFineMeshes();

    internal static AuroraVisualState Evaluate(ulong seed, ulong tick, double fraction,
        Vector3 eye, VolumeAuroraOptions options)
    {
        var sun = ReferenceWeather.SunDirection(tick, fraction);
        var solarAltitude = Vector3.Dot(Vector3.Normalize(eye), sun);
        var scheduled = AuroraSchedule.Evaluate(seed, tick, fraction, solarAltitude);
        return options.PreviewActivity is { } activity
            ? AuroraSchedule.CreatePreview(seed, scheduled.SimulationTimeSeconds, activity) : scheduled;
    }

    internal static RenderSky Apply(RenderSky sky, ulong seed, ulong tick, double fraction, VolumeAuroraOptions options)
    {
        var visual = Evaluate(seed, tick, fraction, sky.EyeMeters, options);
        return sky with
        {
            Aurora = new(MagneticToPlanet, visual.SimulationTimeSeconds, visual.Seed, visual.Activity,
                BaseAltitudeMeters, ThicknessMeters, 4),
            Optical = new(1, RenderOpticalQuality.FullResolution128) { VolumeSky = true },
        };
    }

    internal static string ReadStatus(D3D12Renderer renderer, VolumeAuroraOptions options) =>
        renderer.TryReadResourceDiagnostics(out var snapshot)
            ? FormatStatus(snapshot.OpticalStatus, snapshot.FrameSequence != 0 && snapshot.DrawFence != 0, options)
            : FormatStatus(null, false, options);

    internal static string FormatStatus(D3D12OpticalStatus? status, bool submitted, VolumeAuroraOptions options)
    {
        var mode = options.PreviewActivity.HasValue ? "Aurora activity preview" : "Aurora world schedule";
        var availability = status switch
        {
            null => "waiting for renderer status",
            D3D12OpticalStatus.Disabled => "inactive / no optical emission",
            D3D12OpticalStatus.ReadyRasterSky when submitted => "certified sky tiles",
            D3D12OpticalStatus.ReadyRasterSky => "waiting for certified submission",
            _ => "legacy sky fallback",
        };
        return $"{mode} | {availability}" + (status.HasValue ? $" | {status}" : "");
    }
}

internal sealed partial class VolumeExploration
{
    private string? AppendAuroraStatus(D3D12Renderer renderer, string? baseText)
    {
        if (volumeAurora is null) return baseText;
        var status = VolumeAuroraProfile.ReadStatus(renderer, volumeAurora);
        return baseText is null ? status : $"{baseText}\n{status}";
    }
}
