using System.Numerics;
using System.Runtime.CompilerServices;
using Groundwork.Core;
using Groundwork.Platform.Windows;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

// A renderer Stop fences its owning runtime. Each successive graphics owner therefore
// has its own bounded lifetime while the world and the HWND keep their original authority.
internal sealed class ProceduralRenderHost(WindowsHostModule window, bool warp, RuntimeTimingLimits timing,
    ResourceQuota quota, bool measure, bool qualifyR09 = false, bool volumeAurora = false, bool propMipTailPreview = false, bool groundFogPreview = false) : IDisposable
{
    private readonly NativeOrbitCapture? _orbitalCapture = NativeOrbitCapture.CreateIfRequested(qualifyR09);
    internal void SetOrbitalCaptureScripted(bool scripted)
    {
        if (_orbitalCapture is { } capture) capture.ScriptedHost = scripted;
    }

    private readonly ProcessResourceBudget _budget = new(new ProcessResourceLimits(1, quota));
    private RuntimeSafetyAuthority? _runtime;
    private D3D12DeviceSession? _device;
    private readonly D3D12PipelineTrace? _pipelineTrace = BiomeMeasurements.Enabled ? new() : null;
    // Only the teardown times are read here, so one present record is enough.
    private readonly D3D12NativePresentTrace? _teardownTrace = BiomeMeasurements.Enabled ? new(1) : null;
    private D3D12NativePresentTrace? _nativePresentTrace = SkyHandoffDiagnostics.Enabled &&
        Environment.GetEnvironmentVariable("WYU_NATIVE_PRESENT_TRACE") == "1"
        ? new D3D12NativePresentTrace()
        : null;
    // Capture the identity from our actual session before attaching the first
    // renderer. Keep it through session disposal for final settlement correlation.
    internal Guid RetentionIdentity { get; private set; }

    private D3D12DeviceSession Device
    {
        get
        {
            if (_device is not null)
                return _device;
            if (_orbitalCapture is { } capture) _nativePresentTrace = capture.PresentTrace;
            _device = new(new D3D12DiagnosticsOptions(!measure || TexturePressure is not null, true)
            {
                EnableResourceSnapshots = qualifyR09 || SkyMeasurements.Enabled || volumeAurora,
                VolumeAuroraPreview = volumeAurora,
                PropMipTailPreview = propMipTailPreview,
                TerrainMipTailPreview = TerrainFilteringEnabled,
                SceneColorOutput = SceneOutput,
                VolumeForegroundOpticalPreview = groundFogPreview,
                ObservedPropModel = qualifyR09 && R09IndependentTexturePressure.OrbitRequested ? OrbitDemoPreset.BoulderModel : 0,
                ObservedPropMaterial = OrbitDemoPreset.BoulderMaterial,
                TextureCopyQualification = TexturePressure?.Qualification,
                NativePresentTrace = _nativePresentTrace ?? _teardownTrace,
                PipelineTrace = _pipelineTrace,
                OrbitalCapture = _orbitalCapture?.Trace,
                FrameMeasurements = _orbitalCapture?.FullFrameTiming?.Trace,
            }, warp, reuseDirectQueue: true);
            RetentionIdentity = _device.RetentionIdentity;
            return _device;
        }
    }
    internal D3D12Renderer? Current { get; private set; }
    /// <summary>The interface follows from one renderer to the next.</summary>
    internal GameInterface? Interface { private get; set; }

    /// <summary>The device reads this once, when it is created.</summary>
    internal D3D12SceneColorOutput? SceneColor { get; set; } = ReferenceSceneColor.Requested;

    // R09 receipts, native orbit captures and exact pixel readbacks keep the display route they were defined with.
    private D3D12SceneColorOutput? SceneOutput => qualifyR09 || _orbitalCapture is not null || WarpReadback is not null ? null : SceneColor;

    /// <summary>Whether a changed interface appears while the game sends no scene, as in a menu. The engine needs scene color for it.</summary>
    internal bool DrawsInterfaceAlone => SceneOutput is not null;

    /// <summary>Selects the effects of the opened world. The device reads them once, when it is created.</summary>
    internal void EnableSkyEffects(VolumeAuroraOptions options)
    {
        if (_device is not null)
            throw new InvalidOperationException("Sky effects must be selected before the graphics device starts.");
        volumeAurora = true;
        groundFogPreview = options.UsesForegroundOptics;
    }
    internal Wp11WarpReadback? WarpReadback { get; init; }
    internal R09NativeUploadGate? R09UploadGate { get; private set; }
    internal R09IndependentTexturePressure? TexturePressure { get; } = qualifyR09 && R09IndependentTexturePressure.Requested
        ? new() : null;
    private VolumeTerrainSurfaceEvaluator? _colorEvaluator;
    private D3D12TextureHandoff? _materialStream;
    private D3D12TextureView? _materialCut;
    private MaterialPalette? _renderMaterialPalette;
    internal bool TerrainTexturesEnabled { get; private set; } = true;
    // R09 receipts keep the texture path they were defined with.
    internal bool TerrainFilteringEnabled { get; } = OrbitTerrainMaterials.FilteringRequested && !qualifyR09;
    private bool _materialRequestsPending;
    private bool _orbitalMaterialCut;
    internal ReferenceProps? Props { get; set; }
    internal CaveProps? CaveProps { get; set; }
    internal ConstructionVisuals? ConstructionVisuals { get; init; }
    internal ReferenceBiomes? Biomes { get; private set; }
    internal OrbitTerrainMaterials? OrbitMaterials { private get; set; }

    internal bool BuildsOrbitalMaterials => OrbitMaterials is not null;
    internal ProceduralGlobe.Geometry? OrbitalGeometry { get; private set; }
    private PlanetDescriptor? _orbitalDescriptor;
    private Func<VolumePublicationInfo?>? _readOrbitalSource;
    private ulong _orbitalEpoch;
    // Host eligibility before enqueue only. This is not a native recording, rejection-count,
    // GPU or display observation and cannot qualify an installed C capture.
    internal bool LastOrbitalHorizonHostEligible { get; private set; }

    // This profile follows the exact factory branch below. Independent copy-pressure
    // diagnostics and mismatched material hosts are deliberately not admitted.
    internal OrbitalTerrainProfile OrbitalProfile(ProceduralGlobe.Geometry globe) =>
        TexturePressure is not null ? OrbitalTerrainProfile.Unknown :
        globe.Textured ? OrbitMaterials is not null ? OrbitalTerrainProfile.OpaquePbrTerrain : OrbitalTerrainProfile.Unknown :
        OrbitalTerrainProfile.OpaqueVertexTerrain;

    internal RenderFrame GuardOrbitalFrame(D3D12Renderer renderer, RenderFrame frame)
    {
        LastOrbitalHorizonHostEligible = false;
        if (!ReferenceEquals(renderer, Current) || OrbitalGeometry is not { } globe)
            return OrbitalOccluderAdmission.Suppress(frame);
        // A/B and ordinary grouping retain their exact scene and avoid world reads,
        // proof work and changed record/cache keys on the original submission path.
        if (globe.Mode != ProceduralGlobe.MeshMode.Horizon) return frame;
        if (_orbitalDescriptor is not { } descriptor || globe.Grouped is not { UsesOrbitalHorizon: true } ||
            globe.HorizonAdmission != OrbitalOccluderReason.Eligible)
            return OrbitalOccluderAdmission.Suppress(frame);
        frame = globe.Admission.Guard(frame, descriptor, _readOrbitalSource?.Invoke(), _orbitalEpoch, OrbitalProfile(globe));
        var extent = renderer.Read();
        LastOrbitalHorizonHostEligible = frame.Scene is { SuppressOrbitalHorizon: false } scene && extent.AppliedHeight > 0 &&
            OrbitalHorizon.TryCreateForScene(scene, (float)extent.AppliedWidth / extent.AppliedHeight,
                globe.HorizonInnerRadius, globe.HorizonOuterRadius, out _);
        return frame;
    }

    internal RenderSubmissionResult SubmitOrbitalFrame(D3D12Renderer renderer, RenderFrame frame,
        long hostBeginQpc = 0, string? phase = null)
    {
        if (_orbitalCapture?.FullFrameTiming is { } full)
        {
            RenderFrame timedFrame = frame; RenderSubmissionResult? submitted = null; long entered = 0, returned = 0;
            try
            {
                timedFrame = _orbitalCapture.Bind(GuardOrbitalFrame(renderer, frame), _readOrbitalSource?.Invoke());
                entered = System.Diagnostics.Stopwatch.GetTimestamp();
                try { submitted = renderer.TrySubmit(timedFrame); }
                finally { returned = System.Diagnostics.Stopwatch.GetTimestamp(); }
                _orbitalCapture.ObserveSubmission(timedFrame, submitted.Value);
                return submitted.Value;
            }
            finally
            {
                full.Host(frame.Sequence, timedFrame.OrbitalCaptureBinding, hostBeginQpc, entered,
                    returned, submitted, phase);
            }
        }
        var guarded = GuardOrbitalFrame(renderer, frame);
        if (_orbitalCapture is not { } capture) return renderer.TrySubmit(guarded);
        var bound = capture.Bind(guarded, _readOrbitalSource?.Invoke());
        var result = renderer.TrySubmit(bound);
        capture.ObserveSubmission(bound, result);
        return result;
    }

    internal void ClearOrbitalAdmission()
    {
        OrbitalGeometry = null;
        _orbitalDescriptor = null;
        _readOrbitalSource = null;
        _orbitalEpoch = 0;
        LastOrbitalHorizonHostEligible = false;
    }

    internal bool MaterialsResident(D3D12Renderer renderer, VolumeViewIdentity? nearView) =>
        ReferenceEquals(renderer, Current) && OrbitMaterials is { } materials &&
        _materialStream is { } stream && _materialCut is { } cut &&
        (!nearView.HasValue || nearView.Value == cut.View) && materials.IsResident(stream, cut, _orbitalMaterialCut);

    internal void SetBiomes(ReferenceBiomes biomes)
    {
        Biomes = biomes;
        // Only frames with fine structure read its strength from the top byte. All others need opaque colors.
        _colorEvaluator = ReferenceSunlight.Grain
            ? [MethodImpl(MethodImplOptions.AggressiveOptimization)] (position, normal, material) => biomes.Surface(position, normal, material)
            : [MethodImpl(MethodImplOptions.AggressiveOptimization)] (position, normal, material) => biomes.Color(position, normal, material);
        if (WarpReadback is { } readback)
            readback.ColorEvaluator = _colorEvaluator;
        RuntimeHelpers.PrepareDelegate(_colorEvaluator);
        _ = _colorEvaluator(new(0, 1, 0), Vector3.UnitY, (ushort)ReferenceTerrainMaterial.Basalt);
        if (BiomeQueryCounters.Current is { } counters)
            _colorEvaluator = counters.Count(_colorEvaluator);
    }

    internal void SetCaveColors(CavePlanet cave)
    {
        _colorEvaluator = cave.Surface;
        if (WarpReadback is { } readback)
            readback.ColorEvaluator = _colorEvaluator;
    }
    internal D3D12Renderer Active => Current ?? throw new InvalidOperationException("No active planet renderer.");

    internal Task NearAsync(VolumeStreamingCoordinator terrain, CancellationToken token, Action? onStarted = null) =>
        StartAsync(owner =>
        {
            D3D12Renderer renderer;
            if (OrbitMaterials is { } materials)
            {
                renderer = D3D12Renderer.CreateWithTexturedSessionVolumeTerrain(window, owner, terrain,
                    terrain.View.RendererEpoch, Device, _colorEvaluator, timing.Shutdown, timing.Shutdown);
                var stream = materials.CreateStream(TexturePressure is not null);
                renderer.AttachTextureHandoff(stream);
                _materialStream = stream;
                TexturePressure?.AttachOrbit(renderer, stream, materials);
            }
            else
            {
                renderer = D3D12Renderer.CreateWithSessionVolumeTerrain(window, owner, terrain,
                    terrain.View.RendererEpoch, Device, _colorEvaluator, timing.Shutdown, timing.Shutdown);
            }
            if (qualifyR09)
                R09UploadGate = R09NativeUploadGate.Attach(renderer);
            if (TexturePressure is { } pressure)
            {
                if (R09UploadGate?.Twilight is null)
                    throw new InvalidOperationException("Independent R09 texture pressure requires Direct Twilight.");
                if (OrbitMaterials is null)
                    pressure.Attach(renderer);
            }
            if (ConstructionVisuals is { } buildings)
                buildings.Attach(renderer, Props, CaveProps);
            else
                Props?.Attach(renderer);
            return renderer;
        }, token, onStarted);

    internal void PublishSurfaceMaterials(D3D12Renderer renderer, Guid world, in VolumePublicationInfo publication, bool presented)
    {
        if (OrbitMaterials is not { } materials || _materialStream is not { } stream ||
            !ReferenceEquals(renderer, Current) || (!presented && !_materialCut.HasValue))
            return;

        var view = new D3D12TextureView(world, publication.View, publication.TerrainRevision, publication.Generation);
        if (_materialCut == view && !_materialRequestsPending)
            return;
        QueueMaterialCut(materials, stream, view);
    }

    // A superseded copy can temporarily occupy a slot. Retry at a bounded cadence
    // without gating a protected terrain frame on optional upload admission.
    internal void RetryMaterials(D3D12Renderer renderer, ulong sequence)
    {
        if (_materialRequestsPending && sequence % OrbitTerrainMaterials.RetryFrameInterval == 0 && ReferenceEquals(renderer, Current) &&
            OrbitMaterials is { } materials && _materialStream is { } stream && _materialCut is { } cut)
            QueueMaterialCut(materials, stream, cut);
    }

    private void QueueMaterialCut(OrbitTerrainMaterials materials, D3D12TextureHandoff stream, D3D12TextureView cut)
    {
        _materialCut = cut;
        _materialRequestsPending = materials.Publish(stream, cut, _orbitalMaterialCut, _renderMaterialPalette,
            TerrainTexturesEnabled) == OrbitTerrainMaterials.Scheduling.Retry;
    }

    internal bool TrySetTerrainTextures(bool enabled)
    {
        // The diagnostic copy requires the full production palette throughout its measurement.
        if (TexturePressure is not null || OrbitMaterials is not { } materials ||
            _materialStream is not { } stream || _materialCut is not { } cut)
            return false;
        if (TerrainTexturesEnabled == enabled)
            return true;

        var palette = materials.CreatePalette(checked((_renderMaterialPalette?.VisualRevision ?? 1) + 1), enabled);
        if (!materials.PublishPalette(stream, cut, palette, enabled))
            return false;

        _renderMaterialPalette = palette;
        TerrainTexturesEnabled = enabled;
        _materialRequestsPending = enabled;
        return true;
    }

    internal Task FarAsync(ProceduralGlobe.Geometry globe, PlanetDescriptor descriptor, VolumePublicationInfo near,
        OrbitalOccluderAdmission admission, Func<VolumePublicationInfo?> readCurrentSource, CancellationToken token) =>
        StartAsync(owner =>
        {
            var world = descriptor.WorldId;
            _orbitalEpoch = checked(near.View.RendererEpoch + 1);
            _orbitalDescriptor = descriptor;
            _readOrbitalSource = readCurrentSource;
            // Validate again after near Stop, at the exact far factory cut. Reuse tile
            // objects; canonical sampling, texture generation and mesh ordering are unchanged.
            globe = ProceduralGlobe.BindOccluder(globe, admission, descriptor, readCurrentSource(), _orbitalEpoch, OrbitalProfile(globe));
            OrbitalGeometry = globe;
            _orbitalCapture?.BeginGeometry(globe, descriptor, near, _orbitalEpoch, OrbitalProfile(globe));
            if (SkyMeasurements.Enabled)
                SkyMeasurements.Write(new { kind = "orbit-mesh-mode", mode = globe.Mode.ToString(),
                    groups = globe.Grouped?.Instances.Length ?? 2,
                    frustum = globe.Grouped?.UsesFrustumCulling ?? true,
                    // Legacy horizon denotes immutable region capability, not a native per-frame observation.
                    horizon = globe.Grouped?.UsesOrbitalHorizon ?? false, textured = globe.Textured,
                    sourceEpoch = near.View.RendererEpoch, sourceGeneration = near.Generation,
                    horizonAdmission = globe.HorizonAdmission.ToString(),
                    terrainRevision = near.TerrainRevision, rendererEpoch = checked(near.View.RendererEpoch + 1) });

            if (TexturePressure is { } pressure && OrbitMaterials is null)
            {
                if (globe.Textured)
                    throw new InvalidOperationException("R09 Far Horizon copy pressure requires its original untextured geometry.");
                var farView = new VolumeViewIdentity(checked(near.View.RendererEpoch + 1), 1, PlanetLocalFrame.Create(default));
                return pressure.AttachFar(window, owner, globe, Device,
                    new(world, farView, near.TerrainRevision, 1), timing.Shutdown);
            }
            if (!globe.Textured || OrbitMaterials is not { } materials)
            {
                if (TexturePressure is not null)
                    throw new InvalidOperationException("R09 Orbit Combined requires the textured production globe.");
                return globe.Grouped is { } grouped
                    ? D3D12Renderer.CreateWithSessionFixedOrbitalRegion(window, owner, grouped, Device,
                        timing.Shutdown, timing.Shutdown)
                    : D3D12Renderer.CreateWithSessionMeshes(window, owner, globe.Meshes, Device,
                        timing.Shutdown, timing.Shutdown);
            }

            var view = new VolumeViewIdentity(checked(near.View.RendererEpoch + 1), 1, PlanetLocalFrame.Create(default));
            var cut = new D3D12TextureView(world, view, near.TerrainRevision, 1);
            var stream = materials.CreateStream(TexturePressure is not null);
            _materialStream = stream;
            _orbitalMaterialCut = true;
            QueueMaterialCut(materials, stream, cut);
            var region = globe.Grouped ?? new RenderMeshRegion([globe.Meshes.First, globe.Meshes.Second]);
            var renderer = D3D12Renderer.CreateWithSessionTexturedMeshes(window, owner, region, Device, stream, cut,
                timing.Shutdown, timing.Shutdown);
            TexturePressure?.AttachOrbit(renderer, stream, materials, cut);
            return renderer;
        }, token);

    // End shared-session retention before scripted native close, without sealing
    // diagnostic collectors while the final renderer still owns callbacks.
    internal void EndSession() => _device?.Dispose();

    public void Dispose()
    {
        EndSession();
        BiomeMeasurements.WritePipelines(_pipelineTrace);
        BiomeMeasurements.WriteTeardowns(_teardownTrace);
        _orbitalCapture?.Dispose();
        var trace = Interlocked.Exchange(ref _nativePresentTrace, null);
        if (trace is null)
            return;

        var records = trace.Read(out var dropped);
        SkyMeasurements.Write(new { kind = "native-present-inventory",
            frequency = D3D12NativePresentTrace.QpcFrequency, retained = records.Length, dropped });
        foreach (var record in records)
            SkyMeasurements.Write(new { kind = "native-present", present = record });
        DumpNativeTeardowns(trace);
    }

    private static void DumpNativeTeardowns(D3D12NativePresentTrace trace)
    {
        const string schema = "groundwork-native-teardown-v1";
        // Probe overlays can expose this newer diagnostic API while the product
        // package stays pinned. Emit after stop, outside all sampled intervals.
        var read = trace.GetType().GetMethod("ReadTeardowns", [typeof(long).MakeByRefType()]);
        if (read is null)
        {
            SkyMeasurements.Write(new { kind = "native-teardown-inventory", schema, available = false });
            return;
        }
        object?[] arguments = [0L];
        if (read.Invoke(trace, arguments) is not Array records || arguments[0] is not long dropped)
            throw new InvalidOperationException("Unsupported native teardown diagnostic schema.");
        SkyMeasurements.Write(new { kind = "native-teardown-inventory", schema, available = true,
            frequency = D3D12NativePresentTrace.QpcFrequency, retained = records.Length, dropped });
        // Join SwapChainLifetime to native-present. Consecutive QPC boundaries:
        // Started->QueueSettled (retirement), ->WatchdogStopped, ->SwapChainReleased,
        // ->TargetReleased, ->GpuReleased, ->ReadyToSettle (before settlement publication).
        foreach (var record in records)
            SkyMeasurements.Write(new { kind = "native-teardown", schema, teardown = record });
    }

    private async Task StartAsync(Func<IRuntimeOwnership, D3D12Renderer> create, CancellationToken token,
        Action? onStarted = null)
    {
        SkyHandoffDiagnostics.Mark("owner-start-entry");
        if (_runtime is not null || Current is not null)
            throw new InvalidOperationException("The previous graphics owner must settle before handoff.");
        using var reservation = _budget.TryReserveRuntime(quota)
            ?? throw new InvalidOperationException("Graphics runtime admission failed.");
        var clock = TimeProvider.System;
        _runtime = RuntimeSafetyAuthority.Create(clock, timing, reservation);
        SkyHandoffDiagnostics.Mark("owner-create-begin");
        Current = create(_runtime.RuntimeOwnership);
        SkyHandoffDiagnostics.Mark("owner-create-end");
        _orbitalCapture?.FullFrameTiming?.Register(Current);
        SkyMeasurements.Attach(Current);
        NativeSummitPerformance.Current?.Attach(Current);
        SunlightMeasurements.Attach(Current);
        WarpReadback?.Attach(Current);
        Interface?.Attach(Current);
        var context = new EngineModuleContext(clock, timing, _runtime.Reporter, _runtime.StopControl);
        SkyHandoffDiagnostics.Mark("renderer-initialize-begin");
        await Current.InitializeAsync(context, token).ConfigureAwait(false);
        SkyHandoffDiagnostics.Mark("renderer-initialize-end");
        SkyHandoffDiagnostics.Mark("renderer-start-begin");
        await Current.StartAsync(token).ConfigureAwait(false);
        SkyHandoffDiagnostics.Mark("renderer-start-end");
        onStarted?.Invoke();
    }

    internal async Task StopAsync(bool qualifyHandoff = false)
    {
        if (_runtime is not { } runtime)
            return;
        SkyHandoffDiagnostics.Mark("previous-stop-begin");
        var propsStarted = BiomeMeasurements.Start();
        if (Props is { } props)
            await props.StopAsync().ConfigureAwait(false);
        if (CaveProps is { } caveProps)
            await caveProps.StopAsync().ConfigureAwait(false);
        BiomeMeasurements.Write("stop-props", propsStarted);
        SkyHandoffDiagnostics.Mark("previous-props-stopped");
        var renderer = Current;
        Interface?.Detach();
        var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
        SkyHandoffDiagnostics.Mark("previous-renderer-dispose-begin");
        if (renderer is not null)
            await renderer.DisposeAsync().ConfigureAwait(false);
        SkyHandoffDiagnostics.Mark("previous-renderer-disposed");
        var settleStarted = BiomeMeasurements.Start();
        var settlement = runtime.SettleStop();
        while (settlement == ShutdownSettlement.Pending &&
            deadline.GetRemainingForSettlement(TimeProvider.System) > TimeSpan.Zero)
        {
            await Task.Delay(5).ConfigureAwait(false);
            settlement = runtime.SettleStop();
        }
        if (settlement != ShutdownSettlement.Released ||
            renderer is not null && renderer.Read() is not { Lifecycle: RendererLifecycle.Stopped, FirstFault: null,
                FirstCleanupFault: null, IncompleteCleanup: false })
            throw new InvalidOperationException("The planet renderer did not settle for handoff.");
        BiomeMeasurements.Write("stop-settle", settleStarted);
        SkyHandoffDiagnostics.Mark("previous-runtime-settled");
        _orbitalCapture?.Drain();
        if (renderer is not null)
        {
            SkyMeasurements.Flush(renderer);
            SunlightMeasurements.Flush(renderer);
            TexturePressure?.Detach(renderer);
        }
        _runtime = null;
        Current = null;
        R09UploadGate = null;
        _materialStream = null;
        _materialCut = null;
        _materialRequestsPending = false;
        _orbitalMaterialCut = false;
        OrbitalGeometry = null;
        _orbitalDescriptor = null;
        _readOrbitalSource = null;
        _orbitalEpoch = 0;
        LastOrbitalHorizonHostEligible = false;
        if (qualifyHandoff && renderer is not null)
            DesktopSmoke.VerifyAdapterSettlement(renderer, requireDebugLayer: !measure, requireNvidia: !warp,
                useWarp: warp, retentionPhase: D3D12RetentionPhase.ActiveSessionHandoff,
                expectedSessionIdentity: RetentionIdentity);
        SkyHandoffDiagnostics.Mark("previous-stop-end");
    }
}

