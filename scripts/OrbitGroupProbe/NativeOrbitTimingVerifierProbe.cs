using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

internal static class NativeOrbitTimingVerifierProbe
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    internal static void Verify()
    {
        var root = Path.Combine(Path.GetTempPath(), "wyu-native-timing-verifier-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var cases = 0;
        try
        {
            var old = NativeOrbitCaptureVerifierProbe.Fixture.Create(root, "historical-no-sidecar");
            var unavailable = NativeOrbitCaptureVerifier.VerifyTiming(old.Root);
            Check(unavailable.ObservationIntegrity == "UNAVAILABLE" && unavailable.JoinedNativeFrames == 0 && unavailable.FullPhaseTiming == "UNAVAILABLE",
                "Historical captures receive no invented raw timing");

            Accepted("outside-eight-sample-window", f => { }, r => r.JoinedNativeFrames == 12 && r.NativeCaptureCoverage == "COMPLETE" &&
                r.SourceQualification == "UNQUALIFIED" && r.CpuHostFrame == "UNAVAILABLE" && r.PhysicalDisplay == "UNAVAILABLE" &&
                r.FullPhaseTiming == "UNAVAILABLE" && r.Qualification == "BLOCKED" && r.RuntimeImplementation226 == "NO-GO" &&
                r.JoinedFrames.Count == 12 && r.JoinedFrames[0] is { NativeOwner: 77, ObserverOwner: 5, DrawFence: 1, PresentFence: 99,
                    FrameStart: 100, FrameEnd: 200, SkyStart: 125, SkyEnd: 175, GpuFrequency: 1_000_000, PresentAfterQpc: 130 }, count: 12);
            Accepted("repeated-sequence-distinct-fence", f => { }, r => r.JoinedNativeFrames == 2 && r.DuplicateGpuReceipts == 0 && r.NativeCaptureCoverage == "COMPLETE",
                count: 2, repeatedSequence: true);
            Accepted("partial-sparse", f => f.Rows.RemoveAt(0), r => r.JoinedNativeFrames == 11 && r.MissingNativeFrames == 1 &&
                r.UnmatchedPresentBridges == 1 && r.NativeCaptureCoverage == "INCOMPLETE" && r.FullPhaseTiming == "UNAVAILABLE", count: 12);
            Accepted("missing-bridge", f => { f.Rows.RemoveAt(1); f.Inventory["observationInventory"] = "INCOMPLETE"; },
                r => r.JoinedNativeFrames == 0 && r.UnmatchedGpuReceipts == 1);
            Accepted("wrong-present-fence", f => f.Bridge["presentFence"] = 1UL, r => r.JoinedNativeFrames == 0 && r.UnmatchedPresentBridges == 1);
            Accepted("wrong-draw-fence", f => f.Gpu["drawFence"] = 99UL, r => r.JoinedNativeFrames == 0 && r.UnmatchedGpuReceipts == 1);
            Accepted("no-nearest-timestamp", f => f.Bridge["afterQpc"] = 131L, r => r.JoinedNativeFrames == 0 && r.UnmatchedPresentBridges == 1);
            Accepted("wrong-process", f => f.Bridge["processId"] = 11, r => r.JoinedNativeFrames == 0);
            Accepted("failed-present", f => f.Native.Rows[1]["present"]!["HResult"] = -1, r => r.JoinedNativeFrames == 0);
            Accepted("wrong-native-owner-link", f => f.Native.Rows[1]["present"]!["RenderOwnerLifetime"] = 78L, r => r.JoinedNativeFrames == 0);
            Accepted("wrong-swap-lifetime", f => f.Native.Rows[1]["present"]!["SwapChainLifetime"] = 2L, r => r.JoinedNativeFrames == 0);
            Accepted("duplicate-gpu", f => f.Rows.Add(f.Rows[0].DeepClone().AsObject()), r => r.JoinedNativeFrames == 0 &&
                r.DuplicateGpuReceipts == 1 && r.ConflictingGpuReceipts == 0 && r.AmbiguousGpuReceipts == 2);
            Accepted("conflicting-gpu", f => { var copy = f.Rows[0].DeepClone().AsObject(); copy["gpu"]!["frameEnd"] = 201UL; f.Rows.Add(copy); },
                r => r.JoinedNativeFrames == 0 && r.DuplicateGpuReceipts == 1 && r.ConflictingGpuReceipts == 1);
            Accepted("duplicate-bridge", f => f.Rows.Add(f.Rows[1].DeepClone().AsObject()), r => r.JoinedNativeFrames == 0 &&
                r.DuplicatePresentBridges == 1 && r.AmbiguousPresentBridges == 2);
            Accepted("ambiguous-native-present", f => { var p = f.Native.Rows[1].DeepClone().AsObject(); p["present"]!["CallOrdinal"] = 2UL; f.Native.Rows.Add(p); },
                r => r.JoinedNativeFrames == 0 && r.AmbiguousPresentBridges == 1);
            Accepted("gpu-receipt-before-submit", f => f.Gpu["receiptQpc"] = 109L, r => r.JoinedNativeFrames == 0 && r.UnmatchedGpuReceipts == 1);
            Accepted("no-sky-sentinel", f => { f.Gpu["skyStart"] = 0UL; f.Gpu["skyEnd"] = 0UL; }, r => r.JoinedNativeFrames == 1);
            Accepted("overflow-is-incomplete", f => { f.Inventory["gpuLost"] = 1UL; f.Inventory["observationInventory"] = "INCOMPLETE"; },
                r => r.JoinedNativeFrames == 1 && r.LostReceipts == 1 && r.NativeCaptureCoverage == "INCOMPLETE");
            Accepted("late-callback-incomplete", f => { f.Inventory["lateCallbacks"] = 1UL; f.Inventory["observationInventory"] = "INCOMPLETE"; },
                r => r.NativeCaptureCoverage == "INCOMPLETE" && r.LostReceipts == 1);
            Accepted("owner-not-stopped", f => { f.Inventory["owners"]![0]!["stopped"] = false; f.Inventory["observationInventory"] = "INCOMPLETE"; },
                r => r.NativeCaptureCoverage == "INCOMPLETE");

            Rejected("zero-frequency", f => f.Gpu["gpuFrequency"] = 0UL);
            Rejected("huge-frequency", f => f.Gpu["gpuFrequency"] = 1_000_000_000_001UL);
            Rejected("invalid-clock-order", f => f.Gpu["frameEnd"] = 100UL);
            Rejected("sky-outside-frame", f => f.Gpu["skyEnd"] = 201UL);
            Rejected("broken-sky-sentinel", f => f.Gpu["skyStart"] = 0UL);
            Rejected("broken-sky-sentinel-at-zero-frame-start", f => { f.Gpu["frameStart"] = 0UL; f.Gpu["skyStart"] = 0UL; });
            Rejected("negative-clock", f => f.Gpu["frameStart"] = -1L);
            Rejected("string-clock", f => f.Gpu["frameStart"] = "100");
            Rejected("fractional-fence", f => f.Gpu["drawFence"] = 1.5);
            Rejected("mismatched-snapshot-sequence", f => f.Bridge["sourceFrameSequence"] = 2UL);
            Rejected("unknown-observer", f => f.Gpu["observerOwner"] = 6);
            Rejected("duplicate-owner", f => f.Inventory["owners"]!.AsArray().Add(f.Inventory["owners"]![0]!.DeepClone()));
            Rejected("qpc-frequency-mismatch", f => f.Inventory["qpcFrequency"] = 1UL);
            Rejected("unsealed-capture", f => f.Inventory["collectionSealed"] = false);
            Rejected("false-storage-success", f => f.Inventory["gpuLost"] = 1UL);
            Rejected("qualification-escalation", f => f.Inventory["qualification"] = "PASSED");
            Rejected("source-qualification-escalation", f => f.Inventory["sourceQualification"] = "QUALIFIED");
            Rejected("cpu-scalar-shortcut", f => f.Native.Rows[0]["cpuHostFrameNs"] = 1L);
            Rejected("renderer-identity-mismatch", f => f.Inventory["renderer"] = "other-renderer");
            Rejected("invalid-source-hash", f => f.Inventory["clientSha256"] = "");
            Rejected("empty-client-identity", f => { f.Inventory["client"] = ""; f.Native.Manifest["client"] = ""; });
            Rejected("native-submission-order", f => { f.Native.Rows[2]["native"]!["RecordingStartedQpc"] = 100L; f.Native.Rows[2]["native"]!["SubmittedQpc"] = 110L; }, count: 2);
            Rejected("rebound-malformed-native", f => f.Native.Rows[0]["native"]!["BindingValid"] = "not-a-boolean");

            var digest = Fixture.Create(root, "wrong-native-manifest"); digest.Flush();
            digest.Inventory["nativeManifestSha256"] = new string('A', 64); digest.WriteInventory(); MustReject(digest.Root, "wrong-native-manifest");
            var traversal = Fixture.Create(root, "page-traversal"); traversal.Flush();
            traversal.Inventory["pages"]![0]!["name"] = "../timing-page-000.jsonl"; traversal.WriteInventory(); MustReject(traversal.Root, "page-traversal");
            var hash = Fixture.Create(root, "wrong-page-hash"); hash.Flush();
            hash.Inventory["pages"]![0]!["sha256"] = new string('A', 64); hash.WriteInventory(); MustReject(hash.Root, "wrong-page-hash");
            var denominator = Fixture.Create(root, "wrong-row-denominator"); denominator.Flush();
            denominator.Inventory["gpuRows"] = 2; denominator.WriteInventory(); MustReject(denominator.Root, "wrong-row-denominator");
            var duplicateProperty = Fixture.Create(root, "duplicate-property"); duplicateProperty.Flush();
            var inventoryPath = Path.Combine(duplicateProperty.Root, "timing-inventory.json");
            File.WriteAllText(inventoryPath, File.ReadAllText(inventoryPath).Replace("\"capacity\":32768", "\"capacity\":32768,\"capacity\":32768", StringComparison.Ordinal));
            MustReject(duplicateProperty.Root, "duplicate-property");
            Console.WriteLine($"Native Orbit timing verifier: {cases} controls passed; raw observation validity never grants full-phase/source qualification.");
        }
        finally { Directory.Delete(root, recursive: true); }

        void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("Timing verifier regression: " + name);
            cases++;
        }
        void Accepted(string name, Action<Fixture> mutate, Func<NativeOrbitCaptureVerifier.TimingReport, bool> predicate,
            int count = 1, bool repeatedSequence = false)
        {
            var fixture = Fixture.Create(root, name, count, repeatedSequence); mutate(fixture); fixture.Flush();
            var report = NativeOrbitCaptureVerifier.VerifyTiming(fixture.Root);
            Check(report.ObservationIntegrity == "VALIDATED" && predicate(report), name);
        }
        void Rejected(string name, Action<Fixture> mutate, int count = 1)
        {
            var fixture = Fixture.Create(root, name, count); mutate(fixture); fixture.Flush(); MustReject(fixture.Root, name);
        }
        void MustReject(string directory, string name)
        {
            try { NativeOrbitCaptureVerifier.VerifyTiming(directory); }
            catch (Exception exception) when (exception is IOException or InvalidDataException or JsonException or InvalidOperationException or
                FormatException or OverflowException or KeyNotFoundException or ArgumentException)
            { cases++; return; }
            throw new InvalidOperationException("Invalid timing evidence accepted: " + name);
        }
    }

    private sealed class Fixture
    {
        internal required NativeOrbitCaptureVerifierProbe.Fixture Native { get; init; }
        internal required JsonObject Inventory { get; init; }
        internal required List<JsonObject> Rows { get; init; }
        internal string Root => Native.Root;
        internal JsonObject Gpu => Rows.First(row => row.ContainsKey("gpu"))["gpu"]!.AsObject();
        internal JsonObject Bridge => Rows.First(row => row.ContainsKey("bridge"))["bridge"]!.AsObject();

        internal static Fixture Create(string root, string name, int count = 1, bool repeatedSequence = false)
        {
            var native = NativeOrbitCaptureVerifierProbe.Fixture.Create(root, name);
            var template = native.Rows[0]; var presentTemplate = native.Rows[1];
            native.Rows.Clear();
            var timingRows = new List<JsonObject>();
            for (var index = 0; index < count; index++)
            {
                var sequence = repeatedSequence ? 1UL : (ulong)index + 1;
                var fence = (ulong)index + 1; var offset = index * 100L;
                var row = template.DeepClone().AsObject(); var n = row["native"]!.AsObject(); var frame = n["Frame"]!.AsObject();
                frame["Sequence"] = sequence; frame["OrbitalCaptureBinding"] = null;
                var inputHash = Hash(JsonSerializer.SerializeToUtf8Bytes(frame, Json));
                var contextSha = row["contextSha256"]!.GetValue<string>();
                frame["OrbitalCaptureBinding"] = Hash(JsonSerializer.SerializeToUtf8Bytes(new { contextSha256 = contextSha, Sequence = sequence, publicFrameSha256 = inputHash }, Json));
                row["expectedPublicFrameSha256"] = inputHash;
                n["OwnerLifetime"] = 77L; n["Sequence"] = sequence; n["QueueFence"] = fence;
                n["RecordingStartedQpc"] = 100L + offset; n["SubmittedQpc"] = 110L + offset;
                native.Rows.Add(row);
                var p = presentTemplate.DeepClone().AsObject(); var marker = p["present"]!.AsObject();
                marker["CallOrdinal"] = (ulong)index + 1; marker["QueueFence"] = 99UL + (ulong)index;
                marker["RenderOwnerLifetime"] = 77L; marker["RenderFrameSequence"] = sequence; marker["RenderQueueFence"] = fence;
                marker["BeforeQpc"] = 120L + offset; marker["AfterQpc"] = 130L + offset;
                native.Rows.Add(p);
                timingRows.Add(JsonSerializer.SerializeToNode(new { schema = "wyu.native-orbit-timing-gpu.v1", gpu = new {
                    observerOwner = 5, sequence, drawFence = fence, receiptQpc = 150L + offset,
                    frameStart = 100UL, frameEnd = 200UL, skyStart = 125UL, skyEnd = 175UL, gpuFrequency = 1_000_000UL } }, Json)!.AsObject());
                timingRows.Add(JsonSerializer.SerializeToNode(new { schema = "wyu.native-orbit-timing-present.v1", bridge = new {
                    observerOwner = 5, processId = 10, sourceFrameSequence = sequence, sequence, drawFence = fence,
                    presentFence = 99UL + (ulong)index, afterQpc = 130L + offset } }, Json)!.AsObject());
            }
            native.Manifest["nativeRecords"] = count; native.Manifest["client"] = "synthetic-client"; native.Manifest["renderer"] = "synthetic-renderer";
            var inventory = JsonSerializer.SerializeToNode(new {
                schema = "wyu.native-orbit-timing.v1", nativeManifestSha256 = new string('A', 64),
                client = "synthetic-client", renderer = "synthetic-renderer", clientSha256 = new string('B', 64), rendererSha256 = new string('C', 64),
                qpcFrequency = 10_000_000UL, qualification = "BLOCKED", runtimeImplementation226 = "NO-GO", sourceQualification = "UNQUALIFIED",
                cpuHostFrame = "UNAVAILABLE", physicalDisplay = "UNAVAILABLE", gpuScope = "renderer-command-frame-excludes-present-and-optional-readback",
                scheduling = "serialized-prior-queue-idle", capacity = 32768, ownerCapacity = 8, gpuRows = count, presentRows = count,
                gpuLost = 0UL, presentLost = 0UL, ownerLost = 0UL, missingSnapshots = 0UL, lateCallbacks = 0UL, startupPresents = 0UL,
                collectionSealed = true, owners = new[] { new { observerOwner = 5, stopped = true } }, pages = Array.Empty<object>(), observationInventory = "RETAINED"
            }, Json)!.AsObject();
            return new() { Native = native, Inventory = inventory, Rows = timingRows };
        }

        internal void Flush()
        {
            Native.Flush();
            var bytes = Encoding.UTF8.GetBytes(string.Join('\n', Rows.Select(row => JsonSerializer.Serialize(row, Json))) + "\n");
            File.WriteAllBytes(Path.Combine(Root, "timing-page-000.jsonl"), bytes);
            Inventory["pages"] = JsonSerializer.SerializeToNode(new[] { new { name = "timing-page-000.jsonl", bytes = bytes.Length, rows = Rows.Count, sha256 = Hash(bytes) } }, Json);
            Inventory["nativeManifestSha256"] = Hash(File.ReadAllBytes(Path.Combine(Root, "manifest.json")));
            Inventory["gpuRows"] = Rows.Count(row => row.ContainsKey("gpu")); Inventory["presentRows"] = Rows.Count(row => row.ContainsKey("bridge"));
            WriteInventory();
        }
        internal void WriteInventory() => File.WriteAllBytes(Path.Combine(Root, "timing-inventory.json"), JsonSerializer.SerializeToUtf8Bytes(Inventory, Json));
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
