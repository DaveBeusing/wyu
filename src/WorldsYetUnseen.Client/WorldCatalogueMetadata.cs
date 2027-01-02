using System.Buffers.Binary;
using Groundwork.Persistence;

namespace WorldsYetUnseen.Client;

internal sealed record WorldCatalogueMetadata(Guid Slot, ulong? Seed, VolumeWorldSlot.WorldProfile? Profile,
    VolumeSlotStatus? CheckpointStatus, ulong? Generation, ulong? Tick, ulong? TerrainRevision,
    Guid? OperationNonce, string Notice, DateTimeOffset CheckedAt, DateTimeOffset? SavedAt = null,
    string? Name = null, DateTimeOffset? AutosavedAt = null);

internal sealed partial class VolumeWorldSlot
{
    internal const int MaximumCatalogueManifestReadBytes = WreckManifestBytes + 1;
    private static readonly Guid CatalogueComparisonNonce = new("5891340a-5a9c-48af-a72f-9f4f4ed93842");

    // Inspection is lazy and projects values only. It never calls Load/OpenWriter,
    // retains a checkpoint in the result, repairs an intent, or treats successful
    // reading as evidence of writer availability. Only the selected entry calls it.
    internal static WorldCatalogueMetadata ReadCatalogueMetadata(string root, Guid id)
    {
        var inspection = InspectCatalogueSlot(root, id);
        using var described = inspection.Slot;
        if (described?.Checkpoint is { } checkpoint)
            return new(id, checkpoint.Planet.Seed, inspection.Profile, inspection.Status, checkpoint.Generation,
                checkpoint.Tick, checkpoint.TerrainRevision, checkpoint.Operation.Nonce, inspection.Notice, DateTimeOffset.UtcNow,
                SaveTime.OfVolume(root, id, checkpoint.Generation), WorldName.Read(root, id),
                ReadAutosave(root, id, checkpoint, settle: false).SavedAt);
        return new(id, inspection.Seed, inspection.Profile, inspection.Status, null, null, null, null,
            inspection.Notice, DateTimeOffset.UtcNow, Name: WorldName.Read(root, id),
            AutosavedAt: inspection.Status is VolumeSlotStatus.Empty or VolumeSlotStatus.Corrupt
                ? ReadAutosave(root, id, null, settle: false).SavedAt : null);
    }

    // Explicit catalogue opens use the same read-only verification as browsing.
    // Later mode/import rejection can therefore dispose this no-writer slot
    // without creating a lock or clearing a valid retained publication intent.
    internal static VolumeWorldSlot? OpenForCatalogue(string root, Guid id, out VolumeSlotStatus status)
    {
        var inspection = InspectCatalogueSlot(root, id);
        if (inspection.Slot is { } described)
        {
            status = described.ReadOnly ? VolumeSlotStatus.ReadOnlyRecovery : VolumeSlotStatus.Loaded;
            return described;
        }
        status = inspection.Status is VolumeSlotStatus.Verified or VolumeSlotStatus.Mismatch or
            VolumeSlotStatus.Loaded or VolumeSlotStatus.ReadOnlyRecovery
            ? VolumeSlotStatus.Indeterminate : inspection.Status ?? VolumeSlotStatus.Incompatible;
        return null;
    }

