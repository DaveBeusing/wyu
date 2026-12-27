using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

// Separate raw observations, never qualification. Only an explicit native capture
// owns these fixed buffers. GPU-owner callbacks copy numeric values without IO.
internal sealed class SkyTimingReceipts
{
    internal const int Capacity = 32768;
    internal const int OwnerCapacity = 8;
    private const int PageBytes = 4 * 1024 * 1024;
    private static SkyTimingReceipts? _active;
    private readonly Lock _gate = new();
    private readonly GpuReceipt[] _gpu = new GpuReceipt[Capacity];
    private readonly PresentReceipt[] _presents = new PresentReceipt[Capacity];
    private readonly SkyMeasurements?[] _owners = new SkyMeasurements[OwnerCapacity];
    private readonly int[] _ownerIds = new int[OwnerCapacity];
    private int _gpuCount, _presentCount, _ownerCount;
    private long _gpuLost, _presentLost, _ownerLost, _missingSnapshots, _lateCallbacks, _startupPresents;
    private bool _sealed;

    internal static SkyTimingReceipts? Current => Volatile.Read(ref _active);

    internal static void ValidateRequest(bool captureRequested)
    {
        var request = Environment.GetEnvironmentVariable("WYU_ORBIT_NATIVE_TIMING");
        if (request is null or "" or "0") return;
        if (request != "1" || !captureRequested || !SkyMeasurements.Enabled || !SkyHandoffDiagnostics.Enabled)
            throw new InvalidOperationException("Native timing requires explicit native capture, sky measurement and sky diagnostics; it is a separate unqualified cohort.");
    }

    internal static SkyTimingReceipts? CreateIfRequested()
    {
        if (Environment.GetEnvironmentVariable("WYU_ORBIT_NATIVE_TIMING") != "1") return null;
        var result = new SkyTimingReceipts();
        if (Interlocked.CompareExchange(ref _active, result, null) is not null)
            throw new InvalidOperationException("Concurrent native timing captures are not supported.");
        return result;
    }

    internal void Register(SkyMeasurements observer, int owner)
    {
        lock (_gate)
        {
            if (_sealed) { _lateCallbacks++; return; }
            if (_ownerCount == OwnerCapacity) { _ownerLost++; return; }
            _owners[_ownerCount] = observer;
            _ownerIds[_ownerCount++] = owner;
        }
    }

    internal void Gpu(int owner, ulong sequence, ulong fence, ulong first, ulong last,
        ulong skyFirst, ulong skyLast, ulong frequency, long receiptQpc)
    {
        lock (_gate)
        {
            if (_sealed) { _lateCallbacks++; return; }
            if (_gpuCount == Capacity) { _gpuLost++; return; }
            _gpu[_gpuCount++] = new(owner, sequence, fence, receiptQpc, first, last, skyFirst, skyLast, frequency);
        }
    }

    internal void Present(int owner, int process, ulong sourceSequence, ulong presentedSequence,
        ulong drawFence, ulong presentFence, long afterQpc)
    {
        lock (_gate)
        {
            if (_sealed) { _lateCallbacks++; return; }
            if (sourceSequence == 0 && presentedSequence == 0) { _startupPresents++; return; }
            if (sourceSequence == 0 || sourceSequence != presentedSequence || drawFence == 0 || presentFence == 0 || afterQpc <= 0)
            { _missingSnapshots++; return; }
            if (_presentCount == Capacity) { _presentLost++; return; }
            _presents[_presentCount++] = new(owner, process, sourceSequence, presentedSequence, drawFence, presentFence, afterQpc);
        }
    }

    internal void MissingSnapshot()
    {
        lock (_gate)
            if (_sealed) _lateCallbacks++; else _missingSnapshots++;
    }

    internal void Release() => Interlocked.CompareExchange(ref _active, null, this);

