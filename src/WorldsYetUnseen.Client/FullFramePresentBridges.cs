using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

internal sealed partial class FullFrameReceipts
{
    // One fixed numeric row per successful callback. Registration is an opaque local
    // renderer identity, NEVER a native render owner or swap-chain lifetime.
    private readonly PresentBridgeReceipt[] _presentBridges = new PresentBridgeReceipt[Capacity];
    private int _presentBridgeCount;
    private long _presentBridgeLost, _presentBridgeMissing, _presentBridgeLate, _presentBridgeStartup;
    private static long PresentBridgeUpperBoundBytes => checked(128L + (long)Capacity * Unsafe.SizeOf<PresentBridgeReceipt>());

    internal void CapturePresentBridge(D3D12Renderer renderer, ulong fence, long afterQpc)
    {
        var available = renderer.TryReadResourceDiagnostics(out var snapshot);
        RecordPresentBridge(renderer, available, snapshot, fence, afterQpc);
    }

    // Kept separate so the actual producer validation/storage/export path can be
    // exercised with coherent value snapshots without constructing a GPU device.
    internal void RecordPresentBridge(D3D12Renderer renderer, bool available, D3D12ResourceSnapshot snapshot,
        ulong fence, long afterQpc)
    {
        lock (_gate)
        {
            if (_sealed) { _presentBridgeLate++; return; }
            if (!available || snapshot.PresentFence != fence || snapshot.PresentTimestamp != afterQpc ||
                fence == 0 || afterQpc <= 0)
            { _presentBridgeMissing++; return; }
            if (snapshot.FrameSequence == 0 && snapshot.PresentedSequence == 0) { _presentBridgeStartup++; return; }
            if (snapshot.FrameSequence == 0 || snapshot.FrameSequence != snapshot.PresentedSequence || snapshot.DrawFence == 0)
            { _presentBridgeMissing++; return; }
            var registration = 0;
            for (var i = 0; i < _rendererCount; i++)
                if (ReferenceEquals(_renderers[i], renderer)) { registration = i + 1; break; }
            if (registration == 0) { _presentBridgeMissing++; return; }
            if (_presentBridgeCount == Capacity) { _presentBridgeLost++; return; }
            _presentBridges[_presentBridgeCount++] = new(registration, Environment.ProcessId, snapshot.FrameSequence,
                snapshot.PresentedSequence, snapshot.DrawFence, fence, afterQpc);
        }
    }

    private void ExportPresentBridges(string directory, bool stopped)
    {
        var pages = new List<object>(); FileStream? page = null; IncrementalHash? hash = null;
        string? name = null; var rows = 0;
        try
        {
            for (var i = 0; i < _presentBridgeCount; i++)
            {
                var b = _presentBridges[i];
                var bytes = JsonSerializer.SerializeToUtf8Bytes(new { schema = "wyu.full-frame-present-bridge-row.v1", bridge = new
                {
                    attachmentId = 1, rendererRegistration = b.RendererRegistration, processId = b.Process,
                    sourceFrameSequence = b.SourceSequence, presentedSequence = b.PresentedSequence,
                    drawFence = b.DrawFence, presentFence = b.PresentFence, afterQpc = b.AfterQpc,
                } });
                if (bytes.Length + 1 > PageBytes) throw new InvalidOperationException("Present bridge row byte bound.");
                if (page is not null && page.Length + bytes.Length + 1 > PageBytes) ClosePage();
                if (page is null)
                {
                    if (pages.Count == 64) throw new InvalidOperationException("Present bridge page bound.");
                    name = $"full-frame-present-bridges-{pages.Count:D3}.jsonl";
                    page = new FileStream(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                    hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                }
                page.Write(bytes); page.WriteByte((byte)'\n'); hash!.AppendData(bytes); hash.AppendData([(byte)'\n']); rows++;
            }
        }
        finally { ClosePage(); }
        var client = Identity(typeof(FullFrameReceipts).Assembly);
        var renderer = Identity(typeof(D3D12Renderer).Assembly);
        using var output = new FileStream(Path.Combine(directory, "full-frame-present-bridges-inventory.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        JsonSerializer.Serialize(output, new
        {
            schema = "wyu.full-frame-present-bridges.v1", nativeManifestSha256 = FileHash(Path.Combine(directory, "manifest.json")),
            fullFrameInventorySha256 = FileHash(Path.Combine(directory, "full-frame-timing-inventory.json")),
            volumeHostInventorySha256 = FileHash(Path.Combine(directory, "volume-frame-hosts-inventory.json")),
            clientSha256 = client.Hash, rendererSha256 = renderer.Hash, processId = Environment.ProcessId,
            qpcFrequency = Stopwatch.Frequency, capacity = Capacity, rendererCapacity = OwnerCapacity,
            rendererRegistrations = _rendererCount, collectionSealed = true, stopped,
            qualification = "UNQUALIFIED", physicalDisplay = "UNAVAILABLE", geometryAuthority = "NONE",
            scheduling = "asynchronous-fence-retirement", observationScope = "successful-native-present-call-bridge",
            retainedCpuUpperBoundBytes = PresentBridgeUpperBoundBytes,
            rows = _presentBridgeCount, lost = _presentBridgeLost, missingSnapshots = _presentBridgeMissing,
            lateCallbacks = _presentBridgeLate, startupPresents = _presentBridgeStartup, pages,
        });

        void ClosePage()
        {
            if (page is null) return;
            pages.Add(new { name, bytes = page.Length, rows, sha256 = Convert.ToHexString(hash!.GetHashAndReset()) });
            page.Dispose(); page = null; hash.Dispose(); hash = null; rows = 0;
        }
    }

    private readonly record struct PresentBridgeReceipt(int RendererRegistration, int Process, ulong SourceSequence,
        ulong PresentedSequence, ulong DrawFence, ulong PresentFence, long AfterQpc);
}
