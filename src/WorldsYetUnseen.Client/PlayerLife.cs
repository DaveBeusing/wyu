using Groundwork.Persistence;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

/// <summary>Health of the player and the way back to what the last death left behind.</summary>
/// <param name="State">Health and body warmth. Health 0 means that the return to the start is still open.</param>
/// <param name="Bundle">Container with the things of the last death, or 0. It counts only while that container exists.</param>
internal readonly record struct PlayerLife(SurvivalState State, ulong Bundle)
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
}

/// <summary>Save section of the player: version, health, warmth, seconds without recovery, steps and the bundle.</summary>
internal static class LifeCheckpoint
{
    private const ushort Version = 1;
    internal const int Bytes = 16;

    /// <summary>Writes the section and returns its size. A healthy player without a bundle has none. An invalid state returns -1.</summary>
    internal static int Write(PlayerLife life, InventoryState items, Span<byte> destination)
    {
        if (!life.State.IsValid)
            return -1;
        var bundle = life.FindBundle(items)?.Id ?? 0;
        if (life.State.IsHealthy && bundle == 0)
            return 0;
        WriteUInt16LittleEndian(destination, Version);
        WriteUInt16LittleEndian(destination[2..], life.State.Health);
        WriteInt16LittleEndian(destination[4..], life.State.Warmth);
        destination[6] = life.State.RestSeconds;
        destination[7] = life.State.Steps;
        WriteUInt64LittleEndian(destination[8..], bundle);
        return Bytes;
    }

    internal static SaveGameValidation Read(ReadOnlySpan<byte> bytes, InventoryState items, out PlayerLife life)
    {
        life = PlayerLife.New;
        if (bytes.Length < sizeof(ushort))
            return SaveGameValidation.Malformed;
        if (ReadUInt16LittleEndian(bytes) != Version)
            return SaveGameValidation.Unsupported;
        if (bytes.Length != Bytes)
            return SaveGameValidation.Malformed;
        var loaded = new PlayerLife(new(ReadUInt16LittleEndian(bytes[2..]), ReadInt16LittleEndian(bytes[4..]), bytes[6], bytes[7]),
            ReadUInt64LittleEndian(bytes[8..]));
        if (!loaded.State.IsValid || loaded.State.IsHealthy && loaded.Bundle == 0 ||
            loaded.Bundle != 0 && loaded.FindBundle(items) is null)
            return SaveGameValidation.Malformed;
        life = loaded;
        return SaveGameValidation.Valid;
    }
}
