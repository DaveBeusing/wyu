using Groundwork.Persistence;

namespace WorldsYetUnseen.Client;

/// <param name="Checkpoint">The newest autosave ahead of the manual save, or null.</param>
/// <param name="Unreadable">No autosave can be offered, and one that may be newer than the manual save could not be read.</param>
/// <param name="Replaceable">Autosaves that the next autosave may delete: the offered one and those a manual save has passed.</param>
internal sealed record AutosaveOffer(VolumeCheckpoint? Checkpoint, DateTimeOffset? SavedAt, bool Unreadable,
    IReadOnlyList<VolumeSaveOperation> Replaceable)
{
    internal bool Asks => Checkpoint is not null || Unreadable;
}

// Autosaves of a world live beside the world list in autosave/<world id>/v2, in the ordinary slot format.
// The manual slot never depends on them, so builds without autosave keep working with the same worlds.
internal sealed partial class VolumeWorldSlot
{
    private string? _autosaveRoot;
    private VolumeCheckpoint? _resumed;
    private readonly List<VolumeSaveOperation> _replaceable = [];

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

    /// <summary>Looks for autosaves that hold progress beyond the manual save.</summary>
    /// <remarks>
    /// The tick decides, because file times follow a clock that can be set back. They only pick the newest of
    /// several autosaves; the others stay. Nothing that was not read and offered or passed becomes replaceable.
    /// </remarks>
    /// <param name="settle">False only reads. True may also finish an interrupted autosave, as opening a world does.</param>
    internal static AutosaveOffer ReadAutosave(string root, Guid world, VolumeCheckpoint? manual, bool settle)
    {
        (VolumeCheckpoint Checkpoint, DateTimeOffset? SavedAt)? newest = null;
        var replaceable = new List<VolumeSaveOperation>();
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
                    // Its files stay. A manual save made after the last write ends the question about it.
                    DateTimeOffset? written = SaveTime.OfVolume(autosaves, id, 1), other = SaveTime.OfVolume(autosaves, id, 2);
                    unreadable |= manualSavedAt is null || !((other > written ? other : written ?? other) < manualSavedAt);
                    continue;
                }
                if (manual is not null && checkpoint.Tick <= manual.Tick)
                {
                    replaceable.Add(checkpoint.Operation);
                    continue;
                }
                if (manual is not null && (checkpoint.Planet != manual.Planet || checkpoint.TerrainRevision < manual.TerrainRevision))
                    continue;
                var savedAt = SaveTime.OfVolume(autosaves, id, checkpoint.Generation);
                if (newest is not { } best || savedAt > best.SavedAt)
                    newest = (checkpoint, savedAt);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            unreadable = true;
        }
        if (newest is { } offered)
            replaceable.Add(offered.Checkpoint.Operation);
        return new(newest?.Checkpoint, newest?.SavedAt, newest is null && unreadable, replaceable);
    }

    /// <summary>
    /// Opens a world whose own save cannot be continued, so that one of its autosaves can. The result has no checkpoint.
    /// It is writable only when the world was never saved by hand; a damaged save stays read-only.
    /// </summary>
    internal static VolumeWorldSlot? OpenWithoutSave(string root, Guid id)
    {
        try
        {
            using var directory = new WorldCatalogueDirectory(root);
            using var manifest = directory.OpenManifest(id);
            if (DescribeStored(directory.Root, id, manifest) is not { } slot)
                return null;
            var status = slot.Storage.Load().Status;
            if (status is not (VolumeSlotStatus.Empty or VolumeSlotStatus.Corrupt))
                return null;
            slot.ReadOnly = status == VolumeSlotStatus.Corrupt;
            return slot;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Copies an autosave into a new world, for a world whose manual save is damaged. Changes no existing file.</summary>
    internal VolumeWorldSlot? CopyAutosave(VolumeCheckpoint autosave)
    {
        try
        {
            using var target = Reserve(root, Seed, Profile, terrainWorld);
            var copied = target.Storage.CopyRecoveredCut(new(VolumeSlotStatus.ReadOnlyRecovery, autosave), Guid.NewGuid());
            if (copied is not { Status: VolumeSlotStatus.Committed, Checkpoint: { } checkpoint })
                return null;
            target.PublishManifest(Seed, Profile);
            var copy = checkpoint.Operation.SlotId;
            // The name is presentation only; failing to copy it must not fail the copy.
            if (WorldName.Read(root, id) is { } name)
                WorldName.TryWrite(root, copy, name);
            return OpenForCatalogue(root, copy, out _);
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

    /// <summary>Removes this session's own reservation if nothing was ever published in it.</summary>
    internal void RemoveUnused()
    {
        var directory = Path.Combine(root, id.ToString("N"));
        try
        {
            if (!File.Exists(ManifestPath(root, id)) && !File.Exists(Path.Combine(directory, "volume.a")) &&
                !File.Exists(Path.Combine(directory, "volume.b")) && Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // An empty reservation is never listed. Removing it is optional.
        }
    }

    /// <summary>Allows the next listed autosave to delete these, as long as they still hold the same state.</summary>
    internal void ReplaceAutosaves(IEnumerable<VolumeSaveOperation> autosaves) => _replaceable.AddRange(autosaves);

    /// <summary>Lists a committed autosave of this world and then removes the ones it replaces.</summary>
    internal void ListAutosave(VolumeWorldSlot autosave)
    {
        autosave.PublishManifest(Seed, Profile);
        foreach (var operation in _replaceable)
            RemoveAutosave(_autosaveRoot!, operation);
        _replaceable.Clear();
    }

    private static void RemoveAutosave(string root, VolumeSaveOperation operation)
    {
        var directory = Path.Combine(root, operation.SlotId.ToString("N"));
        try
        {
            using (var current = OpenForCatalogue(root, operation.SlotId, out _))
                if (current?.Checkpoint?.Operation != operation)
                    return;
            // Another running game holds this file open. Its autosave stays.
            File.Delete(Path.Combine(directory, "volume.writer"));
            File.Delete(ManifestPath(root, operation.SlotId));
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Removing an old autosave is optional.
        }
    }
}
