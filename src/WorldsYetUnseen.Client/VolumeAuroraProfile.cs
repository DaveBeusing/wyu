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
    internal const int SelectionWidth = 4;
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
        ReadStatus(renderer, options, out _);

    internal static string ReadStatus(D3D12Renderer renderer, VolumeAuroraOptions options,
        out D3D12ResourceSnapshot? observed)
    {
        if (renderer.TryReadResourceDiagnostics(out var snapshot) && snapshot.FrameSequence != 0 && snapshot.DrawFence != 0)
        {
            observed = snapshot;
            return FormatStatus(snapshot.OpticalStatus, snapshot.FrameSequence != 0 && snapshot.DrawFence != 0,
                options, snapshot.VolumeOpticalReason.ToString());
        }
        observed = null;
        return FormatStatus(null, false, options);
    }

    internal static string FormatStatus(D3D12OpticalStatus? status, bool submitted, VolumeAuroraOptions options,
        string? reason = null)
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
        return $"{mode} | {availability}" + (status.HasValue ? $" | {status}" : "") +
            (status.HasValue && !string.IsNullOrEmpty(reason) ? $" | reason={reason}" : "");
    }
}

internal sealed partial class VolumeExploration
{
    // Temporary bounded evidence at the game-side HUD, never a renderer-owner callback.
    private int _auroraReasonLogCount;
    private int _auroraAdvancingDrawsSinceLog;
    private ulong _auroraLastObservedFrame;
    private D3D12Renderer? _auroraObservedRenderer;
    private D3D12OpticalStatus? _auroraLastLoggedStatus;
    private D3D12VolumeOpticalAdmissionReason? _auroraLastLoggedReason;

    private string? AppendAuroraStatus(D3D12Renderer renderer, string? baseText)
    {
        if (volumeAurora is null) return baseText;
        if (!ReferenceEquals(_auroraObservedRenderer, renderer))
        {
            _auroraObservedRenderer = renderer;
            _auroraLastObservedFrame = 0;
            _auroraAdvancingDrawsSinceLog = 0;
            _auroraLastLoggedStatus = null;
            _auroraLastLoggedReason = null;
        }
        var status = VolumeAuroraProfile.ReadStatus(renderer, volumeAurora, out var observed);
        if (observed is { } snapshot)
        {
            var advancing = snapshot.FrameSequence > _auroraLastObservedFrame;
            if (advancing) _auroraLastObservedFrame = snapshot.FrameSequence;
            // These are last observed draw fields, not current-world or presentation authority.
            status += FormattableString.Invariant(
                $" | last observed frame={snapshot.FrameSequence} drawFence={snapshot.DrawFence} ({(advancing ? "advancing" : "not advancing")})");
            if (_auroraReasonLogCount < 32 && advancing)
            {
                _auroraAdvancingDrawsSinceLog++;
                if (_auroraLastLoggedStatus != snapshot.OpticalStatus ||
                    _auroraLastLoggedReason != snapshot.VolumeOpticalReason || _auroraAdvancingDrawsSinceLog >= 120)
                {
                    Console.Error.WriteLine(FormattableString.Invariant(
                        $"WYU_VOLUME_AURORA_ACTUAL frame={snapshot.FrameSequence} drawFence={snapshot.DrawFence} presentedSequence={snapshot.PresentedSequence} presentFence={snapshot.PresentFence} submittedFence={snapshot.SubmittedFence} completedFence={snapshot.CompletedFence} status={snapshot.OpticalStatus} reason={snapshot.VolumeOpticalReason} drawEpoch=UNAVAILABLE_PUBLIC_API hostEpoch={_published.View.RendererEpoch} hostGeneration={_published.Generation} hostTerrainRevision={_published.TerrainRevision}"));
                    _auroraReasonLogCount++;
                    _auroraAdvancingDrawsSinceLog = 0;
                    _auroraLastLoggedStatus = snapshot.OpticalStatus;
                    _auroraLastLoggedReason = snapshot.VolumeOpticalReason;
                }
            }
        }
        return baseText is null ? status : $"{baseText}\n{status}";
    }
}
