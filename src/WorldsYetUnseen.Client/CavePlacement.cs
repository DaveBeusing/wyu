using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>One dripstone or loose stone in planet-centred metres.</summary>
internal readonly record struct CaveStone(int Kind, PlanetVector Foot, Quaternion Rotation, float Scale, uint Tint);

/// <summary>Where dripstones and loose stones stand in a cave world. The seed alone decides the places, and the published
/// ground decides what fits there. Ground that a player dug or filled gets nothing.</summary>
internal sealed class CavePlacement(CavePlanet cave)
{
    internal const int CellSize = 8;
    internal const int LayerHeight = 12;
    private const int Candidates = 16;
    internal const int InstancesPerCell = 32;
    internal const int CellCapacity = 448;
    // Caves around the player within the lamp light. Boulders beside entrances are visible from farther away.
    private const double CaveReach = 36;
    private const double SurfaceReach = 60;
    // From this depth on the player no longer sees the surface.
    private const double SurfaceDepth = 12;
    private const double Below = 1;
    private const double Headroom = 2.3;
    private const double LongestDripstone = 1.8;
    private const double LevelGround = 0.97;
    // Ground that rises beside a form hides its edge. Only a wall is too high.
    private const double MostRise = 0.7;
    // Lines are sampled in fixed parts, so a surface gets the same place whatever else the player has in range.
    private const int PartHeight = 6;
    // How far beside a place the ground may open for the place to count as the edge of an entrance.
    private const double EdgeReach = 2.6;
    // No boulder stands closer to a place where the player can start.
    internal const double StartClearance = 3;
    private const int FaceCount = 6;
    // The cells of blocks, cables and machines on the same stream use 6 to 10.
    private const int FirstKey = 16;
    private const int LayerOffset = 1000;

    /// <summary>All cells that can show stones around a player, nearest first.</summary>
    internal List<PropCellKey> Cover(PlanetVector position)
    {
        var here = Scale(Unit(position), cave.Descriptor.RadiusMeters);
        var face = Face(here);
        var (u, v) = Chart(face, here);
        var layer = Layer(position);
        var surface = cave.Depth(position) < SurfaceDepth;
        var reach = (int)Math.Ceiling(SurfaceReach / CellSize);
        var (x, y) = ((long)Math.Floor(u / CellSize), (long)Math.Floor(v / CellSize));
        var columns = new List<(double Distance, long X, long Y)>();
        for (var dx = -reach; dx <= reach; dx++)
            for (var dy = -reach; dy <= reach; dy++)
            {
                var distance = Math.Sqrt(Square((x + dx + 0.5) * CellSize - u) + Square((y + dy + 0.5) * CellSize - v));
                if (distance <= (surface ? SurfaceReach : CaveReach))
                    columns.Add((distance, x + dx, y + dy));
            }
        columns.Sort();
        var cells = new List<PropCellKey>(CellCapacity);
        foreach (var column in columns)
        {
            var (low, high) = column.Distance <= CaveReach ? (layer - 1, layer + 1) : (long.MaxValue, long.MinValue);
            if (surface && OnSphere(face, (column.X + 0.5) * CellSize, (column.Y + 0.5) * CellSize) is { } center)
            {
                var ground = -cave.Depth(center);
                low = Math.Min(low, (long)Math.Floor((ground - 3) / LayerHeight));
                high = Math.Max(high, (long)Math.Floor((ground + 3) / LayerHeight));
            }
            for (var level = low; level <= high && cells.Count < CellCapacity; level++)
                cells.Add(Key(column.X, column.Y, level, face));
        }
        return cells;

        static double Square(double value) => value * value;
    }

