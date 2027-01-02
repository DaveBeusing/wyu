using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public enum RainColumn { Unknown, Open, Covered }

/// <summary>Looks straight down one column of the world.</summary>
public interface IRainProbe
{
    /// <summary>Open when nothing lies between the two points. Covered gives the distance to the highest surface,
    /// or to the start of the look when that lies in the ground. Unknown while that place is not loaded.</summary>
    RainColumn Probe(PlanetVector top, PlanetVector bottom, out double distance);
}

/// <summary>
/// The highest surface in each square metre around the player. Rain falls down to it and not below. The columns are
/// fixed to the world, so walking only adds new ones at the edge. Work per call is bounded and nothing is allocated.
/// </summary>
public sealed class RainShelter
{
    public const int Width = 24;
    public const int Columns = Width * Width;
    /// <summary>High enough for halls and overhangs. The probe starts lower where less is loaded.</summary>
    public const double ProbeAbove = 96;
    public const double ProbeBelow = 12;
    // The columns stand upright at the anchor. This far away they lean by less than two degrees.
    private const double AnchorRangeMeters = 128;
    // A player who climbed or dropped further may have a roof above that the first look missed.
    private const double HeightRangeMeters = 6;
    private const double TopToleranceMeters = .005;
    private static readonly (int X, int Y)[] NearestFirst = [.. Enumerable.Range(0, Columns)
        .Select(index => (X: index % Width - Width / 2, Y: index / Width - Width / 2))
        .OrderBy(cell => cell.X * cell.X + cell.Y * cell.Y).ThenBy(cell => cell.Y).ThenBy(cell => cell.X)];

    // A version that no caller reaches, so a carried height stays only until its column is measured again.
    private const ulong Carried = ulong.MaxValue;

    private Column[] _columns = new Column[Columns];
    private Column[] _carried = new Column[Columns];
    private PlanetVector _origin, _up, _east, _north;
    private bool _anchored;
    private ulong _version;
    private int _cursor, _centerX, _centerY;
    private float _exposure;

    /// <summary>Unit axes of the upright frame. North is the cross product of up and east.</summary>
    public PlanetVector East => _east;
    public PlanetVector Up => _up;

    /// <summary>Changes whenever <see cref="ReadTops"/> would give other values.</summary>
    public ulong Revision { get; private set; }

    private record struct Column(int X, int Y, RainColumn State, ulong Version, double Top, double MeasuredAt);

