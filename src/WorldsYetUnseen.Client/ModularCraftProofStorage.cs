using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed partial class ModularCraftProofHost
{
    private static readonly Guid ProofSaveSlot = new("7e5627fd-39a4-4c50-93f9-225f0ab5493b");
    private static readonly Guid ProofSaveLineage = new("ea92b052-69ca-46a1-a2f0-424b7ca93dc3");
    private static readonly Guid ProofSaveNonce = new("bd2032c7-4664-44f8-9172-7cd8b48809ef");
    private bool hasRestoredEnvironment;
    private ulong restoredEnvironmentTick;
    private ulong restoredEnvironmentCoreTick;
    private PlanetWalkState? savedCheckpointPlayer;

    /// <summary>The saved game clock continues even though restoration creates a fresh Core runtime.</summary>
    internal ulong CheckpointEnvironmentTick => hasRestoredEnvironment
        ? checked(restoredEnvironmentTick + (tick - restoredEnvironmentCoreTick)) : tick;

    /// <summary>Proof-only save/continue through the real volume codec and complete game envelope.
    /// Reconstructs the declared normal slab; native F5 uses VolumeWorldSlot for arbitrary worlds.</summary>
    internal ModularCraftProofHost SaveAndRecreate(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Check(source.Top == 16 && source.HalfWidth == 8, "Checkpoint proof requires its declared restored slab.");
        // Never overwrite unknown, future, damaged or oversized pre-existing output.
        if (File.Exists(path)) _ = ReadProofCheckpoint(path);
        var publication = World.Publication.Committed.Read();
        var terrainRoot = publication.Root as VolumeWorldRoot ?? throw new InvalidOperationException("Missing proof terrain root.");
        var gameRoot = terrainRoot.State as CaveInventory ?? throw new InvalidOperationException("Missing proof game root.");
        Check(gameRoot.Craft is not null, "Missing committed craft for checkpoint.");
        var environmentTick = CheckpointEnvironmentTick;
        // The headless host has no walking avatar. Retain a parked checkpoint metadata pose;
        // this is not a claim that the native player is restored by this headless fixture.
        var player = terrainRoot.Player ?? savedCheckpointPlayer ??
            new PlanetWalkState(gameRoot.Landing?.Foot ?? new PlanetVector(0, 0, 18), new(1, 0, 0), default);
        var game = new byte[VolumeCheckpoint.MaximumGameBytes];
        int gameLength = InventoryCheckpoint.Write(gameRoot.Items, gameRoot.Construction, gameRoot.Landing,
            player, terrainRoot.Terrain.TerrainRevision, environmentTick, gameRoot.Craft, game);
        Check(gameLength > 0, "Whole game checkpoint exceeded its bounded envelope.");
        byte[] overlay;
        using (var terrain = Terrain.TryRead() ?? throw new InvalidOperationException("No terrain checkpoint read."))
        {
            Check(terrain.Info == terrainRoot.Terrain, "Checkpoint terrain identity changed.");
            // This prescribed scene changes its source between declared slabs, never edits the overlay.
            // A nonempty overlay needs the native slot restore route, not a pretend slab reconstruction.
            overlay = new byte[8]; // Checkpoint format: zero density rows and zero material rows.
            if (terrain.EditOverlayBytes == 0)
            {
                // Noneditable coordinators have no overlay lineage and expose no serialized overlay.
                Check(terrain.EditLineage is null &&
                    !terrain.TryWriteEditOverlay(Span<byte>.Empty, out int absentLength) && absentLength == 0,
                    "Unexpected absent-overlay checkpoint contract.");
            }
            else
            {
                Check(terrain.EditOverlayBytes == overlay.Length,
                    "Headless slab checkpoint does not restore arbitrary overlay edits.");
                Check(terrain.TryWriteEditOverlay(overlay, out int overlayLength) && overlayLength == overlay.Length &&
                    overlay.AsSpan().SequenceEqual(new byte[8]), "Checkpoint overlay must be canonically empty.");
            }
        }
        var checkpoint = new VolumeCheckpoint(new(ProofSaveSlot, 0, ProofSaveNonce), ProofSaveLineage,
            Descriptor, tick, terrainRoot.Terrain.TerrainRevision, overlay, game.AsSpan(0, gameLength), player: player);
        byte[] encoded = VolumeCheckpointCodec.Encode(checkpoint);
        WriteProofCheckpoint(path, encoded);
        var restored = ReadProofCheckpoint(path);
        Check(InventoryCheckpoint.Read(restored, out var items, out var construction, out var landing,
            out ulong loadedEnvironmentTick, out var craft) == SaveGameValidation.Valid &&
            items is not null && construction is not null && craft is not null, "Whole game checkpoint restore failed.");
        Check(craft == gameRoot.Craft && loadedEnvironmentTick == environmentTick,
            "Checkpoint changed canonical body, accepted counter, reserve or environment clock.");

        ModularCraftProofHost? replacement = null;
        try
        {
            replacement = new ModularCraftProofHost();
            var freshRoot = (VolumeWorldRoot)replacement.World.Publication.Committed.Read().Root;
            var restoredRoot = new CaveInventory(freshRoot.World, items!, landing)
            { Construction = construction!, Craft = craft };
            replacement.PublishRestoredGameRoot(restoredRoot);
            replacement.savedCheckpointPlayer = restored.Player;
            replacement.hasRestoredEnvironment = true;
            replacement.restoredEnvironmentTick = loadedEnvironmentTick;
            replacement.restoredEnvironmentCoreTick = replacement.tick;
            replacement.AcceptedDebit = ModularCraftFixture.MaximumEnergyMilliJoules - craft!.Value.EnergyMilliJoules;
            Check(replacement.State == State && replacement.CheckpointEnvironmentTick == environmentTick,
                "Fresh host failed canonical continuation.");
            var actualRoot = (CaveInventory)((VolumeWorldRoot)replacement.World.Publication.Committed.Read().Root).State;
            var canonical = new byte[VolumeCheckpoint.MaximumGameBytes];
            int canonicalLength = InventoryCheckpoint.Write(actualRoot.Items, actualRoot.Construction, actualRoot.Landing,
                restored.Player, restored.TerrainRevision, loadedEnvironmentTick, actualRoot.Craft, canonical);
            Check(canonicalLength == restored.Game.Length && restored.Game.SequenceEqual(canonical.AsSpan(0, canonicalLength)),
                "Fresh Core root did not preserve the whole inventory/construction/landing/craft envelope.");
            Dispose();
            return replacement;
        }
        catch
        {
            replacement?.Dispose();
            throw;
        }
    }

    private void PublishRestoredGameRoot(CaveInventory restored)
    {
        var cut = Seal(tick, BarrierKind.CommitResults);
        var old = (VolumeWorldRoot)World.Publication.Committed.Read().Root;
        var root = old.WithState(restored);
        var permit = World.Publication.RootChanges.TryReserve(cut, root)
            ?? throw new InvalidOperationException("Restored game root permit unavailable.");
        var prepared = World.Publication.Preparation.TryPrepare(new BarrierPublicationDraft(cut, root,
            World.State.Read().PendingFaultGeneration, [], permit));
        Check(prepared.Publication is not null, "Restored game root preparation failed.");
        var committed = World.Publication.Finalization.TryFinalize(prepared.Publication!);
        Check(committed.Status == BarrierStatus.Committed, "Restored game root commit failed.");
        Observer(committed.Stamp!.Value); Drain(); Begin();
    }

    private static VolumeCheckpoint ReadProofCheckpoint(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length is <= 0 or > VolumeCheckpointCodec.MaximumBytes)
            throw new InvalidDataException("Proof checkpoint size is unsupported.");
        var bytes = new byte[checked((int)file.Length)];
        file.ReadExactly(bytes);
        if (file.ReadByte() != -1) throw new InvalidDataException("Proof checkpoint changed while reading.");
        var decoded = VolumeCheckpointCodec.Decode(bytes, ProofSaveSlot, ProofSaveLineage, Descriptor);
        if (decoded.Status != VolumeCheckpointStatus.Valid || decoded.Checkpoint is not { } checkpoint ||
            InventoryCheckpoint.Validate(checkpoint) != SaveGameValidation.Valid)
            throw new InvalidDataException("Proof checkpoint is damaged or unsupported; original file preserved.");
        return checkpoint;
    }

    private static void WriteProofCheckpoint(string path, ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > VolumeCheckpointCodec.MaximumBytes)
            throw new InvalidDataException("Proof checkpoint exceeds its bound.");
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        Directory.CreateDirectory(directory!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { file.Write(bytes); file.Flush(flushToDisk: true); }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