internal static partial class ProceduralGlobe
{
    private const int Level = 2;
    private const int TilesPerAxis = 1 << Level;
    private static readonly Vector4 Space = new(0.01f, 0.018f, 0.04f, 1);

    private static readonly Lazy<SamplingPlan> Plan = new(CreatePlan);

    // Directions and topology depend only on the fixed globe LOD.
    internal static void Prepare() => _ = Plan.Value;

    internal enum MeshMode { Baseline, Grouped, Horizon, GroupedUnculled }

    internal sealed record Geometry(Lazy<RenderMeshPair> Legacy, bool Textured, RenderMeshRegion? Grouped, MeshMode Mode)
    {
        // Only the legacy path and existing CPU readback oracle need the two-half representation.
        internal RenderMeshPair Meshes => Legacy.Value;
        internal PlanetDescriptor? Descriptor { get; init; }
        internal OrbitalOccluderReason HorizonAdmission { get; init; } = OrbitalOccluderReason.NotRequested;
        internal OrbitalOccluderAdmission Admission { get; init; }
        internal double HorizonInnerRadius { get; init; }
        internal double HorizonOuterRadius { get; init; }
    }

    internal static Geometry BindOccluder(Geometry geometry, OrbitalOccluderAdmission admission, PlanetDescriptor descriptor,
        VolumePublicationInfo? current, ulong destinationEpoch, OrbitalTerrainProfile profile)
    {
        if (geometry.Mode != MeshMode.Horizon) return geometry;
        var reason = geometry.Descriptor == descriptor ? admission.Evaluate(descriptor, current, destinationEpoch, profile) :
            OrbitalOccluderReason.IdentityMismatch;
        var region = geometry.Grouped;
        var inner = 0d;
        var outer = 0d;
        if (region is not { Instances.Length: 97 }) reason = OrbitalOccluderReason.IncompleteGeometry;
        if (reason == OrbitalOccluderReason.Eligible)
        {
            var tiles = region!.Instances[..^1];
            // Sample positions and Frame's camera are planet-centred metres;
            // neither chart coordinates nor lattice-cell units enter this region.
            region = RenderMeshRegion.CreateFixedOrbital(tiles, region.Instances[^1], true, true, admission.RadiusMeters,
                enableNormalConeCulling: NormalConeRequested);
            if (!region.UsesOrbitalHorizon || !OrbitalHorizon.TryGetClosedShellRadiusBounds(tiles, Vector3.Zero, out inner, out outer))
                reason = OrbitalOccluderReason.IncompleteGeometry;
            inner = Math.Min(inner, admission.RadiusMeters);
        }
        return geometry with { Grouped = region, HorizonAdmission = reason, Admission = admission,
            HorizonInnerRadius = inner, HorizonOuterRadius = outer };
    }

