using System.Globalization;
using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Startup-only Aurora options. They never advance or replace the saved world clock.</summary>
internal sealed record VolumeAuroraOptions(float? PreviewActivity = null, Guid? ContinueSlot = null,
    bool PreviewNight = false, bool SkyView = false, bool FreeTestWorld = false,
    bool PreviewCertifiedWalking = false, bool PreviewClouds = false, bool PreviewCloudShapeOnly = false, bool PreviewTreeCutouts = false,
    bool PreviewPropMips = false, bool PreviewBarkBrown = false, bool PreviewGroundFog = false,
    bool PreviewExactWalking = false, bool PreviewCloudInterior = false,
    bool PreviewCloudLayers = false, bool PreviewDistantTerrain = false, bool PreviewRain = false,
    bool GlobeSky = false, bool PreviewPropShadows = false)
{
    internal static VolumeAuroraOptions Parse(string[] args)
    {
        float? activity = null;
        Guid? slot = null;
        bool night = false, skyView = false, freeTestWorld = false, certifiedWalking = false, clouds = false, shapeOnly = false, treeCutouts = false;
        bool propMips = false, barkBrown = false, groundFog = false, exactWalking = false, cloudInterior = false, cloudLayers = false, distantTerrain = false, rain = false, propShadows = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < args.Length; index++)
        {
            var option = args[index];
            if (!seen.Add(option)) throw Usage();
            switch (option)
            {
                case "--preview-ground-fog": groundFog = true; break;
                case "--preview-bark-brown": barkBrown = true; break;
                case "--preview-prop-mips": propMips = true; break;
                case "--preview-tree-cutouts": treeCutouts = true; break;
                case "--preview-clouds": clouds = true; break;
                case "--preview-cloud-interior": cloudInterior = true; break;
                case "--preview-cloud-layers": cloudLayers = true; break;
                case "--preview-distant-terrain": distantTerrain = true; break;
                case "--preview-rain": rain = true; break;
                case "--preview-prop-shadows": propShadows = true; break;
                case "--preview-cloud-shape-only": shapeOnly = true; break;
                case "--preview-night": night = true; break;
                case "--sky-view": skyView = true; break;
                case "--free-test-world": freeTestWorld = true; break;
                case "--preview-certified-walking": certifiedWalking = true; break;
                case "--preview-exact-walking": exactWalking = true; break;
                case "--preview-activity":
                    if (++index >= args.Length ||
                        !float.TryParse(args[index], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                        !float.IsFinite(value) || value is < 0 or > 1)
                        throw Usage();
                    activity = value;
                    break;
                case "--continue":
                    if (++index >= args.Length || args[index].Length != 32 ||
                        !Guid.TryParseExact(args[index], "N", out var id) || id == Guid.Empty)
                        throw Usage();
                    slot = id;
                    break;
                default: throw Usage();
            }
        }
        if (shapeOnly && !clouds || (propMips || barkBrown) && !treeCutouts ||
            certifiedWalking && exactWalking || (cloudInterior || cloudLayers) && !clouds || rain && !cloudLayers) throw Usage();
        return new(PreviewActivity: activity, ContinueSlot: slot, PreviewNight: night, SkyView: skyView,
            FreeTestWorld: freeTestWorld, PreviewCertifiedWalking: certifiedWalking, PreviewClouds: clouds,
            PreviewCloudShapeOnly: shapeOnly, PreviewTreeCutouts: treeCutouts, PreviewPropMips: propMips, PreviewBarkBrown: barkBrown,
            PreviewGroundFog: groundFog, PreviewExactWalking: exactWalking, PreviewCloudInterior: cloudInterior,
            PreviewCloudLayers: cloudLayers, PreviewDistantTerrain: distantTerrain, PreviewRain: rain, PreviewPropShadows: propShadows);
    }

    internal bool RequiresForegroundOptics => PreviewGroundFog || PreviewCloudInterior || PreviewCloudLayers;

    /// <summary>Whether the renderer must offer the pass that reads the depth of each pixel. With <see cref="GlobeSky"/>, clouds
    /// and aurora need it over the globe in flight. The ground keeps the cheaper pass for sky pixels.</summary>
    internal bool UsesForegroundOptics => RequiresForegroundOptics || GlobeSky && (PreviewClouds || PreviewActivity != 0);

    // Each walking policy is an explicit, unqualified opt-in; the ordinary default stays None.
    internal VolumeWalkingPolicy WalkingPolicy => PreviewCertifiedWalking && PreviewExactWalking
        ? throw new InvalidOperationException("Only one walking preview policy can be selected.")
        : PreviewExactWalking ? VolumeWalkingPolicy.ExactSlide
        : PreviewCertifiedWalking ? VolumeWalkingPolicy.CertifiedHorizontalBlock : VolumeWalkingPolicy.None;

    internal bool PreviewWalkingPolicy => WalkingPolicy != VolumeWalkingPolicy.None;

    internal string SelectSaveRoot(string ordinaryRoot, string freeTestRoot) => FreeTestWorld ? freeTestRoot : ordinaryRoot;

    internal void RequireHostMode(bool freeTestWorld)
    {
        if (PreviewCloudInterior && !PreviewClouds)
            throw new InvalidOperationException("Cloud interior preview requires --preview-clouds.");
        if (PreviewCloudLayers && !PreviewClouds)
            throw new InvalidOperationException("Cloud layers require --preview-clouds.");
        if (PreviewRain && !PreviewCloudLayers)
            throw new InvalidOperationException("Rain requires --preview-cloud-layers.");
        if ((PreviewPropMips || PreviewBarkBrown) && !PreviewTreeCutouts)
            throw new InvalidOperationException("Filtered tree materials require --preview-tree-cutouts.");
        if (freeTestWorld != FreeTestWorld)
            throw new InvalidOperationException("Aurora world mode must match the explicit --free-test-world option.");
    }

    private static ArgumentException Usage() => new(
        "Usage: WorldsYetUnseen.Client --volume-aurora [--free-test-world] [--preview-certified-walking | --preview-exact-walking] [--continue GUID-N] [--preview-night] [--sky-view] [--preview-activity 0..1] [--preview-clouds [--preview-cloud-shape-only] [--preview-cloud-interior] [--preview-cloud-layers [--preview-rain]]] [--preview-tree-cutouts [--preview-prop-mips] [--preview-bark-brown]] [--preview-ground-fog] [--preview-distant-terrain] [--preview-prop-shadows]");
}