    /// <summary>Looks at no more than <paramref name="budget"/> columns that are new or outdated, nearest first.</summary>
    /// <param name="version">Changes whenever terrain or buildings change. Old values stay until they are measured again.</param>
    /// <returns>The number of columns looked at.</returns>
    public int Update<T>(PlanetVector foot, ulong version, int budget, ref T probe) where T : struct, IRainProbe
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        if (!_anchored || Math.Abs(Dot(Subtract(foot, _origin), _east)) > AnchorRangeMeters ||
            Math.Abs(Dot(Subtract(foot, _origin), _north)) > AnchorRangeMeters)
            Anchor(foot);
        if (version != _version)
        {
            _version = version;
            _cursor = 0;
        }
        var (x, y, height) = Local(foot);
        int centerX = (int)Math.Floor(x), centerY = (int)Math.Floor(y), used = 0;
        if (centerX != _centerX || centerY != _centerY)
        {
            (_centerX, _centerY) = (centerX, centerY);
            Revision++;
        }
        for (var checkedColumns = 0; checkedColumns < Columns && used < budget; checkedColumns++)
        {
            var (cellX, cellY) = NearestFirst[_cursor];
            _cursor = (_cursor + 1) % Columns;
            cellX += centerX;
            cellY += centerY;
            ref var column = ref _columns[Index(cellX, cellY)];
            var known = column.X == cellX && column.Y == cellY && column.State != RainColumn.Unknown;
            if (known && column.Version == version && Math.Abs(column.MeasuredAt - height) <= HeightRangeMeters)
                continue;
            used++;
            var foothold = Add(Add(_origin, Scale(_east, cellX + .5)), Scale(_north, cellY + .5));
            var state = probe.Probe(Add(foothold, Scale(_up, height + ProbeAbove)), Add(foothold, Scale(_up, height - ProbeBelow)), out var distance);
            if (state == RainColumn.Unknown && known)
                continue;
            var top = state == RainColumn.Covered ? height + ProbeAbove - distance : double.NegativeInfinity;
            // A new look at the same surface differs in the last digits only.
            if (state != RainColumn.Unknown && !(known && (top == column.Top || Math.Abs(top - column.Top) < TopToleranceMeters)))
                Revision++;
            column = new(cellX, cellY, state, version, top, height);
        }
        return used;
    }

    /// <summary>Height above the feet at which rain ends in the column of this point, or null while it is unknown.</summary>
    public double? TopAbove(PlanetVector foot)
    {
        if (!_anchored) return null;
        var (x, y, height) = Local(foot);
        return TryRead((int)Math.Floor(x), (int)Math.Floor(y), out var top) ? top - height : null;
    }

    /// <summary>Metres to the east, to the north and upwards from the fixed point of the frame, or null before the first look.</summary>
    public (double East, double North, double Up)? Locate(PlanetVector position) => _anchored ? Local(position) : null;

    /// <summary>
    /// Heights at which rain ends, on the height axis of <see cref="Locate"/>. Row after row to the north around the last
    /// update. Negative infinity stands for an open column and NaN for an unknown one.
    /// </summary>
    /// <returns>The column of the first entry.</returns>
    public (int X, int Y) ReadTops(Span<float> tops)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(tops.Length, Columns, nameof(tops));
        int minimumX = _centerX - Width / 2, minimumY = _centerY - Width / 2;
        for (var index = 0; index < Columns; index++)
            tops[index] = TryRead(minimumX + index % Width, minimumY + index / Width, out var top) ? (float)top : float.NaN;
        return (minimumX, minimumY);
    }

    /// <summary>
    /// How much of the rain around the player is audible, from 0 (deep in a cave) to 1. Near columns count most.
    /// Rain that lands somewhat higher still counts further away, such as on a slope or the roof of a hut.
    /// Keeps the last value until at least half of the surroundings are known.
    /// </summary>
    public float Exposure(PlanetVector foot)
    {
        if (!_anchored) return _exposure;
        var (x, y, height) = Local(foot);
        int centerX = (int)Math.Floor(x), centerY = (int)Math.Floor(y);
        double all = 0, known = 0, open = 0;
        foreach (var (offsetX, offsetY) in NearestFirst)
        {
            double dx = centerX + offsetX + .5 - x, dy = centerY + offsetY + .5 - y;
            var squared = dx * dx + dy * dy;
            // Half of the weight lies within two metres.
            var weight = 1 / ((1 + squared / 4) * (1 + squared / 4));
            all += weight;
            if (!TryRead(centerX + offsetX, centerY + offsetY, out var top)) continue;
            known += weight;
            if (top - height <= .5 + .5 * Math.Sqrt(squared)) open += weight;
        }
        // Two thirds of open sky already sound like standing outside.
        if (known >= all / 2) _exposure = (float)Math.Min(1, 1.5 * open / known);
        return _exposure;
    }

    // The new frame leans against the old one, so its columns differ. They start with the old heights at their place,
    // or the surroundings would be unknown for half a second.
    private void Anchor(PlanetVector foot)
    {
        var (carries, oldOrigin, oldUp, oldEast, oldNorth) = (_anchored, _origin, _up, _east, _north);
        (_columns, _carried) = (_carried, _columns);
        _anchored = true;
        _up = Scale(foot, 1 / Math.Sqrt(Dot(foot, foot)));
        var side = Math.Abs(_up.Y) < .9 ? new PlanetVector(0, 1, 0) : new PlanetVector(1, 0, 0);
        var east = Cross(side, _up);
        _east = Scale(east, 1 / Math.Sqrt(Dot(east, east)));
        _north = Cross(_up, _east);
        // The player starts in the middle of a column.
        _origin = Subtract(foot, Scale(Add(_east, _north), .5));
        _cursor = 0;
        Array.Clear(_columns);
        Revision++;
        if (!carries) return;
        foreach (var (x, y) in NearestFirst)
        {
            var offset = Subtract(Add(Add(_origin, Scale(_east, x + .5)), Scale(_north, y + .5)), oldOrigin);
            double oldX = Dot(offset, oldEast), oldY = Dot(offset, oldNorth);
            ref readonly var old = ref _carried[Index((int)Math.Floor(oldX), (int)Math.Floor(oldY))];
            if (old.X != (int)Math.Floor(oldX) || old.Y != (int)Math.Floor(oldY) || old.State == RainColumn.Unknown) continue;
            var surface = Add(oldOrigin, Add(Add(Scale(oldEast, oldX), Scale(oldNorth, oldY)), Scale(oldUp, old.Top)));
            var top = old.State == RainColumn.Covered ? Dot(Subtract(surface, _origin), _up) : double.NegativeInfinity;
            _columns[Index(x, y)] = new(x, y, old.State, Carried, top, 0);
        }
    }

    private (double X, double Y, double Height) Local(PlanetVector position)
    {
        var offset = Subtract(position, _origin);
        return (Dot(offset, _east), Dot(offset, _north), Dot(offset, _up));
    }

    private bool TryRead(int x, int y, out double top)
    {
        ref readonly var column = ref _columns[Index(x, y)];
        top = column.Top;
        return column.X == x && column.Y == y && column.State != RainColumn.Unknown;
    }

    private static int Index(int x, int y) => Wrap(y) * Width + Wrap(x);
    private static int Wrap(int value) => (value % Width + Width) % Width;
    private static PlanetVector Add(PlanetVector a, PlanetVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static PlanetVector Subtract(PlanetVector a, PlanetVector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static PlanetVector Scale(PlanetVector v, double s) => new(v.X * s, v.Y * s, v.Z * s);
    private static double Dot(PlanetVector a, PlanetVector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static PlanetVector Cross(PlanetVector a, PlanetVector b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
}
