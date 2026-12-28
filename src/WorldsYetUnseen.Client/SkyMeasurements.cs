using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

// Opt-in qualification instrumentation. Its private engine binding fails closed
// when a package does not contain the exact owner-thread measurement hooks.
internal sealed partial class SkyMeasurements
{
    private const int PreviewAbiVersion = 1;
    private static readonly string? Mode = Environment.GetEnvironmentVariable("WYU_PACKAGE_G_MEASURE");
    private static readonly ConditionalWeakTable<D3D12Renderer, SkyMeasurements> Owners = new();
    private static readonly Lazy<string> EngineHash = new(() =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(D3D12Renderer).Assembly.Location))));
    private static int _nextOwner;
    private static Handoff? _pendingHandoff;
    private readonly D3D12Renderer _renderer;
    private Func<ulong, CancellationToken, ValueTask<RendererSnapshot>>? _presentationWait;
    private readonly int _owner = Interlocked.Increment(ref _nextOwner);
    private readonly Handoff? _handoff = _pendingHandoff;
    private MeasurementWindow? _window;
    private long _firstPresent;
    private static readonly bool GpuPassBreakdownEnabled =
        Environment.GetEnvironmentVariable("WYU_SKY_GPU_PASS_BREAKDOWN") == "1";
    private static readonly bool GpuComputeBreakdownEnabled =
        Environment.GetEnvironmentVariable("WYU_SKY_GPU_STAGE_BREAKDOWN") == "1";
    private bool _lookupPrototype;
    private bool _lookupResourceReuse;
    private const int RouteCapacity = 8192;
    internal static bool RouteGpuEnabled { get; } = Enabled &&
        Environment.GetEnvironmentVariable("WYU_SKY_ROUTE_GPU") == "1";
    private static readonly JsonSerializerOptions RouteJson = new() { IncludeFields = true };
    private readonly Lock _routeGate = new();
    private readonly RouteReceipt[]? _routeReceipts = RouteGpuEnabled ? new RouteReceipt[RouteCapacity] : null;
    private int _routeCount;
    private int _routeDuplicates;
    private const int RouteDuplicateCapacity = 1024;
    private readonly RouteDuplicate[]? _routeDuplicateReceipts = RouteGpuEnabled ? new RouteDuplicate[RouteDuplicateCapacity] : null;
    private int _routeDuplicatesExported;

    internal static void RegisterRoute(D3D12Renderer renderer, ulong sequence, string phase, ulong tick,
        in VolumeCamera camera, RenderScene? scene, bool far, bool scripted)
    {
        if (!RouteGpuEnabled)
            return;
        if (!scripted)
            throw new InvalidOperationException("Route GPU evidence requires the scripted serial flight.");
        var observer = Owners.GetValue(renderer, _ => throw Mismatch());
        // Hash the unmasked production camera, so sky on/off have the same input
        // identity. Explicit fields avoid serializing any mutable renderer state.
        var canonical = new { tick, far, camera.View, camera.Position, camera.Forward, camera.Up,
            camera.FieldOfView, camera.NearPlane, camera.FarPlane, camera.Tint, camera.ClearColor,
            camera.Fog, camera.Sunlight, camera.Sky, camera.TerrainShadows, scene };
        var identity = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(canonical, RouteJson)));
        lock (observer._routeGate)
        {
            if (observer._routeCount == RouteCapacity ||
                observer._routeCount > 0 && observer._routeReceipts![observer._routeCount - 1].Sequence >= sequence)
                throw new InvalidOperationException("Route GPU sequence capacity/order violated; evidence is incomplete.");
            observer._routeReceipts![observer._routeCount++] = new()
            {
                Sequence = sequence, Phase = phase, Tick = tick, Far = far, Identity = identity,
                RegisteredQpc = Stopwatch.GetTimestamp(),
            };
        }
    }

    private void ObserveRoute(ulong sequence, ulong fence, bool gpu, double a, double b, long allocated, bool hasSky)
    {
        if (_routeReceipts is null)
            return;
        lock (_routeGate)
        {
            int first = 0, last = _routeCount - 1;
            while (first <= last)
            {
                int middle = first + (last - first) / 2;
                ref var receipt = ref _routeReceipts[middle];
                if (receipt.Sequence < sequence) { first = middle + 1; continue; }
                if (receipt.Sequence > sequence) { last = middle - 1; continue; }
                if (gpu ? receipt.HasGpu : receipt.HasRecord)
                {
                    if (_routeDuplicates == RouteDuplicateCapacity)
                        throw new InvalidOperationException("Route duplicate receipt capacity exhausted; evidence is incomplete.");
                    _routeDuplicateReceipts![_routeDuplicates++] = new(sequence, fence, gpu,
                        Stopwatch.GetTimestamp(), a, b, allocated, hasSky, receipt.Phase, receipt.Tick, receipt.Identity,
                        gpu ? receipt.GpuFence : receipt.RecordFence, gpu ? receipt.GpuQpc : receipt.RecordQpc);
                    return;
                }
                if (gpu)
                {
                    receipt.HasGpu = true;
                    receipt.GpuFence = fence;
                    receipt.GpuQpc = Stopwatch.GetTimestamp();
                    receipt.FrameMicroseconds = a;
                    receipt.SkyMicroseconds = b;
                    receipt.HasSky = hasSky;
                }
                else
                {
                    receipt.HasRecord = true;
                    receipt.RecordFence = fence;
                    receipt.RecordQpc = Stopwatch.GetTimestamp();
                    receipt.RecordMicroseconds = a;
                    receipt.Draws = (int)b;
                    receipt.AllocatedBytes = allocated;
                }
                return;
            }
        }
    }

    private void FlushRouteEvidence()
    {
        if (_routeReceipts is null)
            return;
        RouteReceipt[] snapshot;
        RouteDuplicate[] duplicateSnapshot;
        int duplicates;
        lock (_routeGate)
        {
            snapshot = _routeReceipts.AsSpan(0, _routeCount).ToArray();
            duplicates = _routeDuplicates;
            duplicateSnapshot = _routeDuplicateReceipts!.AsSpan(_routeDuplicatesExported,
                _routeDuplicates - _routeDuplicatesExported).ToArray();
            _routeDuplicatesExported = _routeDuplicates;
            for (int i = 0; i < _routeCount; i++)
            {
                ref var receipt = ref _routeReceipts[i];
                receipt.RegisteredExported = true;
                receipt.RecordExported |= receipt.HasRecord;
                receipt.GpuExported |= receipt.HasGpu;
            }
        }
        // The native hooks only mutate bounded storage. Serialize this snapshot
        // outside their lock and only at existing evidence-flush boundaries.
        foreach (var receipt in snapshot)
        {
            if (!receipt.RegisteredExported)
                Write(new { kind = "route-frame", owner = _owner, sequence = receipt.Sequence,
                    phase = receipt.Phase, tick = receipt.Tick, far = receipt.Far, identity = receipt.Identity,
                    registeredQpc = receipt.RegisteredQpc });
            if (receipt.HasRecord && !receipt.RecordExported)
                Write(new { kind = "route-record", owner = _owner, sequence = receipt.Sequence,
                    phase = receipt.Phase, tick = receipt.Tick, identity = receipt.Identity,
                    fence = receipt.RecordFence, observedQpc = receipt.RecordQpc,
                    recordMicroseconds = receipt.RecordMicroseconds, allocatedBytes = receipt.AllocatedBytes, draws = receipt.Draws });
            if (receipt.HasGpu && !receipt.GpuExported)
                Write(new { kind = "route-gpu", owner = _owner, sequence = receipt.Sequence,
                    phase = receipt.Phase, tick = receipt.Tick, identity = receipt.Identity,
                    fence = receipt.GpuFence, observedQpc = receipt.GpuQpc,
                    frameMicroseconds = receipt.FrameMicroseconds, skyMicroseconds = receipt.SkyMicroseconds, hasSky = receipt.HasSky });
        }
        // Preserve repeated callbacks verbatim beside the first receipt. A new
        // fence may be a real redraw; the payload makes that distinction testable.
        foreach (var receipt in duplicateSnapshot)
            Write(new { kind = "route-duplicate", owner = _owner, sequence = receipt.Sequence,
                phase = receipt.Phase, tick = receipt.Tick, identity = receipt.Identity,
                callback = receipt.Gpu ? "route-gpu" : "route-record", fence = receipt.Fence,
                observedQpc = receipt.Qpc, originalFence = receipt.OriginalFence, originalObservedQpc = receipt.OriginalQpc,
                frameMicroseconds = receipt.Gpu ? (double?)receipt.A : null,
                skyMicroseconds = receipt.Gpu ? (double?)receipt.B : null,
                hasSky = receipt.Gpu ? (bool?)receipt.HasSky : null,
                recordMicroseconds = receipt.Gpu ? null : (double?)receipt.A,
                draws = receipt.Gpu ? null : (int?)receipt.B,
                allocatedBytes = receipt.Gpu ? null : (long?)receipt.Allocated });
        var missingRecord = snapshot.Where(r => !r.HasRecord).Select(r => r.Sequence).ToArray();
        var missingGpu = snapshot.Where(r => !r.HasGpu).Select(r => r.Sequence).ToArray();
        var fenceMismatches = snapshot.Where(r => r.HasRecord && r.HasGpu && r.RecordFence != r.GpuFence)
            .Select(r => r.Sequence).ToArray();
        bool stopped = _renderer.Read().Lifecycle == RendererLifecycle.Stopped;
        Write(new { kind = "route-inventory", owner = _owner, frequency = Stopwatch.Frequency,
            registered = snapshot.Length, recorded = snapshot.Length - missingRecord.Length,
            retired = snapshot.Length - missingGpu.Length, duplicates, missingRecord, missingGpu, fenceMismatches,
            ownerStopped = stopped,
            status = !stopped ? "COLLECTING" : missingRecord.Length + missingGpu.Length + fenceMismatches.Length + duplicates == 0
                ? "COMPLETE" : "INCOMPLETE" });
    }

    private readonly record struct RouteDuplicate(ulong Sequence, ulong Fence, bool Gpu, long Qpc,
        double A, double B, long Allocated, bool HasSky, string? Phase, ulong Tick, string? Identity,
        ulong OriginalFence, long OriginalQpc);

    private struct RouteReceipt
    {
        internal ulong Sequence, Tick, RecordFence, GpuFence;
        internal string? Phase, Identity;
        internal long RegisteredQpc, RecordQpc, GpuQpc, AllocatedBytes;
        internal double RecordMicroseconds, FrameMicroseconds, SkyMicroseconds;
        internal int Draws;
        internal bool Far, HasRecord, HasGpu, HasSky, RegisteredExported, RecordExported, GpuExported;
    }

    private SkyMeasurements(D3D12Renderer renderer)
    {
        _renderer = renderer;
        _nativeTiming = SkyTimingReceipts.Current;
        _nativeTiming?.Register(this, _owner);
    }

    internal static bool Enabled => ReferenceDaylight.PreviewEnabled && (Mode is "off" or "on");
    internal static bool Smoke => Environment.GetEnvironmentVariable("WYU_SKY_MEASURE_SMOKE") == "1";
    internal static bool CollectPhases => Enabled && Environment.GetEnvironmentVariable("WYU_SKY_MEASURE_PHASES") == "1";
    /// <summary>Measures the scripted flight with clouds, aurora and ground fog instead of the bare sky.</summary>
    internal static VolumeAuroraOptions? Effects => Enabled && !OrbitCombined &&
        Environment.GetEnvironmentVariable("WYU_SKY_MEASURE_EFFECTS") == "1"
            ? new(PreviewActivity: 1, PreviewClouds: true, PreviewGroundFog: true) : null;
    internal static int Warmup => Smoke ? 4 : 40;
    internal static int Samples => Smoke ? 8 : 400;
    internal static string Composition => Environment.GetEnvironmentVariable("WYU_SKY_MEASURE_COMPOSITION") ?? "far-horizon";
    internal static bool OrbitCombined => Composition == "orbit-combined";

    internal static VolumeCamera Submit(VolumeCamera camera) => Enabled && Mode == "off" ? camera with { Sky = null } : camera;
    internal static RenderFrame Submit(RenderFrame frame) => Enabled && Mode == "off" ? frame with { Sky = null } : frame;

    // Paired arms may compare two catalogues. The phase event names the catalogue, so the camera identity leaves it out.
    internal static RenderSky? ComparableSky(RenderSky? sky) => sky is { Celestial: { } celestial } value
        ? value with { Celestial = celestial with { Catalogue = RenderCelestialCatalogue.BrightStarsJ2000V1 } } : sky;

    internal static void RequirePreviewRenderer()
    {
        var device = typeof(D3D12Renderer).Assembly.GetType("Groundwork.Rendering.D3D12.GpuDevice");
        if (device is null || FindPreviewMode(device)?.GetGetMethod(nonPublic: true)?.ReturnType != typeof(bool) ||
            !HasPreviewAbi(device) || !HasPreviewAbi(typeof(RenderMesh)) || !DesktopSmoke.HasPreviewObjectDiagnostics)
            throw new InvalidOperationException("Twilight Preview requires the matching Groundwork Preview renderer.");
    }

    private static bool HasPreviewAbi(Type owner)
    {
        var stamp = owner.GetField("TwilightPreviewAbiVersion",
            BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly);
        return stamp is { IsLiteral: true } && stamp.GetRawConstantValue() is int version && version == PreviewAbiVersion;
    }

    private static PropertyInfo? FindPreviewMode(Type device) =>
        device.GetProperty("TwilightPreviewEnabledForTests", BindingFlags.NonPublic | BindingFlags.Instance);

    internal static void Attach(D3D12Renderer renderer)
    {
        if (!Enabled)
            return;
        if (Composition is not ("far-horizon" or "orbit-combined"))
            throw new InvalidOperationException("Unknown sky measurement composition.");
        if (Environment.GetEnvironmentVariable("WYU_R09_LATENCY") == "1")
            throw new InvalidOperationException("Sky and R09 qualification hooks must run separately; combined pressure is not qualified by this route.");
        if (OrbitCombined && (Environment.GetEnvironmentVariable("WYU_ORBIT_DEMO_SMOKE") != "1" ||
            Environment.GetEnvironmentVariable("WYU_ORBIT_PBR") != "on" ||
            Environment.GetEnvironmentVariable("WYU_ORBIT_BOULDER") != "on" ||
            Environment.GetEnvironmentVariable("WYU_WP15") != "on" ||
            Environment.GetEnvironmentVariable("WYU_WP16") != "on" ||
            Environment.GetEnvironmentVariable("WYU_WP16_SMOKE") != "1"))
            throw new InvalidOperationException("Orbit-combined sky measurement requires the Orbit preset, PBR, boulder and WP15/WP16 in both variants.");
        if (!OrbitCombined && (Environment.GetEnvironmentVariable("WYU_ORBIT_DEMO_SMOKE") == "1" ||
            Environment.GetEnvironmentVariable("WYU_WP15") == "on" ||
            Environment.GetEnvironmentVariable("WYU_WP16_SMOKE") == "1"))
            throw new InvalidOperationException("Far-horizon sky measurement cannot silently include Orbit, WP15 or props.");
        if (!ReferenceSky.Enabled || !BiomeMeasurements.UseBiomes || Environment.GetEnvironmentVariable("WYU_PACKAGE_E") != "on")
            throw new InvalidOperationException("Sky measurement requires canonical G cameras and Packages B/E enabled.");
        var type = typeof(D3D12Renderer);
        var assembly = type.Assembly;
        var hooksType = assembly.GetType("Groundwork.Rendering.D3D12.GpuRetirementTestHooks") ?? throw Mismatch();
        var schema = hooksType.GetField("SkyQualificationHookSchemaVersion", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
        if (schema?.GetRawConstantValue() is not int version || version != 2)
            throw Mismatch();
        var gpuType = assembly.GetType("Groundwork.Rendering.D3D12.GpuDevice") ?? throw Mismatch();
        var field = type.GetField("_retirementHooks", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        if (field is null || !field.IsInitOnly || field.FieldType != hooksType || field.GetValue(renderer) is not null)
            throw Mismatch();
        var constructors = hooksType.GetConstructors();
        if (constructors.Length != 1)
            throw Mismatch();
        var constructor = constructors[0];
        var parameters = constructor.GetParameters();
        if (parameters.Any(parameter => !parameter.HasDefaultValue || parameter.DefaultValue is not null))
            throw Mismatch();
        var observer = new SkyMeasurements(renderer);
        var presentationWait = type.GetMethod("WaitForPresentedAsync", [typeof(ulong), typeof(CancellationToken)]) ?? throw Mismatch();
        observer._presentationWait = presentationWait.CreateDelegate<Func<ulong, CancellationToken, ValueTask<RendererSnapshot>>>(renderer);
        var arguments = new object?[parameters.Length];
        Action<object> initialized = observer.Initialize;
        Bind("AfterDeviceInitialize", Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(gpuType), initialized.Target, initialized.Method));
        Bind("AfterSkyTimingRetired", (Action<ulong, ulong, double, double, bool>)observer.Retired);
        Bind("AfterSkyRecordMeasured", (Action<ulong, ulong, double, long, int>)observer.Recorded);
        Bind("AfterSuccessfulPresent", (Action<ulong, long>)observer.Presented);
        if (SkyHandoffDiagnostics.Enabled)
        {
            Bind("AfterSkyPipelineReady", (Action<long, long, bool>)observer.PipelineReady);
            Bind("AfterSkyTimingDetailsRetired", (Action<ulong, ulong, ulong, ulong, ulong, ulong, ulong>)observer.TimingDetails);
            Bind("AfterSkyClockCalibration", (Action<ulong, ulong, ulong>)observer.ClockCalibration);
            if (GpuPassBreakdownEnabled)
            {
                Bind("AfterSkyPrepassTimingRetired", (Action<ulong, ulong, double, double, double>)observer.PrepassTiming);
                Bind("AfterSkyGpuPassDetailsRetired", (Action<ulong, ulong, ulong, ulong, ulong, ulong>)observer.GpuPassDetails);
            }
            if (Environment.GetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE") == "1")
            {
                Bind("AfterSkyLookupGpuTimingRetired", (Action<ulong, ulong, double, double>)observer.LookupGpuTiming);
                Bind("AfterSkyLookupRecordMeasured", (Action<ulong, ulong, double, double>)observer.LookupRecordTiming);
                Bind("AfterSkyLookupPreparationStage", (Action<string, long, long, bool>)observer.LookupPreparationStage);
            }
        }
        var hooks = constructor.Invoke(arguments);
        if (GpuComputeBreakdownEnabled)
        {
            if (!SkyHandoffDiagnostics.Enabled || !GpuPassBreakdownEnabled)
                throw Mismatch();
            var property = hooksType.GetProperty("AfterSkyComputeDetailsRetired",
                BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            if (property?.PropertyType != typeof(Action<ulong, ulong, ulong, ulong, ulong, ulong>) || !property.CanWrite)
                throw Mismatch();
            property.SetValue(hooks, (Action<ulong, ulong, ulong, ulong, ulong, ulong>)observer.GpuComputeDetails);
        }
        field.SetValue(renderer, hooks);
        Owners.Add(renderer, observer);
        RegisterEvidenceOwner(observer);
        observer.Buffer(new(EventKind.Owner, "startup", 0, 0, Stopwatch.GetTimestamp()));

        void Bind(string name, Delegate callback)
        {
            var index = Array.FindIndex(parameters, parameter => parameter.Name == name);
            if (index < 0 || parameters[index].ParameterType != callback.GetType())
                throw Mismatch();
            arguments[index] = callback;
        }
    }

    private void Initialize(object device)
    {
        SkyHandoffDiagnostics.Mark("gpu-device-initialized");
        if (Enabled && FindPreviewMode(device.GetType())?.GetValue(device) is not true)
            throw Mismatch();
        var requested = Environment.GetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_PROTOTYPE") == "1";
        var enabled = device.GetType().GetProperty("SkyLookupPrototypeEnabledForTests",
            BindingFlags.NonPublic | BindingFlags.Instance);
        if (enabled is null)
        {
            if (requested)
                throw Mismatch();
        }
        else if (enabled.PropertyType != typeof(bool) || enabled.GetValue(device) is not bool actual || actual != requested)
            throw Mismatch();
        _lookupPrototype = requested;
        var reuseRequested = Environment.GetEnvironmentVariable("GROUNDWORK_SKY_LOOKUP_REUSE_RESOURCES") == "1";
        var reuseEnabled = device.GetType().GetProperty("SkyLookupResourceReuseEnabledForTests",
            BindingFlags.NonPublic | BindingFlags.Instance);
        if (reuseEnabled is null)
        {
            if (reuseRequested)
                throw Mismatch();
        }
        else if (reuseEnabled.PropertyType != typeof(bool) || reuseEnabled.GetValue(device) is not bool actualReuse ||
            actualReuse != reuseRequested)
            throw Mismatch();
        _lookupResourceReuse = reuseRequested;
        // Full-frame measurement uses the typed asynchronous trace; never enable the serialized legacy GPU timer.
        if (FullFrameReceipts.Current is not null) return;
        var enable = device.GetType().GetMethod("EnableSkyTimingForTests", BindingFlags.NonPublic | BindingFlags.Instance,
            Type.EmptyTypes) ?? throw Mismatch();
        enable.Invoke(device, null);
    }

    private void Retired(ulong sequence, ulong fence, double frameMicroseconds, double skyMicroseconds, bool hasSky)
    {
        ObserveRoute(sequence, fence, true, frameMicroseconds, skyMicroseconds, 0, hasSky);
        var window = Volatile.Read(ref _window);
        if (window is not null && sequence >= window.First && sequence <= window.Last)
            Buffer(new(EventKind.Gpu, window.Phase, sequence, fence, Stopwatch.GetTimestamp(),
                frameMicroseconds, skyMicroseconds, 0, hasSky));
    }

    private void Recorded(ulong sequence, ulong fence, double recordMicroseconds, long allocatedBytes, int draws)
    {
        ObserveRoute(sequence, fence, false, recordMicroseconds, draws, allocatedBytes, false);
        var window = Volatile.Read(ref _window);
        if (window is not null && sequence >= window.First && sequence <= window.Last)
            Buffer(new(EventKind.Record, window.Phase, sequence, fence, Stopwatch.GetTimestamp(),
                recordMicroseconds, draws, allocatedBytes));
    }

    private void Presented(ulong fence, long timestamp)
    {
        CaptureTimingPresent(fence, timestamp);
        if (_handoff is not { } handoff || Volatile.Read(ref _firstPresent) != 0)
            return;
        if (!_renderer.TryReadResourceDiagnostics(out var snapshot) || snapshot.PresentFence != fence ||
            snapshot.PresentTimestamp != timestamp || snapshot.FrameSequence != snapshot.PresentedSequence)
            throw new InvalidOperationException("The native sky Present event does not match its resource snapshot.");
        if (snapshot.PresentedSequence == 0)
        {
            // A startup clear has no submitted view. The first nonzero sequence
            // on this new renderer owner is the requested mask/content view.
            Buffer(new(EventKind.UnboundPresent, "startup", 0, fence, timestamp));
            return;
        }
        if (Interlocked.CompareExchange(ref _firstPresent, timestamp, 0) != 0)
            return;
        SkyHandoffDiagnostics.Complete(_owner, snapshot.PresentedSequence, fence, timestamp);
        Write(new { kind = "handoff", owner = _owner, direction = handoff.Direction,
            start = handoff.Start, end = timestamp, fence, sequence = snapshot.PresentedSequence,
            sourceFrameSequence = snapshot.FrameSequence, frequency = Stopwatch.Frequency });
        FlushEvents();
    }

    internal static void BeginHandoff(string direction)
    {
        if (Enabled)
        {
            SkyHandoffDiagnostics.Prepare();
            FlushBeforeHandoff();
            var started = Stopwatch.GetTimestamp();
            _pendingHandoff = new(direction, started);
            SkyHandoffDiagnostics.Begin(direction, started);
        }
    }

    internal static void BeginPhase(D3D12Renderer renderer, string phase, ulong first, ulong last, string identity,
        ReadOnlySpan<byte> canonicalInputs)
    {
        var observer = Owners.GetValue(renderer, _ => throw Mismatch());
        Volatile.Write(ref observer._window, new(phase, first, last));
        var size = renderer.Read();
        if (!Smoke && (size.AppliedWidth != 1920 || size.AppliedHeight != 1080))
            throw new InvalidOperationException("Full sky measurements require a 1920x1080 render extent.");
        Write(new { kind = "phase", owner = observer._owner, phase, first, last, identity,
            width = size.AppliedWidth, height = size.AppliedHeight, composition = Composition });
        if (GpuPassBreakdownEnabled)
            Write(new { kind = "phase-input", owner = observer._owner, phase, identity,
                canonicalBase64 = Convert.ToBase64String(canonicalInputs) });
        if (SkyHandoffDiagnostics.Enabled)
            Write(new { kind = "clock-anchor", owner = observer._owner, phase,
                qpc = Stopwatch.GetTimestamp(), frequency = Stopwatch.Frequency, utc = DateTime.UtcNow.ToString("O") });
    }

    internal static void Prepared(D3D12Renderer renderer, ulong sequence, double microseconds, long allocatedBytes)
    {
        var observer = Owners.GetValue(renderer, _ => throw Mismatch());
        var window = Volatile.Read(ref observer._window);
        if (window is not null && sequence >= window.First && sequence <= window.Last)
            observer.Buffer(new(EventKind.Prepare, window.Phase, sequence, 0, Stopwatch.GetTimestamp(),
                microseconds, 0, allocatedBytes));
    }

    internal static ValueTask<RendererSnapshot> WaitForPresentedAsync(D3D12Renderer renderer, ulong sequence, CancellationToken token)
    {
        var observer = Owners.GetValue(renderer, _ => throw Mismatch());
        return AwaitPresentationAsync(observer._presentationWait ?? throw Mismatch(), sequence, TimeSpan.FromSeconds(30), token);
    }

    internal static async ValueTask<RendererSnapshot> AwaitPresentationAsync(
        Func<ulong, CancellationToken, ValueTask<RendererSnapshot>> wait, ulong sequence, TimeSpan deadline, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var underlyingCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pending = wait(sequence, underlyingCancellation.Token);
        RendererSnapshot state;
        try
        {
            state = pending.IsCompletedSuccessfully ? pending.Result :
                await pending.AsTask().WaitAsync(deadline, token).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is TimeoutException || failure is OperationCanceledException && token.IsCancellationRequested)
        {
            try { underlyingCancellation.Cancel(); }
            catch (Exception error)
            {
                try { Console.Error.WriteLine("Presentation waiter cancellation also failed: " + error); }
                catch { /* Retain the original wait failure. */ }
            }
            throw;
        }
        if (state.FirstFault is not null || state.Lifecycle != RendererLifecycle.Running)
            throw new InvalidOperationException($"Terrain renderer failed ({state}).");
        if (state.LastPresentedSequence < sequence)
            throw new InvalidOperationException("Presentation acknowledgement did not reach the requested sequence.");
        return state;
    }

    internal static void Write(object value) => Console.WriteLine("PACKAGE G MEASURE " + JsonSerializer.Serialize(value));

    internal static void WriteMeshUploadObservation(D3D12Renderer renderer,in D3D12ResourceSnapshot resources,
        string phase,long captureQpc,string boundary="retired-resource-export")
    {
        // BeginPhase/WaitForPresented require this CWT observer already. Never manufacture a GPU owner
        // or throw a new ordinary-flow exception if the optional observer is absent; absence is not zero.
        if(!Enabled||!Owners.TryGetValue(renderer,out var observer)||observer._owner<=0)return;
        var mesh=MeshUploadObservationCapture.FromSnapshot(in resources,true,phase+"/"+boundary,
            "sky-measurement-observer",(ulong)observer._owner,captureQpc);
        Console.WriteLine(System.Text.Encoding.UTF8.GetString(MeshUploadObservationContract.WriteSky(mesh)));
    }

    // True means no further boundary work is needed. A disabled/missing optional observer emits no row,
    // never a fabricated zero. Keep the full snapshot inside this synchronous helper, not across an await.
    internal static bool WriteMeshUploadStartIfReady(D3D12Renderer renderer,ulong sequence,string phase)
    {
        if(!Enabled||!Owners.TryGetValue(renderer,out var observer)||observer._owner<=0)return true;
        if(!renderer.TryReadResourceDiagnostics(out var resources)||resources.FrameSequence!=sequence||
            resources.PresentedSequence!=sequence)return false;
        WriteMeshUploadObservation(renderer,in resources,phase,Stopwatch.GetTimestamp(),"warmup-presented-boundary");
        return true;
    }

    private static InvalidOperationException Mismatch() => new("The pinned Groundwork engine does not expose the expected sky measurement hook schema.");
    private sealed record MeasurementWindow(string Phase, ulong First, ulong Last);
    private sealed record Handoff(string Direction, long Start);
}

internal sealed partial class VolumeExploration
{
    private static readonly JsonSerializerOptions SkyMeasurementJson = new() { IncludeFields = true };
    // A low view keeps terrain, fog and the galactic band in one measured frame.
    private void AimAtGalacticPlane(PlanetWalkState player)
    {
        (_yaw, _pitch) = (0, 0);
        var (tangent, up) = WalkingView(player.Position, player.Heading);
        var target = ReferenceNightSky.GalacticPlaneView(up, _previewTime ?? _environmentTick, 0.44f);
        _yaw = MathF.Atan2(System.Numerics.Vector3.Dot(target, System.Numerics.Vector3.Cross(tangent, up)),
            System.Numerics.Vector3.Dot(target, tangent));
        _pitch = MathF.Asin(Math.Clamp(System.Numerics.Vector3.Dot(target, up), -1, 1));
    }

    private async Task MeasureSkyPhaseAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        VolumeCamera camera, string phase, bool far, ulong tick, CancellationToken token, bool texturedOrbit = false)
    {
        Exception? primaryFailure = null;
        try
        {
            await MeasureSkyPhaseCoreAsync(terrain, renderer, camera, phase, far, tick, token, texturedOrbit).ConfigureAwait(false);
        }
        catch (Exception error) { primaryFailure = error; throw; }
        finally
        {
            try { SkyMeasurements.Flush(renderer); }
            catch (Exception error) when (primaryFailure is not null)
            {
                try { Console.Error.WriteLine("Sky evidence flush also failed: " + error); }
                catch { /* Keep the original measurement failure. */ }
            }
        }
    }

    private async Task MeasureSkyPhaseCoreAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        VolumeCamera camera, string phase, bool far, ulong tick, CancellationToken token, bool texturedOrbit = false)
    {
        if (!SkyMeasurements.CollectPhases)
            return;
        if (SkyMeasurements.OrbitCombined && (!orbitDemo || OrbitMaterialHost is null || !far && Props is null || far && !texturedOrbit))
            throw new InvalidOperationException("Orbit-combined measurement requires the production Orbit material/prop route, without a base-color fallback.");
        var referencePhase = FullFrameReceipts.ReferenceSamplesFor(phase);
        var warmup = referencePhase ? 256 : SkyMeasurements.Warmup;
        var samples = referencePhase ? 2000 : SkyMeasurements.Samples;
        var supplied = camera;
        var suppliedNear = supplied.Sunlight.HasValue ? supplied :
            ApplySunlight(supplied, FlightPresentationClock((tick, 0), _previewTime).Tick, 0);
        var expected = !far || texturedOrbit ? suppliedNear : orbitDemo && suppliedNear.Sunlight is { } suppliedSun
            ? supplied with { Tint = ReferenceSunlight.GlobeTint(supplied.Position, suppliedSun) } : supplied;
        // Production cameras start with neutral environment fields. Preserve the
        // fixed pose/projection while rebuilding exactly the synchronous weather,
        // sky and sunlight chain; never include await/logging in its CPU interval.
        var baseCamera = camera with { Tint = System.Numerics.Vector4.One, ClearColor = Sky,
            Fog = null, Sky = null, Sunlight = null, TerrainShadows = false };
        var sampleTick = tick;
        camera = PrepareCamera();
        if (camera != expected)
            throw new InvalidOperationException("The held preparation does not reproduce the production atmosphere camera.");
        var movingCamera = Environment.GetEnvironmentVariable("WYU_SKY_MOVING_CAMERA") == "1";
        var dynamicInputs = Environment.GetEnvironmentVariable("WYU_SKY_DYNAMIC_INPUTS") == "1";
        var initialBaseCamera = baseCamera;
        var canonicalScene = far ? ProceduralGlobe.Frame(1, camera).Scene : null;
        var canonical = new { seed = Descriptor.Seed, tick, camera.Position, camera.Forward, camera.Up,
            camera.FieldOfView, camera.NearPlane, camera.FarPlane, camera.Tint, camera.ClearColor, camera.Fog,
            camera.Sunlight, Sky = SkyMeasurements.ComparableSky(camera.Sky), camera.TerrainShadows, camera.View.Frame, scene = canonicalScene,
            revision = _published.TerrainRevision, profile = ReferenceSky.Profile,
            composition = SkyMeasurements.Composition, orbitDemo, texturedOrbit,
            pbr = SkyMeasurements.OrbitCombined && OrbitDemoPreset.PbrEnabled,
            boulder = SkyMeasurements.OrbitCombined && OrbitDemoPreset.BoulderEnabled,
            wp15 = ReferenceSunlight.Enabled, props = Props is not null, movingCamera, dynamicInputs,
            motionPolicy = "radial-4m-tick1-yaw0005-v1" };
        var bytes = referencePhase && phase == "orbit"
            ? JsonSerializer.SerializeToUtf8Bytes(new { canonical, protocol = "full-frame-reference-orbit-v1", warmup, samples, retirement = 1 }, SkyMeasurementJson)
            : referencePhase
                ? JsonSerializer.SerializeToUtf8Bytes(new { canonical, protocol = "full-frame-reference-phase-v1", phase, warmup, samples, retirement = 1 }, SkyMeasurementJson)
                : JsonSerializer.SerializeToUtf8Bytes(canonical, SkyMeasurementJson);
        var identity = Convert.ToHexString(SHA256.HashData(bytes));
        var count = checked(warmup + samples);
        if (SkyMeasurements.OrbitCombined)
        {
            // Six maps each need at most coarse/fine copy turns and one final
            // retry observation. Each submitted frame awaits native presentation;
            // the measurement device also retires prior work before query reuse.
            // This is a bounded preparation attempt, not a relaxed sample window.
            var preparationFirst = _sequence + 1;
            var preparationFrames = 0;
            while (true)
            {
                var textures = renderer.ReadTextureDiagnostics();
                if (OrbitMaterialHost?.MaterialsResident(renderer, far ? null : camera.View) == true &&
                    textures.UploadedBytes > 0 && textures.StagingBytes == 0)
                    break;
                if (preparationFrames == OrbitTerrainMaterials.MaximumPreparationFrames)
                    throw new InvalidOperationException($"Orbit texture preparation did not settle after {preparationFrames} acknowledged frames: " +
                        $"uploaded={textures.UploadedBytes}, staging={textures.StagingBytes}.");
                var hostFrameBegin = FullFrameReceipts.Begin();
                await PresentHeldAsync(PrepareCamera(), measurePreparation: false, hostBeginQpc: hostFrameBegin).ConfigureAwait(false);
                preparationFrames++;
            }
            var settled = renderer.ReadTextureDiagnostics();
            SkyMeasurements.Write(new { kind = "texture-preparation", phase, composition = SkyMeasurements.Composition,
                first = preparationFirst, last = _sequence, frames = preparationFrames,
                maximumFrames = OrbitTerrainMaterials.MaximumPreparationFrames,
                targetCount = OrbitTerrainMaterials.MapCount, allTargetsResident = true,
                settled.UploadedBytes, settled.StagingBytes });
        }
        var first = _sequence + 1;
        FullFrameReceipts.Current?.DeclarePhase(phase, first, warmup, samples, 1, identity, volumeCamera: !far);
        SkyMeasurements.BeginPhase(renderer, phase, first + (ulong)warmup,
            first + (ulong)count - 1, identity, bytes);
        var heldTextures = renderer.ReadTextureDiagnostics();
        for (var i = 0; i < count + 1; i++)
        {
            var hostFrameBegin = FullFrameReceipts.Begin();
            if (movingCamera || dynamicInputs)
            {
                var rotation = System.Numerics.Quaternion.CreateFromAxisAngle(initialBaseCamera.Up, 0.0005f * i);
                baseCamera = baseCamera with
                {
                    Forward = System.Numerics.Vector3.Transform(initialBaseCamera.Forward, rotation),
                    Position = dynamicInputs ? FlightVector.Add(initialBaseCamera.Position,
                        FlightVector.Scale(FlightVector.Unit(initialBaseCamera.Position), 4.0 * i / count)) : initialBaseCamera.Position
                };
                sampleTick = dynamicInputs ? checked(tick + (ulong)i) : tick;
                camera = PrepareCamera();
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var started = Stopwatch.GetTimestamp();
            var prepared = PrepareCamera();
            var preparationMicroseconds = Stopwatch.GetElapsedTime(started).TotalMicroseconds;
            var preparationAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            if (prepared != camera)
                throw new InvalidOperationException("The held atmosphere preparation changed its canonical inputs.");
            await PresentHeldAsync(prepared, measurePreparation: true, preparationMicroseconds, preparationAllocatedBytes, hostFrameBegin).ConfigureAwait(false);
            if (i == warmup - 1)
            {
                heldTextures = renderer.ReadTextureDiagnostics();
                // Before the first measured frame, observe the same owner's completed warmup submission.
                // This is a CPU-side snapshot/Present boundary, not GPU completion or physical display.
                var meshBoundaryDeadline = Stopwatch.GetTimestamp();
                while (!SkyMeasurements.WriteMeshUploadStartIfReady(renderer, _sequence, phase))
                {
                    token.ThrowIfCancellationRequested();
                    var state = renderer.Read();
                    if (state.FirstFault is not null || state.Lifecycle != RendererLifecycle.Running)
                        throw new InvalidOperationException($"Sky measurement renderer failed ({state}).");
                    if (Stopwatch.GetElapsedTime(meshBoundaryDeadline) >= TimeSpan.FromSeconds(2))
                        throw new InvalidOperationException("Sky mesh observations did not reach the warmup Present boundary.");
                    await Task.Delay(1, token).ConfigureAwait(false);
                }
            }
            if (SkyMeasurements.OrbitCombined && i >= warmup)
            {
                var currentTextures = renderer.ReadTextureDiagnostics();
                if (heldTextures.UploadedBytes == 0 || currentTextures.UploadedBytes != heldTextures.UploadedBytes || currentTextures.StagingBytes != 0)
                    throw new InvalidOperationException("Orbit texture uploads did not settle before the held measurement window.");
            }
        }
        using var published = terrain.TryRead();
        if (!far && (published is null || published.Info.TerrainRevision != _published.TerrainRevision))
            throw new InvalidOperationException("Sky-only sampling changed the terrain revision.");
        // The native publisher may be mid-seqlock-copy after the final receipt.
        // Retry outside the timing window; require the exact retired sample.
        var snapshotDeadline = Stopwatch.GetTimestamp();
        D3D12ResourceSnapshot resources;
        while (!renderer.TryReadResourceDiagnostics(out resources) || resources.RetiredPresentSequence != _sequence)
        {
            token.ThrowIfCancellationRequested();
            var state = renderer.Read();
            if (state.FirstFault is not null || state.Lifecycle != RendererLifecycle.Running)
                throw new InvalidOperationException($"Sky measurement renderer failed ({state}).");
            if (Stopwatch.GetElapsedTime(snapshotDeadline) >= TimeSpan.FromSeconds(2))
                throw new InvalidOperationException("Sky measurement resource snapshot did not reach the final retired sample.");
            await Task.Delay(1, token).ConfigureAwait(false);
        }
        var textureSnapshot = renderer.ReadTextureDiagnostics();
        SkyMeasurements.Write(new { kind = "textures", phase, composition = SkyMeasurements.Composition,
            textureSnapshot.UploadedBytes, textureSnapshot.NativeHighWaterBytes });
        SkyMeasurements.Write(new { kind = "optical", phase, effects = volumeAurora is not null,
            status = resources.OpticalStatus.ToString(), reason = resources.VolumeOpticalReason.ToString() });
        SkyMeasurements.Write(new { kind = "celestial", phase, catalogue = camera.Sky?.Celestial?.Catalogue.ToString(),
            starRadiance = camera.Sky?.Celestial?.StarRadiance });
        foreach (var owner in Enum.GetValues<D3D12ResourceOwner>())
        {
            var balance = resources.GetBalance(owner);
            SkyMeasurements.Write(new { kind = "resource", phase, resourceOwner = owner.ToString(),
                balance.Live, balance.LiveBytes, balance.Retained, balance.RetainedBytes,
                resources.LedgerHasUnknownSizes, resources.LedgerOverflowed });
        }
        // Reuse the exact retired snapshot after the timed window, without another read or wait.
        SkyMeasurements.WriteMeshUploadObservation(renderer,in resources,phase,Stopwatch.GetTimestamp());

        async Task PresentHeldAsync(VolumeCamera prepared, bool measurePreparation, double preparationMicroseconds = 0,
            long preparationAllocatedBytes = 0, long hostBeginQpc = 0)
        {
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var sequence = ++_sequence;
            if (measurePreparation)
                SkyMeasurements.Prepared(renderer, sequence, preparationMicroseconds, preparationAllocatedBytes);
            OrbitMaterialHost?.RetryMaterials(renderer, sequence);
            if (far)
                RequireFrame(SubmitOrbitalFrame(renderer, SkyMeasurements.Submit(ProceduralGlobe.Frame(sequence, prepared)), hostBeginQpc, phase));
            else
            {
                Props?.Pump();
                if (FullFrameReceipts.Current is { } full)
                {
                    RenderSubmissionResult? submitted = null;
                    var entered = Stopwatch.GetTimestamp();
                    try
                    {
                        submitted = renderer.TrySubmitVolumeCamera(_published.Generation, sequence, SkyMeasurements.Submit(prepared));
                        RequireFrame(submitted.Value);
                    }
                    finally
                    {
                        full.VolumeHost(sequence, hostBeginQpc, entered, Stopwatch.GetTimestamp(), submitted);
                    }
                }
                else
                    RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence, SkyMeasurements.Submit(prepared)));
            }
            await SkyMeasurements.WaitForPresentedAsync(renderer, sequence, token).ConfigureAwait(false);
            Drain(terrain);
        }

        VolumeCamera PrepareCamera()
        {
            // A presentation override moves the sun and the stars, not the clock of the world.
            var visualTick = FlightPresentationClock((sampleTick, 0), _previewTime).Tick;
            var weather = Atmosphere(baseCamera.Position, visualTick);
            var environment = ApplySky(ApplyAtmosphere(baseCamera, weather), visualTick, 0, weather, (sampleTick, 0));
            var nearCamera = ApplySunlight(environment, visualTick, 0);
            return !far || texturedOrbit ? nearCamera : orbitDemo && nearCamera.Sunlight is { } sun
                ? environment with { Tint = ReferenceSunlight.GlobeTint(environment.Position, sun) } : environment;
        }
    }
}
