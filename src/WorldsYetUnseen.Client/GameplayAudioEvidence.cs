using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace WorldsYetUnseen.Client;

// Opt-in host-thread observations. Nothing here runs on the render callback.
internal sealed class GameplayAudioEvidence
{
    private static readonly JsonSerializerOptions ReportJson = new() { WriteIndented = true };
    internal const string OutputVariable = "WYU_AUDIO_ACCEPTANCE_OUTPUT";
    internal const int EventCapacity = 4_096;
    internal const int SampleCapacity = 65_536;
    private static int sessions;
    private readonly AudioCommandObservation[] commands = new AudioCommandObservation[EventCapacity];
    private readonly long[] coreSamples = new long[SampleCapacity];
    private readonly long[] iterationSamples = new long[SampleCapacity];
    private readonly int[] commandCalls = new int[Enum.GetValues<AudioCommandKind>().Length];
    private readonly AudioStateObservation[] outputStates = new AudioStateObservation[64];
    private readonly Func<ulong> readTick;
    private readonly DateTime startedUtc = DateTime.UtcNow;
    private readonly long startedTimestamp = Stopwatch.GetTimestamp();
    private int commandCount, coreCount, iterationCount, invalidNumbers, outputStateCount;
    private long droppedCommands, droppedSamples, coreAttempts, otherCoreAttempts, otherIterations;
    private long acceptedTerrainBrickRequests, audioUpdates, audioUpdatesWithAdmissions;
    private bool finished;
    private AudioStateObservation previousOutput;
    private bool observedOutput;
    private long droppedOutputStates;
    private AudioCommandKind lastAttemptKind;
    private bool observedCommand, observedLevels;
    private AudioCommandObservation previousLevels;

    private GameplayAudioEvidence(string directory, Func<ulong> tickReader)
    {
        Directory = directory;
        readTick = tickReader;
    }

    internal string Directory { get; }
    internal string? PublicationError { get; private set; }
    internal long AcceptedTerrainBrickRequests => Interlocked.Read(ref acceptedTerrainBrickRequests);

