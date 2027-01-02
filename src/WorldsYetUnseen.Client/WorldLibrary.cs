using System.Globalization;
using System.Security.Cryptography;
using Groundwork.Persistence;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>The worlds of one folder for the start menu. It holds at most one open world.</summary>
/// <param name="test">The folder of the test worlds, which has one more kind.</param>
internal sealed class WorldLibrary(string root, bool test = false) : IWorldLibrary
{
    private const string TryAgain = "Its files were kept. Check storage access, then try again.";
    private static readonly (VolumeWorldSlot.WorldProfile Profile, WorldKind Kind)[] AllKinds =
    [
        (VolumeWorldSlot.WorldProfile.Seamed, new(CavePlanet.SeamedName, "Caves with coal and ore below high ridges. The start is at an open cave.")),
        (VolumeWorldSlot.WorldProfile.Reference, new(ReferencePlanet.DisplayName, "Biomes, weather, sky, shadows and vegetation.")),
        (VolumeWorldSlot.WorldProfile.SummitSea, new(ReferencePlanet.SummitSeaName, "Preview with continents, coasts, mountains and climate zones.")),
        (VolumeWorldSlot.WorldProfile.Cave, new(CavePlanet.Name, "The first cave world, on a smooth planet.", CavePlanet.Seed)),
        (VolumeWorldSlot.WorldProfile.Connected, new(CavePlanet.ConnectedName, "Caves below high ridges, without coal.", CavePlanet.Seed)),
        (VolumeWorldSlot.WorldProfile.OrbitDemo, new(OrbitDemoPreset.DisplayName, "A flight to orbit in the light of a sunset.", OrbitDemoPreset.Seed)),
    ];

    private readonly (VolumeWorldSlot.WorldProfile Profile, WorldKind Kind)[] _kinds =
        [.. AllKinds.Where(entry => test || entry.Profile != VolumeWorldSlot.WorldProfile.OrbitDemo)];
    private readonly WorldCatalogueReader _reader = new(root), _trash = new(WorldTrash.Root(root));
    private VolumeWorldSlot? _slot;
    private AutosaveOffer? _offer;

    internal bool IsTest => test;
    public string Title => test ? "Test worlds" : "Worlds";
    public ValueList<WorldKind> Kinds => [.. _kinds.Select(static entry => entry.Kind)];

    /// <summary>The open world now belongs to the caller.</summary>
    internal VolumeWorldSlot Take()
    {
        var slot = _slot ?? throw new InvalidOperationException("No world is open.");
        (_slot, _offer) = (null, null);
        return slot;
    }

    public WorldShelf List(bool deleted, string keep) =>
        Describe(deleted, (deleted ? _trash : _reader).Refresh(Guid.TryParseExact(keep, "N", out var world) ? world : null));

    public WorldShelf ListMore(bool deleted) => Describe(deleted, (deleted ? _trash : _reader).ReadNext());

    public WorldEntry Inspect(bool deleted, WorldEntry world) =>
        Describe(VolumeWorldSlot.ReadCatalogueMetadata(Folder(deleted), Parse(world.Id)), world);

    public WorldNews Rename(string id, string name) => new(id, WorldName.TryWrite(root, Parse(id), name) ? "World name saved."
        : $"The name could not be saved. {TryAgain}");

    public WorldNews Copy(string id)
    {
        var copied = VolumeWorldSlot.CopyWorld(root, Parse(id));
        return new(copied.World is { } copy ? copy.ToString("N") : id, copied.Message);
    }

    public WorldNews Delete(string id) => new(id, WorldTrash.Delete(root, Parse(id)) switch
    {
        WorldMoveResult.Moved => "The world was deleted. You can restore it from the deleted worlds.",
        WorldMoveResult.Busy => "This world is in use and was not deleted. Try again.",
        WorldMoveResult.Exists => "The deleted worlds already hold a world with this identity. Both were kept.",
        _ => $"This world could not be deleted. {TryAgain}",
    });

    public WorldNews Restore(string id) => WorldTrash.Restore(root, Parse(id)) switch
    {
        WorldMoveResult.Moved => new(id, "The world was restored."),
        WorldMoveResult.Busy => new("", "This world is in use and was not restored. Try again."),
        WorldMoveResult.Exists => new("", "The world list already holds a world with this identity. Both were kept."),
        _ => new("", $"This world could not be restored. {TryAgain}"),
    };

