using System.Text;
using Groundwork.Persistence;
using Groundwork.Voxels;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

/// <summary>The waypoints in a saved world.</summary>
internal sealed partial record WaypointState
{
    // Section: version, count, target + 1 (0 without one), then position and name of each waypoint.
    private const ushort Version = 1;
    private const int HeaderBytes = 4;
    private const int PositionBytes = 24;
    internal const int BytesLimit = HeaderBytes + Maximum * (PositionBytes + 1 + WorldName.MaximumBytes);

    /// <summary>Writes the save section and returns its size. An empty list has no section.</summary>
    internal int Write(Span<byte> destination)
    {
        if (Items.IsEmpty)
            return 0;
        WriteUInt16LittleEndian(destination, Version);
        destination[2] = (byte)Items.Length;
        destination[3] = (byte)(Target + 1 ?? 0);
        var length = HeaderBytes;
        foreach (var (position, name) in Items)
        {
            WriteDoubleLittleEndian(destination[length..], position.X);
            WriteDoubleLittleEndian(destination[(length + 8)..], position.Y);
            WriteDoubleLittleEndian(destination[(length + 16)..], position.Z);
            length += PositionBytes;
            var bytes = Encoding.UTF8.GetBytes(name, destination[(length + 1)..]);
            destination[length] = (byte)bytes;
            length += 1 + bytes;
        }
        return length;
    }

    internal static SaveGameValidation Read(ReadOnlySpan<byte> bytes, out WaypointState waypoints)
    {
        waypoints = Empty;
        if (bytes.Length < HeaderBytes)
            return SaveGameValidation.Malformed;
        if (ReadUInt16LittleEndian(bytes) != Version)
            return SaveGameValidation.Unsupported;
        var (count, target) = (bytes[2], bytes[3]);
        if (count is 0 or > Maximum || target > count)
            return SaveGameValidation.Malformed;
        bytes = bytes[HeaderBytes..];
        var loaded = Empty;
        for (var index = 0; index < count; index++)
        {
            if (bytes.Length <= PositionBytes || bytes.Length < PositionBytes + 1 + bytes[PositionBytes])
                return SaveGameValidation.Malformed;
            var position = new PlanetVector(ReadDoubleLittleEndian(bytes), ReadDoubleLittleEndian(bytes[8..]), ReadDoubleLittleEndian(bytes[16..]));
            var name = WorldName.Decode(bytes.Slice(PositionBytes + 1, bytes[PositionBytes]));
            if (name is null || loaded.TryAdd(position, name, out loaded) != WaypointChangeStatus.Applied)
                return SaveGameValidation.Malformed;
            bytes = bytes[(PositionBytes + 1 + bytes[PositionBytes])..];
        }
        if (!bytes.IsEmpty)
            return SaveGameValidation.Malformed;
        waypoints = loaded with { Target = target == 0 ? null : target - 1 };
        return SaveGameValidation.Valid;
    }
}
