using System.Text.Json;
using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Client.Tests;

internal static class AudioEvidenceTests
{
    internal static void DisabledAndInvalidPathsDoNotCreateOutput()
    {
        Check(GameplayAudioEvidence.CreateIfRequested(null, () => 0) is null, "Missing opt-in was enabled.");
        Check(GameplayAudioEvidence.CreateIfRequested("", () => 0) is null, "Empty opt-in was enabled.");
        Reject<ArgumentException>(() => GameplayAudioEvidence.CreateIfRequested("relative-output", () => 0));
        Reject<DirectoryNotFoundException>(() => GameplayAudioEvidence.CreateIfRequested(
            Path.Combine(Path.GetTempPath(), "wyu-no-audio-root-" + Guid.NewGuid().ToString("N")), () => 0));
    }

    internal static void StoppedEvidenceSeparatesIntentTimingAndAdmissions()
    {
        string root = NewRoot();
        try
        {
            ulong tick = 0;
            var evidence = GameplayAudioEvidence.CreateIfRequested(root, () => tick)!;
            using (evidence.MeasureIteration()) tick = 1;
            using (evidence.MeasureIteration()) { }
            var core = evidence.BeginCoreTick(0);
            evidence.EndCoreTick(core, 1, true);
            evidence.EndCoreTick(evidence.BeginCoreTick(1), 1, false);
            evidence.ObserveAcceptedTerrainRequests(3);
            evidence.EndAudioUpdate(evidence.BeginAudioUpdate());
            var audioUpdate = evidence.BeginAudioUpdate();
            evidence.ObserveAcceptedTerrainRequests(2);
            evidence.EndAudioUpdate(audioUpdate);
            evidence.Observe(AudioCommandKind.Footstep, true, x: double.NaN, first: double.PositiveInfinity);
            for (int i = 0; i < 64; i++) evidence.Observe(AudioCommandKind.Listener, true, x: i);
            evidence.ObserveOutputState(1, 0, 0);
            evidence.ObserveOutputState(1, 0, 0);
            evidence.ObserveOutputState(2, unchecked((int)0x80004005), 1);
            Check(evidence.Complete(StoppedOutput(), typeof(AudioEvidenceTests).Assembly), "Evidence publication failed.");
            using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(evidence.Directory, "report.json")));
            var report = document.RootElement;
            Check(report.GetProperty("commandScope").GetString()!.Contains("NOT rendered", StringComparison.Ordinal), "Intent was called playback.");
            Check(!report.GetProperty("output").GetProperty("NativeOutput").GetBoolean(), "Offline observation claimed a native device.");
            Check(report.GetProperty("acceptedTerrainBrickRequests").GetInt64() == 5, "Accepted requests were miscounted.");
            Check(report.GetProperty("audioUpdates").GetInt64() == 2 &&
                report.GetProperty("audioUpdatesWithConcurrentTerrainAdmissions").GetInt64() == 1, "Audio update admission observation was lost.");
            Check(report.GetProperty("coreTick").GetProperty("samples").GetInt32() == 1 &&
                report.GetProperty("otherCoreAttempts").GetInt64() == 1, "Uncommitted attempts entered the committed timing sample.");
            Check(report.GetProperty("singleTickHostIteration").GetProperty("samples").GetInt32() == 1 &&
                report.GetProperty("otherHostIterations").GetInt64() == 1, "Non-tick host iteration entered the tick cohort.");
            Check(report.GetProperty("commands").GetArrayLength() == 10, "Continuous command sampling was not bounded as documented.");
            Check(!report.GetProperty("commands")[0].GetProperty("Finite").GetBoolean() &&
                report.GetProperty("commands")[0].GetProperty("X").GetDouble() == 0 &&
                report.GetProperty("invalidNumbers").GetInt32() == 1, "Nonfinite commands escaped JSON sanitation.");
            Check(report.GetProperty("outputStates").GetArrayLength() == 2, "Repeated unchanged output state was retained.");
            Check(!report.GetProperty("truncated").GetBoolean(), "Small report was falsely truncated.");
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    internal static void FixedBoundsAndEmptySamplesRemainExplicit()
    {
        string root = NewRoot();
        try
        {
            var evidence = GameplayAudioEvidence.CreateIfRequested(root, () => 0)!;
            for (int i = 0; i <= GameplayAudioEvidence.EventCapacity; i++) evidence.Observe(AudioCommandKind.Footstep, true);
            for (int i = 0; i <= GameplayAudioEvidence.SampleCapacity; i++) evidence.EndCoreTick(evidence.BeginCoreTick(0), 1, true);
            Check(evidence.Complete(StoppedOutput()), "Bounded report publication failed.");
            using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(evidence.Directory, "report.json")));
            var report = document.RootElement;
            Check(report.GetProperty("commands").GetArrayLength() == GameplayAudioEvidence.EventCapacity &&
                report.GetProperty("droppedCommands").GetInt64() == 1, "Command bound was not explicit.");
            Check(report.GetProperty("coreTick").GetProperty("samples").GetInt32() == GameplayAudioEvidence.SampleCapacity &&
                report.GetProperty("droppedSamples").GetInt64() == 1 && report.GetProperty("truncated").GetBoolean(), "Timing bound was not explicit.");
            Check(!report.GetProperty("singleTickHostIteration").GetProperty("available").GetBoolean(), "Empty timing claimed availability.");
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    internal static void UnstoppedOutputAndExistingReportCannotBecomeSuccess()
    {
        string root = NewRoot();
        try
        {
            var evidence = GameplayAudioEvidence.CreateIfRequested(root, () => 0)!;
            Reject<InvalidOperationException>(() => evidence.Complete(StoppedOutput() with { State = "Recovering" }));
            string path = Path.Combine(evidence.Directory, "report.json");
            Check(!File.Exists(path), "Unstopped output wrote a final report.");
            File.WriteAllText(path, "preserve existing bytes");
            Check(!evidence.Complete(StoppedOutput()) && evidence.PublicationError is not null, "Existing report was claimed as success.");
            Check(File.ReadAllText(path) == "preserve existing bytes", "Existing bytes were overwritten.");
        }
        finally { System.IO.Directory.Delete(root, true); }
    }

    private static AudioOutputObservation StoppedOutput() => new(false, "Stopped", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false);
    private static string NewRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "wyu-audio-evidence-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(root);
        return root;
    }
    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
    private static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
}