    public ulong DrawSeed(int kind) => _kinds[kind] switch
    {
        { Kind.Seed: { } only } => only,
        { Profile: VolumeWorldSlot.WorldProfile.Seamed } => CavePlanet.DrawSeed(RandomSeed),
        _ => RandomSeed(),
    };

    public WorldStep Create(int kind, string name, ulong? seed)
    {
        Close();
        var (profile, described) = _kinds[kind];
        try
        {
            _slot = described.Seed is { } only ? VolumeWorldSlot.Create(root, only, profile)
                : VolumeWorldSlot.CreateNew(root, seed ?? DrawSeed(kind), profile);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Refuse("The world could not be created. Check storage access, then try again.");
        }
        // A world without its name is still the world that the player wanted.
        if (name.Length > 0)
            WorldName.TryWrite(root, _slot.Id, name);
        return new(WorldOpening.Ready);
    }

    public WorldStep Open(string id)
    {
        Close();
        var world = Parse(id);
        _slot = VolumeWorldSlot.OpenForCatalogue(root, world, out var status);
        if (_slot is { NeedsInventoryImport: true } old)
        {
            if (old.InventoryImportError is not { } error)
                return new(WorldOpening.Import);
            Close();
            return Refuse($"{error}\nThe original save was kept.");
        }
        if (_slot is null && status is not (VolumeSlotStatus.Empty or VolumeSlotStatus.Corrupt))
            return Refuse(Explain(status, unreadable: false));
        _offer = VolumeWorldSlot.ReadAutosave(root, world, _slot?.Checkpoint, settle: true);
        if (_slot is null && _offer.Checkpoint is not null)
            _slot = VolumeWorldSlot.OpenWithoutSave(root, world);
        return _slot is null ? Refuse(Explain(status, _offer.Unreadable)) : Ask(_slot, _offer);
    }

    public WorldStep Answer(string answer)
    {
        if (_slot is not { } slot || _offer is not { } offer)
            throw new InvalidOperationException("No world waits for an answer.");
        switch (answer)
        {
            case StartPages.Retry:
                _offer = VolumeWorldSlot.ReadAutosave(root, slot.Id, slot.Checkpoint, settle: true);
                return Ask(slot, _offer);
            case StartPages.Autosave when slot.ReadOnly:
                var copy = slot.CopyAutosave(offer.Checkpoint!);
                Close();
                _slot = copy;
                return copy is null ? Refuse("The autosave could not be copied into a new world. All files were kept.") : new(WorldOpening.Ready);
            case StartPages.Autosave when !slot.TryResume(offer.Checkpoint!):
                Close();
                return Refuse("The autosave does not match this world. All files were kept.");
        }
        slot.ReplaceAutosaves(offer.Replaceable);
        return new(WorldOpening.Ready);
    }

    public void Close()
    {
        _slot?.Dispose();
        (_slot, _offer) = (null, null);
    }

    public void Dispose()
    {
        Close();
        _reader.Dispose();
        _trash.Dispose();
    }

    /// <summary>The world that was saved last, found by the times of its files alone.</summary>
    internal (string Id, string Title, DateTimeOffset Saved)? FindNewest()
    {
        using var reader = new WorldCatalogueReader(root);
        (Guid Id, DateTimeOffset Saved)? newest = null;
        for (var page = reader.ReadNext(); ; page = reader.ReadNext())
        {
            foreach (var world in page.Slots)
                if (FindNewestFile(root, world) is { } saved && !(newest?.Saved >= saved))
                    newest = (world, saved);
            if (!page.HasMore)
                break;
        }
        return newest is { } last
            ? (last.Id.ToString("N"), new WorldEntry(last.Id.ToString("N"), WorldName.Read(root, last.Id) ?? "").Title, last.Saved) : null;
    }

