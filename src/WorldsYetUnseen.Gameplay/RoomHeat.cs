using System.Collections.Immutable;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>How heaters change the air. Their heat stands in <see cref="PowerDevice.Energy"/>.</summary>
public static class RoomHeat
{
    /// <summary>A heater brings the air up to this and never above it.</summary>
    public const double Comfort = 20;
    /// <summary>What a heater warms beside it, also in the open.</summary>
    public const double NearWarmth = 10;
    public const double NearMeters = 2;
    public const int CubicMetersPerHeater = 100;

    /// <summary>Part of the full heat, from 0 to 1.</summary>
    public static double Level(in PowerDevice heater) => heater.Kind == PowerDeviceKind.Heater
        ? (double)heater.Energy / PowerRules.HeaterCapacity : 0;

    /// <summary>Air in a closed room. Too few heaters warm it in part.</summary>
    /// <param name="levels">Sum of the heat levels of all heaters in the room.</param>
    public static double InRoom(double outside, double levels, double cubicMeters) => cubicMeters <= 0 ? outside :
        Warm(outside, (Comfort - outside) * Math.Clamp(levels * CubicMetersPerHeater / cubicMeters, 0, 1));

    /// <param name="meters">Distance to the surface of the heater.</param>
    public static double Beside(double outside, double level, double meters) =>
        Warm(outside, NearWarmth * Math.Clamp(level, 0, 1) * Math.Clamp(1 - meters / NearMeters, 0, 1));

    private static double Warm(double outside, double gain) => outside >= Comfort ? outside : Math.Min(Comfort, outside + gain);

    /// <summary>Distance from a point to the surface of a block, or zero inside.</summary>
    public static double Distance(in ConstructionBox box, PlanetVector point)
    {
        var offset = ConstructionMath.Subtract(point, box.Center);
        return ConstructionMath.Length(new(Outside(box.XAxis, box.HalfExtent.X), Outside(box.YAxis, box.HalfExtent.Y),
            Outside(box.ZAxis, box.HalfExtent.Z)));

        double Outside(PlanetVector axis, double half) => Math.Max(0, Math.Abs(ConstructionMath.Dot(offset, axis)) - half);
    }
}

public enum RoomGround { Air, Solid, Unknown }

/// <summary>Tells rock from air.</summary>
public interface IRoomProbe
{
    /// <summary>Unknown while that place is not loaded.</summary>
    RoomGround Probe(PlanetVector position);
}

public enum RoomStatus
{
    /// <summary>Not looked at yet, or not loaded.</summary>
    Unknown,
    /// <summary>The air leads outside, or the room is larger than a closed room may be.</summary>
    Open,
    Closed
}

/// <param name="Heaters">Blocks of the heaters that stand in the room or in its wall.</param>
public sealed record Room(RoomStatus Status, double CubicMeters, ImmutableArray<uint> Heaters)
{
    public static Room Unknown { get; } = new(RoomStatus.Unknown, 0, []);
}

/// <summary>
/// Follows the air around the player from cell to cell on the building grid of 25 cm, until it is enclosed by blocks
/// and ground or too large. The result depends on the room alone, not on the place of the player in it. Work per call is bounded. Moving about where the last search has been costs a few lookups.
/// </summary>
public sealed class RoomSearch
{
    public const int MaximumHeaters = 4;
    /// <summary>A longer or taller room counts as open.</summary>
    public const int LongestMeters = 30;
    public const int TallestMeters = 15;
    public const int CellsPerCubicMeter = 64;
    // The window around the player holds a room of the largest size, wherever in it the player stands.
    private const int Width = 256;
    private const int Height = 128;
    private const int LongestCells = (int)(LongestMeters / ConstructionGridBounds.CellMeters);
    private const int TallestCells = (int)(TallestMeters / ConstructionGridBounds.CellMeters);
    // The diagonal of the largest room.
    private const double HeaterReachMeters = 45;
    // Air touches a heater when the middle of a cell lies this close. Half a cell is the distance through a face.
    private const double TouchMeters = .15;
    // The body stands free around these heights. The first is the usual one, the last the head of a swimmer.
    private static readonly double[] BodyHeights = [.9, 1.4, .4, 1.65];

    // Both hold one bit for each cell around the start.
    private readonly ulong[] _solid = new ulong[Width * Width * Height / 64];
    private readonly ulong[] _air = new ulong[Width * Width * Height / 64];
    private readonly int[] _queue = new int[MaximumHeaters * RoomHeat.CubicMetersPerHeater * CellsPerCubicMeter + 6];
    private ConstructionState? _construction;
    private ulong _version;
    private int _limit, _head, _tail;
    private ConstructionFrame _frame;
    private (int X, int Y, int Z) _low;
    // The outermost cells of the air so far, inside the window.
    private (int X, int Y, int Z) _first, _last;

    /// <summary>The last finished search. It stays until the next one ends.</summary>
    public Room Current { get; private set; } = Room.Unknown;
    /// <summary>Whether <see cref="Current"/> belongs to the last call.</summary>
    public bool IsFinished { get; private set; }

