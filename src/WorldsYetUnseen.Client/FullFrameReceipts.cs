using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

// Separate raw observations. Numeric storage is fixed; only post-settlement export performs IO.
// Attachment 1 is this capture's shared device trace, never a native-owner identity.
internal sealed partial class FullFrameReceipts
{
    internal const int Capacity = 32768, OwnerCapacity = 8, PhaseCapacity = 64;
    private const int PageBytes = 4 * 1024 * 1024;
    private static FullFrameReceipts? _active;
    private readonly Lock _gate = new();
    private readonly HostReceipt[] _host = new HostReceipt[Capacity];
    private readonly VolumeHostReceipt[] _volumeHost = new VolumeHostReceipt[Capacity];
    private readonly D3D12FrameMeasurement[] _gpu = new D3D12FrameMeasurement[Capacity];
    private readonly D3D12Renderer?[] _renderers = new D3D12Renderer[OwnerCapacity];
    private readonly PhasePlan[] _phases = new PhasePlan[PhaseCapacity];
    private readonly bool[] _volumePhases = new bool[PhaseCapacity];
    private int _hostCount, _gpuCount, _rendererCount, _phaseCount;
    private long _hostLost, _gpuLost, _ownerLost, _phaseLost, _invalidHost, _late, _replaced, _rejected, _faulted;
    private int _volumeHostCount;
    private long _volumeHostLost, _volumeInvalidHost, _volumeLate, _volumeReplaced, _volumeRejected, _volumeFaulted;
    private bool _sealed;
    internal D3D12FrameMeasurementTrace Trace { get; } = new(Capacity);
    // Diagnostic-owned retained storage only, not a whole-heap/native/world quota claim.
    // Per-phase allowances charge both bounded UTF-16 strings even if actual references are shared.
    internal long RetainedCpuUpperBoundBytes => checked(1024L + 4 * 64L +
        (long)Capacity * (Unsafe.SizeOf<HostReceipt>() + Unsafe.SizeOf<VolumeHostReceipt>() + Unsafe.SizeOf<D3D12FrameMeasurement>()) +
        PhaseCapacity + 2 * 64L +
        OwnerCapacity * (long)IntPtr.Size + PhaseCapacity * (long)Unsafe.SizeOf<PhasePlan>() +
        PhaseCapacity * (2L * (64 + 64) + 2 * 64L) + Trace.RetainedCpuUpperBoundBytes + PresentBridgeUpperBoundBytes);
    internal static FullFrameReceipts? Current => Volatile.Read(ref _active);
    internal static long Begin() => Current is null ? 0 : Stopwatch.GetTimestamp();
    internal static bool ReferenceOrbitRequested =>
        ReferenceSamplesFor("orbit");
    internal static bool ReferenceSamplesFor(string phase) =>
        (phase is "surface" or "ascent" or "orbit" or "return" or "landing") &&
        Environment.GetEnvironmentVariable("WYU_ORBIT_FULL_FRAME_REFERENCE") == phase;
    internal static bool ValidReferenceRequest(string? reference, string? timing, bool collectPhases) =>
        (reference is "surface" or "ascent" or "orbit" or "return" or "landing") && timing == "1" && collectPhases;

    internal static void ValidateRequest(bool captureRequested)
    {
        var value = Environment.GetEnvironmentVariable("WYU_ORBIT_FULL_FRAME_TIMING");
        var reference = Environment.GetEnvironmentVariable("WYU_ORBIT_FULL_FRAME_REFERENCE");
        if (reference is not (null or "") &&
            !ValidReferenceRequest(reference, value, SkyMeasurements.CollectPhases))
            throw new InvalidOperationException("Full-frame reference phase requires full timing and explicit sky phase collection.");
        if (value is null or "" or "0") return;
        if (value != "1" || !captureRequested || Environment.GetEnvironmentVariable("WYU_ORBIT_NATIVE_TIMING") == "1")
            throw new InvalidOperationException("Full-frame timing requires explicit native capture and excludes legacy native timing.");
    }

    internal static FullFrameReceipts? CreateIfRequested()
    {
        if (Environment.GetEnvironmentVariable("WYU_ORBIT_FULL_FRAME_TIMING") != "1") return null;
        var result = new FullFrameReceipts();
        if (Interlocked.CompareExchange(ref _active, result, null) is not null)
            throw new InvalidOperationException("Concurrent full-frame captures are unsupported.");
        return result;
    }

