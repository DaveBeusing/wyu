using System.Text.Json;
using System.Text.RegularExpressions;

internal static partial class NativeOrbitCaptureVerifier
{
    private const int TimingOwnerLimit = 8;
    private const string TimingGpuScope = "renderer-command-frame-excludes-present-and-optional-readback";
    private const string TimingScheduling = "serialized-prior-queue-idle";

    internal sealed record TimingReport(string ObservationIntegrity, string ObservationInventory,
        string NativeCaptureCoverage, string FullPhaseTiming, string SourceQualification,
        string Qualification, string RuntimeImplementation226, string CpuHostFrame, string PhysicalDisplay,
        int NativeFrames, int GpuReceipts, int PresentBridges, int JoinedNativeFrames,
        int MissingNativeFrames, int UnmatchedGpuReceipts, int UnmatchedPresentBridges,
        int AmbiguousGpuReceipts, int DuplicateGpuReceipts, int ConflictingGpuReceipts,
        int DuplicatePresentBridges, int AmbiguousPresentBridges, ulong LostReceipts,
        IReadOnlyList<TimingJoinedFrame> JoinedFrames, string GpuScope, string Scheduling, IReadOnlyList<string> Limitations);

    internal sealed record TimingJoinedFrame(long NativeOwner, ulong Sequence, ulong DrawFence, long SwapChainLifetime,
        int ProcessId, uint NativeThreadId, int ObserverOwner, long SubmittedQpc, long ReceiptQpc,
        ulong FrameStart, ulong FrameEnd, ulong SkyStart, ulong SkyEnd, ulong GpuFrequency,
        ulong PresentFence, long PresentAfterQpc, ulong PresentCallOrdinal);