    /// <summary>Looks at about <paramref name="budget"/> cells and starts again when something changed.</summary>
    /// <param name="version">Changes whenever the terrain changes.</param>
    /// <returns>The number of cells looked at, up to five more than the budget.</returns>
    public int Update<T>(PlanetVector foot, ConstructionState construction, ulong version, int budget, ref T probe) where T : struct, IRoomProbe
    {
        ArgumentNullException.ThrowIfNull(construction);
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        var used = 0;
        if (version != _version || !ReferenceEquals(construction, _construction) || IsFinished && !Contains(foot))
        {
            (IsFinished, _version, _construction) = (false, version, construction);
            if (!Start(foot, construction, ref probe, ref used))
            {
                Forget();
                return used;
            }
        }
        while (!IsFinished && used < budget)
        {
            if (_head == _tail)
            {
                Finish(RoomStatus.Closed);
                break;
            }
            var cell = _queue[_head++];
            var (x, y, z) = (cell % Width, cell / (Width * Width), cell / Width % Width);
            _first = (Math.Min(_first.X, x), Math.Min(_first.Y, y), Math.Min(_first.Z, z));
            _last = (Math.Max(_last.X, x), Math.Max(_last.Y, y), Math.Max(_last.Z, z));
            if (_last.X - _first.X >= LongestCells || _last.Z - _first.Z >= LongestCells || _last.Y - _first.Y >= TallestCells)
            {
                Finish(RoomStatus.Open);
                break;
            }
            ReadOnlySpan<int> neighbours = [cell - Width * Width, cell - 1, cell + 1, cell - Width, cell + Width, cell + Width * Width];
            foreach (var next in neighbours)
            {
                if (Has(_solid, next) || Has(_air, next))
                    continue;
                used++;
                switch (probe.Probe(Center(next)))
                {
                    case RoomGround.Unknown:
                        // The ground may be there with the next call.
                        Forget();
                        return used;
                    case RoomGround.Solid:
                        Set(_solid, next);
                        break;
                    default:
                        Set(_air, next);
                        _queue[_tail++] = next;
                        break;
                }
            }
            if (_tail > _limit)
                Finish(RoomStatus.Open);
        }
        return used;
    }

    private bool Start<T>(PlanetVector foot, ConstructionState construction, ref T probe, ref int used) where T : struct, IRoomProbe
    {
        var (heaters, nearest) = (0, double.PositiveInfinity);
        foreach (var block in construction.Blocks)
        {
            if (block.Type != ConstructionBlockType.Heater || !construction.TryGetAnchor(block.AnchorId, out var anchor))
                continue;
            // Every heater of the world counts, so the limit is the same everywhere in a room.
            heaters++;
            var distance = RoomHeat.Distance(block.Box(anchor), foot);
            if (distance < nearest)
                (nearest, _frame) = (distance, anchor.Frame);
        }
        if (nearest > HeaterReachMeters)
            return false;
        _limit = Math.Min(heaters, MaximumHeaters) * RoomHeat.CubicMetersPerHeater * CellsPerCubicMeter;
        var middle = Cell(Body(foot, BodyHeights[0]));
        _low = (middle.X - Width / 2, middle.Y - Height / 2, middle.Z - Width / 2);
        // Who dives has no air around the body. Every step asks again, so this comes before the work for a whole window.
        Span<int> starts = stackalloc int[BodyHeights.Length];
        var count = 0;
        foreach (var height in BodyHeights)
        {
            var cell = Index(Cell(Body(foot, height)));
            if (cell < 0)
                continue;
            used++;
            if (probe.Probe(Center(cell)) == RoomGround.Air)
                starts[count++] = cell;
        }
        if (count == 0)
            return false;
        Array.Clear(_solid);
        Array.Clear(_air);
        foreach (var block in construction.Blocks)
            Fill(construction, block);
        foreach (var cell in starts[..count])
        {
            if (Has(_solid, cell))
                continue;
            Set(_air, cell);
            _queue[0] = cell;
            (_head, _tail) = (0, 1);
            _first = _last = (cell % Width, cell / (Width * Width), cell / Width % Width);
            return true;
        }
        return false;
    }

    /// <summary>Marks the cells of a block. One from another grid takes every cell whose middle it covers, so a turned
    /// wall stays closed: a step from cell to cell is never longer than the wall is thick.</summary>
    private void Fill(ConstructionState construction, in ConstructionBlock block)
    {
        if (!block.TryGetGridBounds(out var grid) || !construction.TryGetAnchor(block.AnchorId, out var anchor))
            return;
        var frame = anchor.Frame;
        if (frame == _frame)
        {
            for (var y = Math.Max(grid.MinY, _low.Y); y < Math.Min(grid.MaxY, _low.Y + Height); y++)
                for (var z = Math.Max(grid.MinZ, _low.Z); z < Math.Min(grid.MaxZ, _low.Z + Width); z++)
                    for (var x = Math.Max(grid.MinX, _low.X); x < Math.Min(grid.MaxX, _low.X + Width); x++)
                        Set(_solid, Index((x, y, z)));
            return;
        }
        var box = grid.Box(frame);
        foreach (var cell in Around(box, 0))
            if (RoomHeat.Distance(box, Center(cell)) == 0)
                Set(_solid, cell);
    }

