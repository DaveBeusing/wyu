using Groundwork.Persistence;

namespace WorldsYetUnseen.Client;

/// <param name="Checkpoint">The newest autosave, or null when autosaves exist but none could be read.</param>
internal sealed record AutosaveOffer(VolumeCheckpoint? Checkpoint, DateTimeOffset? SavedAt);

// Autosaves of a world live beside the world list in autosave/<world id>/v2, in the ordinary slot format.
// The manual slot never depends on them, so builds without autosave keep working with the same worlds.
internal sealed partial class VolumeWorldSlot
{
    private string? _autosaveRoot;
    private VolumeCheckpoint? _resumed;

    /// <summary>The state this session starts from: a chosen autosave, otherwise the last manual save.</summary>
    internal VolumeCheckpoint? Resume => _resumed ?? Checkpoint;
    internal bool ResumesAutosave => _resumed is not null;
    internal bool CanAutosave => _autosaveRoot is not null && !ReadOnly && !NeedsInventoryImport;

    internal void EnableAutosave() => _autosaveRoot = AutosaveRoot(root, id);

    internal bool TryResume(VolumeCheckpoint autosave)
    {
        if (autosave.Planet != (Cave?.Descriptor ?? Planet!.Descriptor) || ReadOnly || !InventoryCheckpoint.IsCurrent(autosave.Game))
            return false;
        _resumed = autosave;
        return true;
    }

    internal static string AutosaveRoot(string root, Guid world) => Path.Combine(
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)))!, "autosave", world.ToString("N"), "v2");

    /// <summary>
    /// Finds the newest autosave that is newer than the manual save. Returns null when there is none to offer.
    /// An autosave with an earlier tick belongs to progress that a manual save has replaced.
    /// </summary>
    /// <param name="settle">False only reads. True may also finish an interrupted autosave, as opening a world does.</param>
    internal static AutosaveOffer? ReadAutosave(string root, Guid world, VolumeCheckpoint? manual, bool settle)
    {
        AutosaveOffer? newest = null;
        var unreadable = false;
        try
        {
            var autosaves = AutosaveRoot(root, world);
            var manualSavedAt = manual is null ? null : SaveTime.OfVolume(root, world, manual.Generation);
            foreach (var id in List(autosaves))
            {
                using var slot = settle ? Open(autosaves, id, out _) : OpenForCatalogue(autosaves, id, out _);
                if (slot?.Checkpoint is not { } checkpoint)
                {
                    unreadable = true;
                    continue;
                }
                var savedAt = SaveTime.OfVolume(autosaves, id, checkpoint.Generation);
                if (manual is not null && (checkpoint.Planet != manual.Planet || checkpoint.Tick <= manual.Tick ||
                    checkpoint.TerrainRevision < manual.TerrainRevision || savedAt <= manualSavedAt))
                    continue;
                if (newest is null || savedAt > newest.SavedAt)
                    newest = new(checkpoint, savedAt);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            unreadable = true;
        }
        return newest ?? (unreadable ? new(null, null) : null);
    }

    /// <summary>Opens a world that was never saved by hand, so that one of its autosaves can continue in it.</summary>
    internal static VolumeWorldSlot? OpenUnsaved(string root, Guid id)
    {
        try
        {
            using var directory = new WorldCatalogueDirectory(root);
            using var manifest = directory.OpenManifest(id);
            return DescribeStored(directory.Root, id, manifest) is { } slot && slot.Storage.Load().Status == VolumeSlotStatus.Empty
                ? slot : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            return null;
        }
    }

    internal VolumeWorldSlot ReserveAutosave()
    {
        var target = Reserve(_autosaveRoot ?? throw new InvalidOperationException("Autosave is not enabled for this world."),
            Seed, Profile, terrainWorld);
        target.CaptureLooseBodies = () => CaptureLooseBodies?.Invoke() ?? SavedLooseBodySection();
        return target;
    }

    /// <summary>Lists this committed autosave and then removes the ones it replaces.</summary>
    internal void ListAutosave()
    {
        PublishManifest(Seed, Profile);
        foreach (var path in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(path);
            if (!Guid.TryParseExact(name, "N", out var other) || other == id)
                continue;
            try
            {
                // Another running game holds this file open. Its autosave stays.
                File.Delete(Path.Combine(path, "volume.writer"));
                File.Delete(ManifestPath(root, other));
                Directory.Delete(path, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Removing an old autosave is optional. The next session tries again.
            }
        }
    }
}
