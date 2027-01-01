using Groundwork.Persistence;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

/// <summary>Health of the player and the way back to what the last death left behind.</summary>
/// <param name="State">Health and body warmth. Health 0 means that the return to the start is still open.</param>
/// <param name="Bundle">Container with the things of the last death, or 0. It counts only while that container exists.</param>
/// <param name="Bed">Bed that the player returns to, or 0. It counts only while that block exists.</param>
internal readonly record struct PlayerLife(SurvivalState State, ulong Bundle, uint Bed = 0)
{
    internal static PlayerLife New { get; } = new(SurvivalState.Healthy, 0);

    /// <summary>The bundle of the last death, or null once it was emptied.</summary>
    internal InventoryContainer? FindBundle(InventoryState items)
    {
        if (Bundle != 0)
            foreach (var container in items.Containers)
                if (container.Id == Bundle && container.Kind == InventoryContainerKind.ReliefDrop)
                    return container;
        return null;
    }

    /// <summary>The chosen bed, or null once it was dismantled.</summary>
    internal ConstructionBlock? FindBed(ConstructionState construction) =>
        Bed != 0 && construction.TryGetBlock(Bed, out var block) && block.Type == ConstructionBlockType.Bed ? block : null;
}

/// <summary>Save section of the player: version, health, warmth, seconds without recovery, steps, the bundle and a chosen bed.</summary>
internal static class LifeCheckpoint
{
    private const ushort Version = 1;
    /// <summary>A chosen bed follows. Without one the section stays the first version byte for byte.</summary>
    private const ushort BedVersion = 2;
    internal const int Bytes = 16;
    internal const int BytesWithBed = Bytes + sizeof(uint);

    /// <summary>Writes the section and returns its size. A healthy player without a bundle and a bed has none. An invalid state returns -1.</summary>
    internal static int Write(PlayerLife life, InventoryState items, ConstructionState construction, Span<byte> destination)
    {
        if (!life.State.IsValid)
            return -1;
        var bundle = life.FindBundle(items)?.Id ?? 0;
        var bed = life.FindBed(construction)?.Id ?? 0;
        if (life.State.IsHealthy && bundle == 0 && bed == 0)
            return 0;
        WriteUInt16LittleEndian(destination, bed == 0 ? Version : BedVersion);
        WriteUInt16LittleEndian(destination[2..], life.State.Health);
        WriteInt16LittleEndian(destination[4..], life.State.Warmth);
        destination[6] = life.State.RestSeconds;
        destination[7] = life.State.Steps;
        WriteUInt64LittleEndian(destination[8..], bundle);
        if (bed == 0)
            return Bytes;
        WriteUInt32LittleEndian(destination[Bytes..], bed);
        return BytesWithBed;
    }

    internal static SaveGameValidation Read(ReadOnlySpan<byte> bytes, InventoryState items, ConstructionState construction, out PlayerLife life)
    {
        life = PlayerLife.New;
        if (bytes.Length < sizeof(ushort))
            return SaveGameValidation.Malformed;
        var version = ReadUInt16LittleEndian(bytes);
        if (version is not (Version or BedVersion))
            return SaveGameValidation.Unsupported;
        if (bytes.Length != (version == Version ? Bytes : BytesWithBed))
            return SaveGameValidation.Malformed;
        var loaded = new PlayerLife(new(ReadUInt16LittleEndian(bytes[2..]), ReadInt16LittleEndian(bytes[4..]), bytes[6], bytes[7]),
            ReadUInt64LittleEndian(bytes[8..]), version == Version ? 0 : ReadUInt32LittleEndian(bytes[Bytes..]));
        if (!loaded.State.IsValid || version == Version && loaded.State.IsHealthy && loaded.Bundle == 0 ||
            loaded.Bundle != 0 && loaded.FindBundle(items) is null || version == BedVersion && loaded.FindBed(construction) is null)
            return SaveGameValidation.Malformed;
        life = loaded;
        return SaveGameValidation.Valid;
    }
}