    // After a crash the last progress may be only in an autosave, also in a world that was never saved by hand.
    private static DateTimeOffset? FindNewestFile(string folder, Guid world)
    {
        var newest = SaveTime.NewestOfWorld(folder, world);
        try
        {
            var autosaves = VolumeWorldSlot.AutosaveRoot(folder, world);
            if (Directory.Exists(autosaves))
                foreach (var autosave in VolumeWorldSlot.List(autosaves))
                    if (SaveTime.NewestOfWorld(autosaves, autosave) is { } saved && !(newest >= saved))
                        newest = saved;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The time only sorts. Opening the world reports what cannot be read.
        }
        return newest;
    }

    private string Folder(bool deleted) => deleted ? WorldTrash.Root(root) : root;

    private WorldStep Ask(VolumeWorldSlot slot, AutosaveOffer offer)
    {
        if (!offer.Asks)
        {
            slot.ReplaceAutosaves(offer.Replaceable);
            return new(WorldOpening.Ready);
        }
        return new(WorldOpening.Autosave)
        {
            Autosave = new(new WorldEntry(slot.Id.ToString("N"), WorldName.Read(root, slot.Id) ?? "").Title)
            {
                Autosaved = offer.Checkpoint is null ? null : Format(offer.SavedAt),
                Saved = slot.Checkpoint is { } saved ? Format(SaveTime.OfVolume(root, slot.Id, saved.Generation)) : null,
                Damaged = slot.ReadOnly,
            },
        };
    }

    private WorldShelf Describe(bool deleted, WorldCataloguePage page)
    {
        var folder = Folder(deleted);
        return new(
        [
            // The last save is what the player looks for. Identities alone have no order that means something.
            .. page.Slots.OrderByDescending(world => FindNewestFile(folder, world))
                .Select(world => new WorldEntry(world.ToString("N"), WorldName.Read(folder, world) ?? "") { Saved = Format(SaveTime.NewestOfWorld(folder, world)) }),
        ], page.HasMore, !deleted && WorldTrash.HasWorlds(root), page.Status == WorldCatalogueScanStatus.Unavailable
            ? $"The {(deleted ? "deleted worlds are" : "world list is")} unavailable. Check storage access, then refresh." : "");
    }

    internal static WorldEntry Describe(WorldCatalogueMetadata read, WorldEntry known)
    {
        var condition = read.CheckpointStatus switch
        {
            VolumeSlotStatus.Verified or VolumeSlotStatus.Mismatch => WorldCondition.Good,
            VolumeSlotStatus.ReadOnlyRecovery => WorldCondition.ReadOnly,
            VolumeSlotStatus.Empty => WorldCondition.Unsaved,
            VolumeSlotStatus.Incompatible => WorldCondition.Newer,
            VolumeSlotStatus.Corrupt => WorldCondition.Damaged,
            _ => WorldCondition.Busy,
        };
        return known with
        {
            Condition = condition, Name = read.Name ?? "", Seed = read.Seed,
            Profile = read.Profile is { } profile && Enum.IsDefined(profile) ? VolumeWorldSlot.ProfileName(profile) : "",
            Saved = condition == WorldCondition.Unsaved ? "" : read.SavedAt is { } saved ? SaveTime.Format(saved) : known.Saved,
            Autosaved = Format(read.AutosavedAt), Finding = condition == WorldCondition.Busy ? read.Notice : "",
        };
    }

    private static string Explain(VolumeSlotStatus status, bool unreadable) => status switch
    {
        VolumeSlotStatus.Incompatible => "This world has incompatible or missing metadata. Its files were kept.",
        VolumeSlotStatus.Corrupt => "This world has damaged checkpoint data. Its files were kept." +
            (unreadable ? "\nIts autosave could not be read either. Open it again to retry." : ""),
        VolumeSlotStatus.Empty => unreadable ? "This world was never saved by hand and its autosave could not be read.\nIts files were kept. Open it again to retry."
            : "This world has no save yet.",
        VolumeSlotStatus.Busy or VolumeSlotStatus.Indeterminate => "This world could not be opened while busy or recovering. Try again.",
        _ => "This world could not be opened. Check storage access, then try again.",
    };

    private static WorldStep Refuse(string reason) => new(WorldOpening.Refused) { Reason = reason };
    private static Guid Parse(string id) => Guid.ParseExact(id, "N");
    private static string Format(DateTimeOffset? time) => time is { } known ? SaveTime.Format(known) : "";
    private static ulong RandomSeed() => BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong)));
}