    /// <summary>Samples the wanted cells on one published ground. Cells of the same column share their rays.</summary>
    internal Dictionary<PropCellKey, List<CaveStone>> Sample(VolumeStreamingLease lease, IReadOnlyCollection<PropCellKey> wanted,
        CancellationToken token)
    {
        var result = new Dictionary<PropCellKey, List<CaveStone>>(wanted.Count);
        foreach (var key in wanted)
            result.Add(key, []);
        var surfaces = new List<Surface>();
        var edges = new List<(PropCellKey Key, CaveStone Boulder)>();
        foreach (var column in wanted.GroupBy(static key => (key.X, key.Y, Face: (key.Z - FirstKey) % FaceCount)))
        {
            token.ThrowIfCancellationRequested();
            // The parts above the highest and below the lowest cell decide about the headroom there.
            var top = (column.Max(LayerOf) + 1) * LayerHeight / PartHeight + 1;
            var bottom = column.Min(LayerOf) * LayerHeight / PartHeight - 1;
            var changed = false;
            edges.Clear();
            for (uint ordinal = 0; ordinal < Candidates; ordinal++)
            {
                if (Candidate(column.Key.X, column.Key.Y, column.Key.Face, ordinal, out var hash) is not { } place)
                    continue;
                var up = Unit(place);
                // The ground can be gone completely where a player dug into the cave below.
                changed = changed || IsChanged(lease, Scale(up, cave.Descriptor.RadiusMeters + cave.Depth(place) - Below));
                surfaces.Clear();
                surfaces.Add(new(Radius(top), null));
                for (var part = top; part > bottom; part--)
                    Probe(lease, up, Radius(part), Radius(part - 1), surfaces);
                surfaces.Add(new(Radius(bottom), null));
                for (var index = 1; index + 1 < surfaces.Count; index++)
                {
                    if (surfaces[index].Hit is not { } hit)
                        continue;
                    var roof = Dot(hit.Normal, up) < 0;
                    var opposite = surfaces[roof ? index + 1 : index - 1];
                    var gap = Math.Abs(surfaces[index].Radius - opposite.Radius);
                    var dug = IsChanged(lease, Subtract(hit.Position, hit.Normal)) || IsChanged(lease, Add(hit.Position, hit.Normal));
                    // Digging far below the surface leaves the entrance as it was.
                    changed |= dug && cave.Depth(hit.Position) < PartHeight / 2d;
                    if (dug || !Natural(hit))
                        continue;
                    var layer = Layer(hit.Position);
                    var key = Key(column.Key.X, column.Key.Y, layer, column.Key.Face);
                    // Near the end of the ground that can be sampled the headroom is unknown.
                    if (gap < (opposite.Hit is null ? Headroom + LongestDripstone : Headroom) ||
                        !result.TryGetValue(key, out var stones) ||
                        stones.Count == InstancesPerCell)
                        continue;
                    if (Choose(lease, ordinal, Mix(hash ^ (ulong)(layer * 2 + (roof ? 1 : 0))), hit, up, roof, gap, out var boulder) is { } stone)
                        stones.Add(stone);
                    if (boulder is { } possible)
                        edges.Add((key, possible));
                }
            }
            // Few places fit at some entrances, so a cell at an edge gets at least one boulder. A player who digs at the
            // surface there loses this extra one. Otherwise it could move to a new place beside the player.
            if (changed)
                continue;
            foreach (var (key, boulder) in edges)
            {
                var stones = result[key];
                if (stones.Exists(static stone => stone.Kind == CaveStones.Boulder))
                    continue;
                stones.RemoveAll(stone => stone.Foot == boulder.Foot);
                if (stones.Count < InstancesPerCell)
                    stones.Add(boulder);
            }
        }
        return result;

        double Radius(long part) => cave.Descriptor.RadiusMeters + part * PartHeight;
    }

    /// <summary>Whether an edit can change the ground or the headroom of a cell.</summary>
    internal static bool Affects(PlanetDescriptor planet, PropCellKey key, VolumeBrushIntent edit)
    {
        // Half the diagonal of a cell at the corner of a planet face, the headroom above it and the reach of a mesh change.
        const double reach = 16;
        var (u, v) = ((key.X + 0.5) * CellSize, (key.Y + 0.5) * CellSize);
        var face = (key.Z - FirstKey) % FaceCount;
        var normal = planet.RadiusMeters * planet.RadiusMeters - u * u - v * v;
        if (normal <= 0)
            return true;
        var center = Scale(Unit(OnFace(face, normal, u, v)), planet.RadiusMeters + (LayerOf(key) + 0.5) * LayerHeight);
        var cell = planet.CellSizeMeters;
        var gap = new PlanetVector(Outside(center.X, edit.Minimum.X, edit.Maximum.X), Outside(center.Y, edit.Minimum.Y, edit.Maximum.Y),
            Outside(center.Z, edit.Minimum.Z, edit.Maximum.Z));
        return Length(gap) <= reach;

        double Outside(double value, long low, long high) => Math.Max(0, Math.Max(low * cell - value, value - (high + 1) * cell));
    }

    // One surface on a vertical line, or a place where the ground above or below it is unknown.
    private readonly record struct Surface(double Radius, VolumeRayHit? Hit);

