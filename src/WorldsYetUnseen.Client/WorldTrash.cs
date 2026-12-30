namespace WorldsYetUnseen.Client;

internal enum WorldMoveResult { Moved, Busy, Exists, Failed }

/// <summary>
/// Deleted worlds, kept until they are restored. The trash is a second world list in <c>trash/v2</c> beside the first one,
/// so names, saves and autosaves are read there like in any other list. Nothing in it is ever removed by the game.
/// </summary>
internal static class WorldTrash
{
    internal static string Root(string root) => Path.Combine(
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)))!, "trash", "v2");

    internal static bool HasWorlds(string root)
    {
        var trash = Root(root);
        if (!Directory.Exists(trash))
            return false;
        using var reader = new WorldCatalogueReader(trash);
        var page = reader.ReadNext();
        return !page.Slots.IsEmpty || page.HasMore;
    }

    internal static WorldMoveResult Delete(string root, Guid world) => Move(root, Root(root), world);

    internal static WorldMoveResult Restore(string root, Guid world) => Move(Root(root), root, world);

    /// <summary>Renames the parts of a world on the same drive and never replaces a file.</summary>
    /// <remarks>
    /// A failed step undoes the earlier ones. After a crash in between, the world is incomplete in both lists;
    /// deleting or restoring it again moves the rest, because parts that already moved are skipped.
    /// </remarks>
    private static WorldMoveResult Move(string from, string to, Guid world)
    {
        var moved = new Stack<(string From, string To)>();
        try
        {
            if (world == Guid.Empty)
                return WorldMoveResult.Failed;
            Directory.CreateDirectory(to);
            using var source = new WorldCatalogueDirectory(from);
            using var target = new WorldCatalogueDirectory(to);
            var name = world.ToString("N");
            var autosaves = AutosaveFolder(source.Root, world);
            foreach (var folder in new[] { autosaves, AutosaveFolder(target.Root, world) })
            {
                ThrowIfLink(Path.GetDirectoryName(folder)!);
                ThrowIfLink(folder);
            }
            if (InBoth(name) || InBoth($"{name}.wyu"))
                return WorldMoveResult.Exists;
            ThrowIfInUse(Path.Combine(source.Root, name));
            var slots = Path.Combine(autosaves, "v2");
            if (Directory.Exists(slots))
                foreach (var slot in Directory.EnumerateDirectories(slots))
                    ThrowIfInUse(slot);

            Step(Path.Combine(source.Root, name), Path.Combine(target.Root, name));
            // Another running game may have autosaved a world after it was deleted. Both sets are kept then.
            var others = Path.Combine(AutosaveFolder(target.Root, world), "v2");
            if (!Directory.Exists(others))
                Step(autosaves, AutosaveFolder(target.Root, world));
            else if (Directory.Exists(slots))
                foreach (var entry in Directory.GetFileSystemEntries(slots))
                    Step(entry, Path.Combine(others, Path.GetFileName(entry)));
            // A world that was renamed between an interrupted move and this one has two names. That must not stop it.
            if (!InBoth($"{name}.name"))
                Step(Path.Combine(source.Root, $"{name}.name"), Path.Combine(target.Root, $"{name}.name"));
            Step(Path.Combine(source.Root, $"{name}.wyu"), Path.Combine(target.Root, $"{name}.wyu"));
            RemoveEmpty(slots);
            RemoveEmpty(autosaves);
            return moved.Count > 0 ? WorldMoveResult.Moved : WorldMoveResult.Failed;

            bool InBoth(string part) => Path.Exists(Path.Combine(source.Root, part)) && Path.Exists(Path.Combine(target.Root, part));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            while (moved.TryPop(out var step))
                try { Directory.Move(step.To, step.From); }
                catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
                {
                    // The part stays complete in the other list; moving the world again picks it up.
                }
            return error is IOException && (error.HResult & 0xffff) is 32 or 33 ? WorldMoveResult.Busy : WorldMoveResult.Failed;
        }

        // Directory.Move renames files as well, and fails when the target exists.
        void Step(string old, string next)
        {
            if (!Path.Exists(old))
                return;
            Directory.CreateDirectory(Path.GetDirectoryName(next)!);
            Directory.Move(old, next);
            moved.Push((old, next));
        }
    }

    // Moving autosaves one by one leaves their folder. It is only removed when nothing is in it.
    private static void RemoveEmpty(string folder)
    {
        try { Directory.Delete(folder); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static string AutosaveFolder(string root, Guid world) => Path.GetDirectoryName(VolumeWorldSlot.AutosaveRoot(root, world))!;

    // The two world lists check their own path. The autosave folders beside them get the same rule here.
    private static void ThrowIfLink(string folder)
    {
        if (Path.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("An autosave folder is a link.");
    }

    // Another running game that writes this slot holds one of these files open.
    private static void ThrowIfInUse(string slot)
    {
        foreach (var name in new[] { "volume.writer", "volume.lock" })
        {
            var path = Path.Combine(slot, name);
            if (File.Exists(path))
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) { }
        }
    }
}
