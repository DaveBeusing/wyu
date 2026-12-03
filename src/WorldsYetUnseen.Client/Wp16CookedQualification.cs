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

// Diagnostic only. Submitted native instance counts establish post-frustum/LOD
// admission, not pixel visibility or missing per-prop CPU/GPU timing metrics.
internal static partial class GameHost
{
    internal static async Task<int> RunWp16CookedQualificationAsync(bool warp)
    {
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
            if (!AlphaWindowSize.TryApply((1920, 1080)))
                throw new InvalidOperationException("Dense qualification requires a 1920x1080 client area.");
            if (!runtime.TryAllocateWorldId(out var id))
                throw new InvalidOperationException("Could not allocate the qualification world.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Empty), new ExplorationJobScope());
            var planet = new ReferencePlanet(new Guid("d89e4d83-1228-4780-b2c4-1af37f48468e"), 42);
            var exploration = new VolumeExploration(world, planet, window, null, null, null, null);
            terrain = exploration.CreateTerrain();
            var diagnostics = new D3D12DiagnosticsOptions(true, true)
            {
                EnableResourceSnapshots = true,
                ObservedPropModel = Wp16CookedScene.BoulderModel,
                ObservedPropMaterial = Wp16CookedScene.BoulderMaterial,
            };
            renderer = D3D12Renderer.CreateWithVolumeTerrain(window, runtime.RuntimeOwnership, terrain,
                terrain.View.RendererEpoch, diagnostics, warp, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));
            props = Wp16CookedScene.CreateStream();
            renderer.AttachPropCells(props);
            await renderer.InitializeAsync(context, token).ConfigureAwait(false);
            await renderer.StartAsync(token).ConfigureAwait(false);
            await exploration.RunDenseCookedSceneAsync(terrain, renderer, props, token).ConfigureAwait(false);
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
            if (renderer is null || props?.ReadStatistics().NativeBytes != 0 ||
                terrain?.Statistics is not { Readers: 0, Generations: 0 } settled || settled.Used != default)
                throw new InvalidOperationException("Dense qualification retained terrain or prop resources.");
            DesktopSmoke.VerifyShutdown(renderer, requireDebugLayer: true, requireNvidia: !warp, useWarp: warp);
            if (renderer.ReadDiagnostics().DebugMessages is not { Warnings: 0 })
                throw new InvalidOperationException("Dense qualification produced a native debug warning.");
            Console.WriteLine("PASS: dense cooked/legacy asset diagnostic, native counters and clean shutdown. Prop GPU/CPU timing and render-owner allocation qualification remain unverified.");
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
    internal const long ByteLimit = 64L * 1024 * 1024;
    internal static readonly string[] Unverified =
    [
        "prop GPU p95/p99", "render-owner CPU phases and allocations", "prop CPU memory high-water",
        "protected terrain mixed-load", "pixel visibility", "five paired runs per applicable phase",
    ];

    internal static D3D12PropCells CreateStream()
    {
        var grass = RenderMesh.Create(
            [new(-0.04f, 0, -0.04f), new(0.04f, 0, -0.04f), new(0.04f, 0, 0.04f), new(-0.04f, 0, 0.04f)],
            [0, 2, 1, 0, 3, 2]);
        var block = ConstructionVisuals.BuildMesh(new Vector3(0.125f));
        D3D12PropAsset[] assets =
        [
            new(new(1, 1, 0.06f, 32, 20, 24), grass, grass),
            new(new(BoulderModel, BoulderMaterial, 1.35f, 128, 30, 35),
                OrbitDemoPreset.LoadBoulder(0), OrbitDemoPreset.LoadBoulder(1)),
            new(new(3, 3, 0.217f, 128, 30, 35), block, block),
        ];
        return new(new(Cells, Cells, Instances, Instances, 6), PerCell, 42, 1, assets);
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
        D3D12PropCells props, CancellationToken token)
    {
        var state = await OpenTerrainAsync(terrain, renderer, token).ConfigureAwait(false);
        var eye = state.Position with { Y = state.Position.Y + 100 };
        Wp16CookedScene.Stage(props, terrain.WorldIdentity, _published, eye);
        int peakUpload = 0;
        long peakNative = 0;
        ulong peakBacking = 0;
        int peakDraws = 0;
        int observed = 0;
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
        for (int frame = 0; frame < 120 + 60 + Wp16CookedScene.MeasuredFrames; frame++)
        {
            // Every camera registration occupies the bounded terrain event journal.
            // Retire it through the same empty engine barriers/drain as Twilight,
            // without advancing the environment clock or changing the terrain cut.
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var sequence = ++_sequence;
            var camera = new VolumeCamera(_published.View, eye with { X = eye.X + ((frame & 1) == 0 ? 0.001 : -0.001) },
                -Vector3.UnitY, Vector3.UnitZ, 1.2f, 0.1f, 128, Vector4.One, new(0.1f, 0.15f, 0.2f, 1));
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence, camera));
            D3D12ResourceSnapshot snapshot = default;
            try
            {
                await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence &&
                    renderer.TryReadResourceDiagnostics(out snapshot) && snapshot.FrameSequence == sequence &&
                    snapshot.PresentedSequence == sequence && snapshot.RetiredPresentSequence == sequence &&
                    snapshot.CompletedFence >= snapshot.PresentFence, token).ConfigureAwait(false);
            }
            catch (TimeoutException error)
            {
                throw new TimeoutException($"Dense {selector}, attempted frame {frame}, complete frames {observed}, " +
                    $"sequence {sequence}, generation {_published.Generation}, renderer {renderer.Read()}, " +
                    $"diagnostics {renderer.ReadDiagnostics()}, terrain {terrain.Statistics}, props {props.ReadStatistics()}.", error);
            }
            Drain(terrain);
            var rendered = renderer.Read();
            if (rendered.AppliedWidth != 1920 || rendered.AppliedHeight != 1080)
                throw new InvalidOperationException("Dense qualification lost its 1920x1080 render size.");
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
            bool complete = statistics.Instances == Wp16CookedScene.Instances && statistics.DeferredCells == 0 &&
                near is { Draws: 1, Instances: 1000, IndicesPerInstance: 7488 } &&
                far is { Draws: 1, Instances: 1000, IndicesPerInstance: 1488 };
            if (!complete)
            {
                if (observed != 0 || frame >= 120)
                    throw new InvalidOperationException($"Dense native counts are incomplete: {statistics}, near={near}, far={far}.");
                continue;
            }
            observed++;
            if (observed <= 60)
                continue;
            if (statistics.PayloadBytes != 0)
                throw new InvalidOperationException("Camera-only dense frames uploaded mesh or instance payload.");
            if (observed == 61 && captureDirectory is not null)
            {
                string capturePath = Path.Combine(captureDirectory, $"{selector}-dense-first.bmp");
                if (File.Exists(capturePath))
                    throw new InvalidOperationException("Dense capture already exists; choose a fresh capture directory.");
                await Task.Delay(50, token).ConfigureAwait(false);
                captureWindow!.RequireUnobstructed(rendered.AppliedWidth, rendered.AppliedHeight);
                var capture = SkyPixels.Capture(rendered.AppliedWidth, rendered.AppliedHeight, clientSurface: true);
                if (capture.Width != 1920 || capture.Height != 1080)
                    throw new InvalidOperationException("Dense capture must cover the physical 1920x1080 client.");
                capture.SaveBmp(capturePath);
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
                selector, frame = observed - 60, sequence, width = rendered.AppliedWidth, height = rendered.AppliedHeight,
                submittedAfterCulling = statistics.Instances, grass = Wp16CookedScene.Grass,
                boulderNear = near.Instances, boulderFar = far.Instances, construction = 1,
                boulderDraws = near.Draws + far.Draws, statistics.Draws, statistics.UploadBytes,
                statistics.PayloadBytes, statistics.MetadataBytes, statistics.NativeBytes,
                livePropBacking = balance.LiveBytes, retainedPropBacking = balance.RetainedBytes,
            }));
            if (observed == 60 + Wp16CookedScene.MeasuredFrames)
                break;
        }
        if (observed != 60 + Wp16CookedScene.MeasuredFrames)
            throw new InvalidOperationException("Dense qualification did not collect its complete frame denominator.");
        using var publication = terrain.TryRead();
        if (publication?.Info != originalPublication || _published != originalPublication || _environmentTick != environmentTick)
            throw new InvalidOperationException("Dense camera-only diagnostic changed the environment clock or terrain publication.");
        Console.WriteLine("WP16 DENSE SUMMARY " + JsonSerializer.Serialize(new
        {
            selector, measuredFrames = Wp16CookedScene.MeasuredFrames, warmupFrames = 60,
            submittedAfterCulling = Wp16CookedScene.Instances, peakUpload, peakNative, peakBacking, peakDraws,
            boulderNearSha256 = OrbitDemoPreset.BoulderDigest(0), boulderFarSha256 = OrbitDemoPreset.BoulderDigest(1),
            completeReferenceAcceptance = false,
            unverified = Wp16CookedScene.Unverified,
        }));
    }
}
