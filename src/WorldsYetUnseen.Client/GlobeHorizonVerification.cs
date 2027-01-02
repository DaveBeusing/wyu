using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Compares the horizon of ground and globe at the height where a flight changes between them. Needs no GPU.</summary>
internal static class GlobeHorizonVerification
{
    private const int Directions = 720;
    // Pixels for a unit of the tangent at 1080 lines.
    private static readonly double Focal = 540 / Math.Tan(ProceduralGlobe.FieldOfView / 2);

    // Worlds without a sky have a view of their own. Looking down all the time it showed even ground of one color and nothing else.
    private static void RequireHorizonInOrbit()
    {
        const double orbit = CavePlanet.Radius + 160;
        var horizon = Math.Acos(CavePlanet.Radius / orbit) + ProceduralGlobe.FieldOfView / 2;
        Require(Below(0) > horizon + 0.1, "The view at the change between ground and globe must look down like the one of the ground.");
        Require(Below(1) < horizon - 0.1, "The horizon is out of view in orbit.");
        for (var step = 1; step <= 100; step++)
            Require(Math.Abs(Below(step / 100d) - Below((step - 1) / 100d)) < 0.01, "The view jumps while the craft climbs.");

        // Near the ground the background has the color of the ground. That is right as long as no corner reaches the horizon.
        var place = Scale(Unit(CavePlanet.SurfaceProbe), CavePlanet.Radius + LandingFootprint.OuterHeight + 10);
        var (forward, up) = VolumeExploration.LegacyGroundView(place, CavePlanet.Heading);
        var right = Vector3.Normalize(Vector3.Cross(forward, up));
        var half = MathF.Tan(VolumeExploration.LegacyGroundFieldOfView / 2);
        var corner = Vector3.Normalize(forward + half * Vector3.Cross(right, forward) + half * 32 / 9 * right);
        Require(-Math.Asin(Vector3.Dot(corner, up)) > Math.Acos(CavePlanet.Radius / Length(place)) + 0.05,
            "The view near the ground reaches the horizon, where the background must be sky.");
        Require(ProceduralGlobe.LegacyFrame(1, place, CavePlanet.Heading, null, Vector4.One, 0).ClearColor == Vector4.One,
            "The sky over the ground changes its color with the view.");

        // Angle between the middle of the view and the level.
        static double Below(double rise)
        {
            var up = Unit(CavePlanet.SurfaceProbe);
            var view = ProceduralGlobe.LegacyFrame(1, Scale(up, orbit), CavePlanet.Heading, null, Vector4.One, rise).Scene!.Value.View;
            return Math.Asin(Vector3.Dot(new(view.M13, view.M23, view.M33), ProceduralGlobe.Float(up)));
        }
    }

    internal static void Run()
    {
        RequireHorizonInOrbit();
        foreach (var seed in new ulong[] { 42, 20261111 })
        {
            var planet = new ReferencePlanet(new Guid("8a11e630-9070-4fc7-b38b-44131254ca04"), seed);
            var pad = ProceduralGlobe.Sample(planet.Descriptor, planet.Field.SampleLandform, planet.Field.SampleMaterial,
                Unit(new(0.02, 1, 0.03)), null).Position;
            var up = Unit(pad);
            var eye = Scale(up, planet.Descriptor.RadiusMeters + LandingFootprint.OuterHeight + 2.6);
            var selection = VolumeAuroraProfile.Select(planet.Descriptor, LandingFootprint.CoverageCenter(planet.Descriptor, pad),
                new(1, 0, 0), LandingFootprint.SupportCells);
            var hills = PlanetDistantTerrain.Build(planet.Field, selection, 800);

            var ground = new Horizon(eye);
            var cell = planet.Descriptor.CellSizeMeters;
            foreach (ref readonly var triangle in hills.Mesh.Triangles)
                ground.Add(Point(triangle.A), Point(triangle.B), Point(triangle.C));
            var plain = ProceduralGlobe.Build(planet, pad, null, CancellationToken.None).Meshes;
            var globe = ProceduralGlobe.Build(planet, pad, null, CancellationToken.None, hills: hills).Meshes;
            var before = Compare(ground, OfGlobe(eye, plain));
            var after = Compare(ground, OfGlobe(eye, globe));
            Require(before.Median > 2 && after.Median < 0.1 && after.High < 8 && after.High < before.High,
                FormattableString.Invariant($"The horizon moves between ground and globe, seed {seed}: median {after.Median:F2} px, 95 % {after.High:F2} px, plain globe {before.Median:F2} and {before.High:F2} px."));
            Require(globe.Second.Mesh.Indices.Length > 6 && ProceduralGlobe.MarkerAimPoint(globe) == ProceduralGlobe.MarkerAimPoint(plain),
                "The landing marker must keep the last indices.");
            RequireClosed(planet, up, globe, seed);
            Console.WriteLine(FormattableString.Invariant($"Horizon change seed={seed} median={after.Median:F2} p95={after.High:F2} px, plain globe {before.Median:F2} and {before.High:F2} px."));

            PlanetVector Point(in VolumeVertex vertex) => new((hills.Mesh.Origin.X + (double)vertex.Position.X) * cell,
                (hills.Mesh.Origin.Y + (double)vertex.Position.Y) * cell, (hills.Mesh.Origin.Z + (double)vertex.Position.Z) * cell);
        }
    }

