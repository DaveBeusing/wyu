using Groundwork.Persistence;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    private static async Task<VolumeWorldSlot> OpenCaveSmokeSlotAsync(string root, string phase, CancellationToken token)
    {
        var fixture = Path.GetFullPath(root);
        if (!File.Exists(Path.Combine(fixture, "wyu-cave-smoke.fixture")))
            throw new InvalidOperationException("Cave smoke requires an isolated fixture directory.");
        var volume = Path.Combine(fixture, "v2");
        var connected = phase.StartsWith("v3-", StringComparison.Ordinal);
        if (connected)
            phase = phase[3..];
        var seed = ReadCaveSmokeSeed(fixture, connected);
        if (phase == "init")
        {
            if (Directory.Exists(volume))
                throw new InvalidOperationException("Cave smoke must start with a fresh world.");
            return VolumeWorldSlot.Create(volume, seed, cave: true, connected: connected);
        }
        if (phase != "resume" && !(connected && phase == "landed"))
            throw new ArgumentOutOfRangeException(nameof(phase));
        var id = VolumeWorldSlot.List(volume).Single();
        for (var attempt = 0; attempt < 40; attempt++)
        {
            var slot = VolumeWorldSlot.Open(volume, id, out var status);
            if (slot?.Cave is { } cave && (cave.Descriptor.GeneratorVersion == 3) == connected &&
                cave.Descriptor.Seed == seed)
                return slot;
            slot?.Dispose();
            if (status is not (VolumeSlotStatus.Busy or VolumeSlotStatus.Indeterminate))
                throw new InvalidOperationException($"Cave checkpoint could not continue ({status}).");
            await Task.Delay(50, token).ConfigureAwait(false);
        }
        throw new TimeoutException("Cave checkpoint remained locked after writer exit.");
    }

    private static ulong ReadCaveSmokeSeed(string fixture, bool connected)
    {
        var path = Path.Combine(fixture, "wyu-connected-seed.fixture");
        if (!File.Exists(path)) return CavePlanet.Seed;
        if (!connected) throw new InvalidOperationException("The V2 cave route retains seed 42.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 or > 20) throw new InvalidDataException("Invalid connected route seed fixture.");
        Span<byte> bytes = stackalloc byte[20];
        var length = (int)stream.Length;
        stream.ReadExactly(bytes[..length]);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Connected seed fixture grew while reading.");
        if (bytes[..length].SequenceEqual("42"u8)) return 42;
        if (bytes[..length].SequenceEqual("20261111"u8)) return 20261111;
        if (bytes[..length].SequenceEqual("18446744073709551615"u8)) return ulong.MaxValue;
        throw new InvalidDataException("Use one of the three frozen connected route seeds.");
    }

}
