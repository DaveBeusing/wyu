using System.Globalization;
using Groundwork.Persistence;

namespace WorldsYetUnseen.Client;

/// <param name="World">The new world, or null when nothing was copied.</param>
internal readonly record struct WorldCopyResult(Guid? World, string Message);

internal sealed partial class VolumeWorldSlot
{
    private const string CopySuffix = " copy";

    /// <summary>Copies the last save of a world, and its newer autosave, into a new world. Changes no file of the source.</summary>
    /// <remarks>
    /// The copy gets its own identity and a complete slot, so it does not depend on which files the source folder still has.
    /// It is listed last, after everything in it was committed and read back.
    /// </remarks>
    internal static WorldCopyResult CopyWorld(string root, Guid world)
    {
        VolumeWorldSlot? target = null;
        var listed = false;
        try
        {
            using var source = OpenForCatalogue(root, world, out var status) ??
                (status == VolumeSlotStatus.Empty ? OpenWithoutSave(root, world, status) : null);
            if (source is null)
                return new(null, status switch
                {
                    VolumeSlotStatus.Busy => "This world is busy and was not copied. Try again.",
                    VolumeSlotStatus.Indeterminate =>
                        "The last save of this world could not be confirmed, so it was not copied. Its files were kept.",
                    VolumeSlotStatus.Corrupt => "The last save of this world is damaged and was not copied. Its files were kept." +
                        (ReadAutosave(root, world, null, settle: false).Checkpoint is null ? ""
                            : "\nPress Enter to continue its autosave in a new world."),
                    _ => "This world could not be read and was not copied. Its files were kept.",
                });
            var autosave = ReadAutosave(root, world, source.Checkpoint, settle: false);
            if (source.Checkpoint is null && autosave.Checkpoint is null)
                return new(null, autosave.Unreadable
                    ? "The autosave of this world could not be read, so nothing was copied. Try again."
                    : "This world has no save to copy yet.");

            target = source.ReserveCopy();
            if (source.Checkpoint is { } saved && !target.TryCommitCopy(saved))
                return Failed();
            if (autosave.Checkpoint is { } newer)
            {
                target.EnableAutosave();
                using var beside = target.ReserveAutosave();
                if (!beside.TryCommitCopy(newer))
                    return Failed();
                beside.PublishManifest(source.Seed, source.Profile);
            }
            target.PublishManifest(source.Seed, source.Profile);
            listed = true;
            // The name is presentation only; failing to write it must not fail the copy.
            WorldName.TryWrite(root, target.Id, CopyName(WorldName.Read(root, world)));
            return new(target.Id, autosave.Unreadable
                ? "This is the copy. An autosave of the original could not be read and is missing here."
                : "This is the copy. The original world is unchanged.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            return Failed();
        }
        finally
        {
            if (!listed)
                target?.RemoveUnlistedCopy();
            target?.Dispose();
        }

        static WorldCopyResult Failed() =>
            new(null, "The world could not be copied. The original is unchanged. Check free space and storage access, then try again.");
    }

    /// <summary>"Red Moon" becomes "Red Moon copy", and a copy of that "Red Moon copy 2".</summary>
    internal static string CopyName(string? name)
    {
        name ??= "World";
        var number = 1;
        var at = name.LastIndexOf(CopySuffix, StringComparison.Ordinal);
        if (at > 0)
        {
            var end = name.AsSpan(at + CopySuffix.Length);
            if (end.IsEmpty)
                number = 2;
            else if (end[0] == ' ' && end.Length <= 4 &&
                int.TryParse(end[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var previous))
                number = previous + 1;
            if (number > 1)
                name = name[..at];
        }
        var suffix = number == 1 ? CopySuffix : string.Create(CultureInfo.InvariantCulture, $"{CopySuffix} {number}");
        return name[..Math.Min(name.Length, WorldName.MaximumLength - suffix.Length)].TrimEnd() + suffix;
    }

    // The same terrain under a new identity. It is not listed yet.
    private VolumeWorldSlot ReserveCopy() => Reserve(root, Seed, Profile, terrainWorld, HasOutposts);

    // Commits a verified cut as the first save of this new and still unlisted slot.
    private bool TryCommitCopy(VolumeCheckpoint cut) =>
        Storage.CopyRecoveredCut(new(VolumeSlotStatus.ReadOnlyRecovery, cut), Guid.NewGuid()) is
        { Status: VolumeSlotStatus.Committed, Checkpoint: not null };

    // Both folders carry the identity that this copy reserved for itself, so no other world can be in them.
    private void RemoveUnlistedCopy()
    {
        try
        {
            File.Delete(ManifestPath(root, id) + ".pending");
            foreach (var directory in new[] { Path.Combine(root, id.ToString("N")), Path.GetDirectoryName(AutosaveRoot(root, id))! })
                if (Directory.Exists(directory))
                    Directory.Delete(directory, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // What is left holds no world that was reported as copied.
        }
    }
}