    internal static TimingReport VerifyTiming(string directory)
    {
        var root = Path.GetFullPath(directory);
        // Validate the existing proof/context/native journals through their bounded parser.
        // Timing does not need to spend the independent geometric replay budget.
        var nativeReport = Verify(root, maximumReplayTriangles: 0, out var capture);
        if (!File.Exists(Path.Combine(root, "timing-inventory.json")))
            return TimingResult("UNAVAILABLE", "UNAVAILABLE", nativeReport.NativeFrames);

        using var timingDocument = Parse(Read(root, "timing-inventory.json", FileLimit));
        var timing = timingDocument.RootElement;
        Require(Text(timing, "schema") == "wyu.native-orbit-timing.v1", "Unknown timing inventory schema.");
        Require(Digest(timing, "nativeManifestSha256") == capture.ManifestSha256, "Timing/native inventory digest mismatch.");
        Require(Text(timing, "client") == capture.Client &&
            Text(timing, "renderer") == capture.Renderer &&
            !string.IsNullOrWhiteSpace(Text(timing, "client")) && !string.IsNullOrWhiteSpace(Text(timing, "renderer")),
            "Timing source identity differs from native inventory.");
        _ = Digest(timing, "clientSha256"); _ = Digest(timing, "rendererSha256");
        Require(Text(timing, "qualification") == "BLOCKED" && Text(timing, "runtimeImplementation226") == "NO-GO" &&
            Text(timing, "sourceQualification") == "UNQUALIFIED", "Raw timing cannot grant source or runtime qualification.");
        Require(Text(timing, "cpuHostFrame") == "UNAVAILABLE" && Text(timing, "physicalDisplay") == "UNAVAILABLE",
            "This timing schema has no host CPU or physical-display source.");
        Require(Text(timing, "gpuScope") == TimingGpuScope && Text(timing, "scheduling") == TimingScheduling,
            "Unsupported GPU clock scope or scheduling mode.");
        Require(Unsigned(timing, "qpcFrequency") == capture.QpcFrequency, "Timing QPC frequency differs from native capture.");
        Require(Integer(timing, "capacity") == FrameLimit && Integer(timing, "ownerCapacity") == TimingOwnerLimit,
            "Unsupported timing storage bounds.");
        Require(Boolean(timing, "collectionSealed"), "Timing callbacks are not settled.");
        var ownerIds = new HashSet<int>();
        var stopped = true;
        foreach (var owner in Array(timing, "owners", TimingOwnerLimit))
        {
            var id = Integer(owner, "observerOwner");
            Require(id > 0 && ownerIds.Add(id), "Invalid or repeated timing observer owner.");
            stopped &= Boolean(owner, "stopped");
        }
        ulong losses = 0;
        foreach (var name in new[] { "gpuLost", "presentLost", "ownerLost", "missingSnapshots", "lateCallbacks" })
            losses = checked(losses + Unsigned(timing, name));
        _ = Unsigned(timing, "startupPresents");

        var gpu = new List<TimingGpu>();
        var bridges = new List<TimingBridge>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in Array(timing, "pages", 64))
        {
            var name = Text(page, "name");
            Require(TimingPageName().IsMatch(name) && names.Add(name), "Unsafe or duplicate timing page.");
            var bytes = ReadBound(root, page, name);
            Require(bytes[^1] == (byte)'\n', "Timing journal requires newline-terminated rows.");
            var lines = StrictUtf8.GetString(bytes).Split('\n');
            Require((ulong)(lines.Length - 1) == Unsigned(page, "rows"), "Timing page row count mismatch.");
            foreach (var line in lines.AsSpan(0, lines.Length - 1))
            {
                Require(line.Length is > 0 and <= 4096 && gpu.Count + bridges.Count < 2 * FrameLimit, "Timing journal row bound exceeded.");
                using var document = Parse(StrictUtf8.GetBytes(line));
                var row = document.RootElement;
                switch (Text(row, "schema"))
                {
                    case "wyu.native-orbit-timing-gpu.v1":
                        Require(gpu.Count < FrameLimit, "Too many GPU timing receipts.");
                        var receipt = ReadTimingGpu(Property(row, "gpu"));
                        Require(ownerIds.Contains(receipt.Owner), "GPU timing references an absent observer owner.");
                        gpu.Add(receipt);
                        break;
                    case "wyu.native-orbit-timing-present.v1":
                        Require(bridges.Count < FrameLimit, "Too many timing Present bridges.");
                        var bridge = ReadTimingBridge(Property(row, "bridge"));
                        Require(ownerIds.Contains(bridge.Owner), "Present bridge references an absent observer owner.");
                        bridges.Add(bridge);
                        break;
                    default: throw Invalid("Unknown timing journal schema.");
                }
            }
        }
        Require((ulong)gpu.Count == Unsigned(timing, "gpuRows") && (ulong)bridges.Count == Unsigned(timing, "presentRows"),
            "Timing receipt denominator mismatch.");
        var retained = gpu.Count > 0 && bridges.Count > 0 && ownerIds.Count > 0 && stopped && losses == 0;
        Require(Text(timing, "observationInventory") == (retained ? "RETAINED" : "INCOMPLETE"), "Timing storage disposition contradicts its inventory.");