    /// <summary>The change above a beach of Summit Sea: the coast around the pad and the mountains beyond the sea stay in place.</summary>
    internal static void RunSummitSea(ReferencePlanet planet)
    {
        var (pad, heading) = FlightSkyVerification.FindBeach(planet);
        var (radius, up) = (planet.Descriptor.RadiusMeters, Unit(pad));
        var eye = Scale(up, radius + planet.FlightFloor(pad) + LandingFootprint.OuterHeight + 2.6);
        var selection = VolumeAuroraProfile.Select(planet.Descriptor, LandingFootprint.CoverageCenter(planet.Descriptor, pad, planet.FlightFloor(pad)),
            heading, LandingFootprint.SupportCells);
        PlanetHorizon? horizon = null;
        var hills = VolumeExploration.BuildDistantTerrain(planet, planet.Field, ref horizon, selection,
            VolumeExploration.FlightDistantTerrainRange(planet), CancellationToken.None);
        var globe = ProceduralGlobe.Build(planet, pad, null, CancellationToken.None, hills: hills).Meshes;

        // The ground decides inside the terrain window. Less than 20 cm of sand or water is no coast that anyone sees.
        var random = new Random(7);
        var (places, moved) = (0, 0);
        while (places < 600)
        {
            var direction = Unit(Add(Scale(up, radius), new((random.NextDouble() * 2 - 1) * 55, (random.NextDouble() * 2 - 1) * 55,
                (random.NextDouble() * 2 - 1) * 55)));
            var ground = planet.GroundHeight(Scale(direction, radius));
            if (Math.Abs(ground) < .2)
                continue;
            places++;
            var drawn = Math.Max(Surface(globe.First.Mesh, direction, 0), Surface(globe.Second.Mesh, direction, 6)) - radius;
            moved += drawn > 0 != ground > 0 ? 1 : 0;
        }

        // Below its horizon the sea hides all land.
        var sea = -Math.Sqrt(1 - radius / Length(eye) * (radius / Length(eye))) / (radius / Length(eye));
        var near = new Horizon(eye, 3_000, sea);
        foreach (ref readonly var triangle in hills.Mesh.Triangles)
            near.Add(Point(triangle.A), Point(triangle.B), Point(triangle.C));
        var change = Compare(near, OfGlobe(eye, globe, 3_000, sea));
        var line = FormattableString.Invariant($"seed={planet.Descriptor.Seed} coast={moved}/{places} horizon median={change.Median:F2} p95={change.High:F2} px");
        // The globe shows mountains beyond the largest range of the hills more coarsely. High ones can fill most of the horizon,
        // where half of it may move by less than one pixel.
        Require(moved < places / 20 && change.Median < (planet.HasHighMountains ? .5 : .1) && change.High < 32, $"Coast or horizon of Summit Sea move between ground and globe: {line}.");
        Console.WriteLine("Beach change " + line);

        PlanetVector Point(in VolumeVertex vertex) => new(hills.Mesh.Origin.X + (double)vertex.Position.X,
            hills.Mesh.Origin.Y + (double)vertex.Position.Y, hills.Mesh.Origin.Z + (double)vertex.Position.Z);
    }

    // Looks down on random places around the pad, across the window, the hills and their edge.
    private static void RequireClosed(ReferencePlanet planet, PlanetVector up, RenderMeshPair globe, ulong seed)
    {
        var random = new Random(7);
        for (var i = 0; i < 150; i++)
        {
            var reach = (i % 3) switch { 0 => 120, 1 => 750, _ => 1000 };
            var direction = Unit(Add(Scale(up, planet.Descriptor.RadiusMeters), new((random.NextDouble() * 2 - 1) * reach,
                (random.NextDouble() * 2 - 1) * reach, (random.NextDouble() * 2 - 1) * reach)));
            var expected = Length(ProceduralGlobe.Sample(planet.Descriptor, planet.Field.SampleLandform,
                planet.Field.SampleMaterial, direction, null).Position);
            var highest = Math.Max(Surface(globe.First.Mesh, direction, 0), Surface(globe.Second.Mesh, direction, 6));
            // Coarse globe cells begin at the edge of the hills and may miss a ridge by more.
            var limit = Dot(direction, up) > Math.Cos(700d / planet.Descriptor.RadiusMeters) ? 3 : 30;
            Require(Math.Abs(highest - expected) < limit, FormattableString.Invariant(
                $"The globe has a hole or a step near the pad, seed {seed}, place {i}: {highest:F1} m instead of {expected:F1} m."));
        }
    }

