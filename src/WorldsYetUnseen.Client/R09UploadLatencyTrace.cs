using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorldsYetUnseen.Client;

// Diagnostic-only binding: the normal R09 route does not create this object.
// Reflection and serialization occur on the host after the original ready timestamp,
// never on the render owner or under an authority lock.
internal sealed class R09UploadLatencyTrace
{
    private readonly object _probe;
    private readonly MethodInfo _read;
    private readonly MethodInfo? _readPreparation;

    private R09UploadLatencyTrace(object probe, MethodInfo read, MethodInfo? readPreparation)
    {
        _probe = probe;
        _read = read;
        _readPreparation = readPreparation;
    }

    internal static R09UploadLatencyTrace? Attach(object hooks)
    {
        var detailSetting = Environment.GetEnvironmentVariable("WYU_R09_PREPARATION_TRACE");
        if (!string.IsNullOrEmpty(detailSetting) && detailSetting is not ("0" or "1"))
            throw new InvalidOperationException("WYU_R09_PREPARATION_TRACE must be 0 or 1.");
        var setting = Environment.GetEnvironmentVariable("WYU_R09_UPLOAD_LATENCY_TRACE");
        if (string.IsNullOrEmpty(setting) || setting == "0")
        {
            if (detailSetting == "1")
                throw new InvalidOperationException("Detailed R09 preparation requires WYU_R09_UPLOAD_LATENCY_TRACE=1.");
            return null;
        }
        if (setting != "1")
            throw new InvalidOperationException("WYU_R09_UPLOAD_LATENCY_TRACE must be 0 or 1.");
        var property = hooks.GetType().GetProperty("VolumeUploadTrace", BindingFlags.Public | BindingFlags.Instance);
        var probeType = property?.PropertyType;
        var read = probeType?.GetMethod("TryRead", BindingFlags.Public | BindingFlags.Instance);
        var parameters = read?.GetParameters();
        if (property is null || !property.CanWrite || probeType?.FullName != "Groundwork.Rendering.D3D12.GpuVolumeUploadTrace" ||
            read?.ReturnType != typeof(bool) || parameters is not { Length: 1 } || !parameters[0].IsOut ||
            !parameters[0].ParameterType.IsByRef)
            throw new InvalidOperationException("The pinned engine does not provide the requested R09 upload trace schema.");
        var snapshotType = parameters[0].ParameterType.GetElementType()!;
        foreach (var name in new[] { "Frequency", "PreparationStarted", "Prepared", "ConfirmationRequested",
                     "ConfirmationEntered", "NativeReadyWritten", "Completed" })
            RequireProperty(snapshotType, name, typeof(long));
        foreach (var name in new[] { "RendererEpoch", "Generation" })
            RequireProperty(snapshotType, name, typeof(ulong));
        foreach (var name in new[] { "Complete", "Ready", "Valid" })
            RequireProperty(snapshotType, name, typeof(bool));
        MethodInfo? readPreparation = null;
        if (detailSetting == "1")
        {
            readPreparation = probeType.GetMethod("TryReadPreparation", BindingFlags.Public | BindingFlags.Instance);
            var detailParameters = readPreparation?.GetParameters();
            if (readPreparation?.ReturnType != typeof(bool) || detailParameters is not { Length: 1 } ||
                !detailParameters[0].IsOut || !detailParameters[0].ParameterType.IsByRef)
                throw new InvalidOperationException("The pinned engine does not provide detailed R09 preparation diagnostics.");
            var detailType = detailParameters[0].ParameterType.GetElementType()!;
            foreach (var name in PreparationStamps)
                RequireProperty(detailType, name, typeof(long));
            RequireProperty(detailType, "Frequency", typeof(long));
            foreach (var name in new[] { "RendererEpoch", "Generation" })
                RequireProperty(detailType, name, typeof(ulong));
            foreach (var name in new[] { "Empty", "Complete", "Valid" })
                RequireProperty(detailType, name, typeof(bool));
        }
        var probe = Activator.CreateInstance(probeType)
            ?? throw new InvalidOperationException("Could not create the optional R09 upload trace.");
        property.SetValue(hooks, probe);
        if (!ReferenceEquals(property.GetValue(hooks), probe))
            throw new InvalidOperationException("Could not bind the optional R09 upload trace.");
        return new(probe, read, readPreparation);
    }