    // Opt-in normal-cone rejection on top of the admitted horizon (Groundwork #212); unqualified preview, off by default.
    internal static bool NormalConeRequested => Environment.GetEnvironmentVariable("WYU_ORBIT_NORMAL_CONE") switch
    {
        null or "" or "0" => false,
        "1" => true,
        _ => throw new InvalidOperationException("WYU_ORBIT_NORMAL_CONE must be 0 or 1.")
    };

    internal static MeshMode ReadMode() =>
        Environment.GetEnvironmentVariable("WYU_ORBIT_MESHES") switch
        {
            null or "" or "baseline" => MeshMode.Baseline,
            "grouped" => MeshMode.Grouped,
            "grouped-unculled" => MeshMode.GroupedUnculled,
            "horizon" => MeshMode.Horizon,
            _ => throw new InvalidOperationException("WYU_ORBIT_MESHES must be baseline, grouped, grouped-unculled or horizon.")
        };

    internal static Geometry Build(ReferencePlanet planet, PlanetVector pad, ReferenceBiomes? biomes, CancellationToken token,
        bool textured = false, MeshMode mode = MeshMode.Baseline, PlanetDistantTerrain? hills = null)
    {
        var globe = Build(planet.Descriptor, planet.SampleDistantLandform, planet.Field.SampleMaterial, pad, biomes, token, textured, mode);
        // The textured and the grouped globe have their own bounds and keep the plain surface.
        if (hills is null || textured || mode != MeshMode.Baseline)
            return globe;
        var pair = AddHills(globe.Meshes, hills, planet, biomes, token);
        return globe with { Legacy = new Lazy<RenderMeshPair>(() => pair) };
    }