    internal void Export(string directory)
    {
        // The native capture calls this only after its owning device has settled.
        // Keep the lock through export: a late callback cannot change the published
        // inventory while it is being hashed and serialized.
        lock (_gate)
        {
            if (_sealed) throw new InvalidOperationException("Native timing was already sealed.");
            _sealed = true;
            var owners = new OwnerReceipt[_ownerCount];
            for (var index = 0; index < owners.Length; index++)
                owners[index] = new(_ownerIds[index], _owners[index]!.TimingOwnerStopped);
            var clientAssembly = typeof(SkyTimingReceipts).Assembly;
            var rendererAssembly = typeof(D3D12Renderer).Assembly;
            var client = Identity(clientAssembly);
            var renderer = Identity(rendererAssembly);
            var pages = new List<object>();
            FileStream? page = null;
            IncrementalHash? pageHash = null;
            string? pageName = null;
            var pageRows = 0;
            try
            {
                for (var index = 0; index < _gpuCount; index++)
                    Append(new { schema = "wyu.native-orbit-timing-gpu.v1", gpu = _gpu[index] });
                for (var index = 0; index < _presentCount; index++)
                    Append(new { schema = "wyu.native-orbit-timing-present.v1", bridge = _presents[index] });
            }
            finally { ClosePage(); }
            using var output = new FileStream(Path.Combine(directory, "timing-inventory.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(output, new
            {
                schema = "wyu.native-orbit-timing.v1",
                nativeManifestSha256 = FileHash(Path.Combine(directory, "manifest.json")),
                client = client.Version, renderer = renderer.Version,
                clientSha256 = client.Sha256, rendererSha256 = renderer.Sha256,
                qpcFrequency = Stopwatch.Frequency,
                qualification = "BLOCKED", runtimeImplementation226 = "NO-GO", sourceQualification = "UNQUALIFIED",
                cpuHostFrame = "UNAVAILABLE", physicalDisplay = "UNAVAILABLE",
                gpuScope = "renderer-command-frame-excludes-present-and-optional-readback",
                scheduling = "serialized-prior-queue-idle",
                capacity = Capacity, ownerCapacity = OwnerCapacity,
                gpuRows = _gpuCount, presentRows = _presentCount,
                gpuLost = _gpuLost, presentLost = _presentLost, ownerLost = _ownerLost,
                missingSnapshots = _missingSnapshots, lateCallbacks = _lateCallbacks, startupPresents = _startupPresents,
                collectionSealed = true, owners, pages,
                observationInventory = _gpuCount > 0 && _presentCount > 0 && owners.Length > 0 && owners.All(value => value.stopped) &&
                    _gpuLost + _presentLost + _ownerLost + _missingSnapshots + _lateCallbacks == 0 ? "RETAINED" : "INCOMPLETE"
            });

            void Append<T>(T row)
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(row);
                if (bytes.Length + 1 > PageBytes) throw new InvalidOperationException("Native timing row exceeds its page bound.");
                if (page is not null && page.Length + bytes.Length + 1 > PageBytes) ClosePage();
                if (page is null)
                {
                    if (pages.Count == 64) throw new InvalidOperationException("Native timing page bound exhausted.");
                    pageName = $"timing-page-{pages.Count:D3}.jsonl";
                    page = new FileStream(Path.Combine(directory, pageName), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                    pageHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                }
                page.Write(bytes); page.WriteByte((byte)'\n');
                pageHash!.AppendData(bytes); pageHash.AppendData([(byte)'\n']);
                pageRows++;
            }

            void ClosePage()
            {
                if (page is null) return;
                pages.Add(new { name = pageName!, sha256 = Convert.ToHexString(pageHash!.GetHashAndReset()), bytes = page.Length, rows = pageRows });
                page.Dispose(); page = null;
                pageHash.Dispose(); pageHash = null;
                pageRows = 0;
            }
        }
    }

    private static (string Version, string Sha256) Identity(Assembly assembly)
    {
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(assembly.Location))
            throw new InvalidOperationException("Native timing requires actual assembly identities.");
        return (version, FileHash(assembly.Location));
    }

    private static string FileHash(string path)
    {
        using var input = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input));
    }

    private readonly record struct GpuReceipt(int observerOwner, ulong sequence, ulong drawFence, long receiptQpc,
        ulong frameStart, ulong frameEnd, ulong skyStart, ulong skyEnd, ulong gpuFrequency);
    private readonly record struct PresentReceipt(int observerOwner, int processId, ulong sourceFrameSequence,
        ulong sequence, ulong drawFence, ulong presentFence, long afterQpc);
    private readonly record struct OwnerReceipt(int observerOwner, bool stopped);
}

internal sealed partial class SkyMeasurements
{
    private readonly SkyTimingReceipts? _nativeTiming;
    internal bool TimingOwnerStopped => _renderer.Read().Lifecycle == RendererLifecycle.Stopped;

    private void CaptureTimingPresent(ulong fence, long timestamp)
    {
        // Full-frame collection stays asynchronous and independent of legacy timing.
        FullFrameReceipts.Current?.CapturePresentBridge(_renderer, fence, timestamp);
        if (_nativeTiming is not { } timing) return;
        if (!_renderer.TryReadResourceDiagnostics(out var snapshot) || snapshot.PresentFence != fence ||
            snapshot.PresentTimestamp != timestamp)
        {
            timing.MissingSnapshot();
            return;
        }
        timing.Present(_owner, Environment.ProcessId, snapshot.FrameSequence, snapshot.PresentedSequence,
            snapshot.DrawFence, fence, timestamp);
    }
}
