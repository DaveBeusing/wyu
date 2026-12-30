using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Finds an open way from any place in a cave to the surface. Every climbing step is still checked against
/// the published collision, so the route only has to be plausible and never moves the player by itself.</summary>
internal static class CaveExit
{
    /// <summary>Depth below the uncarved surface from which a player counts as underground.</summary>
    internal const double MinimumDepth = 2;
    private const double BodyCenter = PlanetSurfaceWalker.BodyHeight / 2;
    // Inside a cave, density is close to the distance from the rock in metres. The body fits a sphere of 0.85 m.
    private const double NodeClearance = 1.5;
    private const double SegmentClearance = 2;
    // Cave and open air blend into each other at the mouth. There density stays low although the rock is metres away.
    private const double MouthClearance = 0.6;
    private const double MouthReach = 5;
    // Steps closer to the rock than this cost more, so the climb keeps to the middle of a passage.
    private const double PreferredClearance = 3;
    private const double SegmentSpacing = 0.5;
    private const int MaximumSegmentNodes = 24;
    private const int StartReach = 4;
    private const int StartCandidates = 16;
    // A body that rests against rock can report contact in every direction, even away from the rock, unless the step
    // is very short. Such a step frees it first.
    private static readonly double[] ReleaseDistances = [0.02, 0.005];
    private const int MaximumNodes = 60_000;
    private static readonly LatticeCoordinate[] Neighbours =
        [new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1)];

    /// <summary>Metres below the uncarved surface, negative above it.</summary>
    internal static double Depth(PlanetGeologyField field, PlanetVector position) =>
        field.Descriptor.RadiusMeters - Length(position) +
        field.SampleLandform(field.Descriptor.SampleAt(position).Vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;

    /// <summary>Returns the foot positions of the climb, or an empty route if no open way was found.</summary>
    /// <remarks>Terrain edits count inside the loaded window. Outside it the search sees natural terrain only.</remarks>
    internal static PlanetVector[] Find(PlanetGeologyField field, VolumeStreamingLease lease, PlanetVector foot)
    {
        var planet = field.Descriptor;
        var densities = new Dictionary<LatticeCoordinate, double>();
        var center = Add(foot, Scale(Unit(foot), BodyCenter));
        if (FindStart(out var released) is not { } start)
            return [];

        var previous = new Dictionary<LatticeCoordinate, LatticeCoordinate> { [start] = start };
        var costs = new Dictionary<LatticeCoordinate, double> { [start] = 0 };
        var open = new PriorityQueue<LatticeCoordinate, double>();
        open.Enqueue(start, 0);
        while (open.TryDequeue(out var node, out _) && previous.Count < MaximumNodes)
        {
            if (IsExit(node))
                return Shorten(node);
            foreach (var step in Neighbours)
            {
                var next = Offset(node, step.X, step.Y, step.Z);
                var clearance = Density(next);
                if (clearance < Clearance(Position(next), NodeClearance))
                    continue;
                var cost = costs[node] + 1 + Math.Max(0, PreferredClearance - clearance);
                if (costs.TryGetValue(next, out var known) && known <= cost)
                    continue;
                costs[next] = cost;
                previous[next] = node;
                open.Enqueue(next, cost + 2 * Math.Max(0, planet.RadiusMeters - Length(Position(next))));
            }
        }
        return [];

        PlanetVector Position(LatticeCoordinate vertex) =>
            new(vertex.X * planet.CellSizeMeters, vertex.Y * planet.CellSizeMeters, vertex.Z * planet.CellSizeMeters);

        double Clearance(PlanetVector position, double inside) =>
            planet.RadiusMeters - Length(position) < MouthReach ? MouthClearance : inside;

        double Density(LatticeCoordinate vertex)
        {
            if (densities.TryGetValue(vertex, out var known))
                return known;
            if (!lease.TryReadDensity(new(planet.WorldId, planet.PlanetId, vertex), out var density))
                density = field.SampleDensity(vertex);
            return densities[vertex] = density / (double)PlanetDensityField.UnitsPerCell;
        }

        // The nearest open point that the body reaches in a straight line, from its place or after a short release step.
        LatticeCoordinate? FindStart(out PlanetVector released)
        {
            var origin = planet.SampleAt(center).Vertex;
            var candidates = new List<(double Distance, LatticeCoordinate Vertex)>();
            for (var x = -StartReach; x <= StartReach; x++)
            for (var y = -StartReach; y <= StartReach; y++)
            for (var z = -StartReach; z <= StartReach; z++)
            {
                var vertex = Offset(origin, x, y, z);
                if (Density(vertex) >= NodeClearance)
                    candidates.Add((Length(Subtract(Position(vertex), center)), vertex));
            }
            var nearest = candidates.OrderBy(candidate => candidate.Distance).Take(StartCandidates).ToArray();
            var up = Unit(foot);
            PlanetVector[] directions = [up, AwayFromRock(foot), AwayFromRock(center)];
            PlanetVector[] steps = [default, .. ReleaseDistances.SelectMany(distance => directions.Select(direction => Scale(direction, distance)))];
            foreach (var step in steps)
            {
                released = Add(foot, step);
                if (step != default && !IsFree(foot, step))
                    continue;
                foreach (var (_, vertex) in nearest)
                    if (IsFree(released, Subtract(Position(vertex), Add(center, step))))
                        return vertex;
            }
            released = foot;
            return null;
        }

        bool IsFree(PlanetVector from, PlanetVector displacement) =>
            lease.Sweep(CaveTerrain.Body(from), displacement, CaveTerrain.Queries).Status == VolumeQueryStatus.Clear;

        PlanetVector AwayFromRock(PlanetVector position)
        {
            var cell = planet.CellSizeMeters;
            var gradient = new PlanetVector(
                Interpolate(position with { X = position.X + cell }) - Interpolate(position with { X = position.X - cell }),
                Interpolate(position with { Y = position.Y + cell }) - Interpolate(position with { Y = position.Y - cell }),
                Interpolate(position with { Z = position.Z + cell }) - Interpolate(position with { Z = position.Z - cell }));
            return Length(gradient) > 0.001 ? Unit(gradient) : default;
        }

        // Just above solid ground beside the cave mouth, so that the player lands on the surface.
        bool IsExit(LatticeCoordinate vertex)
        {
            var position = Position(vertex);
            if (planet.RadiusMeters - Length(position) > CavePlanet.MaximumConnectedRelief * 2)
                return false;
            var depth = Depth(field, position);
            if (depth is > -NodeClearance or < -NodeClearance - 2)
                return false;
            var up = Unit(position);
            var ground = Add(position, Scale(up, depth - MinimumDepth));
            var east = Unit(Subtract(CavePlanet.Heading, Scale(up, Dot(CavePlanet.Heading, up))));
            var north = new PlanetVector(up.Y * east.Z - up.Z * east.Y, up.Z * east.X - up.X * east.Z, up.X * east.Y - up.Y * east.X);
            for (var x = -2; x <= 2; x += 2)
            for (var y = -2; y <= 2; y += 2)
                if (Density(planet.SampleAt(Add(ground, Add(Scale(east, x), Scale(north, y)))).Vertex) >= 0)
                    return false;
            return true;
        }

        PlanetVector[] Shorten(LatticeCoordinate exit)
        {
            var nodes = new List<PlanetVector>();
            for (var node = exit; ; node = previous[node])
            {
                nodes.Add(Position(node));
                if (previous[node] == node)
                    break;
            }
            nodes.Reverse();
            var route = new List<PlanetVector> { nodes[0] };
            for (var index = 0; index < nodes.Count - 1;)
            {
                var next = Math.Min(index + MaximumSegmentNodes, nodes.Count - 1);
                while (next > index + 1 && !IsClear(nodes[index], nodes[next]))
                    next--;
                route.Add(nodes[index = next]);
            }
            return [released, .. route.Select(position => Subtract(position, Scale(Unit(position), BodyCenter)))];
        }

        bool IsClear(PlanetVector from, PlanetVector to)
        {
            var path = Subtract(to, from);
            var samples = (int)Math.Ceiling(Length(path) / SegmentSpacing);
            for (var sample = 1; sample < samples; sample++)
            {
                var position = Add(from, Scale(path, sample / (double)samples));
                if (Interpolate(position) < Clearance(position, SegmentClearance))
                    return false;
            }
            return true;
        }

        double Interpolate(PlanetVector position)
        {
            var scaled = Scale(position, 1 / planet.CellSizeMeters);
            var corner = new LatticeCoordinate((long)Math.Floor(scaled.X), (long)Math.Floor(scaled.Y), (long)Math.Floor(scaled.Z));
            double x = scaled.X - corner.X, y = scaled.Y - corner.Y, z = scaled.Z - corner.Z, sum = 0;
            for (var index = 0; index < 8; index++)
            {
                int dx = index & 1, dy = index >> 1 & 1, dz = index >> 2;
                sum += (dx == 1 ? x : 1 - x) * (dy == 1 ? y : 1 - y) * (dz == 1 ? z : 1 - z) * Density(Offset(corner, dx, dy, dz));
            }
            return sum;
        }
    }

    private static LatticeCoordinate Offset(LatticeCoordinate vertex, long x, long y, long z) =>
        new(vertex.X + x, vertex.Y + y, vertex.Z + z);
}
