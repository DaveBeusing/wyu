using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Ecs;
using Groundwork.Platform.Windows;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

// Opt-in qualification only. Submitted counts establish admission, not pixel visibility.
internal static partial class GameHost
{
    internal static async Task<int> RunWp16CookedQualificationAsync(bool warp)
    {
        var configuration = Wp16QualificationConfiguration.Read();
        var lifecycleDirectory = Environment.GetEnvironmentVariable("WYU_WP16_LIFECYCLE_DIR");
        using var lifecycleOwnership = Wp16Lifecycle.AcquireDirectory(lifecycleDirectory);
        using var lifecycleSlot = Wp16Lifecycle.OpenSlot(lifecycleDirectory, configuration.Seed);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var token = deadline.Token;
        var clock = TimeProvider.System;
        var timing = new RuntimeTimingLimits(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Could not reserve the qualification runtime.");
        var runtime = RuntimeSafetyAuthority.Create(clock, timing, reservation);
        var context = new EngineModuleContext(clock, timing, runtime.Reporter, runtime.StopControl);
        var window = new WindowsHostModule(new WindowsHostOptions(DesktopSmoke.WindowTitle, 1920, 1080, 256),
            runtime.UiWake, runtime.RuntimeOwnership);
        D3D12Renderer? renderer = null;
        VolumeStreamingCoordinator? terrain = null;
        D3D12PropCells? props = null;
        Exception? failure = null;
        try
        {
            await window.InitializeAsync(context, token).ConfigureAwait(false);
            await window.StartAsync(token).ConfigureAwait(false);
            // WARP runs only check the route, on desktops that cannot hold the reference size.
            var size = warp ? (Width: 960, Height: 540) : (Width: 1920, Height: 1080);
            if (!AlphaWindowSize.TryApplyPixels(size))
                throw new InvalidOperationException($"Dense qualification requires a {size.Width}x{size.Height} client area.");
            if (!runtime.TryAllocateWorldId(out var id))
                throw new InvalidOperationException("Could not allocate the qualification world.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Empty), new ExplorationJobScope(), lifecycleSlot?.Checkpoint?.Tick ?? 0);
            var planet = lifecycleSlot?.Planet ?? new ReferencePlanet(new Guid("d89e4d83-1228-4780-b2c4-1af37f48468e"), configuration.Seed);
            var exploration = new VolumeExploration(world, planet, window, null, null, lifecycleSlot, null,
                freeTestWorld: lifecycleDirectory is not null);
            terrain = exploration.CreateTerrain();
            var diagnostics = new D3D12DiagnosticsOptions(configuration.DebugLayer, true)
            {
                EnableResourceSnapshots = true,
                EnablePropMeasurements = true,
                ObservedPropModel = lifecycleDirectory is null ? Wp16CookedScene.BoulderModel : 3,
                ObservedPropMaterial = lifecycleDirectory is null ? Wp16CookedScene.BoulderMaterial : 3,
            };
            var biomes = new ReferenceBiomes(planet);
            renderer = D3D12Renderer.CreateWithColoredVolumeTerrain(window, runtime.RuntimeOwnership, terrain,
                terrain.View.RendererEpoch, (position, material) => biomes.Color(position, material), diagnostics, warp, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));
            if (lifecycleDirectory is not null)
            {
                exploration.Props = new ReferenceProps(planet, orbitBoulder: true) { EnableQualificationReceipts = true };
                exploration.Props.Attach(renderer);
            }
            else
            {
                props = Wp16CookedScene.CreateStream(configuration.Seed);
                if (configuration.Props) renderer.AttachPropCells(props);
            }
            await renderer.InitializeAsync(context, token).ConfigureAwait(false);
            await renderer.StartAsync(token).ConfigureAwait(false);
            if (lifecycleDirectory is not null)
                await exploration.RunWp16LifecycleAsync(terrain, renderer, lifecycleDirectory, token).ConfigureAwait(false);
            else
                await exploration.RunDenseCookedSceneAsync(terrain, renderer, props!, configuration, size, token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            terrain?.Stop();
            try
            {
                await StopAsync(runtime, clock, renderer, window, null, new EcsStorageBudget(StorageBytes),
                    null, null, HostStopReason.ExternalCancellation).ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                failure = failure is null ? cleanup : new AggregateException(failure, cleanup);
            }
        }
        if (failure is not null)
        {
            Console.Error.WriteLine(failure);
            return 1;
        }
        try
        {
            if (renderer is null || (props is not null && props.ReadStatistics().NativeBytes != 0) ||
                terrain?.Statistics is not { Readers: 0, Generations: 0 } settled || settled.Used != default)
                throw new InvalidOperationException("Dense qualification retained terrain or prop resources.");
            Console.WriteLine("WP16 NATIVE DEBUG " + JsonSerializer.Serialize(renderer.ReadDiagnostics().DebugMessages));
            DesktopSmoke.VerifyShutdown(renderer, requireDebugLayer: configuration.DebugLayer, requireNvidia: !warp, useWarp: warp);
            if (configuration.DebugLayer && renderer.ReadDiagnostics().DebugMessages is not { Warnings: 0 })
                throw new InvalidOperationException("Dense qualification produced a native debug warning.");
            Console.WriteLine("PASS: WP16 native measurement run with complete frame denominator and clean shutdown. Campaign acceptance requires all paired phases and lifecycle evidence.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}

internal static class Wp16CookedScene
{
    internal const uint BoulderModel = 2;
    internal const uint BoulderMaterial = 2;
    internal const int Grass = 50_000;
    internal const int Boulders = 2_000;
    internal const int Construction = 1;
    internal const int Instances = Grass + Boulders + Construction;
    internal const int Cells = 53;
    internal const int PerCell = 1000;
    internal const int MeasuredFrames = 2000;
    internal static readonly long ProducerCpuUpperBound = PerCell * System.Runtime.CompilerServices.Unsafe.SizeOf<PropPlacement>() + Cells * System.Runtime.CompilerServices.Unsafe.SizeOf<PropCellKey>() + 1024;
    internal const long ByteLimit = 64L * 1024 * 1024;
    internal static readonly string[] Unverified =
    [
        "prop GPU p95/p99", "render-owner CPU phases and allocations", "prop CPU memory high-water",
        "protected terrain mixed-load", "pixel visibility", "five paired runs per applicable phase",
    ];

    internal static D3D12PropCells CreateStream(ulong seed)
    {
        var grass = RenderMesh.Create(
            [new(-0.04f, 0, -0.04f), new(0.04f, 0, -0.04f), new(0.04f, 0, 0.04f), new(-0.04f, 0, 0.04f)],
            [0, 2, 1, 0, 3, 2]);
        var block = ConstructionVisuals.BuildMesh(new Vector3(0.125f));
        D3D12PropAsset[] assets =
        [
            new(new(1, 1, 0.06f, 128, 20, 24), grass, grass),
            new(new(BoulderModel, BoulderMaterial, 1.35f, 128, 30, 35),
                OrbitDemoPreset.LoadBoulder(0), OrbitDemoPreset.LoadBoulder(1)),
            new(new(3, 3, 0.217f, 128, 30, 35), block, block),
        ];
        return new(new(Cells, Cells, Instances, Instances, 6), PerCell, seed, 1, assets);
    }

    internal static void ShiftGrassCell(D3D12PropCells stream, Guid world, VolumePublicationInfo terrain,
        PlanetVector origin, int coordinate, ulong revision)
    {
        var key = new PropCellKey(10000 + coordinate, 0, 0);
        var keys = Enumerable.Range(0, Cells).Select(index => index == 0 ? key : new PropCellKey(index, 0, 0)).ToArray();
        var publication = new PropPublication(world, terrain.View.RendererEpoch, terrain.TerrainRevision, terrain.Generation);
        if (!stream.TryReviseCoverage(publication, keys, [], keys, revision))
            throw new InvalidOperationException("Streaming phase coverage replacement was rejected.");
        if (stream.TryRequest(key, PerCell, out var request) != PropCellResult.Accepted)
            throw new InvalidOperationException("Streaming phase replacement cell request was rejected.");
        var placements = new PropPlacement[PerCell];
        for (int ordinal = 0; ordinal < placements.Length; ordinal++)
            placements[ordinal] = new((uint)ordinal, 0,
                new((ordinal % 224 - 111.5f) * 0.09f, -25, (ordinal / 224 - 111.5f) * 0.09f),
                Quaternion.Identity, 1, 0xff36824a);
        if (stream.TryStage(request, new(origin.X, origin.Y, origin.Z), placements) != PropCellResult.Accepted)
            throw new InvalidOperationException("Streaming phase replacement cell staging was rejected.");
        stream.CompleteWorker(request);
    }

    internal static void Stage(D3D12PropCells stream, Guid world, VolumePublicationInfo terrain, PlanetVector camera)
    {
        var keys = Enumerable.Range(0, Cells).Select(index => new PropCellKey(index, 0, 0)).ToArray();
        stream.Publish(new(world, terrain.View.RendererEpoch, terrain.TerrainRevision, terrain.Generation), keys);
        for (int cell = 0; cell < Cells; cell++)
        {
            int count = cell == Cells - 1 ? 1 : PerCell;
            if (stream.TryRequest(keys[cell], count, out var request) != PropCellResult.Accepted)
                throw new InvalidOperationException($"Dense cell {cell} request was not admitted.");
            var placements = new PropPlacement[count];
            for (int ordinal = 0; ordinal < count; ordinal++)
            {
                int model;
                Vector3 position;
                uint tint;
                if (cell < 50)
                {
                    int index = cell * PerCell + ordinal;
                    model = 0;
                    position = new((index % 224 - 111.5f) * 0.09f, -25, (index / 224 - 111.5f) * 0.09f);
                    tint = 0xff36824a;
                }
                else if (cell < 52)
                {
                    model = 1;
                    position = new((ordinal % 40 - 19.5f) * 0.3f, cell == 50 ? -20 : -40,
                        (ordinal / 40 - 12) * 0.3f);
                    tint = uint.MaxValue;
                }
                else
                {
                    model = 2;
                    position = new(14, -25, 0);
                    tint = uint.MaxValue;
                }
                placements[ordinal] = new((uint)ordinal, model, position, Quaternion.Identity,
                    model == 1 ? 0.1f : 1, tint);
            }
            if (stream.TryStage(request, new(camera.X, camera.Y, camera.Z), placements) != PropCellResult.Accepted)
                throw new InvalidOperationException($"Dense cell {cell} staging was not admitted.");
        }
    }
}

internal sealed partial class VolumeExploration
{
    internal async Task RunDenseCookedSceneAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        D3D12PropCells props, Wp16QualificationConfiguration configuration, (int Width, int Height) size, CancellationToken token)
    {
        var state = await OpenTerrainAsync(terrain, renderer, token).ConfigureAwait(false);
        var eye = state.Position with { Y = state.Position.Y + 100 };
        if (configuration.Props) Wp16CookedScene.Stage(props, terrain.WorldIdentity, _published, eye);
        int peakUpload = 0;
        long peakNative = 0;
        ulong peakBacking = 0;
        int peakDraws = 0;
        int observed = 0;
        int coverageCell = int.MinValue;
        ulong sceneRevision = 0;
        int coverageTransitions = 0;
        var expectedNear = new bool[Wp16CookedScene.Boulders];
        int lodInstanceTransitions = 0, stableHysteresisSamples = 0;
        int firstLodTransitionFrame = -1, lastLodTransitionFrame = -1;
        int terrainBrickRequests = _selection!.Requests.Length;
        var selector = CookedStaticAsset.UseLegacy ? "legacy" : "cooked";
        var environmentTick = _environmentTick;
        var originalPublication = _published;
        var captureDirectory = Environment.GetEnvironmentVariable("WYU_DENSE_CAPTURE_DIR");
        if (captureDirectory is not null)
        {
            if (captureDirectory.Length > 1024 || captureDirectory.Any(char.IsControl))
                throw new InvalidOperationException("Dense capture directory is invalid.");
            captureDirectory = Path.GetFullPath(captureDirectory);
            if (!Directory.Exists(captureDirectory) ||
                (File.GetAttributes(captureDirectory) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Create a regular dense capture directory before running the route.");
        }
        using var captureWindow = captureDirectory is null ? null : new SkyPixels.CaptureWindow();
        for (int frame = 0; frame < 120 + 60 + configuration.Frames; frame++)
        {
            // Every camera registration occupies the bounded terrain event journal.
            // Retire it through the same empty engine barriers/drain as Twilight,
            // without advancing the environment clock or changing the terrain cut.
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var sequence = ++_sequence;
            var phaseFrame = Math.Max(0, observed - 60);
            // Fixed inputs; neither movement nor LOD transitions depend on wall-clock timing.
            float angle = configuration.Phase == "rapid-turn" ? MathF.Sin(phaseFrame * 0.12f) * 0.22f : 0;
            double lift = configuration.Phase == "lod-transition" ? 12.5 * (1 - Math.Cos(phaseFrame * Math.PI / 100)) : 0;
            // Warmup also changes the camera so preserved-color reuse cannot hide
            // the native prop population. Measured inputs depend only on observed frames.
            var jitter = configuration.Phase != "lod-transition" || observed < 60
                ? ((observed & 1) == 0 ? 0.001 : -0.001) : 0;
            var camera = new VolumeCamera(_published.View, eye with { X = eye.X + (configuration.Phase == "lod-transition" ? 4.1 * Math.Sin(phaseFrame * Math.PI / 100) : 0) + jitter, Y = eye.Y + lift },
                new Vector3(MathF.Sin(angle), -MathF.Cos(angle), 0), Vector3.UnitZ, 1.2f, 0.1f, 128, Vector4.One, new(0.1f, 0.15f, 0.2f, 1));
            camera = ApplyNearEnvironment(camera, environmentTick, 0);
            if (camera.Sunlight is null || camera.Sky is null || camera.Fog is null)
                throw new InvalidOperationException("WP16 protocol requires active fixed lighting, sky and fog contracts.");
            if (configuration.Phase == "lod-transition")
            {
                int nextCell = (int)Math.Floor(camera.Position.X / 8);
                if (nextCell != coverageCell)
                {
                    coverageCell = nextCell;
                    coverageTransitions++;
                    if (configuration.Props) Wp16CookedScene.ShiftGrassCell(props, terrain.WorldIdentity, _published, eye, coverageCell, ++sceneRevision);
                }
            }
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence, camera));
            D3D12ResourceSnapshot snapshot = default;
            D3D12PropMeasurement measurement = default;
            try
            {
                await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence &&
                    renderer.TryReadResourceDiagnostics(out snapshot) && snapshot.FrameSequence == sequence &&
                    snapshot.PresentedSequence == sequence && snapshot.RetiredPresentSequence == sequence &&
                    snapshot.CompletedFence >= snapshot.PresentFence &&
                    renderer.TryReadPropMeasurement(out measurement) && measurement.Sequence == sequence &&
                    measurement.Epoch == _published.View.RendererEpoch, token).ConfigureAwait(false);
            }
            catch (TimeoutException error)
            {
                throw new TimeoutException($"Dense {selector}, attempted frame {frame}, complete frames {observed}, " +
                    $"sequence {sequence}, generation {_published.Generation}, renderer {renderer.Read()}, " +
                    $"diagnostics {renderer.ReadDiagnostics()}, terrain {terrain.Statistics}, props {props.ReadStatistics()}.", error);
            }
            Drain(terrain);
            var rendered = renderer.Read();
            if (rendered.AppliedWidth != size.Width || rendered.AppliedHeight != size.Height)
                throw new InvalidOperationException($"Dense qualification lost its {size.Width}x{size.Height} render size.");
            var statistics = props.ReadStatistics();
            var balance = snapshot.GetBalance(D3D12ResourceOwner.Props);
            peakUpload = Math.Max(peakUpload, statistics.UploadBytes);
            peakNative = Math.Max(peakNative, statistics.NativeBytes);
            peakBacking = Math.Max(peakBacking, balance.LiveBytes + balance.RetainedBytes);
            peakDraws = Math.Max(peakDraws, statistics.Draws);
            if (statistics.UploadBytes > D3D12PropCells.MaximumUploadBytes || statistics.NativeBytes > Wp16CookedScene.ByteLimit ||
                peakBacking > Wp16CookedScene.ByteLimit || statistics.Draws > 96 ||
                snapshot.LedgerOverflowed || snapshot.LedgerHasUnknownSizes || snapshot.Custody != D3D12CustodyStatus.None)
                throw new InvalidOperationException("Dense qualification exceeded a declared upload/draw/native-memory bound.");
            var near = snapshot.ObservedNearPropDraw;
            var far = snapshot.ObservedFarPropDraw;
            int expectedNearCount = 0;
            for (int index = 0; index < expectedNear.Length; index++)
            {
                int ordinal = index % 1000;
                double dx = (ordinal % 40 - 19.5f) * 0.3f - (camera.Position.X - eye.X);
                double dy = (index < 1000 ? -20 : -40) - (camera.Position.Y - eye.Y);
                double dz = (ordinal / 40 - 12) * 0.3f;
                double squared = dx * dx + dy * dy + dz * dz;
                bool previous = expectedNear[index];
                double threshold = previous ? 35 : 30;
                expectedNear[index] = squared <= threshold * threshold;
                if (observed >= 60 && configuration.Props)
                {
                    if (expectedNear[index] != previous)
                    {
                        lodInstanceTransitions++;
                        firstLodTransitionFrame = firstLodTransitionFrame < 0 ? phaseFrame : firstLodTransitionFrame;
                        lastLodTransitionFrame = phaseFrame;
                    }
                    if (squared > 30 * 30 && squared <= 35 * 35 && expectedNear[index] == previous)
                        stableHysteresisSamples++;
                }
                if (expectedNear[index]) expectedNearCount++;
            }
            if (configuration.Props && statistics.DeferredCells == 0 && statistics.Instances == Wp16CookedScene.Instances &&
                (near.Instances != expectedNearCount || far.Instances != Wp16CookedScene.Boulders - expectedNearCount))
                throw new InvalidOperationException("Actual native Boulder LOD counts disagree with deterministic 30/35m hysteresis.");
            bool denseComplete = statistics.Instances == Wp16CookedScene.Instances && statistics.DeferredCells == 0 &&
                near is { Draws: 1, Instances: 1000, IndicesPerInstance: 7488 } &&
                far is { Draws: 1, Instances: 1000, IndicesPerInstance: 1488 };
            bool complete = !configuration.Props || (configuration.Phase == "dense" || observed <= 60 ? denseComplete :
                statistics.DeferredCells == 0 && statistics.Instances == Wp16CookedScene.Instances && near.Instances + far.Instances == Wp16CookedScene.Boulders);
            if (!complete)
            {
                if (observed != 0 || frame >= 120)
                    throw new InvalidOperationException($"Dense native counts are incomplete: {statistics}, near={near}, far={far}.");
                continue;
            }
            observed++;
            if (observed <= 60)
                continue;
            if (measurement.Status != D3D12PropMeasurementStatus.Retired ||
                measurement.FrameGpuMicroseconds is null || measurement.PropGpuMicroseconds is null ||
                measurement.TimestampFrequency == 0 || measurement.DroppedSamples != 0 ||
                measurement.RetainedCpuUpperBoundBytes + measurement.MeasurementCpuUpperBoundBytes + Wp16CookedScene.ProducerCpuUpperBound > Wp16CookedScene.ByteLimit)
                throw new InvalidOperationException("WP16 measurement is unavailable, dropped, or exceeds the owned CPU payload bound.");
            if (configuration.Phase != "lod-transition" && statistics.PayloadBytes != 0)
                throw new InvalidOperationException("Camera-only dense frames uploaded mesh or instance payload.");
            if (observed == 61 && captureDirectory is not null)
            {
                string capturePath = Path.Combine(captureDirectory, $"{selector}-{configuration.Phase}-first.bmp");
                if (File.Exists(capturePath))
                    throw new InvalidOperationException("Dense capture already exists; choose a fresh capture directory.");
                await Task.Delay(50, token).ConfigureAwait(false);
                captureWindow!.RequireUnobstructed(rendered.AppliedWidth, rendered.AppliedHeight);
                var capture = SkyPixels.Capture(rendered.AppliedWidth, rendered.AppliedHeight, clientSurface: true);
                if (capture.Width != 1920 || capture.Height != 1080)
                    throw new InvalidOperationException("Dense capture must cover the physical 1920x1080 client.");
                capture.SaveQualificationBmpExclusive(capturePath);
                Console.WriteLine("WP16 DENSE CAPTURE " + JsonSerializer.Serialize(new
                {
                    selector, sequence, file = Path.GetFileName(capturePath), capture.Width, capture.Height,
                    captureRegion = "full-physical-client", sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(capturePath))),
                    eye = new[] { camera.Position.X, camera.Position.Y, camera.Position.Z },
                    forward = new[] { camera.Forward.X, camera.Forward.Y, camera.Forward.Z }, camera.FieldOfView,
                }));
            }
            Console.WriteLine("WP16 DENSE FRAME " + JsonSerializer.Serialize(new
            {
                selector, configuration.Seed, configuration.Phase, propsEnabled = configuration.Props, coverageCell, coverageTransitions,
                cameraInput = new { phaseFrame, camera.Position.X, camera.Position.Y, camera.Position.Z, angle, lift },
                measurement, expectedNearCount, lodInstanceTransitions, stableHysteresisSamples, frame = observed - 60, sequence, width = rendered.AppliedWidth, height = rendered.AppliedHeight,
                submittedAfterCulling = statistics.Instances, grass = configuration.Props ? statistics.Instances - near.Instances - far.Instances - 1 : 0,
                boulderNear = near.Instances, boulderFar = far.Instances, construction = configuration.Props ? 1 : 0,
                boulderDraws = near.Draws + far.Draws, statistics.Draws, statistics.UploadBytes,
                statistics.PayloadBytes, statistics.MetadataBytes, statistics.NativeBytes,
                livePropBacking = balance.LiveBytes, retainedPropBacking = balance.RetainedBytes,
                producerCpuUpperBound = Wp16CookedScene.ProducerCpuUpperBound,
            }));
            if (observed == 60 + configuration.Frames)
                break;
        }
        if (observed != 60 + configuration.Frames)
            throw new InvalidOperationException("Dense qualification did not collect its complete frame denominator.");
        if (configuration.Props && configuration.Phase == "lod-transition" && (lodInstanceTransitions == 0 || stableHysteresisSamples == 0))
            throw new InvalidOperationException("Streaming phase did not exercise actual native LOD transitions and stable hysteresis bands.");
        using var publication = terrain.TryRead();
        if (publication?.Info != originalPublication || _published != originalPublication || _environmentTick != environmentTick || _selection!.Requests.Length != terrainBrickRequests ||
            configuration.Phase == "lod-transition" && coverageTransitions < 10)
            throw new InvalidOperationException("Dense camera-only diagnostic changed the environment clock or terrain publication.");
        Console.WriteLine("WP16 DENSE SUMMARY " + JsonSerializer.Serialize(new
        {
            selector, configuration.Seed, configuration.Phase, propsEnabled = configuration.Props, measuredFrames = configuration.Frames, warmupFrames = 60,
            submittedAfterCulling = configuration.Props ? Wp16CookedScene.Instances : 0, coverageTransitions, lodInstanceTransitions, stableHysteresisSamples, firstLodTransitionFrame, lastLodTransitionFrame, terrainBrickRequests, additionalTerrainBrickRequests = 0, peakUpload, peakNative, peakBacking, peakDraws,
            boulderNearSha256 = OrbitDemoPreset.BoulderDigest(0), boulderFarSha256 = OrbitDemoPreset.BoulderDigest(1),
            completeReferenceAcceptance = false,
            unverified = Wp16CookedScene.Unverified,
        }));
    }
}

internal sealed record Wp16QualificationConfiguration(ulong Seed, string Phase, bool Props, int Frames, bool DebugLayer)
{
    internal static Wp16QualificationConfiguration Read()
    {
        var seedText = Environment.GetEnvironmentVariable("WYU_WP16_QUALIFICATION_SEED") ?? "42";
        if (!ulong.TryParse(seedText, out var seed) || seed is not (42 or 20261111))
            throw new InvalidOperationException("WP16 qualification supports only seeds 42 and 20261111.");
        var phase = Environment.GetEnvironmentVariable("WYU_WP16_QUALIFICATION_PHASE") ?? "dense";
        if (phase is not ("dense" or "rapid-turn" or "lod-transition"))
            throw new InvalidOperationException("Unknown WP16 qualification phase.");
        var props = Environment.GetEnvironmentVariable("WYU_WP16_QUALIFICATION_PROPS") ?? "on";
        if (props is not ("on" or "off")) throw new InvalidOperationException("Unknown WP16 props arm.");
        // Fewer frames only check that the route works. The LOD phase needs its full length for its transitions.
        var framesText = Environment.GetEnvironmentVariable("WYU_WP16_QUALIFICATION_FRAMES");
        var frames = Wp16CookedScene.MeasuredFrames;
        if (framesText is not null && (!int.TryParse(framesText, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out frames) || frames is < 1 or > Wp16CookedScene.MeasuredFrames ||
            phase == "lod-transition" && frames != Wp16CookedScene.MeasuredFrames))
            throw new InvalidOperationException("WP16 qualification frames must be 1 to 2000, and 2000 in the LOD phase.");
        // Only for measuring the cost of the debug layer. Such a run cannot prove warning-free native work.
        var debugLayer = Environment.GetEnvironmentVariable("WYU_WP16_QUALIFICATION_DEBUG_LAYER") ?? "on";
        if (debugLayer is not ("on" or "off")) throw new InvalidOperationException("Unknown WP16 debug layer setting.");
        return new(seed, phase, props == "on", frames, debugLayer == "on");
    }
}

internal sealed partial class SkyPixels
{
    // CreateNew makes concurrent or repeated evidence writes fail without replacing prior evidence.
    internal void SaveQualificationBmpExclusive(string path)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0x4d42);
        writer.Write(checked(54 + Colors.Length));
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(Width);
        writer.Write(-Height);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(0);
        writer.Write(Colors.Length);
        writer.Write(0); writer.Write(0); writer.Write(0); writer.Write(0);
        writer.Write(Colors);
    }
}
