using System.Collections.Immutable;
using System.Text;
using Groundwork.Persistence;
using Groundwork.Voxels;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

internal readonly record struct Waypoint(PlanetVector Position, string Name);

internal enum WaypointChangeStatus { Applied, Full, InvalidName, NameInUse, NotFound, InvalidPosition }

/// <summary>The waypoints that a player set in one world, with the one that is shown while walking. Immutable, because it
/// is part of the committed world state.</summary>
internal sealed record WaypointState
{
    internal const int Maximum = 16;
    internal static WaypointState Empty { get; } = new();

    private WaypointState() { }

    internal ImmutableArray<Waypoint> Items { get; private init; } = [];

    /// <summary>Index of the waypoint shown while walking, or null.</summary>
    internal int? Target { get; private init; }

    internal WaypointChangeStatus TryAdd(PlanetVector position, string name, out WaypointState next)
    {
        next = this;
        if (Items.Length >= Maximum)
            return WaypointChangeStatus.Full;
        if (!IsPosition(position))
            return WaypointChangeStatus.InvalidPosition;
        if (CheckName(name) is not WaypointChangeStatus.Applied and var refused)
            return refused;
        next = this with { Items = Items.Add(new(position, name)), Target = Items.Length };
        return WaypointChangeStatus.Applied;
    }

    internal WaypointChangeStatus TryRename(int index, string name, out WaypointState next)
    {
        next = this;
        if ((uint)index >= (uint)Items.Length)
            return WaypointChangeStatus.NotFound;
        if (CheckName(name, index) is not WaypointChangeStatus.Applied and var refused)
            return refused;
        next = this with { Items = Items.SetItem(index, Items[index] with { Name = name }) };
        return WaypointChangeStatus.Applied;
    }

    internal WaypointChangeStatus TryRemove(int index, out WaypointState next)
    {
        next = this;
        if ((uint)index >= (uint)Items.Length)
            return WaypointChangeStatus.NotFound;
        next = this with
        {
            Items = Items.RemoveAt(index),
            Target = Target == index ? null : Target > index ? Target - 1 : Target,
        };
        return WaypointChangeStatus.Applied;
    }

    internal WaypointChangeStatus TrySelect(int? index, out WaypointState next)
    {
        next = this;
        if (index is { } selected && (uint)selected >= (uint)Items.Length)
            return WaypointChangeStatus.NotFound;
        next = this with { Target = index };
        return WaypointChangeStatus.Applied;
    }

    /// <summary>The first free name of the form "Waypoint 1".</summary>
    internal string SuggestName()
    {
        for (var number = 1; ; number++)
        {
            var name = FormattableString.Invariant($"Waypoint {number}");
            if (CheckName(name) == WaypointChangeStatus.Applied)
                return name;
        }
    }

    private WaypointChangeStatus CheckName(string name, int except = -1)
    {
        if (!WorldName.IsValid(name))
            return WaypointChangeStatus.InvalidName;
        for (var index = 0; index < Items.Length; index++)
            if (index != except && string.Equals(Items[index].Name, name, StringComparison.OrdinalIgnoreCase))
                return WaypointChangeStatus.NameInUse;
        return WaypointChangeStatus.Applied;
    }

    private static bool IsPosition(PlanetVector position) => position != default &&
        double.IsFinite(position.X) && double.IsFinite(position.Y) && double.IsFinite(position.Z);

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
