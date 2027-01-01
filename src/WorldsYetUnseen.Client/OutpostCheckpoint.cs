using System.Collections.Immutable;
using Groundwork.Persistence;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

/// <summary>Save section of the changed outposts: version, count, then number, searched crates and removed parts of each.</summary>
internal static class OutpostCheckpoint
{
    /// <summary>Returns the size of the section, 0 for a world without changes or -1 for an invalid state.</summary>
    internal static int Write(OutpostState state, Span<byte> destination)
    {
        if (!state.IsValid() || destination.Length < state.EncodedBytes)
            return -1;
        if (state.Changes.IsEmpty)
            return 0;
        WriteUInt16LittleEndian(destination, OutpostPlanner.Version);
        WriteUInt16LittleEndian(destination[2..], (ushort)state.Changes.Length);
        var rest = destination[OutpostState.HeaderBytes..];
        foreach (var change in state.Changes)
        {
            WriteUInt16LittleEndian(rest, change.Number);
            rest[2] = change.Opened;
            rest[3] = (byte)change.Taken.Length;
            rest = rest[OutpostState.ChangeBytes..];
            foreach (var word in change.Taken)
            {
                WriteUInt64LittleEndian(rest, word);
                rest = rest[sizeof(ulong)..];
            }
        }
        return state.EncodedBytes;
    }

    internal static SaveGameValidation Read(ReadOnlySpan<byte> bytes, out OutpostState state)
    {
        state = OutpostState.Empty;
        if (bytes.Length is < OutpostState.HeaderBytes + OutpostState.ChangeBytes or > OutpostState.BytesLimit)
            return SaveGameValidation.Malformed;
        if (ReadUInt16LittleEndian(bytes) != OutpostPlanner.Version)
            return SaveGameValidation.Unsupported;
        int count = ReadUInt16LittleEndian(bytes[2..]);
        var rest = bytes[OutpostState.HeaderBytes..];
        if (count == 0 || count * OutpostState.ChangeBytes > rest.Length)
            return SaveGameValidation.Malformed;
        var changes = ImmutableArray.CreateBuilder<OutpostChange>(count);
        for (var index = 0; index < count; index++)
        {
            if (rest.Length < OutpostState.ChangeBytes || rest[3] > OutpostChange.MaximumWords)
                return SaveGameValidation.Malformed;
            var (number, opened, words) = (ReadUInt16LittleEndian(rest), rest[2], new ulong[rest[3]]);
            rest = rest[OutpostState.ChangeBytes..];
            if (rest.Length < words.Length * sizeof(ulong))
                return SaveGameValidation.Malformed;
            for (var word = 0; word < words.Length; word++)
                words[word] = ReadUInt64LittleEndian(rest[(word * sizeof(ulong))..]);
            changes.Add(new(number, opened, [.. words]));
            rest = rest[(words.Length * sizeof(ulong))..];
        }
        var read = new OutpostState(changes.MoveToImmutable());
        if (!rest.IsEmpty || !read.IsValid())
            return SaveGameValidation.Malformed;
        state = read;
        return SaveGameValidation.Valid;
    }
}
