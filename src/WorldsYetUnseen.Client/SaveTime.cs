using System.Globalization;

namespace WorldsYetUnseen.Client;

// Checkpoints carry no wall-clock time. Both save protocols write a new file and rename it into place,
// so the last write time of a committed member is the time of that save. It is presentation only.
internal static class SaveTime
{
    internal static DateTimeOffset? OfVolume(string root, Guid id, ulong generation) =>
        OfFile(Path.Combine(root, id.ToString("N"), generation % 2 == 1 ? "volume.a" : "volume.b"));

    /// <summary>The newest file of a world, without a check if it is its last good save.</summary>
    internal static DateTimeOffset? NewestOfWorld(string root, Guid id)
    {
        var (odd, even) = (OfVolume(root, id, 1), OfVolume(root, id, 2));
        return odd > even || even is null ? odd : even;
    }

    // The newest save of a mission, including the flight that continues it.
    internal static DateTimeOffset? OfMission(string directory)
    {
        try
        {
            return Directory.EnumerateDirectories(directory, "flight-*").Prepend(directory)
                .SelectMany(static slot => new[] { OfFile(Path.Combine(slot, "save.a")), OfFile(Path.Combine(slot, "save.b")) })
                .Max();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static string Format(DateTimeOffset saved, TimeZoneInfo? zone = null) =>
        TimeZoneInfo.ConvertTime(saved, zone ?? TimeZoneInfo.Local).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static DateTimeOffset? OfFile(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? new DateTimeOffset(file.LastWriteTimeUtc) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
