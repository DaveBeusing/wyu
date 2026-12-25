using System.Globalization;

namespace WorldsYetUnseen.Client.Tests;

internal static class SaveTimeTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 25, 22, 30, 0, TimeSpan.Zero);

    internal static void MissionUsesNewestCommittedSave() => InDirectory(root =>
    {
        Equal(null, SaveTime.OfMission(Path.Combine(root, "missing")));
        Equal(null, SaveTime.OfMission(root));
        Write(root, "save.pending", 9);
        Equal(null, SaveTime.OfMission(root));
        Write(root, "save.a", 2);
        Equal(Start.AddHours(2), SaveTime.OfMission(root));
        Write(root, "save.b", 1);
        Equal(Start.AddHours(2), SaveTime.OfMission(root));
        Write(Path.Combine(root, "flight-1"), "save.b", 3);
        Write(Path.Combine(root, "other"), "save.a", 8);
        Equal(Start.AddHours(3), SaveTime.OfMission(root));
    });

    internal static void VolumeUsesMemberOfGeneration() => InDirectory(root =>
    {
        var id = Guid.NewGuid();
        var slot = Path.Combine(root, id.ToString("N"));
        Equal(null, SaveTime.OfVolume(root, id, 1));
        Write(slot, "volume.a", 1);
        Write(slot, "volume.b", 2);
        Equal(Start.AddHours(1), SaveTime.OfVolume(root, id, 3));
        Equal(Start.AddHours(2), SaveTime.OfVolume(root, id, 4));
    });

    internal static void FormatIsLocalAndCultureIndependent()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            var zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), null, null);
            var text = SaveTime.Format(Start, zone);
            if (text != "2026-12-26 00:30")
                throw new InvalidOperationException($"Unexpected save time: {text}");
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    private static void Write(string directory, string name, int hours)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllBytes(path, []);
        File.SetLastWriteTimeUtc(path, Start.AddHours(hours).UtcDateTime);
    }

    private static void InDirectory(Action<string> run)
    {
        var root = Directory.CreateTempSubdirectory("wyu-save-time-").FullName;
        try { run(root); }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void Equal(DateTimeOffset? expected, DateTimeOffset? actual)
    {
        if (expected != actual)
            throw new InvalidOperationException($"Expected {expected:O}, got {actual:O}.");
    }
}