    internal void Register(D3D12Renderer renderer)
    {
        lock (_gate)
        {
            if (_sealed) { _late++; return; }
            for (var i = 0; i < _rendererCount; i++)
                if (ReferenceEquals(_renderers[i], renderer)) { _ownerLost++; return; }
            if (_rendererCount == OwnerCapacity) { _ownerLost++; return; }
            _renderers[_rendererCount++] = renderer;
        }
    }

    internal void DeclarePhase(string phase, ulong firstSequence, int warmup, int measured, int retirement, string identity,
        bool volumeCamera = false)
    {
        lock (_gate)
        {
            if (_sealed) { _late++; return; }
            if (_phaseCount == PhaseCapacity) { _phaseLost++; return; }
            var count = checked(warmup + measured + retirement);
            if (string.IsNullOrWhiteSpace(phase) || phase.Length > 64 || firstSequence == 0 || warmup < 0 || measured <= 0 ||
                retirement != 1 || count > Capacity || !Digest.TryRead(identity, out _))
                throw new InvalidOperationException("Invalid explicit full-frame phase declaration.");
            var last = checked(firstSequence + (ulong)count - 1);
            for (var i = 0; i < _phaseCount; i++)
                if (string.Equals(phase, _phases[i].Name, StringComparison.Ordinal) || firstSequence <= _phases[i].Last && last >= _phases[i].First)
                    throw new InvalidOperationException("Duplicate full-frame phase or overlapping sequence ranges.");
            _volumePhases[_phaseCount] = volumeCamera;
            _phases[_phaseCount++] = new(phase, firstSequence, last, warmup, measured, retirement, identity);
        }
    }

    // Separate declarations of real volume-camera attempts. They never receive an orbital binding.
    internal void VolumeHost(ulong sequence, long begin, long entered, long returned, RenderSubmissionResult? result)
    {
        lock (_gate)
        {
            if (_sealed) { _volumeLate++; return; }
            DrainLocked();
            if (_volumeHostCount == Capacity) { _volumeHostLost++; return; }
            if (sequence == 0 || begin <= 0 || entered < begin || returned < entered) _volumeInvalidHost++;
            if (!result.HasValue) _volumeFaulted++;
            else if (result == RenderSubmissionResult.Replaced) _volumeReplaced++;
            else if (result != RenderSubmissionResult.Accepted) _volumeRejected++;
            var phase = -1; var sampleIndex = -1; byte kind = 0;
            for (var i = 0; i < _phaseCount; i++)
                if (_volumePhases[i] && sequence >= _phases[i].First && sequence <= _phases[i].Last)
                {
                    phase = i; sampleIndex = checked((int)(sequence - _phases[i].First));
                    kind = sampleIndex < _phases[i].Warmup ? (byte)1 :
                        sampleIndex < _phases[i].Warmup + _phases[i].Measured ? (byte)2 : (byte)3;
                    break;
                }
            _volumeHost[_volumeHostCount++] = new(sequence, phase, kind, sampleIndex, begin, entered, returned, result);
        }
    }

    internal void Host(ulong sequence, string? binding, long begin, long entered, long returned,
        RenderSubmissionResult? result, string? diagnosticPhase)
    {
        lock (_gate)
        {
            if (_sealed) { _late++; return; }
            DrainLocked();
            if (_hostCount == Capacity) { _hostLost++; return; }
            var hasBinding = Digest.TryRead(binding, out var digest);
            var valid = hasBinding && sequence != 0 && begin > 0 && entered >= begin && returned >= entered;
            if (!valid) _invalidHost++;
            if (!result.HasValue) _faulted++;
            else if (result == RenderSubmissionResult.Replaced) _replaced++;
            else if (result != RenderSubmissionResult.Accepted) _rejected++;
            var phase = -1; var sampleIndex = -1; byte kind = 0;
            for (var i = 0; i < _phaseCount; i++)
                if (sequence >= _phases[i].First && sequence <= _phases[i].Last)
                {
                    phase = i; sampleIndex = checked((int)(sequence - _phases[i].First));
                    kind = sampleIndex < _phases[i].Warmup ? (byte)1 :
                        sampleIndex < _phases[i].Warmup + _phases[i].Measured ? (byte)2 : (byte)3;
                    break;
                }
            _host[_hostCount++] = new(sequence, digest, hasBinding, phase, DiagnosticPhase(diagnosticPhase), kind, sampleIndex,
                begin, entered, returned, result);
        }
    }