internal static partial class VolumeAuroraProfile
{
    internal const int SelectionWidth = 4;
    internal const long MeshBudgetBytes = 32 * 1024 * 1024;
    internal const float BaseAltitudeMeters = 128;
    internal const float ThicknessMeters = 96;
    // Between the clouds above high mountains and the orbit there.
    private const float HighMountainBaseMeters = 1400, HighMountainThicknessMeters = 400;
    // Magnetic north is tilted forty degrees from the reference world's positive-Y spawn pole.
    internal static readonly Quaternion MagneticToPlanet = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 40 / 180);

    internal static VolumeStreamingSelection Select(PlanetDescriptor descriptor, PlanetVector position,
        PlanetVector heading, int supportCells)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        // The even-width planner anchors its centre at the containing brick's
        // lower corner. Round the ordinary walking window to the nearest brick
        // centre instead. This is planning focus only, never the rendered eye.
        // Larger support halos include saved landing/flight interests; retain
        // their existing midpoint selection unchanged.
        var halfBrick = descriptor.CellSizeMeters * (PlanetDescriptor.BrickEdge / 2d);
        var focus = supportCells == 8 ? new PlanetVector(position.X + halfBrick,
            position.Y + halfBrick, position.Z + halfBrick) : position;
        return VolumeStreamingSelection.Select(descriptor, focus, heading,
            width: SelectionWidth, supportCells: supportCells).WithFineMeshes();
    }

    internal static AuroraVisualState Evaluate(ulong seed, ulong tick, double fraction,
        Vector3 eye, VolumeAuroraOptions options)
    {
        var sun = ReferenceWeather.SunDirection(tick, fraction);
        var solarAltitude = Vector3.Dot(Vector3.Normalize(eye), sun);
        var scheduled = AuroraSchedule.Evaluate(seed, tick, fraction, solarAltitude);
        return options.PreviewActivity is { } activity
            ? AuroraSchedule.CreatePreview(seed, scheduled.SimulationTimeSeconds, activity) : scheduled;
    }

    // Select the real existing catalogue/background for this explicit preview only.
    // Presentation orientation remains independent of the saved Aurora simulation clock.
    internal static RenderSky SelectBackground(RenderSky sky, ulong visualTick, double visualFraction, bool orbitDemo = false) =>
        sky.Celestial.HasValue ? sky : sky with { Celestial = ReferenceNightSky.CreateVisible(sky, visualTick, visualFraction, orbitDemo) };

    internal static RenderSky Apply(RenderSky sky, ulong seed, ulong tick, double fraction, VolumeAuroraOptions options)
    {
        var visual = Evaluate(seed, tick, fraction, sky.EyeMeters, options);
        var high = ReferenceSky.HasHighMountains(sky);
        return sky with
        {
            Aurora = new(MagneticToPlanet, visual.SimulationTimeSeconds, visual.Seed, visual.Activity,
                high ? HighMountainBaseMeters : BaseAltitudeMeters, high ? HighMountainThicknessMeters : ThicknessMeters, 4),
            Optical = new(1, Quality(options)) { VolumeSky = true, VolumeForeground = options.RequiresForegroundOptics,
                // A raised eye sees over the installed terrain. Pixels without terrain show the sky there.
                ClearDepthIsSky = options.RequiresForegroundOptics },
        };
    }

    // Cloud layers spread their march over four frames. The single layer has soft shapes, so clouds and air at a quarter of
    // the width and height look the same and take a fraction of the time. Only frames with clouds have these levels.
    private static RenderOpticalQuality Quality(VolumeAuroraOptions options) => !options.PreviewClouds
        ? RenderOpticalQuality.FullResolution128
        : options.PreviewCloudLayers ? RenderOpticalQuality.TemporalCloudLayers : RenderOpticalQuality.ReducedClouds;

    /// <summary>Selects the only pass that draws clouds and aurora over the globe. It costs more than the one for sky pixels, so
    /// a sky without clouds and without active aurora keeps that one. Reduced clouds change to full resolution there: they
    /// miss the image limit at the edge of the globe, and the engine prepares only this pipeline before the flight.</summary>
    internal static RenderSky OverGlobe(RenderSky sky, VolumeAuroraOptions options)
    {
        if (sky.Optical is not { } optical) return sky;
        if (optical.Quality == RenderOpticalQuality.ReducedClouds)
            optical = optical with { Quality = RenderOpticalQuality.FullResolution128 };
        if (options.GlobeSky && (sky.Clouds.HasValue || sky.CloudLayers.HasValue || sky.Aurora is { Activity: > 0 }))
            optical = optical with { VolumeForeground = true, ClearDepthIsSky = true };
        return sky with { Optical = optical };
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

    // A detail refresh follows stable provenance/instance identity, not every moving-camera operand.
    internal static (bool Available, PropInstanceId InstanceId, int ModelIndex, PropPublication Publication, ulong OpticalVersion)
        OverlapIdentity(in PropOpticalOverlapObservation observation) => observation.Available
            ? (true, observation.InstanceId, observation.ModelIndex, observation.Publication, observation.OpticalVersion)
            : default;

    internal static string FormatOverlapObservation(in PropOpticalOverlapObservation observation)
    {
        if (!observation.Available) return "overlapDetails=unavailable";
        var id = observation.InstanceId;
        var model = observation.Model;
        var data = observation.InstanceData;
        var cell = observation.CellOrigin;
        var camera = observation.Camera;
        var publication = observation.Publication;
        var scene = observation.PreciseSceneOrigin is { } origin
            ? FormattableString.Invariant($"sceneOriginAvailable=1 sceneOriginX={origin.X:R} sceneOriginY={origin.Y:R} sceneOriginZ={origin.Z:R}")
            : "sceneOriginAvailable=0";
        // Explicit invariant scalars preserve the observed operands. Generated record formatting loses that contract.
        return FormattableString.Invariant(
            $"overlapDetails=available instanceSeed={id.Seed} instanceRecipe={id.Recipe} instanceCellX={id.Cell.X} instanceCellY={id.Cell.Y} instanceCellZ={id.Cell.Z} instanceOrdinal={id.Ordinal} modelIndex={observation.ModelIndex} modelKey={model.Model} modelMaterial={model.Material} modelRadius={model.Radius:R} modelRange={model.Range:R} modelNearEnter={model.NearEnter:R} modelNearExit={model.NearExit:R} packedTranslationX={data.Translation.X:R} packedTranslationY={data.Translation.Y:R} packedTranslationZ={data.Translation.Z:R} packedRotation={data.Rotation:X16} packedScale={data.Scale:R} packedTint={data.Tint:X8} packedCellSlot={data.CellSlot} cellOriginX={cell.X:R} cellOriginY={cell.Y:R} cellOriginZ={cell.Z:R} cameraX={camera.X:R} cameraY={camera.Y:R} cameraZ={camera.Z:R} {scene} publicationWorld={publication.World:N} publicationRendererEpoch={publication.RendererEpoch} publicationTerrainRevision={publication.TerrainRevision} publicationCoverageGeneration={publication.CoverageGeneration} opticalVersion={observation.OpticalVersion} scaledModelRadius={observation.ScaledModelRadius:R} fourRRadius={observation.FourRRadius:R} geometricRadius={observation.GeometricRadius:R} guard={observation.Guard:R} inflatedRadius={observation.InflatedRadius:R} clearanceRadius={observation.ClearanceRadius:R} distance={observation.Distance:R}");
    }

    internal static string FormatStatus(D3D12OpticalStatus? status, bool submitted, VolumeAuroraOptions options,
        string? reason = null)
    {
        var mode = options.PreviewActivity.HasValue ? "Aurora activity preview" : "Aurora world schedule";
        if (options.PreviewClouds) mode += options.PreviewCloudShapeOnly
            ? " + cloud sky requested (shape-only light)" : " + cloud sky requested (full light)";
        if (options.PreviewCloudLayers) mode += " + cloud layers";
        if (options.PreviewTreeCutouts) mode += " + tree cutouts requested";
        if (options.PreviewGroundFog) mode += " + terrain fog requested";
        if (options.PreviewCloudInterior) mode += " + cloud interior requested";
        var availability = status switch
        {
            null => "waiting for renderer status",
            D3D12OpticalStatus.Disabled => "inactive / no optical emission",
            D3D12OpticalStatus.ReadyRasterForeground when submitted && (options.PreviewCloudInterior || options.PreviewCloudLayers) && !options.PreviewGroundFog => "foreground optics admitted (cloud prefix coverage may be partial)",
            D3D12OpticalStatus.ReadyRasterForeground when submitted && !options.RequiresForegroundOptics => "drawn over the globe",
            D3D12OpticalStatus.ReadyRasterForeground when submitted => "foreground optics admitted (terrain fog coverage may be partial)",
            D3D12OpticalStatus.ReadyRasterForeground => "waiting for foreground submission",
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
    private uint? _auroraLastLoggedOverlapModel;
    private bool? _auroraLastLoggedRasterAvailable;
    private (bool Available, PropInstanceId InstanceId, int ModelIndex, PropPublication Publication, ulong OpticalVersion)
        _auroraLastLoggedOverlapIdentity;

    // Called once by the ordinary host, before terrain/camera startup. F3 time live
    // and ordinary camera controls can replace these presentation choices afterwards.
    internal void ApplyAuroraStartupPresentation()
    {
        if (volumeAurora is null) return;
        if (volumeAurora.PreviewNight) _ = SetTimePreview("night");
        if (volumeAurora.SkyView) _pitch = .8f;
    }

    private string? AppendAuroraStatus(D3D12Renderer renderer, string? baseText)
    {
        if (volumeAurora is null || SkyEffectsFromSettings && baseText is null) return baseText;
        if (!ReferenceEquals(_auroraObservedRenderer, renderer))
        {
            _auroraObservedRenderer = renderer;
            _auroraLastObservedFrame = 0;
            _auroraAdvancingDrawsSinceLog = 0;
            _auroraLastLoggedStatus = null;
            _auroraLastLoggedReason = null;
            _auroraLastLoggedOverlapModel = null;
            _auroraLastLoggedRasterAvailable = null;
            _auroraLastLoggedOverlapIdentity = default;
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
                var overlap = snapshot.VolumeOpticalOverlapObservation;
                var overlapIdentity = VolumeAuroraProfile.OverlapIdentity(overlap);
                var rasterAvailable = snapshot.VolumeOpticalRasterObservation.Available;
                _auroraAdvancingDrawsSinceLog++;
                if (_auroraLastLoggedStatus != snapshot.OpticalStatus ||
                    _auroraLastLoggedReason != snapshot.VolumeOpticalReason ||
                    _auroraLastLoggedOverlapModel != snapshot.VolumeOpticalOverlapModel ||
                    _auroraLastLoggedOverlapIdentity != overlapIdentity ||
                    _auroraLastLoggedRasterAvailable != rasterAvailable || _auroraAdvancingDrawsSinceLog >= 120)
                {
                    Console.Error.WriteLine(FormattableString.Invariant(
                        $"WYU_VOLUME_AURORA_ACTUAL frame={snapshot.FrameSequence} drawFence={snapshot.DrawFence} presentedSequence={snapshot.PresentedSequence} presentFence={snapshot.PresentFence} submittedFence={snapshot.SubmittedFence} completedFence={snapshot.CompletedFence} status={snapshot.OpticalStatus} reason={snapshot.VolumeOpticalReason} overlapModel={snapshot.VolumeOpticalOverlapModel} drawEpoch=UNAVAILABLE_PUBLIC_API hostEpoch={_published.View.RendererEpoch} hostGeneration={_published.Generation} hostTerrainRevision={_published.TerrainRevision}") + " " + VolumeAuroraProfile.FormatOverlapObservation(overlap) + " " +
                        VolumeAuroraProfile.FormatRasterObservation(snapshot.VolumeOpticalRasterObservation));
                    _auroraReasonLogCount++;
                    _auroraAdvancingDrawsSinceLog = 0;
                    _auroraLastLoggedStatus = snapshot.OpticalStatus;
                    _auroraLastLoggedReason = snapshot.VolumeOpticalReason;
                    _auroraLastLoggedOverlapModel = snapshot.VolumeOpticalOverlapModel;
                    _auroraLastLoggedOverlapIdentity = overlapIdentity;
                    _auroraLastLoggedRasterAvailable = rasterAvailable;
                }
            }
        }
        return baseText is null ? status : $"{baseText}\n{status}";
    }
}
