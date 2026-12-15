using System.Text;
using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Client.Tests;

internal static class Program
{
    private const string Valid = "{\"version\":1,\"sizeIndex\":2,\"sensitivity\":175,\"invertVertical\":true}";
    private static readonly AlphaSettings Expected = new(2, 175, true);

    private static int Main()
    {
        (string Name, Action Run)[] tests =
        [
            (nameof(CancellationSourceStatesRemainDistinct), CancellationSourceStatesRemainDistinct),
            (nameof(CancellationDiagnosticIsCultureIndependent), CancellationDiagnosticIsCultureIndependent),
            (nameof(ExactByteBoundaryAndShortReads), ExactByteBoundaryAndShortReads),
            (nameof(GrowingAndHugeStreamsStayBounded), GrowingAndHugeStreamsStayBounded),
            (nameof(MalformedDepthAndVersionRecovery), MalformedDepthAndVersionRecovery),
            (nameof(ReadFailureUsesDefaults), ReadFailureUsesDefaults),
            (nameof(LoadNeverMutatesRejectedBytes), LoadNeverMutatesRejectedBytes),
            (nameof(SaveRestartAndCompatibleCleanup), SaveRestartAndCompatibleCleanup),
            (nameof(SavePreservesActualRejectedOriginal), SavePreservesActualRejectedOriginal),
            (nameof(FailedReplacementPreservesOriginal), FailedReplacementPreservesOriginal),
        ];
        int failed = 0;
        foreach (var (name, run) in tests)
        {
            try { run(); Console.WriteLine($"PASS: {name}"); }
            catch (Exception error) { failed++; Console.Error.WriteLine($"FAIL: {name}: {error}"); }
        }
        Console.WriteLine($"WYU client: {tests.Length - failed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    private static void CancellationSourceStatesRemainDistinct()
    {
        for (var sources = 0; sources < 8; sources++)
        {
            using var guard = new CancellationTokenSource();
            using var console = new CancellationTokenSource();
            using var local = new CancellationTokenSource();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(guard.Token, console.Token, local.Token);
            if ((sources & 1) != 0) guard.Cancel();
            if ((sources & 2) != 0) console.Cancel();
            if ((sources & 4) != 0) local.Cancel();
            var message = ExplorationCancellation.Describe(180000, 180001, guard.Token, console.Token, linked.Token);
            var expected = $"guardRequested={((sources & 1) != 0)} consoleRequested={((sources & 2) != 0)} observedRequested={sources != 0}";
            if (!message.Contains(expected, StringComparison.Ordinal) ||
                !message.EndsWith("not first-cause attribution", StringComparison.Ordinal))
                throw new InvalidOperationException("Cancellation sources were conflated or a race was attributed to one cause.");
        }
    }

    private static void CancellationDiagnosticIsCultureIndependent()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            var message = ExplorationCancellation.Describe(180000, 180001.125, default, default, default);
            if (!message.Contains("allowanceMs=180000.000 elapsedMs=180001.125", StringComparison.Ordinal))
                throw new InvalidOperationException("Cancellation timing cannot be parsed consistently across cultures.");
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }

    private static void ExactByteBoundaryAndShortReads()
    {
        foreach (string prefix in new[] { Valid, "\uFEFF" + Valid })
        foreach (int length in new[] { Encoding.UTF8.GetByteCount(prefix), AlphaSettingsStore.MaximumFileBytes })
        {
            using var stream = new GeneratedStream(length, prefix, 7);
            var result = AlphaSettingsStore.LoadFrom(stream);
            Check(result.Value == Expected && result.Notice is null, $"Valid {length}-byte file rejected");
            Check(stream.BytesRead == length, "Short reads were mistaken for EOF");
        }
        using var tooLarge = new GeneratedStream(AlphaSettingsStore.MaximumFileBytes + 1L, Valid, 5);
        Rejected(AlphaSettingsStore.LoadFrom(tooLarge));
        Check(tooLarge.BytesRead == AlphaSettingsStore.MaximumFileBytes + 1, "Overflow sentinel missing");
    }

    private static void GrowingAndHugeStreamsStayBounded()
    {
        // Length is deliberately stale (zero) and the stream is non-seekable.
        using (var warm = new GeneratedStream(1L << 30, Valid, 4096))
            Rejected(AlphaSettingsStore.LoadFrom(warm));
        using var huge = new GeneratedStream(1L << 30, Valid, 13);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var result = AlphaSettingsStore.LoadFrom(huge);
        long allocation = GC.GetAllocatedBytesForCurrentThread() - before;
        Rejected(result);
        Check(huge.BytesRead == AlphaSettingsStore.MaximumFileBytes + 1, "Read continued into huge input");
        Check(allocation < 1024 * 1024, $"Oversized startup allocated {allocation} bytes");
        Console.WriteLine($"Bounded startup: {huge.BytesRead} bytes read, {allocation} managed bytes allocated.");
    }

    private static void MalformedDepthAndVersionRecovery()
    {
        string[] invalid = ["", "{", "[]", Valid.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal),
            Valid.Replace("175", "999", StringComparison.Ordinal),
            Valid.Replace("true", "null", StringComparison.Ordinal),
            "{\"value\":\"" + new string('x', 100_000) + "\"}",
            "{" + string.Join(',', Enumerable.Repeat("\"x\":0", 20_000)) + "}",
            "{\"x\":" + new string('[', 17) + "0" + new string(']', 17) + "}"];
        foreach (string value in invalid)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(value));
            Rejected(AlphaSettingsStore.LoadFrom(stream));
        }
        // Unknown fields remain compatible inside the explicit depth bound.
        string atDepth = Valid[..^1] + ",\"x\":" + new string('[', 15) + "0" + new string(']', 15) + "}";
        using var boundary = new MemoryStream(Encoding.UTF8.GetBytes(atDepth));
        Check(AlphaSettingsStore.LoadFrom(boundary).Value == Expected, "Depth boundary rejected");
    }

    private static void ReadFailureUsesDefaults()
    {
        using var fault = new GeneratedStream(1024, Valid, 7, throwAfter: 28);
        var result = AlphaSettingsStore.LoadFrom(fault);
        Rejected(result);
        Check(result.Notice!.Contains("unreadable", StringComparison.Ordinal), "Missing I/O recovery notice");
        WithDirectory(directory =>
        {
            string path = Path.Combine(directory, "settings.json");
            File.WriteAllText(path, Valid);
            using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Rejected(new AlphaSettingsStore(directory).Load());
        });
    }

    private static void LoadNeverMutatesRejectedBytes() => WithDirectory(directory =>
    {
        var store = new AlphaSettingsStore(directory);
        Check(store.Load() == (AlphaSettings.Defaults, null), "Missing file should quietly use defaults");
        string path = Path.Combine(directory, "settings.json");
        byte[] original = Encoding.UTF8.GetBytes("{invalid");
        File.WriteAllBytes(path, original);
        Rejected(store.Load());
        Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(original), "Load changed rejected bytes");
        Check(Directory.GetFiles(directory).Length == 1, "Load created a backup");
    });

    private static void SaveRestartAndCompatibleCleanup() => WithDirectory(directory =>
    {
        var store = new AlphaSettingsStore(directory);
        store.Publish(Expected);
        Check(new AlphaSettingsStore(directory).Load() == (Expected, null), "First save/restart failed");
        store.Publish(AlphaSettings.Defaults);
        Check(new AlphaSettingsStore(directory).Load() == (AlphaSettings.Defaults, null), "Replacement/restart failed");
        Check(Directory.GetFiles(directory).Length == 1, "Compatible backup or temp leaked");
    });

    private static void SavePreservesActualRejectedOriginal() => WithDirectory(directory =>
    {
        var store = new AlphaSettingsStore(directory);
        string path = Path.Combine(directory, "settings.json");
        string[] rejected = ["{malformed", Valid.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal), new string('x', 2 * AlphaSettingsStore.MaximumFileBytes)];
        for (int i = 0; i < rejected.Length; i++)
        {
            File.WriteAllText(path, "{old-invalid");
            Rejected(store.Load());
            byte[] actual = Encoding.UTF8.GetBytes(rejected[i]);
            File.WriteAllBytes(path, actual); // Changed after Load: preserve the displaced file.
            store.Publish(Expected);
            Check(store.Load() == (Expected, null), "Save did not publish compatible settings");
            string[] backups = Directory.GetFiles(directory, "settings-rejected-*.json");
            Check(backups.Length == i + 1, "Rejected original backup missing");
            Check(backups.Any(backup => File.ReadAllBytes(backup).AsSpan().SequenceEqual(actual)), "Backup differs from displaced original");
        }
        Check(Directory.GetFiles(directory, "*.tmp").Length == 0, "Save temporary leaked");
    });

    private static void FailedReplacementPreservesOriginal() => WithDirectory(directory =>
    {
        string path = Path.Combine(directory, "settings.json");
        File.WriteAllText(path, Valid);
        var original = File.ReadAllBytes(path);
        // Deny delete-sharing so the Windows atomic replacement must fail.
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool failed = false;
            try { new AlphaSettingsStore(directory).Publish(AlphaSettings.Defaults); }
            catch (IOException) { failed = true; }
            Check(failed, "Locked replacement unexpectedly succeeded");
            Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(original), "Failed publication changed original");
        }
        Check(Directory.GetFiles(directory, "*.tmp").Length == 0, "Failed save temporary leaked");
    });

    private static void Rejected((AlphaSettings Value, string? Notice) result) =>
        Check(result.Value == AlphaSettings.Defaults && !string.IsNullOrWhiteSpace(result.Notice), "Rejected input did not recover with defaults and notice");
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void WithDirectory(Action<string> run)
    {
        string directory = Path.Combine(Path.GetTempPath(), "wyu-settings-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try { run(directory); }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class GeneratedStream(long length, string prefix, int chunk, long throwAfter = long.MaxValue) : Stream
    {
        private readonly byte[] _prefix = Encoding.UTF8.GetBytes(prefix);
        internal long BytesRead { get; private set; }
        public override int Read(Span<byte> buffer)
        {
            if (BytesRead >= throwAfter) throw new IOException("Injected read failure");
            int count = (int)Math.Min(Math.Min(buffer.Length, chunk), length - BytesRead);
            for (int i = 0; i < count; i++)
                buffer[i] = BytesRead + i < _prefix.Length ? _prefix[(int)(BytesRead + i)] : (byte)' ';
            BytesRead += count;
            return count;
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 0; // A pre-read snapshot does not describe subsequent bytes.
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