    // Only the finest ground answers queries. A part that leaves it is halved once.
    private static void Probe(VolumeStreamingLease lease, PlanetVector up, double top, double bottom, List<Surface> surfaces)
    {
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[16];
        var ray = lease.Raycast(Scale(up, top), Scale(up, bottom), hits, CaveTerrain.Queries);
        if (ray.Status == VolumeQueryStatus.Contact)
            foreach (var hit in hits[..ray.Count])
                surfaces.Add(new(Length(hit.Position), hit));
        else if (ray.Status == VolumeQueryStatus.CoverageUnavailable && top - bottom > PartHeight / 2d)
        {
            var middle = (top + bottom) / 2;
            Probe(lease, up, top, middle, surfaces);
            Probe(lease, up, middle, bottom, surfaces);
        }
        else if (ray.Status != VolumeQueryStatus.Clear)
        {
            surfaces.Add(new(top, null));
            surfaces.Add(new(bottom, null));
        }
    }

    // Also returns the boulder that could stand here, whether it was chosen or not.
    private CaveStone? Choose(VolumeStreamingLease lease, uint ordinal, ulong hash, in VolumeRayHit hit, PlanetVector up, bool roof, double gap,
        out CaveStone? boulder)
    {
        boulder = null;
        // Dark coal is hard to find as it is.
        if (hit.Material == CavePlanet.Coal)
            return null;
        var steep = Math.Abs(Dot(hit.Normal, up));
        var chance = (hash & 255) / 256f;
        var size = (hash >> 8 & 255) / 255f;
        int kind;
        float scale;
        if (roof)
        {
            var room = (float)Math.Min(gap - Headroom, LongestDripstone);
            if (steep < 0.5 || room < 0.3f || cave.Depth(hit.Position) < Below || chance > Wetness(hit.Position))
                return null;
            (kind, scale) = (CaveStones.Dripstone, MathF.Min(room, 0.6f + 1.2f * size) / CaveStones.DripstoneLength);
        }
        else if (steep < 0.55)
            return null;
        else if (cave.Depth(hit.Position) < Below)
        {
            var edge = AtEdge(hit.Position, up);
            if (edge && StartDistance(hit.Position) >= StartClearance)
                boulder = Build(hit, hash, up, CaveStones.Boulder, 0.55f + 0.6f * size);
            if (chance > (edge ? 0.6f : 0.08f))
                return null;
            if (ordinal % 3 != 0 && boulder is not null)
                return boulder;
            (kind, scale) = (CaveStones.Stones, 0.8f + 0.7f * size);
        }
        // The first places keep a dripstone and its stalagmite above each other.
        else if (ordinal < 9 && steep > 0.65 && chance < Wetness(hit.Position))
            (kind, scale) = (CaveStones.Stalagmite, 0.6f + 1.1f * size);
        // Water gathers on level ground in the wet places.
        else if (steep > LevelGround && chance > 0.45f && hit.Material != CavePlanet.Ore && Wetness(hit.Position) > 0.35f &&
            HoldsWater(lease, hit.Position, up, 0.6f + 0.6f * size))
            (kind, scale) = (CaveStones.Pool, 0.6f + 0.6f * size);
        else if (chance < 0.6f)
            (kind, scale) = Rubble(lease, hit, up, hash, size);
        // Elsewhere the rock shows through the dust.
        else if (steep > 0.8 && chance < 0.95f && hit.Material != CavePlanet.Ore &&
            Fit(lease, hit, CaveStones.Plates, 0.7f + 0.5f * size) is { } fitting)
            (kind, scale) = (CaveStones.Plates, fitting);
        else
            return null;
        return Build(hit, hash, up, kind, scale);
    }

    // Rock falls off walls, so its larger pieces lie beside them. Slate breaks into slabs and basalt into blocks. Ore stays
    // as easy to find as before, and large pieces need ground below all of them.
    private (int Kind, float Scale) Rubble(VolumeStreamingLease lease, in VolumeRayHit hit, PlanetVector up, ulong hash, float size)
    {
        var choice = (hash >> 32 & 255) / 256f;
        var kind = hit.Material is CavePlanet.ShallowRock or CavePlanet.DeepRock ? CaveStones.Scree : CaveStones.Slabs;
        var scale = (kind == CaveStones.Scree ? 0.5f : 0.6f) * size + 0.6f;
        return hit.Material != CavePlanet.Ore && choice < (IsBesideWall(hit.Position, up) ? 0.9f : 0.25f) && Fit(lease, hit, kind, scale) is { } fitting
            ? (kind, fitting) : (CaveStones.Stones, 0.6f + 0.8f * size);
    }