    private static CatalogueInspection InspectCatalogueSlot(string root, Guid id)
    {
        if (id == Guid.Empty)
            return new(null, null, null, null, "World identity is unavailable.");
        ulong? seed = null;
        WorldProfile? profile = null;
        VolumeWorldSlot? described = null;
        var transferred = false;
        try
        {
            using var directory = new WorldCatalogueDirectory(root);
            using var manifest = directory.OpenManifest(id);
            Span<byte> bytes = stackalloc byte[MaximumCatalogueManifestReadBytes];
            var count = 0;
            while (count < bytes.Length)
            {
                var read = manifest.Read(bytes[count..]);
                if (read == 0) break;
                count += read;
            }
            if (count is not (LegacyManifestBytes or ManifestBytes or OutpostManifestBytes or WreckManifestBytes))
                return Unavailable("World metadata format is unsupported or incomplete.", VolumeSlotStatus.Incompatible);
            var actual = bytes[..count];
            var lineage = new Guid(actual.Slice(16, 16));
            if (lineage == Guid.Empty || !TryReadProfile(actual, id, out var decodedProfile, out var worldIdentity, out var ruins))
                return Unavailable("World metadata format is unsupported or incomplete.", VolumeSlotStatus.Incompatible);
            var decodedSeed = BinaryPrimitives.ReadUInt64LittleEndian(actual[8..]);
            if (decodedProfile == WorldProfile.Cave && decodedSeed != CavePlanet.Seed)
                return Unavailable("World metadata does not match its profile.", VolumeSlotStatus.Incompatible);
            seed = decodedSeed;
            profile = decodedProfile;

            described = Describe(directory.Root, id, lineage, worldIdentity, decodedSeed, decodedProfile, ruins);
            var planet = described.Cave?.Descriptor ?? described.Planet!.Descriptor;
            // VerifyCommitted compares a constructor-valid expectation with stored
            // members. The expectation is not saved or adopted. Mismatch carries
            // the actual checkpoint independently validated by the owning slot.
            // Never project this comparison value, even if a future API omits the
            // actual checkpoint from a successful-looking result.
            var comparison = new VolumeCheckpoint(new(id, 0, CatalogueComparisonNonce), lineage, planet,
                1, 1, new byte[8], []);
            var result = described.Storage.VerifyCommitted(comparison);
            if (result.Status is VolumeSlotStatus.Verified or VolumeSlotStatus.Mismatch or VolumeSlotStatus.ReadOnlyRecovery)
            {
                if (result.Checkpoint is not { } checkpoint || checkpoint.Operation.SlotId != id ||
                    checkpoint.Lineage != lineage || checkpoint.Planet != planet)
                    return Unavailable("Checkpoint information is unavailable; open the world to check recovery.", result.Status);
                described.Checkpoint = checkpoint;
                described.ReadOnly = result.Status == VolumeSlotStatus.ReadOnlyRecovery;
                transferred = true;
                return new(described, result.Status, seed, profile,
                    described.ReadOnly ? "Verified recovery checkpoint; opening is read-only."
                        : "Checkpoint verified at the last check; opening performs a fresh check.");
            }
            return Unavailable(CatalogueCheckpointNotice(result.Status), result.Status);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return Unavailable("World files are missing. Refresh the list before opening.");
        }
        catch (IOException error) when ((error.HResult & 0xffff) is 32 or 33)
        {
            return Unavailable("Metadata access was busy at the last check. Press F5 to check again.", VolumeSlotStatus.Busy);
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException)
        {
            return Unavailable("World metadata is incompatible with this world namespace.", VolumeSlotStatus.Incompatible);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Unavailable("World metadata is unavailable. Check storage access and refresh.", VolumeSlotStatus.StorageError);
        }
        finally
        {
            if (!transferred) described?.Dispose();
        }

        CatalogueInspection Unavailable(string notice, VolumeSlotStatus? status = null) =>
            new(null, status, seed, profile, notice);
    }

    private sealed record CatalogueInspection(VolumeWorldSlot? Slot, VolumeSlotStatus? Status,
        ulong? Seed, WorldProfile? Profile, string Notice);

    private static string CatalogueCheckpointNotice(VolumeSlotStatus status) => status switch
    {
        VolumeSlotStatus.Empty => "No committed checkpoint was found at the last check.",
        VolumeSlotStatus.Busy => "Metadata access was busy at the last check. Press F5 to check again.",
        VolumeSlotStatus.Indeterminate => "Checkpoint recovery could not be confirmed. Open the world to check recovery.",
        VolumeSlotStatus.Incompatible => "Checkpoint format is incompatible. The existing files are preserved.",
        VolumeSlotStatus.Corrupt => "Checkpoint data is damaged. The existing files are preserved.",
        VolumeSlotStatus.StorageError => "Checkpoint metadata is unavailable. Check storage access and refresh.",
        _ => "Checkpoint information is unavailable. Refresh or open the world to check recovery.",
    };
}