    internal static GameplayAudioEvidence? CreateIfRequested(string? root, Func<ulong> tickReader)
    {
        if (string.IsNullOrEmpty(root)) return null;
        ArgumentNullException.ThrowIfNull(tickReader);
        if (!Path.IsPathFullyQualified(root) || root.StartsWith("\\\\", StringComparison.Ordinal) || root.StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException("Audio evidence requires an absolute local output directory.", nameof(root));
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!System.IO.Directory.Exists(root)) throw new DirectoryNotFoundException("Create the isolated audio evidence root before starting the preview.");
        for (DirectoryInfo? item = new(root); item is not null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse audio evidence paths are unsupported.");
        int session = Interlocked.Increment(ref sessions);
        if (session > 8) throw new InvalidOperationException("Eight audio evidence sessions exhausted the process budget.");
        string destination = Path.Combine(root, $"audio-{Environment.ProcessId}-{session}");
        if (System.IO.Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("Audio evidence refuses an existing session path.");
        System.IO.Directory.CreateDirectory(destination);
        using (var marker = new FileStream(Path.Combine(destination, "owner"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            marker.Flush(true);
        return new(destination, tickReader);
    }

    internal CoreTickObservation BeginCoreTick(ulong previousTick)
    {
        if (finished) return default;
        coreAttempts++;
        return new(Stopwatch.GetTimestamp(), previousTick);
    }

    internal void EndCoreTick(CoreTickObservation observation, ulong tick, bool committed)
    {
        if (finished || observation.Timestamp == 0) return;
        if (committed && observation.PreviousTick != ulong.MaxValue && tick == observation.PreviousTick + 1)
            AddSample(coreSamples, ref coreCount, Stopwatch.GetTimestamp() - observation.Timestamp);
        else otherCoreAttempts++;
    }

    internal IterationObservation MeasureIteration() => finished ? default : new(this, Stopwatch.GetTimestamp(), readTick());

    private void EndIteration(long timestamp, ulong previousTick)
    {
        if (finished) return;
        if (previousTick != ulong.MaxValue && readTick() == previousTick + 1)
            AddSample(iterationSamples, ref iterationCount, Stopwatch.GetTimestamp() - timestamp);
        else otherIterations++;
    }

    internal void ObserveAcceptedTerrainRequests(int count)
    {
        if (count > 0) Interlocked.Add(ref acceptedTerrainBrickRequests, count);
    }

    internal AudioUpdateObservation BeginAudioUpdate() => new(AcceptedTerrainBrickRequests);
    internal void EndAudioUpdate(AudioUpdateObservation observation)
    {
        if (finished) return;
        audioUpdates++;
        if (AcceptedTerrainBrickRequests != observation.AcceptedTerrainBrickRequests) audioUpdatesWithAdmissions++;
    }

    internal void Observe(AudioCommandKind kind, bool accepted, int sound = -1,
        double x = 0, double y = 0, double z = 0, double first = 0, double second = 0, double third = 0)
    {
        if (finished) return;
        int calls = ++commandCalls[(int)kind];
        bool repeatedSuspend = kind == AudioCommandKind.Suspend && observedCommand && lastAttemptKind == kind;
        observedCommand = true;
        lastAttemptKind = kind;
        if (repeatedSuspend) return;
        if (kind == AudioCommandKind.Levels && observedLevels && previousLevels.Accepted == accepted &&
            previousLevels.X == x && previousLevels.Y == y && previousLevels.First == first &&
            previousLevels.Second == second && previousLevels.Third == third) return;
        // Continuous positions/envelopes are sampled, never presented as a complete event trace.
        bool continuous = kind is AudioCommandKind.Listener or AudioCommandKind.MachinePosition or AudioCommandKind.Ambience or AudioCommandKind.Rain or AudioCommandKind.Wind or AudioCommandKind.Engine;
        if (continuous && calls != 1 && (calls & 7) != 0) return;
        if (commandCount == commands.Length) { droppedCommands++; return; }
        bool finite = double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z) && double.IsFinite(first) && double.IsFinite(second) && double.IsFinite(third);
        if (!finite) invalidNumbers++;
        var command = new AudioCommandObservation(kind, Stopwatch.GetTimestamp(), readTick(), accepted, sound,
            Safe(x), Safe(y), Safe(z), Safe(first), Safe(second), Safe(third), finite);
        commands[commandCount++] = command;
        if (kind == AudioCommandKind.Levels) { previousLevels = command; observedLevels = true; }
    }

    internal void ObserveOutputState(int state, int error, long queueRefusals)
    {
        if (finished || observedOutput && previousOutput.State == state && previousOutput.LastError == error && previousOutput.QueueRefusals == queueRefusals) return;
        observedOutput = true;
        previousOutput = new(Stopwatch.GetTimestamp(), readTick(), state, error, queueRefusals);
        if (outputStateCount == outputStates.Length) { droppedOutputStates++; return; }
        outputStates[outputStateCount++] = previousOutput;
    }

    private static double Safe(double value) => double.IsFinite(value) ? value : 0;
    private void AddSample(long[] samples, ref int count, long elapsed)
    {
        if (count == samples.Length) { droppedSamples++; return; }
        samples[count++] = Math.Max(0, elapsed);
    }

    // Called only after a successful native owner stop, never from a finally after a failed stop.
    internal bool Complete(AudioOutputObservation output, params Assembly[] modules)
    {
        if (finished) return PublicationError is null;
        if (output.State != "Stopped") throw new InvalidOperationException("Final audio evidence requires verified output shutdown.");
        finished = true;
        try
        {
            output = output with
            {
                PeriodMicroseconds = Finite(output.PeriodMicroseconds), FillP50 = Finite(output.FillP50),
                FillP99 = Finite(output.FillP99), FillMaximum = Finite(output.FillMaximum),
                WakeIntervalP50 = Finite(output.WakeIntervalP50), WakeIntervalP99 = Finite(output.WakeIntervalP99),
                WakeIntervalMaximum = Finite(output.WakeIntervalMaximum),
            };
            if (modules.Length > 8) throw new InvalidOperationException("Audio evidence module budget exceeded.");
            var identities = modules.Distinct().Select(module =>
            {
                using var stream = new FileStream(module.Location, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                return new
                {
                    name = module.GetName().Name,
                    path = module.Location,
                    sha256 = Convert.ToHexString(SHA256.HashData(stream)),
                    informationalVersion = module.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                };
            }).ToArray();
            var report = new
            {
                schema = "wyu.audio.host-evidence.v1",
                scope = "Opt-in observations only; no installed, playback, device or performance qualification inferred.",
                commandScope = "Producer requests/admission only, NOT rendered voice gain, pan or audible playback.",
                continuousCommandSampling = "First and every eighth listener, machine-position and ambience call; repeated identical levels and consecutive suspend requests are coalesced. Call counts retain all attempts.",
                commandFields = "XYZ=canonical position; Listener First/Second/Third=right XYZ; Levels First/Second/Third=applied master/effects/environment setting, X=mute,Y=suspended; Ambience First/Second=exterior/cave requested gains.",
                startedUtc,
                stoppedUtc = DateTime.UtcNow,
                process = Environment.ProcessId,
                startedTimestamp,
                timestampFrequency = Stopwatch.Frequency,
                modules = identities,
                output,
                callbackTimingAvailable = output.NativeOutput && output.Callbacks > 0 && output.PeriodMicroseconds > 0,
                outputTimingScope = "Latest opened device session only, excluding prefill; previous device-session percentiles are not retained.",
                outputStateScope = "Host observations of output state/error/queue refusal changes, NOT endpoint identity or exact notification timestamps.",
                outputStates = outputStates.AsSpan(0, outputStateCount).ToArray(),
                droppedOutputStates,
                acceptedTerrainBrickRequests = AcceptedTerrainBrickRequests,
                audioUpdates,
                audioUpdatesWithConcurrentTerrainAdmissions = audioUpdatesWithAdmissions,
                terrainCounterScope = "Accepted brick requests after evidence activation; concurrent admissions are not causal attribution to audio.",
                coreTickAttempts = coreAttempts,
                otherCoreAttempts,
                coreTick = Summarize(coreSamples, coreCount, "Committed Core tick attempt including audio submission; excludes cadence, render, menu/save/rebase host work."),
                singleTickHostIteration = Summarize(iterationSamples, iterationCount, "Host iterations whose tick advanced exactly once; includes ordinary host work, not a pure simulation budget."),
                otherHostIterations = otherIterations,
                commandCalls,
                commandKindNames = Enum.GetNames<AudioCommandKind>(),
                commands = commands.AsSpan(0, commandCount).ToArray(),
                droppedCommands,
                droppedSamples,
                invalidNumbers,
                truncated = droppedCommands != 0 || droppedSamples != 0 || droppedOutputStates != 0,
            };
            string temporary = Path.Combine(Directory, "report.tmp");
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            {
                JsonSerializer.Serialize(stream, report, ReportJson);
                stream.Flush(true);
            }
            File.Move(temporary, Path.Combine(Directory, "report.json"));
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or JsonException)
        {
            PublicationError = error.Message;
            return false;
        }
    }

    private double Finite(double value)
    {
        if (double.IsFinite(value)) return value;
        invalidNumbers++;
        return 0;
    }

    private static object Summarize(long[] samples, int count, string scope)
    {
        Array.Sort(samples, 0, count);
        double Percentile(int percent) => count == 0 ? 0 : samples[(int)(((long)count * percent + 99) / 100) - 1] * 1_000_000d / Stopwatch.Frequency;
        return new { scope, available = count != 0, samples = count, p50Microseconds = Percentile(50), p99Microseconds = Percentile(99), maximumMicroseconds = Percentile(100) };
    }

    internal readonly record struct CoreTickObservation(long Timestamp, ulong PreviousTick);
    internal readonly record struct AudioUpdateObservation(long AcceptedTerrainBrickRequests);
    internal readonly struct IterationObservation(GameplayAudioEvidence owner, long timestamp, ulong previousTick) : IDisposable
    {
        public void Dispose() => owner?.EndIteration(timestamp, previousTick);
    }
}

internal enum AudioCommandKind { Listener, Footstep, Ambience, MachineStart, MachinePosition, MachineStop, Levels, Suspend, Action, Rain, Thunder, Wind, Engine }
internal readonly record struct AudioCommandObservation(AudioCommandKind Kind, long Timestamp, ulong Tick, bool Accepted,
    int Sound, double X, double Y, double Z, double First, double Second, double Third, bool Finite);
internal readonly record struct AudioStateObservation(long Timestamp, ulong Tick, int State, int LastError, long QueueRefusals);
internal readonly record struct AudioOutputObservation(bool NativeOutput, string State, int LastError, long QueueRefusals,
    long Callbacks, double PeriodMicroseconds, double FillP50, double FillP99, double FillMaximum,
    double WakeIntervalP50, double WakeIntervalP99, double WakeIntervalMaximum, long EmptyBufferWakes, bool MultimediaPriority);