    private bool IsBesideWall(PlanetVector foot, PlanetVector up)
    {
        const double reach = 1.6;
        var side = Scale(Unit(Cross(up, Math.Abs(up.Z) < 0.9 ? new PlanetVector(0, 0, 1) : new PlanetVector(1, 0, 0))), reach);
        var other = Cross(up, side);
        var chest = Add(foot, Scale(up, 1.2));
        return IsRock(Add(chest, side)) || IsRock(Subtract(chest, side)) || IsRock(Add(chest, other)) || IsRock(Subtract(chest, other));

        bool IsRock(PlanetVector place) => cave.Field.SampleDensity(cave.Descriptor.SampleAt(place).Vertex) < 0;
    }

    // The size at which a form lies on the ground without a gap. Uneven ground still holds a smaller piece.
    private static float? Fit(VolumeStreamingLease lease, in VolumeRayHit hit, int kind, float scale)
    {
        var (reach, drop) = CaveStones.Footing(kind);
        foreach (var size in (ReadOnlySpan<float>)[scale, 0.65f * scale])
            if (IsEven(lease, hit.Position, Unit(hit.Normal), reach * size, drop * size, MostRise))
                return size;
        return null;
    }

    // Water stays only where the ground falls on no side, and ground above its surface would cut it off.
    private static bool HoldsWater(VolumeStreamingLease lease, PlanetVector foot, PlanetVector up, float scale)
    {
        var (reach, drop) = CaveStones.Footing(CaveStones.Pool);
        return IsEven(lease, foot, up, reach * scale, drop * scale, MostRise) &&
            IsEven(lease, foot, up, CaveStones.WaterRadius * scale, drop * scale, CaveStones.WaterRise * scale);
    }

    private static bool IsEven(VolumeStreamingLease lease, PlanetVector foot, PlanetVector up, double reach, double drop, double rise)
    {
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[4];
        var side = Unit(Cross(up, Math.Abs(up.Z) < 0.9 ? new PlanetVector(0, 0, 1) : new PlanetVector(1, 0, 0)));
        var other = Cross(up, side);
        for (var turn = 0; turn < 8; turn++)
        {
            var (sin, cos) = Math.SinCos(turn * Math.PI / 4);
            var beside = Add(foot, Add(Scale(side, cos * reach), Scale(other, sin * reach)));
            // A ray that starts in the rock leaves it without a contact on the way down.
            if (lease.Raycast(Add(beside, Scale(up, rise)), Add(beside, Scale(up, -drop)), hits, CaveTerrain.Queries).Status != VolumeQueryStatus.Contact ||
                Dot(hits[0].Normal, up) <= 0)
                return false;
        }
        return true;
    }

