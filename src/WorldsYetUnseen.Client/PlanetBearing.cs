using Groundwork.Voxels;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Distance, height difference and direction to a place on the planet, as the player sees them.</summary>
/// <param name="Altitude">Height of the target above the player, negative below.</param>
/// <param name="Direction">Text for the direction, or null at the target.</param>
/// <param name="Degrees">Angle from the view, positive to the right, or null where the text gives none.</param>
internal readonly record struct PlanetBearing(double Distance, double Altitude, string? Direction, double? Degrees = null)
{
    private const double LocationTolerance = 0.05;
    private const double DirectionTolerance = 1e-6;

    internal static PlanetBearing? Measure(PlanetVector current, PlanetVector target, Func<PlanetVector>? forward)
    {
        var offset = Subtract(target, current);
        var distance = Length(offset);
        var currentRadius = Length(current);
        var targetRadius = Length(target);
        if (!double.IsFinite(distance) || !double.IsFinite(currentRadius) || !double.IsFinite(targetRadius))
            return null;

        var altitude = targetRadius - currentRadius;
        if (distance < LocationTolerance)
            return new(distance, altitude, null);
        var direction = Describe(current, currentRadius, targetRadius, offset, altitude, forward, out var degrees);
        return new(distance, altitude, direction, degrees);
    }

    internal HudPlace ToPlace(HudPlaceKind kind, string name, PlanetVector target) =>
        new(kind, name, Distance, Altitude, Degrees, Direction, new(target.X, target.Y, target.Z));

    private static string Describe(PlanetVector current, double currentRadius, double targetRadius, PlanetVector offset,
        double altitude, Func<PlanetVector>? forward, out double? degrees)
    {
        degrees = null;
        if (currentRadius <= DirectionTolerance || targetRadius <= DirectionTolerance)
            return "Bearing unavailable.";

        var up = Scale(current, 1 / currentRadius);
        var target = Tangent(offset, up);
        if (Length(target) < LocationTolerance)
        {
            // The opposite radial line has no unique tangent bearing.
            if (Dot(offset, up) < -currentRadius)
                return "Bearing n/a (opposite).";
            return altitude >= 0 ? "Directly above." : "Directly below.";
        }

        if (forward is null)
            return "Bearing unavailable.";
        var view = Tangent(forward(), up);
        var viewLength = Length(view);
        if (!double.IsFinite(viewLength) || viewLength <= DirectionTolerance)
            return "Bearing n/a (view angle).";

        var right = new PlanetVector(view.Y * up.Z - view.Z * up.Y, view.Z * up.X - view.X * up.Z,
            view.X * up.Y - view.Y * up.X);
        var angle = Math.Atan2(Dot(target, right), Dot(target, view)) * (180 / Math.PI);
        degrees = angle;
        var direction = Math.Abs(angle) <= 45 ? "ahead" : Math.Abs(angle) >= 135 ? "behind"
            : angle > 0 ? "right" : "left";
        return FormattableString.Invariant($"Bearing {angle:+0;-0;0}° {direction}");
    }

    private static PlanetVector Tangent(PlanetVector vector, PlanetVector up) =>
        Subtract(vector, Scale(up, Dot(vector, up)));
}