    internal static Geometry Build(CavePlanet cave, PlanetVector pad, CancellationToken token, MeshMode mode = MeshMode.Baseline,
        PlanetDistantTerrain? hills = null)
    {
        var globe = Build(cave.Descriptor, cave.Field.SampleLandform, cave.Field.SampleMaterial, pad, null, token, mode: mode);
        if (hills is null || mode != MeshMode.Baseline)
            return globe;
        var pair = AddHills(globe.Meshes, hills, null, null, token, cave, pad);
        return globe with { Legacy = new Lazy<RenderMeshPair>(() => pair) };
    }

    internal static Geometry Build(PlanetDescriptor descriptor, Func<LatticeCoordinate, PlanetLandform> landform,
        Func<LatticeCoordinate, ushort> material, PlanetVector pad, ReferenceBiomes? biomes, CancellationToken token,
        bool textured = false, MeshMode mode = MeshMode.Baseline)
    {
        var plan = Plan.Value;
        var samples = new GlobeSample[plan.Directions.Length];
        const int batchSize = 512;
        var batches = (samples.Length + batchSize - 1) / batchSize;
        // Disjoint canonical ranges let the runtime rebalance slow batches without
        // changing output order or letting the globe monopolize the CPU.
        Parallel.For(0, batches, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = token }, batch =>
        {
            var start = batch * batchSize;
            var end = Math.Min(start + batchSize, samples.Length);
            for (var i = start; i < end; i++)
            {
                var sample = Sample(descriptor, landform, material, plan.Directions[i], biomes, CellWidth(descriptor));
                samples[i] = biomes is null && CavePlanet.SupportsMaterial(sample.Material)
                    ? sample with { Color = CavePlanet.GlobeColor(sample.Position, sample.Material, pad) } : sample;
            }
        });