        // Numeric owner counters from the two collectors are independent: only
        // the exact successful Present tuple supplies a bridge. Use the original
        // validated projection so same-count file replacement cannot change it.
        var frames = new Dictionary<(long Owner, ulong Fence), TimingNative>();
        foreach (var original in capture.Frames)
        {
            Require(!original.CpuAvailable && !original.GpuAvailable, "Legacy scalar timing cannot serve as raw timing evidence.");
            var frame = new TimingNative(original.Owner, original.Fence, original.Sequence, original.Process,
                original.Thread, original.Submitted, original.SwapChainLifetime ?? 0);
            Require(frames.TryAdd((frame.Owner, frame.Fence), frame), "Duplicate native timing identity.");
        }
        var markerGroups = capture.Presents.GroupBy(p => (p.Process, p.After, p.Fence, p.RenderSequence, p.RenderFence))
            .ToDictionary(g => g.Key, g => g.ToArray());
        var bridgeGroups = bridges.GroupBy(b => b).ToDictionary(g => g.Key, g => g.Count());
        var duplicateBridges = bridgeGroups.Values.Sum(count => count - 1);
        var bridgesByGpu = new Dictionary<(int Owner, ulong Sequence, ulong Fence), List<TimingLink>>();
        var unmatchedBridges = 0; var ambiguousBridges = 0;
        foreach (var group in bridgeGroups)
        {
            var b = group.Key;
            if (!markerGroups.TryGetValue((b.Process, b.After, b.PresentFence, b.Sequence, b.DrawFence), out var candidates))
            { unmatchedBridges += group.Value; continue; }
            if (candidates.Length != 1 || group.Value != 1)
            { ambiguousBridges += group.Value; continue; }
            var p = candidates[0];
            if (p.Result != 0 || !frames.TryGetValue((p.RenderOwner, p.RenderFence), out var frame) ||
                frame.Sequence != p.RenderSequence || frame.SwapChain <= 0 || frame.SwapChain != p.Lifetime ||
                frame.Process != p.Process || frame.Thread != p.Thread || frame.Submitted > p.Before)
            { unmatchedBridges++; continue; }
            var key = (b.Owner, b.Sequence, b.DrawFence);
            if (!bridgesByGpu.TryGetValue(key, out var linked)) bridgesByGpu.Add(key, linked = []);
            linked.Add(new(frame, p));
        }
        var gpuGroups = gpu.GroupBy(g => (g.Owner, g.Sequence, g.Fence)).ToArray();
        var duplicateGpu = gpuGroups.Sum(g => g.Count() - 1);
        var conflictGpu = gpuGroups.Count(g => g.Distinct().Skip(1).Any());
        var joined = new HashSet<(long Owner, ulong Fence)>();
        var joinedFrames = new List<TimingJoinedFrame>();
        var usedBridgeKeys = new HashSet<(int Owner, ulong Sequence, ulong Fence)>();
        var nativeCandidates = new Dictionary<(long Owner, ulong Fence), List<TimingJoinedFrame>>();
        var unmatchedGpu = 0; var ambiguousGpu = 0;
        foreach (var group in gpuGroups)
        {
            var receipts = group.ToArray();
            if (!bridgesByGpu.TryGetValue(group.Key, out var linked)) { unmatchedGpu += receipts.Length; continue; }
            if (receipts.Length != 1 || linked.Count != 1) { ambiguousGpu += receipts.Length; continue; }
            var frame = linked[0].Frame;
            if (receipts[0].ReceiptQpc < frame.Submitted) { unmatchedGpu++; continue; }
            var key = (frame.Owner, frame.Fence);
            if (!nativeCandidates.TryGetValue(key, out var matches)) nativeCandidates.Add(key, matches = []);
            var raw = receipts[0]; var present = linked[0].Present;
            matches.Add(new(frame.Owner, frame.Sequence, frame.Fence, frame.SwapChain, frame.Process, frame.Thread,
                raw.Owner, frame.Submitted, raw.ReceiptQpc, raw.Start, raw.End, raw.SkyStart, raw.SkyEnd, raw.Frequency,
                present.Fence, present.After, present.Ordinal));
            usedBridgeKeys.Add(group.Key);
        }
        unmatchedBridges += bridgesByGpu.Where(pair => !usedBridgeKeys.Contains(pair.Key)).Sum(pair => pair.Value.Count);
        foreach (var pair in nativeCandidates)
            if (pair.Value.Count == 1) { joined.Add(pair.Key); joinedFrames.Add(pair.Value[0]); }
            else ambiguousGpu += pair.Value.Count;
        joinedFrames.Sort((left, right) => left.SubmittedQpc.CompareTo(right.SubmittedQpc));
        var complete = retained && frames.Count > 0 && joined.Count == frames.Count &&
            duplicateGpu == 0 && duplicateBridges == 0 && unmatchedGpu == 0 && unmatchedBridges == 0 && ambiguousGpu == 0 && ambiguousBridges == 0;
        return new("VALIDATED", retained ? "RETAINED" : "INCOMPLETE", complete ? "COMPLETE" : "INCOMPLETE", "UNAVAILABLE", "UNQUALIFIED",
            "BLOCKED", "NO-GO", "UNAVAILABLE", "UNAVAILABLE", frames.Count, gpu.Count, bridges.Count, joined.Count,
            frames.Count - joined.Count, unmatchedGpu, unmatchedBridges, ambiguousGpu, duplicateGpu, conflictGpu,
            duplicateBridges, ambiguousBridges, losses, joinedFrames, TimingGpuScope, TimingScheduling, TimingLimitations);
    }

    private static TimingReport TimingResult(string integrity, string inventory, int frames) =>
        new(integrity, inventory, "INCOMPLETE", "UNAVAILABLE", "UNQUALIFIED", "BLOCKED", "NO-GO", "UNAVAILABLE", "UNAVAILABLE",
            frames, 0, 0, 0, frames, 0, 0, 0, 0, 0, 0, 0, 0, [], TimingGpuScope, TimingScheduling, TimingLimitations);

    private static readonly string[] TimingLimitations =
    [
        "Native-capture coverage is not a declared full-phase warmup/measured denominator or a paired qualification matrix",
        "Source versions and hashes are declarations bound to files, not authenticated collector or package provenance",
        "GPU timestamps measure the renderer command frame; Present, optional readback and physical scanout are excluded",
        "The existing timing mode serializes prior queue-idle work and cannot establish ordinary throughput",
        "Host CPU endpoints and physical-display timing remain unavailable; source qualification is not transferred",
    ];

    private static TimingGpu ReadTimingGpu(JsonElement value)
    {
        var result = new TimingGpu(Integer(value, "observerOwner"), Unsigned(value, "sequence"), Unsigned(value, "drawFence"),
            Signed(value, "receiptQpc"), Unsigned(value, "frameStart"), Unsigned(value, "frameEnd"),
            Unsigned(value, "skyStart"), Unsigned(value, "skyEnd"), Unsigned(value, "gpuFrequency"));
        Require(result.Owner > 0 && result.Sequence > 0 && result.Fence > 0 && result.ReceiptQpc > 0 &&
            result.Frequency is > 0 and <= 1_000_000_000_000 && result.End > result.Start,
            "Invalid GPU timing identity, frequency or raw clock order.");
        Require((result.SkyStart == 0 && result.SkyEnd == 0) ||
            (result.SkyStart != 0 && result.SkyEnd != 0 && result.SkyStart >= result.Start && result.SkyEnd >= result.SkyStart && result.SkyEnd <= result.End),
            "Sky clock interval is outside its renderer frame.");
        Require((decimal)(result.End - result.Start) * 1_000_000_000 / result.Frequency <= 1_000_000_000_000_000,
            "GPU clock interval exceeds the diagnostic duration bound.");
        return result;
    }

    private static TimingBridge ReadTimingBridge(JsonElement value)
    {
        var result = new TimingBridge(Integer(value, "observerOwner"), Integer(value, "processId"),
            Unsigned(value, "sourceFrameSequence"), Unsigned(value, "sequence"), Unsigned(value, "drawFence"),
            Unsigned(value, "presentFence"), Signed(value, "afterQpc"));
        Require(result.Owner > 0 && result.Process > 0 && result.Sequence > 0 && result.SourceSequence == result.Sequence &&
            result.DrawFence > 0 && result.PresentFence > 0 && result.After > 0, "Invalid timing Present bridge identity.");
        return result;
    }

    [GeneratedRegex("^timing-page-[0-9]{3}\\.jsonl$", RegexOptions.CultureInvariant)] private static partial Regex TimingPageName();
    private readonly record struct TimingGpu(int Owner, ulong Sequence, ulong Fence, long ReceiptQpc,
        ulong Start, ulong End, ulong SkyStart, ulong SkyEnd, ulong Frequency);
    private readonly record struct TimingBridge(int Owner, int Process, ulong SourceSequence, ulong Sequence, ulong DrawFence, ulong PresentFence, long After);
    private readonly record struct TimingNative(long Owner, ulong Fence, ulong Sequence, int Process, uint Thread, long Submitted, long SwapChain);
    private readonly record struct TimingLink(TimingNative Frame, Present Present);
    private sealed record TimingNativeCapture(string ManifestSha256, string? Client, string? Renderer,
        ulong QpcFrequency, Frame[] Frames, Present[] Presents);
}