    private static double Surface(RenderMesh mesh, PlanetVector direction, int marker)
    {
        var ray = ProceduralGlobe.Float(direction);
        var positions = mesh.Positions;
        var indices = mesh.Indices[..^marker];
        var highest = 0d;
        for (var i = 0; i < indices.Length; i += 3)
        {
            var a = positions[(int)indices[i]];
            // Globe cells are about 100 m wide.
            if (Vector3.DistanceSquared(a, ray * a.Length()) > 250 * 250)
                continue;
            var (ab, ac) = (positions[(int)indices[i + 1]] - a, positions[(int)indices[i + 2]] - a);
            var cross = Vector3.Cross(ray, ac);
            var determinant = Vector3.Dot(ab, cross);
            if (determinant == 0)
                continue;
            var u = Vector3.Dot(-a, cross) / determinant;
            var side = Vector3.Cross(-a, ab);
            var v = Vector3.Dot(ray, side) / determinant;
            if (u >= -1e-3f && v >= -1e-3f && u + v <= 1.001f)
                highest = Math.Max(highest, Vector3.Dot(ac, side) / determinant);
        }
        return highest;
    }

    private static Horizon OfGlobe(PlanetVector eye, RenderMeshPair globe, double farthest = Horizon.Farthest,
        double lowest = double.NegativeInfinity)
    {
        var horizon = new Horizon(eye, farthest, lowest);
        AddMesh(globe.First.Mesh, 0);
        AddMesh(globe.Second.Mesh, 6);
        return horizon;

        void AddMesh(RenderMesh mesh, int marker)
        {
            var indices = mesh.Indices[..^marker];
            for (var i = 0; i < indices.Length; i += 3)
                horizon.Add(Point(mesh.Positions[(int)indices[i]]), Point(mesh.Positions[(int)indices[i + 1]]),
                    Point(mesh.Positions[(int)indices[i + 2]]));
        }

        static PlanetVector Point(Vector3 value) => new(value.X, value.Y, value.Z);
    }

    private static (double Median, double High) Compare(Horizon a, Horizon b)
    {
        var pixels = new double[Directions];
        for (var i = 0; i < Directions; i++)
            pixels[i] = Math.Abs(a.Slope[i] - b.Slope[i]) * Focal;
        Array.Sort(pixels);
        return (pixels[Directions / 2], pixels[Directions * 95 / 100]);
    }

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    /// <summary>The highest slope of all triangle edges in each direction around the eye.</summary>
    private sealed class Horizon
    {
        internal const double Nearest = 100, Farthest = 2000;
        private readonly double _farthest;
        private readonly PlanetVector _eye, _east, _north, _up;
        internal readonly double[] Slope = new double[Directions];

        internal Horizon(PlanetVector eye, double farthest = Farthest, double lowest = double.NegativeInfinity)
        {
            _farthest = farthest;
            (_eye, _up) = (eye, Unit(eye));
            _east = Unit(new(_up.Y, -_up.X, 0));
            _north = new(_up.Y * _east.Z - _up.Z * _east.Y, _up.Z * _east.X - _up.X * _east.Z, _up.X * _east.Y - _up.Y * _east.X);
            Array.Fill(Slope, lowest);
        }

        internal void Add(PlanetVector a, PlanetVector b, PlanetVector c)
        {
            var (p, q, r) = (Local(a), Local(b), Local(c));
            AddEdge(p, q);
            AddEdge(q, r);
            AddEdge(r, p);
        }

        private PlanetVector Local(PlanetVector point)
        {
            var offset = Subtract(point, _eye);
            return new(Dot(offset, _east), Dot(offset, _north), Dot(offset, _up));
        }

        private void AddEdge(PlanetVector a, PlanetVector b)
        {
            if (Far(a) || Far(b))
                return;
            var from = Math.Atan2(a.Y, a.X) / Math.Tau * Directions;
            var turn = Math.IEEERemainder(Math.Atan2(b.Y, b.X) / Math.Tau * Directions - from, Directions);
            if (turn < 0)
            {
                AddEdge(b, a);
                return;
            }
            for (var i = (int)Math.Ceiling(from); i <= from + turn; i++)
            {
                var index = (i % Directions + Directions) % Directions;
                var (sin, cos) = Math.SinCos(index * Math.Tau / Directions);
                var (left, right) = (a.X * sin - a.Y * cos, b.X * sin - b.Y * cos);
                var t = left == right ? 0 : Math.Clamp(left / (left - right), 0, 1);
                var point = FlightVector.Add(a, Scale(Subtract(b, a), t));
                Slope[index] = Math.Max(Slope[index], point.Z / Math.Sqrt(point.X * point.X + point.Y * point.Y));
            }

            bool Far(PlanetVector point) =>
                point.X * point.X + point.Y * point.Y is var square && (square < Nearest * Nearest || square > _farthest * _farthest);
        }
    }
}
