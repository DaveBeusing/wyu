using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal static class FlightVector
{
    internal static PlanetVector Add(PlanetVector a, PlanetVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    internal static PlanetVector Scale(PlanetVector v, double s) => new(v.X * s, v.Y * s, v.Z * s);
    internal static PlanetVector Subtract(PlanetVector a, PlanetVector b) => Add(a, Scale(b, -1));
    internal static double Dot(PlanetVector a, PlanetVector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    internal static double Length(PlanetVector v) => Math.Sqrt(Dot(v, v));
    internal static PlanetVector Unit(PlanetVector v) => Scale(v, 1 / Length(v));
    internal static PlanetVector Limit(PlanetVector v, double max) => Length(v) > max ? Scale(Unit(v), max) : v;
}