    private void DrainLocked()
    {
        while (Trace.TryRead(out var row))
            if (_gpuCount == Capacity) _gpuLost++; else _gpu[_gpuCount++] = row;
    }

    internal void Release() => Interlocked.CompareExchange(ref _active, null, this);

    internal void Export(string directory)
    {
        lock (_gate)
        {
            if (_sealed) throw new InvalidOperationException("Full-frame capture already sealed.");
            DrainLocked(); _sealed = true;
            var stopped = _rendererCount > 0;
            for (var i = 0; i < _rendererCount; i++) stopped &= _renderers[i]!.Read().Lifecycle == RendererLifecycle.Stopped;
            var unboundGpuRows = 0;
            for (var i = 0; i < _gpuCount; i++) if (!_gpu[i].OrbitalCaptureBound) unboundGpuRows++;
            var client = Identity(typeof(FullFrameReceipts).Assembly);
            var renderer = Identity(typeof(D3D12Renderer).Assembly);
            var pages = new List<object>(); FileStream? page = null; IncrementalHash? hash = null;
            string? name = null; var rows = 0;
            try
            {
                for (var i = 0; i < _hostCount; i++)
                {
                    var h = _host[i];
                    Append(new { schema = "wyu.full-frame-host.v1", host = new
                    {
                        attachmentId = 1, sequence = h.Sequence, binding = h.HasBinding ? h.Binding.Text() : null,
                        phase = h.Phase >= 0 ? _phases[h.Phase].Name : PhaseName(h.DiagnosticPhase),
                        sampleKind = h.Kind switch { 1 => "warmup", 2 => "measured", 3 => "retirement", _ => "diagnostic" },
                        sampleIndex = h.SampleIndex, hostBeginQpc = h.Begin, submitEnterQpc = h.Entered,
                        submitReturnQpc = h.Returned, submissionResult = h.Result?.ToString() ?? "Faulted",
                    } });
                }
                for (var i = 0; i < _gpuCount; i++)
                {
                    var g = _gpu[i];
                    Append(new { schema = "wyu.full-frame-gpu.v1", gpu = new
                    {
                        attachmentId = 1, ownerLifetime = g.OwnerLifetime, sequence = g.Sequence, drawFence = g.DrawFence,
                        swapChainLifetime = g.SwapChainLifetime, frameStart = g.FrameStart, frameEnd = g.FrameEnd,
                        gpuFrequency = g.GpuFrequency, ownerBeginQpc = g.OwnerBeginQpc, recordBeginQpc = g.RecordBeginQpc,
                        submitEndQpc = g.SubmitEndQpc, receiptQpc = g.ReceiptQpc, qpcFrequency = g.QpcFrequency,
                        mode = g.Mode.ToString(), status = g.Status.ToString(), droppedSamples = g.DroppedSamples, readbackRecorded = g.ReadbackRecorded,
                        orbitalCaptureBound = g.OrbitalCaptureBound,
                    } });
                }
            }
            finally { ClosePage(); }
            var phaseplans = new object[_phaseCount];
            for (var i = 0; i < _phaseCount; i++)
            {
                var p = _phases[i];
                phaseplans[i] = new { attachmentId = 1, phase = p.Name, warmup = p.Warmup, measured = p.Measured,
                    retirement = p.Retirement, firstSequence = p.First, identity = p.Identity };
            }
            using var output = new FileStream(Path.Combine(directory, "full-frame-timing-inventory.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(output, new
            {
                schema = "wyu.native-orbit-full-frame-timing.v1", nativeManifestSha256 = FileHash(Path.Combine(directory, "manifest.json")),
                client = client.Version, renderer = renderer.Version, clientSha256 = client.Hash, rendererSha256 = renderer.Hash,
                qpcFrequency = Stopwatch.Frequency, qualification = "BLOCKED", runtimeImplementation226 = "NO-GO",
                sourceQualification = "UNQUALIFIED", physicalDisplay = "UNAVAILABLE", cpuScope = "elapsed-host-frame",
                gpuScope = "renderer-command-list-excludes-present-other-command-lists-and-timestamp-resolve",
                scheduling = "asynchronous-fence-retirement", readbackMode = "per-frame-recorded",
                observationScope = "native-orbit-bound-frames", unboundGpuRows,
                observationScopeNote = "All unbound GPU rows are retained; they provide no near-frame CPU/Present qualification or full-route coverage",
                capacity = Capacity, ownerCapacity = OwnerCapacity, phaseCapacity = PhaseCapacity,
                retainedCpuUpperBoundBytes = RetainedCpuUpperBoundBytes,
                retainedCpuScope = "owned-fixed-receipt-arrays-and-trace-plus-bounded-headers-and-phase-strings; excludes renderer/native storage, export temporaries and whole heap; separate from world quotas",
                hostRows = _hostCount, gpuRows = _gpuCount, hostLost = _hostLost, gpuLost = _gpuLost, traceDropped = Trace.DroppedCount,
                ownerLost = _ownerLost, phaseLost = _phaseLost, invalidHostRows = _invalidHost, lateRows = _late,
                replacedSubmissions = _replaced, rejectedSubmissions = _rejected, faultedSubmissions = _faulted,
                collectionSealed = true, owners = new[] { new { attachmentId = 1, stopped } }, phaseplans, pages,
                observationInventory = stopped && _hostCount > 0 && _gpuCount > 0 &&
                    _hostLost + _gpuLost + Trace.DroppedCount + _ownerLost + _phaseLost + _invalidHost + _late + _replaced + _rejected + _faulted == 0
                    ? "RETAINED" : "INCOMPLETE",
                complete = false, coverage = "REQUIRES_OFFLINE_NATIVE_PRESENT_JOIN",
            });
            // The read-only hash handle must not overlap the inventory's write handle on Windows.
            output.Dispose();
            ExportVolumeHosts(directory, stopped);
            ExportPresentBridges(directory, stopped);

            void Append<T>(T row)
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(row);
                if (bytes.Length + 1 > PageBytes) throw new InvalidOperationException("Full-frame row byte bound.");
                if (page is not null && page.Length + bytes.Length + 1 > PageBytes) ClosePage();
                if (page is null)
                {
                    if (pages.Count == 64) throw new InvalidOperationException("Full-frame page bound.");
                    name = $"full-frame-timing-{pages.Count:D3}.jsonl";
                    page = new FileStream(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                    hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                }
                page.Write(bytes); page.WriteByte((byte)'\n'); hash!.AppendData(bytes); hash.AppendData([(byte)'\n']); rows++;
            }
            void ClosePage()
            {
                if (page is null) return;
                pages.Add(new { name, bytes = page.Length, rows, sha256 = Convert.ToHexString(hash!.GetHashAndReset()) });
                page.Dispose(); page = null; hash.Dispose(); hash = null; rows = 0;
            }
        }
    }

    private void ExportVolumeHosts(string directory, bool stopped)
    {
        // The original GPU/Present inventories are reused, never rewritten or promoted.
        var pages = new List<object>(); FileStream? page = null; IncrementalHash? hash = null;
        string? name = null; var rows = 0;
        try
        {
            for (var i = 0; i < _volumeHostCount; i++)
            {
                var h = _volumeHost[i];
                var bytes = JsonSerializer.SerializeToUtf8Bytes(new { schema = "wyu.volume-frame-host.v1", host = new
                {
                    attachmentId = 1, sequence = h.Sequence, submissionKind = "VolumeCamera",
                    phase = h.Phase >= 0 ? _phases[h.Phase].Name : "diagnostic",
                    sampleKind = h.Kind switch { 1 => "warmup", 2 => "measured", 3 => "retirement", _ => "diagnostic" },
                    sampleIndex = h.SampleIndex, hostBeginQpc = h.Begin, submitEnterQpc = h.Entered,
                    submitReturnQpc = h.Returned, submissionResult = h.Result?.ToString() ?? "Faulted",
                } });
                if (bytes.Length + 1 > PageBytes) throw new InvalidOperationException("Volume host row byte bound.");
                if (page is not null && page.Length + bytes.Length + 1 > PageBytes) ClosePage();
                if (page is null)
                {
                    if (pages.Count == 64) throw new InvalidOperationException("Volume host page bound.");
                    name = $"volume-frame-hosts-{pages.Count:D3}.jsonl";
                    page = new FileStream(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                    hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                }
                page.Write(bytes); page.WriteByte((byte)'\n'); hash!.AppendData(bytes); hash.AppendData([(byte)'\n']); rows++;
            }
        }
        finally { ClosePage(); }
        var phases = new List<object>();
        for (var i = 0; i < _phaseCount; i++)
            if (_volumePhases[i])
            {
                var p = _phases[i];
                phases.Add(new { attachmentId = 1, phase = p.Name, warmup = p.Warmup, measured = p.Measured,
                    retirement = p.Retirement, firstSequence = p.First, identity = p.Identity });
            }
        using var output = new FileStream(Path.Combine(directory, "volume-frame-hosts-inventory.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        JsonSerializer.Serialize(output, new
        {
            schema = "wyu.volume-frame-hosts.v1", nativeManifestSha256 = FileHash(Path.Combine(directory, "manifest.json")),
            fullFrameInventorySha256 = FileHash(Path.Combine(directory, "full-frame-timing-inventory.json")),
            qualification = "UNQUALIFIED", runtimeImplementation226 = "NO-GO", physicalDisplay = "UNAVAILABLE",
            observationScope = "volume-camera-host-gpu-present", geometryAuthority = "NONE",
            processId = Environment.ProcessId, qpcFrequency = Stopwatch.Frequency, capacity = Capacity, collectionSealed = true, stopped,
            hostRows = _volumeHostCount, hostLost = _volumeHostLost, invalidHostRows = _volumeInvalidHost,
            lateRows = _volumeLate, replacedSubmissions = _volumeReplaced, rejectedSubmissions = _volumeRejected,
            faultedSubmissions = _volumeFaulted, phaseplans = phases, pages,
            complete = false, coverage = "REQUIRES_OFFLINE_VOLUME_JOIN",
        });

        void ClosePage()
        {
            if (page is null) return;
            pages.Add(new { name, bytes = page.Length, rows, sha256 = Convert.ToHexString(hash!.GetHashAndReset()) });
            page.Dispose(); page = null; hash.Dispose(); hash = null; rows = 0;
        }
    }

    private static (string Version, string Hash) Identity(Assembly assembly) =>
        (assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ??
            throw new InvalidOperationException("Missing full-frame assembly identity."), FileHash(assembly.Location));
    private static string FileHash(string path) { using var f = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(f)); }
    private static byte DiagnosticPhase(string? phase) => phase switch
    { "Ascent" or "ascent" => 1, "Orbit" or "orbit" => 2, "Descent" or "return" => 3, "FinalApproach" or "landing" => 4, "injection" => 5, "brake" => 6, _ => 0 };
    private static string PhaseName(byte phase) => phase switch { 1 => "ascent", 2 => "orbit", 3 => "return", 4 => "landing", 5 => "injection", 6 => "brake", _ => "diagnostic" };
    private readonly record struct HostReceipt(ulong Sequence, Digest Binding, bool HasBinding, int Phase, byte DiagnosticPhase, byte Kind,
        int SampleIndex, long Begin, long Entered, long Returned, RenderSubmissionResult? Result);
    private readonly record struct VolumeHostReceipt(ulong Sequence, int Phase, byte Kind, int SampleIndex,
        long Begin, long Entered, long Returned, RenderSubmissionResult? Result);
    private readonly record struct PhasePlan(string Name, ulong First, ulong Last, int Warmup, int Measured, int Retirement, string Identity);
    private readonly record struct Digest(ulong A, ulong B, ulong C, ulong D)
    {
        internal static bool TryRead(string? text, out Digest digest)
        {
            digest = default;
            if (text is null || text.Length != 64) return false;
            for (var i = 0; i < text.Length; i++) if (text[i] is not (>= '0' and <= '9' or >= 'A' and <= 'F')) return false;
            if (!ulong.TryParse(text.AsSpan(0, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var a) ||
                !ulong.TryParse(text.AsSpan(16, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b) ||
                !ulong.TryParse(text.AsSpan(32, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var c) ||
                !ulong.TryParse(text.AsSpan(48, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var d)) return false;
            digest = new(a, b, c, d); return true;
        }
        internal string Text() => string.Create(CultureInfo.InvariantCulture, $"{A:X16}{B:X16}{C:X16}{D:X16}");
    }
}