    private static CaveStone Build(in VolumeRayHit hit, ulong hash, PlanetVector up, int kind, float scale)
    {
        // Dripstones follow gravity. Water is level. Stones lie on the slope.
        var axis = kind switch
        {
            CaveStones.Dripstone => Narrow(Scale(up, -1)),
            CaveStones.Stalagmite or CaveStones.Pool => Narrow(up),
            _ => Narrow(hit.Normal),
        };
        var spin = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (hash >> 16 & 255) * (MathF.Tau / 256));
        return new(kind, hit.Position, ReferenceStones.Tilt(axis) * spin, scale, Tint(hit, hash, kind));
    }

    /// <summary>Solid rock below and air above, as in the generated world. Dug and filled ground fails.</summary>
    private bool Natural(in VolumeRayHit hit) =>
        cave.Field.SampleDensity(cave.Descriptor.SampleAt(Subtract(hit.Position, hit.Normal)).Vertex) < 0 &&
        cave.Field.SampleDensity(cave.Descriptor.SampleAt(Add(hit.Position, hit.Normal)).Vertex) >= 0;

    // Whether a player dug or filled the ground here. A thin natural ledge fails the test above, but keeps its density.
    private bool IsChanged(VolumeStreamingLease lease, PlanetVector place)
    {
        var sample = cave.Descriptor.SampleAt(place);
        return lease.TryReadDensity(sample, out var density) && density != cave.Field.SampleDensity(sample.Vertex);
    }

    /// <summary>Horizontal metres to the nearest place where the player can start, for a place on the surface.</summary>
    internal static double StartDistance(PlanetVector place) => CaveTerrain.Probes().Min(probe =>
        Length(Subtract(Scale(Unit(place), CavePlanet.Radius), Scale(Unit(probe), CavePlanet.Radius))));

    // Air below the surface next to a place on the surface means that a cave opens there.
    private bool AtEdge(PlanetVector foot, PlanetVector up)
    {
        var side = Unit(Cross(up, Math.Abs(up.Z) < 0.9 ? new PlanetVector(0, 0, 1) : new PlanetVector(1, 0, 0)));
        var other = Cross(up, side);
        for (var turn = 0; turn < 8; turn++)
        {
            var (sin, cos) = Math.SinCos(turn * Math.PI / 4);
            var beside = Add(Add(foot, Scale(up, -1.5)), Add(Scale(side, cos * EdgeReach), Scale(other, sin * EdgeReach)));
            if (cave.Field.SampleDensity(cave.Descriptor.SampleAt(beside).Vertex) >= 0)
                return true;
        }
        return false;
    }

    // Dripstones gather in wet places. In between the walls stay bare.
    private static float Wetness(PlanetVector place) =>
        (float)Math.Clamp((CavePlanet.Noise(place.X / 9, place.Y / 9, place.Z / 9) - 0.38) * 3.2, 0, 0.9);

    // Loose stones and dripstones cannot be mined, so they never look like ore or coal. Lime makes dripstones paler than the
    // rock, and a ceiling is dark, so what hangs there is darker than what stands on the floor.
    private static uint Tint(in VolumeRayHit hit, ulong hash, int kind)
    {
        var rock = CavePlanet.StoneColor(hit.Position, hit.Material, kind switch
        {
            CaveStones.Dripstone or CaveStones.Stalagmite or CaveStones.Pool => 0.35f,
            CaveStones.Plates => 0.4f,
            CaveStones.Slabs or CaveStones.Scree => 0.15f,
            _ => 0,
        });
        // The narrow range of what hangs keeps every dripstone at least as bright as the ceiling.
        var (dark, range) = kind switch
        {
            CaveStones.Dripstone => (0.42f, 0.12f),
            CaveStones.Stalagmite or CaveStones.Pool => (0.72f, 0.24f),
            _ => (0.92f, 0.24f),
        };
        var shade = dark + range * ((hash >> 24 & 255) / 255f);
        return 0xff000000u | Channel(rock) | Channel(rock >> 8) << 8 | Channel(rock >> 16) << 16;

        uint Channel(uint value) => (uint)Math.Clamp((value & 255) * shade + 0.5f, 0, 255);
    }

    private PlanetVector? Candidate(long x, long y, long face, uint ordinal, out ulong hash)
    {
        hash = Mix(cave.Descriptor.Seed ^ Mix((ulong)x + 7) ^ Mix((ulong)y + 41) ^ Mix((ulong)face + 83) ^ Mix(ordinal + 211));
        var u = (x + (ordinal % 4 + 0.1 + 0.8 * ((hash & 1023) / 1023d)) / 4) * CellSize;
        var v = (y + (ordinal / 4 + 0.1 + 0.8 * ((hash >> 10 & 1023) / 1023d)) / 4) * CellSize;
        return OnSphere(face, u, v);
    }

    // A place beyond its own planet face belongs to the neighbor.
    private PlanetVector? OnSphere(long face, double u, double v)
    {
        var normal = cave.Descriptor.RadiusMeters * cave.Descriptor.RadiusMeters - u * u - v * v;
        if (normal <= 0)
            return null;
        var place = OnFace(face, normal, u, v);
        return Face(place) == face ? place : null;
    }

    private static PlanetVector OnFace(long face, double squaredAxis, double u, double v)
    {
        var axis = Math.Sqrt(squaredAxis) * ((face & 1) == 0 ? 1 : -1);
        return (face / 2) switch { 0 => new(axis, u, v), 1 => new(u, axis, v), _ => new(u, v, axis) };
    }

    private long Layer(PlanetVector place) => (long)Math.Floor((Length(place) - cave.Descriptor.RadiusMeters) / LayerHeight);

    private static PropCellKey Key(long x, long y, long layer, long face) =>
        new(x, y, FirstKey + face + FaceCount * (layer + LayerOffset));

    private static long LayerOf(PropCellKey key) => (key.Z - FirstKey) / FaceCount - LayerOffset;

    private static (double U, double V) Chart(long face, PlanetVector place) => (face / 2) switch
    {
        0 => (place.Y, place.Z),
        1 => (place.X, place.Z),
        _ => (place.X, place.Y),
    };

    private static long Face(PlanetVector place)
    {
        var (x, y, z) = (Math.Abs(place.X), Math.Abs(place.Y), Math.Abs(place.Z));
        return x >= y && x >= z ? place.X < 0 ? 1 : 0 : y >= z ? place.Y < 0 ? 3 : 2 : place.Z < 0 ? 5 : 4;
    }

    private static PlanetVector Cross(PlanetVector a, PlanetVector b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    private static Vector3 Narrow(PlanetVector value) => Vector3.Normalize(new((float)value.X, (float)value.Y, (float)value.Z));

    private static ulong Mix(ulong value)
    {
        value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
        value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
        return value ^ (value >> 31);
    }
}
