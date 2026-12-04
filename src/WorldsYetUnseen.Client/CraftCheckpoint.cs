using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

/// <summary>Fixed, bounded canonical state for the prescribed fixture; no solver handles or caches.</summary>
internal static class CraftCheckpoint
{
    internal const int Bytes = 152;
    private const ushort Version = 1;
    private const ushort FixtureVersion = 1;

    internal static int Write(ModularCraftState state, Span<byte> destination)
    {
        if (destination.Length < Bytes || !ModularCraftOperations.IsValid(state))
            return -1;
        "WYUCRAFT"u8.CopyTo(destination);
        WriteUInt16LittleEndian(destination[8..], Version);
        WriteUInt16LittleEndian(destination[10..], FixtureVersion);
        WriteUInt32LittleEndian(destination[12..], 0);
        var body = state.Body;
        WriteUInt64LittleEndian(destination[16..], body.BodyId);
        WriteUInt64LittleEndian(destination[24..], body.Revision);
        WriteUInt64LittleEndian(destination[32..], body.Tick);
        WriteVector(destination[40..], body.Anchor);
        WriteDoubleLittleEndian(destination[64..], body.Orientation.X);
        WriteDoubleLittleEndian(destination[72..], body.Orientation.Y);
        WriteDoubleLittleEndian(destination[80..], body.Orientation.Z);
        WriteDoubleLittleEndian(destination[88..], body.Orientation.W);
        WriteVector(destination[96..], body.LinearMomentum);
        WriteVector(destination[120..], body.AngularMomentum);
        WriteInt64LittleEndian(destination[144..], state.EnergyMilliJoules);
        return Bytes;
    }

    internal static SaveGameValidation Read(ReadOnlySpan<byte> bytes, out ModularCraftState? state)
    {
        state = null;
        if (bytes.Length < 10)
            return SaveGameValidation.Malformed;
        if (!bytes.StartsWith("WYUCRAFT"u8) || ReadUInt16LittleEndian(bytes[8..]) != Version)
            return SaveGameValidation.Unsupported;
        if (bytes.Length != Bytes)
            return SaveGameValidation.Malformed;
        if (ReadUInt16LittleEndian(bytes[10..]) != FixtureVersion)
            return SaveGameValidation.Unsupported;
        if (ReadUInt32LittleEndian(bytes[12..]) != 0)
            return SaveGameValidation.Malformed;
        var definition = ModularCraftFixture.Definition;
        if (ReadUInt64LittleEndian(bytes[16..]) != definition.Id || ReadUInt64LittleEndian(bytes[24..]) != definition.Revision)
            return SaveGameValidation.Unsupported;
        var body = new AggregateBodyState(ReadUInt64LittleEndian(bytes[16..]), ReadUInt64LittleEndian(bytes[24..]),
            ReadUInt64LittleEndian(bytes[32..]), ReadVector(bytes[40..]),
            new(ReadDoubleLittleEndian(bytes[64..]), ReadDoubleLittleEndian(bytes[72..]),
                ReadDoubleLittleEndian(bytes[80..]), ReadDoubleLittleEndian(bytes[88..])),
            ReadVector(bytes[96..]), ReadVector(bytes[120..]));
        var candidate = new ModularCraftState(body, ReadInt64LittleEndian(bytes[144..]));
        if (!ModularCraftOperations.IsValid(candidate))
            return SaveGameValidation.Malformed;
        state = candidate;
        return SaveGameValidation.Valid;
    }

    private static PlanetVector ReadVector(ReadOnlySpan<byte> bytes) =>
        new(ReadDoubleLittleEndian(bytes), ReadDoubleLittleEndian(bytes[8..]), ReadDoubleLittleEndian(bytes[16..]));
    private static void WriteVector(Span<byte> bytes, PlanetVector value)
    {
        WriteDoubleLittleEndian(bytes, value.X);
        WriteDoubleLittleEndian(bytes[8..], value.Y);
        WriteDoubleLittleEndian(bytes[16..], value.Z);
    }
}