        if (biomes is not null)
            BiomeQueryCounters.Current?.AddGlobe(samples.Length);
        token.ThrowIfCancellationRequested();
        if (mode == MeshMode.Baseline)
        {
            var pair = BuildLegacy(plan, samples, pad, textured, out var mapped);
            return new(new Lazy<RenderMeshPair>(() => pair), mapped, null, mode) { Descriptor = descriptor };
        }

        // A base proxy is not a current-world proof. Horizon is bound later using a charged committed lease.
        var reason = mode == MeshMode.Horizon ? OrbitalOccluderReason.NoAuthoritativeProof : OrbitalOccluderReason.NotRequested;
        var region = BuildGrouped(plan, samples, pad, textured, enableHorizon: false,
            enableFrustum: mode != MeshMode.GroupedUnculled, token);
        return new(new Lazy<RenderMeshPair>(() => BuildLegacy(plan, samples, pad, textured, out _)),
            textured, region, mode) { Descriptor = descriptor, HorizonAdmission = reason };
    }

    private static RenderMeshPair BuildLegacy(SamplingPlan plan, GlobeSample[] samples, PlanetVector pad, bool textured,
        out bool mapped)
    {
        var first = BuildHalf(plan.First, samples, pad, marker: false, textured, out var texturedFirst);
        var second = BuildHalf(plan.Second, samples, pad, marker: true, textured, out var texturedSecond);
        mapped = texturedFirst is not null && texturedSecond is not null;
        return mapped
            ? new(new(texturedFirst!, Vector3.Zero), new(texturedSecond!, Vector3.Zero))
            : new(new(first, Vector3.Zero), new(second, Vector3.Zero));
    }

    private static RenderMeshRegion BuildGrouped(SamplingPlan plan, GlobeSample[] samples, PlanetVector pad,
        bool textured, bool enableHorizon, bool enableFrustum, CancellationToken token)
    {
        const int intervals = PlanetCoordinates.IntervalsPerPatch;
        const int positionCount = (intervals + 1) * (intervals + 1);
        const int indexCount = intervals * intervals * 6;
        var tiles = new RenderMeshInstance[RenderMeshRegion.FixedOrbitalTileCount];
        var tileIndex = 0;
        var vertices = new Vector3[positionCount];
        var indices = new uint[indexCount];
        var colors = new uint[positionCount];
        var canonical = textured ? new PlanetVector[positionCount] : [];
        var materials = textured ? new ushort[positionCount] : [];
        BuildHalfGroups(plan.First);
        BuildHalfGroups(plan.Second);

        var markerVertices = new Vector3[4];
        var markerIndices = new uint[6];
        var markerColors = new uint[4];
        AddMarker(markerVertices, markerIndices, markerColors, pad, 0);
        var markerCanonical = textured ? Array.ConvertAll(markerVertices, p => new PlanetVector(p.X, p.Y, p.Z)) : [];
        var markerMaterials = textured ? new ushort[4] : [];
        Array.Fill(markerMaterials, OrbitTerrainMaterials.OrbitalMarkerMaterial);
        var marker = BuildInstance(markerVertices, markerIndices, markerColors, markerCanonical, markerMaterials);
        return RenderMeshRegion.CreateFixedOrbital(tiles, marker, enableHorizon, enableFrustum);

        void BuildHalfGroups(HalfPlan half)
        {
            for (var patch = 0; patch < half.SampleIndices.Length / positionCount; patch++)
            {
                token.ThrowIfCancellationRequested();
                var firstVertex = patch * positionCount;
                for (var vertex = 0; vertex < positionCount; vertex++)
                {
                    var sample = samples[half.SampleIndices[firstVertex + vertex]];
                    vertices[vertex] = Float(sample.Position);
                    colors[vertex] = sample.Color;
                    if (textured)
                    {
                        canonical[vertex] = sample.Position;
                        materials[vertex] = sample.Material;
                    }
                }

                for (var index = 0; index < indexCount; index++)
                    indices[index] = checked(half.Indices[patch * indexCount + index] - (uint)firstVertex);

                tiles[tileIndex++] = BuildInstance(vertices, indices, colors, canonical, materials);
            }
        }

        RenderMeshInstance BuildInstance(Vector3[] positions, uint[] triangles, uint[] vertexColors,
            PlanetVector[] points, ushort[] materialIds)
        {
            var mesh = RenderMesh.Create(positions, triangles, vertexColors);
            if (textured)
            {
                if (!D3D12Renderer.TryBuildOrbitalTerrainMesh(mesh, points, materialIds, out var mapped))
                    throw new InvalidOperationException("A grouped orbital tile exceeded its textured vertex budget.");
                mesh = mapped;
            }

            return new RenderMeshInstance(mesh, Vector3.Zero);
        }
    }

    /// <summary>Mean width of a globe cell.</summary>
    internal static double CellWidth(PlanetDescriptor descriptor) =>
        Math.PI / 2 * descriptor.RadiusMeters / (PlanetCoordinates.IntervalsPerPatch * TilesPerAxis);

    internal static GlobeSample Sample(PlanetDescriptor descriptor, Func<LatticeCoordinate, PlanetLandform> landform,
        Func<LatticeCoordinate, ushort> sampleMaterial, PlanetVector direction, ReferenceBiomes? biomes,
        double width = 0)
    {
        var radius = descriptor.RadiusMeters;
        var height = 0d;
        var position = Scale(direction, radius);
        var vertex = descriptor.SampleAt(position).Vertex;
        for (var pass = 0; pass < 3; pass++)
        {
            var next = landform(vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;
            if (next == height)
                break;
            height = next;
            position = Scale(direction, radius + height);
            vertex = descriptor.SampleAt(position).Vertex;
        }

        var material = sampleMaterial(vertex);
        // A deposit is a few metres wide. One of these triangles would show it as a hill of ore.
        if (biomes is not null && ReferencePlanet.IsDeposit(material))
            material = (ushort)ReferenceTerrainMaterial.Basalt;
        return new(position, material, width > 0 && biomes is not null ? biomes.WideColor(position, material, width) :
            SurfaceColor(position, material, biomes));
    }

    private static RenderMesh BuildHalf(HalfPlan half, GlobeSample[] samples, PlanetVector pad, bool marker,
        bool textured, out RenderMesh? mapped)
    {
        var count = half.SampleIndices.Length;
        var vertices = new Vector3[count + (marker ? 4 : 0)];
        var colors = new uint[vertices.Length];
        var canonical = textured ? new PlanetVector[vertices.Length] : [];
        var materials = textured ? new ushort[vertices.Length] : [];
        for (var i = 0; i < count; i++)
        {
            var sample = samples[half.SampleIndices[i]];
            vertices[i] = Float(sample.Position);
            colors[i] = sample.Color;
            if (textured)
            {
                canonical[i] = sample.Position;
                materials[i] = sample.Material;
            }
        }

        var indices = half.Indices;
        if (marker)
        {
            indices = new uint[half.Indices.Length + 6];
            half.Indices.CopyTo(indices, 0);
            AddMarker(vertices.AsSpan(count), indices.AsSpan(half.Indices.Length), colors.AsSpan(count), pad, (uint)count);
            for (var i = count; textured && i < vertices.Length; i++)
            {
                var point = vertices[i];
                canonical[i] = new(point.X, point.Y, point.Z);
                materials[i] = OrbitTerrainMaterials.OrbitalMarkerMaterial;
            }
        }

        var mesh = RenderMesh.Create(vertices, indices, colors);
        mapped = null;
        if (textured)
            D3D12Renderer.TryBuildOrbitalTerrainMesh(mesh, canonical, materials, out mapped);
        return mesh;
    }

    private static SamplingPlan CreatePlan()
    {
        const int intervals = PlanetCoordinates.IntervalsPerPatch;
        const int stride = intervals + 1;
        const int intervalsPerFace = intervals * TilesPerAxis;
        const int sampleCount = 6 * intervalsPerFace * intervalsPerFace + 2;
        var faces = Enum.GetValues<PlanetFace>();
        var directions = new List<PlanetVector>(sampleCount);
        var canonical = new Dictionary<PlanetSampleKey, int>(sampleCount);
        var first = MapHalf(faces.AsSpan(0, 3));
        var second = MapHalf(faces.AsSpan(3));
        return new(directions.ToArray(), first, second);

        HalfPlan MapHalf(ReadOnlySpan<PlanetFace> charts)
        {
            var patchCount = charts.Length * TilesPerAxis * TilesPerAxis;
            var sampleIndices = new int[patchCount * stride * stride];
            var indices = new uint[patchCount * intervals * intervals * 6];
            var vertexOffset = 0;
            var indexOffset = 0;
            foreach (var face in charts)
            for (var y = 0; y < TilesPerAxis; y++)
            for (var x = 0; x < TilesPerAxis; x++)
            {
                var patch = PlanetPatchMesh.Build(new(face, Level, x, y), 1, static _ => 0);
                for (var i = 0; i < patch.Samples.Length; i++)
                {
                    var key = patch.Samples[i];
                    if (!canonical.TryGetValue(key, out var sampleIndex))
                    {
                        sampleIndex = directions.Count;
                        canonical.Add(key, sampleIndex);
                        directions.Add(patch.Positions[i]);
                    }
                    sampleIndices[vertexOffset + i] = sampleIndex;
                }
                foreach (var index in patch.Indices)
                    indices[indexOffset++] = (uint)vertexOffset + index;
                vertexOffset += patch.Samples.Length;
            }
            return new(sampleIndices, indices);
        }
    }

    private sealed record SamplingPlan(PlanetVector[] Directions, HalfPlan First, HalfPlan Second);
    private sealed record HalfPlan(int[] SampleIndices, uint[] Indices);
    internal readonly record struct GlobeSample(PlanetVector Position, ushort Material, uint Color);

    private static void AddMarker(Span<Vector3> vertices, Span<uint> indices, Span<uint> colors, PlanetVector pad, uint offset)
    {
        var up = Vector3.Normalize(Float(pad));
        var axis = MathF.Abs(up.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ;
        var east = Vector3.Normalize(Vector3.Cross(up, axis));
        var north = Vector3.Cross(up, east);
        var center = Float(pad) + up * 8;
        vertices[0] = center + east * 8;
        vertices[1] = center + north * 8;
        vertices[2] = center - east * 8;
        vertices[3] = center - north * 8;
        ReadOnlySpan<uint> order = [0, 1, 2, 0, 2, 3];
        for (var i = 0; i < order.Length; i++)
            indices[i] = offset + order[i];
        colors.Fill(0xff19eaffu);
    }

    internal static Vector3 MarkerAimPoint(RenderMeshPair globe)
    {
        var markerMesh = globe.Second;
        var positions = markerMesh.Mesh.Positions;
        var triangle = markerMesh.Mesh.Indices[^6..^3];
        // Aim inside one triangle to avoid rasterization ties along the diamond's diagonal.
        return (positions[(int)triangle[0]] + positions[(int)triangle[1]] + positions[(int)triangle[2]]) / 3 +
            markerMesh.Translation;
    }

    internal const float FieldOfView = 1.05f;

    internal static (Vector3 Forward, Vector3 Up) ViewBasis(PlanetVector position, PlanetVector heading, float tilt = 1.5f)
    {
        var up = Vector3.Normalize(Float(position));
        var tangent = Float(heading) - up * Vector3.Dot(Float(heading), up);
        if (tangent.LengthSquared() < 0.01f)
            tangent = Vector3.Cross(up, MathF.Abs(up.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX);
        return (Vector3.Normalize(-up + Vector3.Normalize(tangent) * tilt), up);
    }

    internal static RenderFrame Frame(ulong sequence, VolumeCamera camera) =>
        new(sequence, camera.Sky is not null || camera.Fog is not null ? camera.ClearColor : Space,
            new RenderScene(Matrix4x4.Identity, camera.Tint,
                Matrix4x4.CreateLookTo(Float(camera.Position), camera.Forward, camera.Up), FieldOfView, 1f, 10_000f)
            { Sunlight = camera.Sunlight, Water = camera.Water })
        { Sky = camera.Sky };

    /// <summary>The globe of a cave world with the view of the ground. Its colors already contain the light.</summary>
    /// <param name="rise">0 where the globe replaces the ground and 1 in orbit. The sky darkens with it.</param>
    internal static RenderFrame CaveFrame(ulong sequence, VolumeCamera camera, double rise) =>
        Frame(sequence, camera with { Tint = Vector4.One, Sunlight = null }) with
        {
            ClearColor = Vector4.Lerp(camera.ClearColor, Space, (float)Math.Clamp(rise, 0, 1)),
        };

    internal static RenderFrame LegacyFrame(ulong sequence, PlanetVector position, PlanetVector heading, ReferenceAtmosphere? atmosphere)
    {
        var (forward, up) = ViewBasis(position, heading, 0.65f);
        return new(sequence, atmosphere?.Sky ?? Space, new RenderScene(Matrix4x4.Identity, atmosphere?.Tint ?? Vector4.One,
            Matrix4x4.CreateLookTo(Float(position), forward, up), FieldOfView, 1f, 10_000f));
    }

    internal static Vector3 Float(PlanetVector vector) => new((float)vector.X, (float)vector.Y, (float)vector.Z);
}
