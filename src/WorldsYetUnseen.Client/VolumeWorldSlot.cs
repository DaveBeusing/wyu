using System.Buffers.Binary;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed record InventoryImportResult(VolumeWorldSlot? Slot, VolumeSlotStatus Status, string? Reason = null);

internal sealed partial class VolumeWorldSlot(string root, Guid id, Guid lineage, Guid terrainWorld, ReferencePlanet? planet,
    CavePlanet? cave, bool orbitDemo = false) : IDisposable
{
    internal Func<byte[]>? CaptureLooseBodies { get; set; }

    private const int LegacyManifestBytes = 32;
    private const int ManifestBytes = 49;
    private const int OutpostManifestBytes = 50;
    private const int WreckManifestBytes = 51;
    private VolumeCheckpointWriter? _writer;
    private bool _retry;

    internal ReferencePlanet? Planet { get; } = planet;
    internal CavePlanet? Cave { get; } = cave;
    internal VolumeCheckpointSlot Storage { get; private set; } = new(root, id, lineage, (cave?.Descriptor ?? planet!.Descriptor), InventoryCheckpoint.Validate);
    internal VolumeCheckpoint? Checkpoint { get; private set; }
    internal bool OrbitDemo { get; } = orbitDemo;
    /// <summary>Whether this world has abandoned outposts. Its manifest decides, so a world from before they existed never gets any.</summary>
    internal bool HasOutposts => Ruins >= WorldRuinSet.Outposts;
    /// <summary>Whether crashes left craters and wrecks in this world. Its manifest decides too, because the craters are part of the ground.</summary>
    internal bool HasWrecks => Ruins >= WorldRuinSet.OutpostsAndWrecks;
    private WorldRuinSet Ruins { get; init; }
    internal bool ReadOnly { get; private set; }
    internal bool HasPendingWrite => _retry;
    internal Guid Id => id;
    internal string Root => root;
    private ulong Seed => (Cave?.Descriptor ?? Planet!.Descriptor).Seed;
    private WorldProfile Profile => OrbitDemo ? WorldProfile.OrbitDemo : Cave is null ? Planet!.World switch
        {
            ReferenceWorld.SummitSea => WorldProfile.SummitSea,
            ReferenceWorld.AlpineSummitSea => WorldProfile.AlpineSummitSea,
            _ => WorldProfile.Reference,
        } :
        Cave.HasCoal ? WorldProfile.Seamed : Cave.Connected ? WorldProfile.Connected : WorldProfile.Cave;
    internal bool NeedsInventoryImport => Checkpoint is { } cut && !InventoryCheckpoint.IsCurrent(cut.Game);
    internal string? InventoryImportError => NeedsInventoryImport && Checkpoint is { } cut &&
        InventoryCheckpoint.Read(cut, out _, out _, out _) != SaveGameValidation.Valid
        ? "The original inventory cannot be represented within the new save limits. The original slot is preserved."
        : null;

    internal static WorldProfile DefaultProfile => WorldProfile.Seamed;

    /// <summary>The number of a profile is stored in the world manifest and never changes.</summary>
    internal enum WorldProfile { Reference, Cave, Connected, OrbitDemo, Seamed, SummitSea, AlpineSummitSea }

    /// <summary>What a world was created with. Each step has everything of the one before.</summary>
    internal enum WorldRuinSet { None, Outposts, OutpostsAndWrecks }

    internal static string ProfileName(WorldProfile profile) => profile switch
    {
        WorldProfile.OrbitDemo => OrbitDemoPreset.DisplayName,
        WorldProfile.Reference => ReferencePlanet.DisplayName,
        // A player sees one world. Older ones only keep their smooth mountains.
        WorldProfile.SummitSea or WorldProfile.AlpineSummitSea => ReferencePlanet.SummitSeaName,
        WorldProfile.Cave => CavePlanet.Name,
        WorldProfile.Connected => CavePlanet.ConnectedName,
        WorldProfile.Seamed => CavePlanet.SeamedName,
        _ => throw new ArgumentOutOfRangeException(nameof(profile)),
    };

    /// <summary>A world that the player starts. It has abandoned outposts and wrecks where its profile allows them.</summary>
    internal static VolumeWorldSlot CreateNew(string root, ulong seed, WorldProfile profile) =>
        Create(root, seed, profile, Allowed(profile));

    // Only the generator of Summit Sea can put craters into its ground.
    private static WorldRuinSet Allowed(WorldProfile profile) => profile switch
    {
        WorldProfile.SummitSea or WorldProfile.AlpineSummitSea => WorldRuinSet.OutpostsAndWrecks,
        WorldProfile.Reference => WorldRuinSet.Outposts,
        _ => WorldRuinSet.None,
    };

    internal static VolumeWorldSlot Create(string root, ulong seed, WorldProfile profile, WorldRuinSet ruins = WorldRuinSet.None)
    {
        var slot = Reserve(root, seed, profile, ruins: ruins);
        slot.PublishManifest(seed, profile);
        return slot;
    }

    internal static ulong? ReadManifestSeed(string root, Guid id)
    {
        try
        {
            using var manifest = new FileStream(ManifestPath(root, id), FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> prefix = stackalloc byte[16];
            if (manifest.Length < prefix.Length)
                return null;
            manifest.ReadExactly(prefix);
            return prefix[..6].SequenceEqual("WYUVOL"u8) ? BinaryPrimitives.ReadUInt64LittleEndian(prefix[8..]) : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal static VolumeWorldSlot Create(string root, ulong seed, bool cave = false, bool connected = false,
        bool orbitDemo = false)
    {
        if (orbitDemo && (cave || connected))
            throw new ArgumentException("The Orbit demo uses the reference planet.", nameof(orbitDemo));
        return Create(root, seed, orbitDemo ? WorldProfile.OrbitDemo : connected ? WorldProfile.Connected :
            cave ? WorldProfile.Cave : WorldProfile.Reference);
    }

    internal static VolumeWorldSlot? Open(string root, Guid id, out VolumeSlotStatus status)
    {
        status = VolumeSlotStatus.Incompatible;
        if (id == Guid.Empty)
            return null;
        try
        {
            using var manifest = new FileStream(ManifestPath(root, id), FileMode.Open, FileAccess.Read, FileShare.Read);
            if (DescribeStored(root, id, manifest) is not { } slot)
                return null;
            var loaded = slot.Storage.Load();
            status = loaded.Status;
            if (loaded.Status is not (VolumeSlotStatus.Loaded or VolumeSlotStatus.ReadOnlyRecovery) || loaded.Checkpoint is null)
                return null;
            slot.Checkpoint = loaded.Checkpoint;
            slot.ReadOnly = loaded.Status == VolumeSlotStatus.ReadOnlyRecovery;
            return slot;
        }
        catch (IOException error)
        {
            status = (error.HResult & 0xffff) is 32 or 33 ? VolumeSlotStatus.Busy :
                error is FileNotFoundException or DirectoryNotFoundException ? VolumeSlotStatus.Incompatible : VolumeSlotStatus.StorageError;
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            status = VolumeSlotStatus.StorageError;
            return null;
        }
    }

    private static VolumeWorldSlot? DescribeStored(string root, Guid id, FileStream manifest)
    {
        var length = manifest.Length;
        if (length is not (LegacyManifestBytes or ManifestBytes or OutpostManifestBytes or WreckManifestBytes))
            return null;
        Span<byte> bytes = stackalloc byte[(int)length];
        manifest.ReadExactly(bytes);
        var slotLineage = new Guid(bytes.Slice(16, 16));
        if (slotLineage == Guid.Empty || !TryReadProfile(bytes, id, out var profile, out var worldIdentity, out var ruins))
            return null;
        var seed = BinaryPrimitives.ReadUInt64LittleEndian(bytes[8..]);
        if (profile == WorldProfile.Cave && seed != CavePlanet.Seed)
            return null;
        return Describe(root, id, slotLineage, worldIdentity, seed, profile, ruins);
    }

    internal static Guid[] List(string root) => Directory.Exists(root)
        ? Directory.EnumerateDirectories(root).Select(Path.GetFileName)
            .Where(static name => Guid.TryParseExact(name, "N", out _)).Select(static name => Guid.ParseExact(name!, "N"))
            .Where(id => id != Guid.Empty && File.Exists(ManifestPath(root, id))).Order().ToArray()
        : [];

    internal VolumeSlotResult Save(VolumeCheckpointCut cut, ulong environmentTick, CancellationToken token)
    {
        var transferred = false;
        try
        {
            if (ReadOnly)
                return new(VolumeSlotStatus.ReadOnlyRecovery);
            if (NeedsInventoryImport)
                return new(VolumeSlotStatus.Incompatible);
            if (token.IsCancellationRequested)
                return new(VolumeSlotStatus.Canceled);
            if (OpenWriter() is { } refused)
                return refused;

            var looseSection = CaptureLooseBodies?.Invoke() ?? SavedLooseBodySection();
            var admitted = _writer!.TryAdmit(cut, 1, (root, buffer) => root.State is CaveInventory state
                ? InventoryCheckpoint.Write(state.Items, state.Construction, state.Landing, root.Player, root.Terrain.TerrainRevision,
                    environmentTick, state.Craft, looseSection, state.Waypoints, state.Power, state.Life, state.Outposts, buffer.Span)
                : -1);
            if (admitted != VolumeCaptureAdmission.Accepted)
                return new(admitted switch
                {
                    VolumeCaptureAdmission.Busy => VolumeSlotStatus.Busy,
                    VolumeCaptureAdmission.Stale => VolumeSlotStatus.Stale,
                    _ => VolumeSlotStatus.InvalidCheckpoint
                });
            transferred = true;
            _retry = true;
            return Execute(token);
        }
        finally
        {
            if (!transferred)
                cut.Dispose();
        }
    }

    /// <summary>Claims the slot for writing. Returns the reason when it cannot be claimed.</summary>
    internal VolumeSlotResult? OpenWriter()
    {
        if (_writer is not null)
            return null;
        _writer = Storage.OpenWriter(out var opened);
        if (_writer is null)
            return opened;
        if (opened.Checkpoint?.Generation == Checkpoint?.Generation)
            return null;
        _writer.Dispose();
        _writer = null;
        return new(VolumeSlotStatus.Stale);
    }

    private byte[] SavedLooseBodySection()
    {
        if (Resume is not { } checkpoint) return [];
        if (InventoryCheckpoint.Read(checkpoint, out _, out _, out _, out _, out _, out var bodies) != SaveGameValidation.Valid)
            throw new InvalidDataException("Invalid loose-body checkpoint.");
        return EncodeLooseBodies(bodies);
    }
    private static byte[] EncodeLooseBodies(LooseBodySnapshot[]? bodies)
    {
        if (bodies is null) return [];
        var result = new byte[LooseBodyCheckpoint.HeaderBytes + bodies.Length * LooseBodyCheckpoint.RecordBytes];
        if (LooseBodyCheckpoint.Write(bodies, result) != result.Length) throw new InvalidDataException("Invalid loose bodies.");
        return result;
    }

    internal VolumeSlotResult Execute(CancellationToken token)
    {
        var result = _writer?.ExecutePending(token) ?? new VolumeSlotResult(VolumeSlotStatus.Empty);
        _retry = result.Status is VolumeSlotStatus.Busy or VolumeSlotStatus.Indeterminate or VolumeSlotStatus.StorageError;
        if (result.Status is VolumeSlotStatus.Committed or VolumeSlotStatus.AlreadyCommitted)
            Checkpoint = result.Checkpoint;
        return result;
    }

    internal InventoryImportResult ImportInventory(VolumeCheckpointCut cut, CancellationToken token)
    {
        var transferred = false;
        try
        {
            if (!NeedsInventoryImport || Checkpoint is not { } source)
                return new(null, VolumeSlotStatus.Incompatible, "The selected slot has no supported legacy checkpoint to import.");
            if (token.IsCancellationRequested)
                return new(null, VolumeSlotStatus.Canceled, "The import was canceled.");
            if (InventoryCheckpoint.Read(source, out var inventory, out var construction, out var landing, out var environmentTick, out var craft, out var looseBodies) !=
                SaveGameValidation.Valid || inventory is null || construction is null)
                return new(null, VolumeSlotStatus.Incompatible, "The original inventory cannot be represented within the new save limits.");

            var expected = new byte[VolumeCheckpoint.MaximumGameBytes];
            var length = InventoryCheckpoint.Write(inventory, construction, landing, source.Player, source.TerrainRevision, environmentTick, craft, EncodeLooseBodies(looseBodies), expected);
            if (length < 0)
                return new(null, VolumeSlotStatus.InvalidCheckpoint, "The imported game state exceeds its save budget.");
            var profile = Profile;

            // Keep terrain identity, but reserve a different save ID and lineage. Publish its menu entry only after readback.
            using var target = Reserve(root, source.Planet.Seed, profile, terrainWorld);
            transferred = true;
            var saved = target.Save(cut, environmentTick, token);
            if (target.HasPendingWrite)
                saved = target.Execute(token);
            var loaded = target.Storage.Load();
            if (loaded.Status != VolumeSlotStatus.Loaded || loaded.Checkpoint is not { } restored ||
                restored.Generation != 1 || restored.Planet != source.Planet || restored.Player != source.Player ||
                restored.TerrainRevision != source.TerrainRevision || !restored.Overlay.SequenceEqual(source.Overlay) ||
                !restored.Game.SequenceEqual(expected.AsSpan(0, length)))
            {
                var committed = saved.Status is VolumeSlotStatus.Committed or VolumeSlotStatus.AlreadyCommitted;
                return new(null, committed ? VolumeSlotStatus.InvalidCheckpoint : saved.Status,
                    committed ? "The new slot did not reproduce the original checkpoint." : $"The import could not save ({saved.Status}).");
            }

            target.PublishManifest(source.Planet.Seed, profile);
            // The name is presentation only; failing to copy it must not fail a verified import.
            if (WorldName.Read(root, id) is { } name)
                WorldName.TryWrite(root, restored.Operation.SlotId, name);
            var verified = Open(root, restored.Operation.SlotId, out var verifiedStatus);
            return verified is not null && verifiedStatus == VolumeSlotStatus.Loaded
                ? new(verified, VolumeSlotStatus.Committed)
                : new(null, verifiedStatus, $"The imported slot could not be opened ({verifiedStatus}).");
        }
        catch (IOException)
        {
            return new(null, VolumeSlotStatus.StorageError, "The new slot could not be written or read back.");
        }
        catch (UnauthorizedAccessException)
        {
            return new(null, VolumeSlotStatus.StorageError, "The save folder does not permit the import.");
        }
        finally
        {
            if (!transferred)
                cut.Dispose();
        }
    }

    public void Dispose() => _writer?.Dispose();

    private static VolumeWorldSlot Reserve(string root, ulong seed, WorldProfile profile, Guid? worldIdentity = null,
        WorldRuinSet ruins = WorldRuinSet.None)
    {
        Directory.CreateDirectory(root);
        var id = Guid.NewGuid();
        var lineage = Guid.NewGuid();
        var slot = Describe(root, id, lineage, worldIdentity ?? id, seed, profile, ruins);
        try
        {
            slot.Storage = VolumeCheckpointSlot.Reserve(root, id, lineage, slot.Cave?.Descriptor ?? slot.Planet!.Descriptor,
                InventoryCheckpoint.Validate);
        }
        catch
        {
            slot.RemoveUnused();
            throw;
        }
        return slot;
    }

    private static VolumeWorldSlot Describe(string root, Guid id, Guid lineage, Guid worldIdentity, ulong seed, WorldProfile profile,
        WorldRuinSet ruins)
    {
        var cave = profile is WorldProfile.Cave or WorldProfile.Connected or WorldProfile.Seamed
            ? new CavePlanet(worldIdentity, seed, profile == WorldProfile.Connected, profile == WorldProfile.Seamed) : null;
        return new(root, id, lineage, worldIdentity, cave is null ? new ReferencePlanet(worldIdentity, seed,
                profile switch
                {
                    WorldProfile.SummitSea => ReferenceWorld.SummitSea,
                    WorldProfile.AlpineSummitSea => ReferenceWorld.AlpineSummitSea,
                    _ => ReferenceWorld.FarHorizon,
                }, ruins >= WorldRuinSet.OutpostsAndWrecks) : null,
            cave, profile == WorldProfile.OrbitDemo) { Ruins = ruins };
    }

    private static bool TryReadProfile(ReadOnlySpan<byte> bytes, Guid id, out WorldProfile profile, out Guid worldIdentity,
        out WorldRuinSet ruins)
    {
        var magic = bytes[..8];
        ruins = bytes.Length == OutpostManifestBytes && magic.SequenceEqual("WYUVOL06"u8) ? WorldRuinSet.Outposts :
            bytes.Length == WreckManifestBytes && magic.SequenceEqual("WYUVOL07"u8) ? WorldRuinSet.OutpostsAndWrecks : WorldRuinSet.None;
        if (ruins != WorldRuinSet.None)
        {
            profile = (WorldProfile)bytes[48];
            worldIdentity = new(bytes.Slice(32, 16));
            // Another version of the rules would put other outposts or wrecks below the saved changes.
            return worldIdentity != Guid.Empty && ruins <= Allowed(profile) && bytes[49] == OutpostPlanner.Version &&
                (ruins < WorldRuinSet.OutpostsAndWrecks || bytes[50] == WreckPlanner.Version);
        }

        if (bytes.Length == ManifestBytes && magic.SequenceEqual("WYUVOL05"u8))
        {
            profile = (WorldProfile)bytes[48];
            worldIdentity = new(bytes.Slice(32, 16));
            return worldIdentity != Guid.Empty && Enum.IsDefined(profile);
        }

        worldIdentity = id;
        profile = magic.SequenceEqual("WYUVOL01"u8) ? WorldProfile.Reference :
            magic.SequenceEqual("WYUVOL02"u8) ? WorldProfile.Cave :
            magic.SequenceEqual("WYUVOL03"u8) ? WorldProfile.Connected :
            magic.SequenceEqual("WYUVOL04"u8) ? WorldProfile.OrbitDemo : (WorldProfile)(-1);
        return bytes.Length == LegacyManifestBytes && Enum.IsDefined(profile);
    }

    private void PublishManifest(ulong seed, WorldProfile profile)
    {
        Span<byte> bytes = stackalloc byte[HasWrecks ? WreckManifestBytes : HasOutposts ? OutpostManifestBytes : ManifestBytes];
        (HasWrecks ? "WYUVOL07"u8 : HasOutposts ? "WYUVOL06"u8 : "WYUVOL05"u8).CopyTo(bytes);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes[8..], seed);
        lineage.TryWriteBytes(bytes[16..]);
        terrainWorld.TryWriteBytes(bytes[32..]);
        bytes[48] = (byte)profile;
        if (HasOutposts)
            bytes[49] = OutpostPlanner.Version;
        if (HasWrecks)
            bytes[50] = WreckPlanner.Version;
        var path = ManifestPath(root, id);
        var candidate = path + ".pending";
        using (var manifest = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            manifest.Write(bytes);
            manifest.Flush(flushToDisk: true);
        }
        File.Move(candidate, path);
    }

    private static string ManifestPath(string root, Guid id) => Path.Combine(root, $"{id:N}.wyu");
}