    internal static Counters ReadCounters() => new(Stopwatch.GetTimestamp(), GC.GetTotalPauseDuration().Ticks,
        GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2),
        GC.GetTotalAllocatedBytes(precise: false), ThreadPool.ThreadCount,
        ThreadPool.PendingWorkItemCount, ThreadPool.CompletedWorkItemCount);

    internal sealed record Capture(string Path, ulong RendererEpoch, ulong Generation, long Frequency,
        long ReleaseRequested, long ReleaseSignalReturned, long OwnerResumed, long PreparationStarted,
        long Prepared, long ConfirmationRequested, long ConfirmationEntered, long NativeReadyWritten,
        long Completed, bool ServiceComplete, long ObservedReady, Counters Before, Counters After)
    {
        [JsonIgnore]
        public Preparation? Detail { get; init; }

        internal void Write()
        {
            Console.WriteLine("WYU R09 UPLOADTRACE v1 " + JsonSerializer.Serialize(this));
            if (Detail is not null)
                Console.WriteLine("WYU R09 PREPARATION v2 " + JsonSerializer.Serialize(Detail));
        }
    }

    // These are process-wide cumulative values at finite checkpoints, not
    // per-thread allocation/CPU measurements or proof of a GC/scheduling cause.
    internal readonly record struct Counters(long Qpc, long TotalGcPauseTimeSpanTicks,
        int Gen0Collections, int Gen1Collections, int Gen2Collections, long ApproximateAllocatedBytes,
        int ThreadPoolThreads, long ThreadPoolPending, long ThreadPoolCompleted);

    internal Capture CaptureReady(string path, ulong epoch, ulong generation, long releaseRequested,
        long signalReturned, long ownerResumed, long observedReady, Counters before)
    {
        var after = ReadCounters();
        object?[] arguments = [null];
        if (_read.Invoke(_probe, arguments) is not true || arguments[0] is not { } snapshot ||
            Read<bool>(snapshot, "Valid") is not true ||
            Read<bool>(snapshot, "Ready") is not true || Read<ulong>(snapshot, "RendererEpoch") != epoch ||
            Read<ulong>(snapshot, "Generation") != generation || Read<long>(snapshot, "Frequency") != Stopwatch.Frequency)
            throw new InvalidOperationException("The optional R09 upload trace is incomplete, invalid or belongs to another candidate.");
        var started = Read<long>(snapshot, "PreparationStarted");
        var prepared = Read<long>(snapshot, "Prepared");
        var requested = Read<long>(snapshot, "ConfirmationRequested");
        var entered = Read<long>(snapshot, "ConfirmationEntered");
        var ready = Read<long>(snapshot, "NativeReadyWritten");
        var completed = Read<long>(snapshot, "Completed");
        var complete = Read<bool>(snapshot, "Complete");
        // The owner may resume before TrySetResult returns to the releasing
        // thread. Completed is after unlocking; it can race the observer too.
        if (!(before.Qpc <= releaseRequested && releaseRequested <= signalReturned && signalReturned <= observedReady &&
              releaseRequested <= ownerResumed && ownerResumed <= started && started <= prepared &&
              prepared <= requested && requested <= entered && entered <= ready &&
              (complete ? ready <= completed : completed == 0) &&
              ready <= observedReady && observedReady <= after.Qpc))
            throw new InvalidOperationException("The optional R09 upload trace has inconsistent event ordering.");
        return new(path, epoch, generation, Stopwatch.Frequency, releaseRequested, signalReturned, ownerResumed,
            started, prepared, requested, entered, ready, completed, complete, observedReady, before, after)
        {
            Detail = CapturePreparation(path, epoch, generation, started, prepared)
        };
    }

    private static readonly string[] PreparationStamps =
    [
        "PreparationStarted", "LayoutCompleted", "AllocationQueryStarted", "AllocationQueryCompleted",
        "ResourceCreationStarted", "ResourceCreationCompleted", "MappingStarted", "MappingCompleted",
        "PackingCompleted", "UnmappingCompleted"
    ];

    internal sealed record Preparation(string Path, ulong RendererEpoch, ulong Generation, long Frequency,
        long PreparationStarted, long LayoutCompleted, long AllocationQueryStarted, long AllocationQueryCompleted,
        long ResourceCreationStarted, long ResourceCreationCompleted, long MappingStarted, long MappingCompleted,
        long PackingCompleted, long UnmappingCompleted, bool Empty, bool Complete, bool Valid);

    private Preparation? CapturePreparation(string path, ulong epoch, ulong generation, long started, long prepared)
    {
        if (_readPreparation is null)
            return null;
        object?[] arguments = [null];
        if (_readPreparation.Invoke(_probe, arguments) is not true || arguments[0] is not { } snapshot ||
            !Read<bool>(snapshot, "Valid") || !Read<bool>(snapshot, "Complete") ||
            Read<ulong>(snapshot, "RendererEpoch") != epoch || Read<ulong>(snapshot, "Generation") != generation ||
            Read<long>(snapshot, "Frequency") != Stopwatch.Frequency || Read<long>(snapshot, "PreparationStarted") != started)
            throw new InvalidOperationException("Detailed R09 preparation is incomplete, invalid or foreign.");
        var empty = Read<bool>(snapshot, "Empty");
        var stamps = PreparationStamps.Select(name => Read<long>(snapshot, name)).ToArray();
        if (started <= 0 || stamps[1] < started || stamps[1] > prepared)
            throw new InvalidOperationException("Detailed R09 layout is outside the original preparation interval.");
        for (var index = 2; index < stamps.Length; index++)
        {
            if (empty ? stamps[index] != 0 : stamps[index] < stamps[index - 1] || stamps[index] > prepared)
                throw new InvalidOperationException("Detailed R09 preparation has inconsistent native stage ordering.");
        }
        return new(path, epoch, generation, Stopwatch.Frequency, stamps[0], stamps[1], stamps[2], stamps[3],
            stamps[4], stamps[5], stamps[6], stamps[7], stamps[8], stamps[9], empty, true, true);
    }

    private static void RequireProperty(Type type, string name, Type expected)
    {
        if (type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.PropertyType != expected)
            throw new InvalidOperationException($"Unsupported R09 upload trace property {name}.");
    }

    private static T Read<T>(object value, string name) =>
        value.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.GetValue(value) is T result
            ? result : throw new InvalidOperationException($"Invalid R09 upload trace field {name}.");
}
