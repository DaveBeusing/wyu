using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

// Managed storage and transport only. No renderer construction, native window,
// device initialization, GPU submission or native timing execution is performed.
internal static class SkyTimingReceiptChecks
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Statics = BindingFlags.Static | BindingFlags.NonPublic;

    internal static void Verify(Assembly client)
    {
        var type = client.GetType("WorldsYetUnseen.Client.SkyTimingReceipts", true)!;
        var observerType = client.GetType("WorldsYetUnseen.Client.SkyMeasurements", true)!;
        var active = type.GetField("_active", Statics)!;
        Require(active.GetValue(null) is null, "The managed timing test requires no active capture.");
        var request = Environment.GetEnvironmentVariable("WYU_ORBIT_NATIVE_TIMING");
        try
        {
            var validate = type.GetMethod("ValidateRequest", Statics)!.CreateDelegate<Action<bool>>();
            foreach (var invalid in new[] { "yes", "2", "1" })
            {
                Environment.SetEnvironmentVariable("WYU_ORBIT_NATIVE_TIMING", invalid);
                Reject(() => validate(false));
            }
            Environment.SetEnvironmentVariable("WYU_ORBIT_NATIVE_TIMING", null);
            validate(false);
            Require(type.GetMethod("CreateIfRequested", Statics)!.Invoke(null, null) is null,
                "Disabled native timing allocated a collector.");

            var renderer = (D3D12Renderer)RuntimeHelpers.GetUninitializedObject(typeof(D3D12Renderer));
            GC.SuppressFinalize(renderer);
            var observer = observerType.GetConstructor(Instance, null, [typeof(D3D12Renderer)], null)!.Invoke([renderer]);
            var details = observerType.GetMethod("TimingDetails", Instance)!
                .CreateDelegate<Action<ulong, ulong, ulong, ulong, ulong, ulong, ulong>>(observer);
            for (var index = 0; index < 64; index++) details(1, 2, 10, 20, 12, 18, 1000);
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 1000; index++) details(1, 2, 10, 20, 12, 18, 1000);
            Require(GC.GetAllocatedBytesForCurrentThread() == allocated,
                "Disabled timing callback allocated without a phase window.");

            var buffer = Activator.CreateInstance(type, nonPublic: true)!;
            active.SetValue(null, buffer);
            var enabledObserver = observerType.GetConstructor(Instance, null, [typeof(D3D12Renderer)], null)!.Invoke([renderer]);
            var enabledDetails = observerType.GetMethod("TimingDetails", Instance)!
                .CreateDelegate<Action<ulong, ulong, ulong, ulong, ulong, ulong, ulong>>(enabledObserver);
            Require(Field<int>(buffer, "_ownerCount") == 1, "Timing observer did not register its actual lifetime.");
            for (var index = 0; index < 64; index++) enabledDetails(1, 2, 10, 20, 12, 18, 1000);
            allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 1000; index++) enabledDetails(1, 2, 10, 20, 12, 18, 1000);
            Require(GC.GetAllocatedBytesForCurrentThread() == allocated && Field<int>(buffer, "_gpuCount") == 1064,
                "Raw callbacks allocated, deduplicated observations or retained only the eight-sample phase window.");
            var records = Field<Array>(buffer, "_gpu");
            Require(records.Length == 32768, "Raw receipt fixed capacity changed.");
            // TimingDetails supplies a real receipt QPC, so compare stable raw payload
            // separately instead of demanding equal callback observation times.
            var first = records.GetValue(0)!;
            Require((ulong)first.GetType().GetProperty("sequence")!.GetValue(first)! == 1 &&
                (ulong)first.GetType().GetProperty("drawFence")!.GetValue(first)! == 2,
                "Raw receipt identity was lost.");
            for (var index = 1064; index < 32770; index++) enabledDetails((ulong)index, 2, 10, 20, 12, 18, 1000);
            Require(Field<int>(buffer, "_gpuCount") == 32768 && Field<long>(buffer, "_gpuLost") == 2,
                "Timing overflow overwrote receipts or omitted explicit loss.");
            var retainedFirst = records.GetValue(0)!;
            Require(first.Equals(retainedFirst), "Overflow overwrote the first raw receipt.");
            var missing = type.GetMethod("MissingSnapshot", Instance)!.CreateDelegate<Action>(buffer);
            missing();
            Require(Field<long>(buffer, "_missingSnapshots") == 1, "Unavailable snapshots were not recorded.");
            var present = type.GetMethod("Present", Instance)!
                .CreateDelegate<Action<int, int, ulong, ulong, ulong, ulong, long>>(buffer);
            present(1, Environment.ProcessId, 0, 0, 0, 7, 100);
            present(1, Environment.ProcessId, 3, 4, 5, 7, 100);
            Require(Field<long>(buffer, "_startupPresents") == 1 && Field<long>(buffer, "_missingSnapshots") == 2,
                "Startup clear or mismatched Present snapshot was treated as a valid bridge.");
            for (var index = 0; index < 64; index++) present(1, Environment.ProcessId, 3, 3, 5, 7, 100);
            allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 1000; index++) present(1, Environment.ProcessId, 3, 3, 5, 7, 100);
            Require(GC.GetAllocatedBytesForCurrentThread() == allocated && Field<int>(buffer, "_presentCount") == 1064,
                "Numeric Present bridges allocated or lost repeated observations.");
            for (var index = 1064; index < 32769; index++) present(1, Environment.ProcessId, 3, 3, 5, 7, 100);
            Require(Field<int>(buffer, "_presentCount") == 32768 && Field<long>(buffer, "_presentLost") == 1,
                "Present bridge capacity failed to retain explicit overflow.");
            var register = type.GetMethod("Register", Instance)!;
            for (var index = 0; index < 8; index++) register.Invoke(buffer, [enabledObserver, index + 10]);
            Require(Field<int>(buffer, "_ownerCount") == 8 && Field<long>(buffer, "_ownerLost") == 1,
                "Timing owner registration exceeded its fixed bound.");

            // Release disconnects only this exact capture. A future capture cannot
            // receive callbacks from an observer which retains the old buffer.
            type.GetMethod("Release", Instance)!.Invoke(buffer, null);
            Require(active.GetValue(null) is null, "Timing capture remained globally active after release.");
            var next = Activator.CreateInstance(type, nonPublic: true)!;
            active.SetValue(null, next);
            enabledDetails(999, 2, 10, 20, 12, 18, 1000);
            Require(Field<int>(next, "_gpuCount") == 0, "A stale observer contaminated the next capture.");
            type.GetMethod("Release", Instance)!.Invoke(buffer, null);
            Require(ReferenceEquals(active.GetValue(null), next), "Old release disconnected a different capture.");
            type.GetMethod("Release", Instance)!.Invoke(next, null);

            // Exercise the real managed renderer lifecycle at the export boundary.
            // Ending session retention alone must not certify a still-running owner.
            foreach (var stopped in new[] { false, true })
            {
                var lifetime = new RendererFrameAdmission();
                lifetime.MarkInitialized();
                lifetime.MarkRunning();
                var ownerRenderer = (D3D12Renderer)RuntimeHelpers.GetUninitializedObject(typeof(D3D12Renderer));
                GC.SuppressFinalize(ownerRenderer);
                typeof(D3D12Renderer).GetField("_admission", Instance)!.SetValue(ownerRenderer, lifetime);
                var owned = Activator.CreateInstance(type, nonPublic: true)!;
                active.SetValue(null, owned);
                var ownerObserver = observerType.GetConstructor(Instance, null, [typeof(D3D12Renderer)], null)!.Invoke([ownerRenderer]);
                var ownerId = Field<int>(ownerObserver, "_owner");
                type.GetMethod("Gpu", Instance)!.Invoke(owned, [ownerId, 3UL, 5UL, 10UL, 20UL, 12UL, 18UL, 1000UL, 100L]);
                type.GetMethod("Present", Instance)!.Invoke(owned, [ownerId, Environment.ProcessId, 3UL, 3UL, 5UL, 7UL, 100L]);
                if (stopped)
                {
                    lifetime.BeginStop();
                    lifetime.MarkStopped();
                }
                var directory = Path.Combine(Path.GetTempPath(), "wyu-timing-owner-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                try
                {
                    File.WriteAllText(Path.Combine(directory, "manifest.json"), "{}");
                    type.GetMethod("Export", Instance)!.Invoke(owned, [directory]);
                    using var inventory = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "timing-inventory.json")));
                    var value = inventory.RootElement;
                    Require(value.GetProperty("owners")[0].GetProperty("stopped").GetBoolean() == stopped &&
                        value.GetProperty("observationInventory").GetString() == (stopped ? "RETAINED" : "INCOMPLETE") &&
                        value.GetProperty("qualification").GetString() == "BLOCKED",
                        "Timing export did not distinguish an active owner from a stopped owner, or claimed qualification.");
                }
                finally
                {
                    type.GetMethod("Release", Instance)!.Invoke(owned, null);
                    Directory.Delete(directory, recursive: true);
                }
            }

            var empty = Activator.CreateInstance(type, nonPublic: true)!;
            var root = Path.Combine(Path.GetTempPath(), "wyu-timing-storage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllText(Path.Combine(root, "manifest.json"), "{}");
                var export = type.GetMethod("Export", Instance)!.CreateDelegate<Action<string>>(empty);
                export(root);
                using var inventory = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "timing-inventory.json")));
                Require(inventory.RootElement.GetProperty("observationInventory").GetString() == "INCOMPLETE" &&
                    inventory.RootElement.GetProperty("qualification").GetString() == "BLOCKED" &&
                    inventory.RootElement.GetProperty("collectionSealed").GetBoolean(),
                    "An empty sealed transport claimed complete timing or qualification.");
                var emptyGpu = type.GetMethod("Gpu", Instance)!
                    .CreateDelegate<Action<int, ulong, ulong, ulong, ulong, ulong, ulong, ulong, long>>(empty);
                emptyGpu(1, 1, 2, 10, 20, 12, 18, 1000, 100);
                Require(Field<long>(empty, "_lateCallbacks") == 1 && Field<int>(empty, "_gpuCount") == 0,
                    "A sealed capture accepted or silently lost a late callback.");
                Reject(() => export(root));
            }
            finally { Directory.Delete(root, recursive: true); }
        }
        finally
        {
            active.SetValue(null, null);
            Environment.SetEnvironmentVariable("WYU_ORBIT_NATIVE_TIMING", request);
        }
    }

    private static T Field<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, Instance)!.GetValue(instance)!;

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Invalid native timing input was accepted.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
