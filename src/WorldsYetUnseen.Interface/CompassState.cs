namespace WorldsYetUnseen.Interface;

/// <summary>A place or direction in metres from the centre of the planet. It does not depend on the origin of the renderer.</summary>
public readonly record struct GlobePoint(double X, double Y, double Z)
{
    internal double Length => Math.Sqrt(Dot(this, this));

    public static GlobePoint operator +(GlobePoint a, GlobePoint b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static GlobePoint operator -(GlobePoint a, GlobePoint b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static GlobePoint operator *(GlobePoint a, double scale) => new(a.X * scale, a.Y * scale, a.Z * scale);
    internal static double Dot(GlobePoint a, GlobePoint b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    internal static GlobePoint Cross(GlobePoint a, GlobePoint b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
}

/// <summary>A place on the compass.</summary>
/// <param name="Name">Name for the text, such as "Home beacon".</param>
/// <param name="Meters">Direct distance, or null out of range.</param>
/// <param name="Altitude">Height above the player in metres, negative below.</param>
/// <param name="Degrees">Angle from the view, positive to the right. Null where no direction exists, such as straight below.</param>
public readonly record struct CompassMarker(string Name, double? Meters, double Altitude = 0, double? Degrees = null)
{
    private const double LeastClimb = 3, ClimbShare = 1 / 3.0;

    /// <summary>1 when the target is clearly above, -1 when it is clearly below, and 0 on gentle ground.</summary>
    internal int Climb => Meters is { } meters && Math.Abs(Altitude) >= Math.Max(LeastClimb, meters * ClimbShare) ? Math.Sign(Altitude) : 0;
}

/// <summary>What the compass shows in one frame.</summary>
/// <param name="Heading">Degrees from north to the view, clockwise from 0 to 360. Null without a direction.</param>
/// <param name="Letters">Opacity of the directions, from 0 to 1. Close to a pole they mean nothing.</param>
/// <param name="AlwaysVisible">Shows the strip without a target too.</param>
public readonly record struct CompassState(double? Heading, float Letters, CompassMarker? Home = null, CompassMarker? Waypoint = null,
    CompassMarker? Bundle = null, CompassMarker? Mark = null, bool AlwaysVisible = false)
{
    public bool IsVisible => AlwaysVisible || Home is not null || Waypoint is not null || Bundle is not null || Mark is not null;
}

/// <summary>The view of one frame, from which all directions of the compass follow. Use position and view of the camera that
/// draws the same frame, so the strip never lags behind the picture.</summary>
public readonly struct CompassBearing
{
    private const double Tolerance = 1e-6, PlaceTolerance = 0.05, Degree = 180 / Math.PI;
    // The letters are gone half a degree before the pole and complete one degree before it.
    private const double HiddenDegrees = 0.5, CompleteDegrees = 1;
    private readonly GlobePoint _position, _up, _view, _right;
    private readonly bool _hasPlace, _hasView;

    /// <summary>The pole from which the planet turns counterclockwise, so the sun rises in the east.</summary>
    public static GlobePoint North => new(1, 0, 0);

    public CompassBearing(GlobePoint position, GlobePoint view)
    {
        _position = position;
        var radius = position.Length;
        if (!double.IsFinite(radius) || radius <= Tolerance)
            return;
        (_hasPlace, _up) = (true, position * (1 / radius));
        var level = Level(view);
        var length = level.Length;
        if (!double.IsFinite(length) || length <= Tolerance)
            return;
        (_hasView, _view) = (true, level * (1 / length));
        _right = GlobePoint.Cross(_view, _up);

        var north = Level(North);
        // The sine of the distance to the nearer pole.
        var away = Math.Asin(Math.Min(1, north.Length)) * Degree;
        Letters = (float)Math.Clamp((away - HiddenDegrees) / (CompleteDegrees - HiddenDegrees), 0, 1);
        if (north.Length <= Tolerance)
            return;
        var east = GlobePoint.Cross(north, _up);
        Heading = Turn(Math.Atan2(GlobePoint.Dot(_view, east), GlobePoint.Dot(_view, north)) * Degree);
    }

    /// <summary>Degrees from north, clockwise from 0 to 360, or null.</summary>
    public double? Heading { get; }

    /// <summary>Opacity of the directions.</summary>
    public float Letters { get; }

    public CompassMarker Measure(string name, GlobePoint target)
    {
        var offset = target - _position;
        var distance = offset.Length;
        var altitude = target.Length - _position.Length;
        if (!double.IsFinite(distance) || !_hasPlace)
            return new(name, null);
        var level = Level(offset);
        // Straight above, straight below and on the opposite side every direction is equally right.
        if (!_hasView || level.Length < PlaceTolerance)
            return new(name, distance, altitude);
        return new(name, distance, altitude, Math.Atan2(GlobePoint.Dot(level, _right), GlobePoint.Dot(level, _view)) * Degree);
    }

    private static double Turn(double degrees) => degrees < 0 ? degrees + 360 : degrees;

    private GlobePoint Level(GlobePoint vector) => vector - _up * GlobePoint.Dot(vector, _up);
}