    private void Finish(RoomStatus status)
    {
        IsFinished = true;
        if (status != RoomStatus.Closed)
        {
            Current = new(status, 0, []);
            return;
        }
        var heaters = ImmutableArray.CreateBuilder<uint>();
        foreach (var block in _construction!.Blocks)
            if (block.Type == ConstructionBlockType.Heater && _construction.TryGetAnchor(block.AnchorId, out var anchor) &&
                Touches(block.Box(anchor)))
                heaters.Add(block.Id);
        var cubicMeters = (double)_tail / CellsPerCubicMeter;
        // Heaters elsewhere only made the search longer.
        Current = heaters.Count > 0 && cubicMeters > heaters.Count * RoomHeat.CubicMetersPerHeater ? new(RoomStatus.Open, 0, [])
            : new(status, cubicMeters, heaters.ToImmutable());
    }

    private bool Touches(in ConstructionBox box)
    {
        foreach (var cell in Around(box, ConstructionGridBounds.CellMeters))
            if (Has(_air, cell) && RoomHeat.Distance(box, Center(cell)) <= TouchMeters)
                return true;
        return false;
    }

    private void Forget() => (Current, _construction, IsFinished) = (Room.Unknown, null, false);

    private bool Contains(PlanetVector foot)
    {
        foreach (var height in BodyHeights)
            if (Index(Cell(Body(foot, height))) is >= 0 and var cell && Has(_air, cell))
                return true;
        return false;
    }

    private static PlanetVector Body(PlanetVector foot, double height)
    {
        var scale = 1 + height / ConstructionMath.Length(foot);
        return ConstructionMath.Scale(foot, scale);
    }

    /// <summary>All cells of the window that a box can cover, with a margin.</summary>
    private IEnumerable<int> Around(ConstructionBox box, double margin)
    {
        var middle = _frame.ToLocal(box.Center);
        var (reachX, reachY, reachZ) = (Reach(_frame.XAxis), Reach(_frame.YAxis), Reach(_frame.ZAxis));
        var (lowX, highX) = Range(middle.X, reachX, _low.X, Width);
        var (lowY, highY) = Range(middle.Y, reachY, _low.Y, Height);
        var (lowZ, highZ) = Range(middle.Z, reachZ, _low.Z, Width);
        for (var y = lowY; y <= highY; y++)
            for (var z = lowZ; z <= highZ; z++)
                for (var x = lowX; x <= highX; x++)
                    yield return Index((x, y, z));

        double Reach(PlanetVector axis) => margin + box.HalfExtent.X * Math.Abs(ConstructionMath.Dot(axis, box.XAxis)) +
            box.HalfExtent.Y * Math.Abs(ConstructionMath.Dot(axis, box.YAxis)) + box.HalfExtent.Z * Math.Abs(ConstructionMath.Dot(axis, box.ZAxis));

        static (int Low, int High) Range(double middle, double reach, int low, int size) =>
            ((int)Math.Max(low, Math.Floor((middle - reach) / ConstructionGridBounds.CellMeters)),
                (int)Math.Min(low + size - 1d, Math.Floor((middle + reach) / ConstructionGridBounds.CellMeters)));
    }

    private (int X, int Y, int Z) Cell(PlanetVector position)
    {
        var local = _frame.ToLocal(position);
        return ((int)Math.Floor(local.X / ConstructionGridBounds.CellMeters), (int)Math.Floor(local.Y / ConstructionGridBounds.CellMeters),
            (int)Math.Floor(local.Z / ConstructionGridBounds.CellMeters));
    }

    private PlanetVector Center(int cell) => _frame.ToWorld(new(
        (_low.X + cell % Width + .5) * ConstructionGridBounds.CellMeters,
        (_low.Y + cell / (Width * Width) + .5) * ConstructionGridBounds.CellMeters,
        (_low.Z + cell / Width % Width + .5) * ConstructionGridBounds.CellMeters));

    /// <summary>Place of a cell in the window, or -1 outside it.</summary>
    private int Index((int X, int Y, int Z) cell)
    {
        var (x, y, z) = (cell.X - _low.X, cell.Y - _low.Y, cell.Z - _low.Z);
        return x is < 0 or >= Width || y is < 0 or >= Height || z is < 0 or >= Width ? -1 : (y * Width + z) * Width + x;
    }

    private static bool Has(ulong[] cells, int index) => (cells[index >> 6] >> index & 1) != 0;
    private static void Set(ulong[] cells, int index) => cells[index >> 6] |= 1UL << index;
}
