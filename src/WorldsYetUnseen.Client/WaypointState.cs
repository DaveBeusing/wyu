using System.Collections.Immutable;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal readonly record struct Waypoint(PlanetVector Position, string Name);

internal enum WaypointChangeStatus { Applied, Full, InvalidName, NameInUse, NotFound, InvalidPosition }

/// <summary>The waypoints that a player set in one world, with the one that is shown while walking. Immutable, because it
/// is part of the committed world state.</summary>
internal sealed partial record WaypointState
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
}
