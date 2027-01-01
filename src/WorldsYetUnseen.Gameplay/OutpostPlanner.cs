using System.Collections.Immutable;

namespace WorldsYetUnseen.Gameplay;

/// <summary>
/// Designs an abandoned outpost from rules: areas for living, power and storage become buildings, buildings become rooms, walls
/// and wall fields, and those become parts on the 25 cm grid. A design counts only if every part rests on the ground and a player
/// can walk from outside through every door into every room. Otherwise the next seed tries again.
/// </summary>
public static class OutpostPlanner
{
    /// <summary>A saved world names parts by their place in the plan. Any other result for the same ground needs a new version.</summary>
    public const byte Version = 1;
    public const int MaximumAttempts = 8;

    // Cells of 25 cm.
    private const int Tile = 4, WallHeight = 10, DoorHeight = 9, Skirt = 10;
    private const int BuildReach = 60, WalkReach = 4 * OutpostGround.Reach - 4, Gap = 10, MaximumRamp = 4;
    // The mesh of the ground differs by this much from the known heights. The floor stays above it.
    private const double Cell = ConstructionGridBounds.CellMeters, FloorLift = 0.15, Buried = 0.12;

    private enum Field : byte { Solid, Window, Door, Breach }

    private readonly record struct Spot(int Left, int Near, int Right, int Far)
    {
        internal bool Overlaps(Spot other) => Left < other.Right && other.Left < Right && Near < other.Far && other.Near < Far;
    }

    private readonly record struct RoomPlan(OutpostRoomKind Kind, int First, int Tiles);

    /// <summary>The plan for one place, or null if none of the attempts fits the ground.</summary>
    public static OutpostPlan? Create(ulong seed, OutpostGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        for (var attempt = 0; attempt < MaximumAttempts; attempt++)
            if (new Draft(new OutpostRandom(seed).Next() + (ulong)attempt, ground).Build(attempt) is { } plan)
                return plan;
        return null;
    }

    /// <summary>What may stand beside a wall field. An opening keeps a solid field beside a door, so the door has a frame,
    /// and a broken field never touches another opening.</summary>
    private static bool MayStandBeside(Field left, Field right) => (left, right) switch
    {
        (Field.Solid, _) or (_, Field.Solid) => true,
        (Field.Window, Field.Window) => true,
        _ => false,
    };

    private sealed class Draft(ulong seed, OutpostGround ground)
    {
        private OutpostRandom _random = new(seed);
        private double _decay;
        private readonly List<OutpostPart> _parts = [];
        private readonly List<OutpostRoom> _rooms = [];
        private readonly List<OutpostArea> _areas = [];
        private readonly List<(OutpostArea Area, int Turn)> _ramps = [];
        // Loose parts may be missing. All others carry something or close a room.
        private readonly HashSet<OutpostPart> _loose = [];

        internal OutpostPlan? Build(int attempt)
        {
            _decay = _random.Next(100) / 100d;
            foreach (var rooms in Divide())
                if (!TryBuilding(rooms))
                    return null;
            if (!RestsOnGround() || _parts.Count > OutpostPlan.MaximumParts || !OutpostReach.IsWalkable(_parts, _rooms, _ramps, ground))
                return null;
            return new(seed, attempt, [.. _parts], [.. _rooms], [.. _areas]);
        }

        /// <summary>The three areas in one to three buildings.</summary>
        private OutpostRoomKind[][] Divide()
        {
            OutpostRoomKind[] kinds = [OutpostRoomKind.Living, OutpostRoomKind.Power, OutpostRoomKind.Storage];
            for (var last = kinds.Length - 1; last > 0; last--)
            {
                var other = _random.Next(last + 1);
                (kinds[last], kinds[other]) = (kinds[other], kinds[last]);
            }
            return _random.Next(5) switch
            {
                0 => [kinds],
                1 or 2 => [kinds[..2], kinds[2..]],
                _ => [kinds[..1], kinds[1..2], kinds[2..]],
            };
        }

        private bool TryBuilding(OutpostRoomKind[] kinds)
        {
            var rooms = new RoomPlan[kinds.Length];
            var tiles = 0;
            for (var index = 0; index < kinds.Length; index++)
            {
                var width = (kinds[index] == OutpostRoomKind.Living ? 4 : 3) + _random.Next(2);
                rooms[index] = new(kinds[index], tiles, width);
                tiles += width;
            }
            var depth = 3 + _random.Next(2);
            for (var place = 0; place < 24; place++)
            {
                var site = new Building(tiles, depth, _random.Next(4), 0, 0, 0);
                // The first places are close to the middle, the later ones spread over the whole site.
                var spread = Math.Min(BuildReach, 16 + 4 * place);
                var (sizeX, sizeZ) = site.Size;
                site = site with { X = _random.Next(2 * spread + 1) - spread - sizeX / 2, Z = _random.Next(2 * spread + 1) - spread - sizeZ / 2 };
                var footprint = site.Area(0, 0, site.Length, site.Depth);
                if (!footprint.IsWithin(BuildReach) || _areas.Any(area => area.Intersects(footprint, Gap)))
                    continue;
                var (low, high) = ground.Range(footprint);
                var floor = (int)Math.Ceiling((high + FloorLift) / Cell);
                if (low - Buried < (floor - Skirt) * Cell)
                    continue;
                site = site with { Floor = floor };
                // Door tiles keep away from corners and partitions.
                var room = rooms[_random.Next(rooms.Length)];
                var door = room.First + 1 + _random.Next(room.Tiles - 2);
                if (FindRamp(site, door) is not { } ramp)
                    continue;
                var way = site.Area(door * Tile, -(int)Math.Ceiling(ramp * OutpostPart.RampCosine * Tile), (door + 1) * Tile, 0);
                if (!way.IsWithin(WalkReach) || _areas.Any(area => area.Intersects(way, Gap)))
                    continue;
                _ramps.Add((way, site.Turn));
                _areas.Add(new(Math.Min(footprint.MinX, way.MinX), Math.Min(footprint.MinZ, way.MinZ),
                    Math.Max(footprint.MaxX, way.MaxX), Math.Max(footprint.MaxZ, way.MaxZ)));
                return Furnish(site, rooms, door, ramp);
            }
            return false;
        }

        /// <summary>The fewest ramp parts that lead from the door into the ground.</summary>
        private int? FindRamp(Building site, int door)
        {
            var (outX, outZ) = OutpostPart.Outward(site.Turn);
            var (x, z) = site.Place(door * Tile + Tile / 2, 0);
            var level = site.Floor * Cell;
            for (var parts = 1; parts <= MaximumRamp; parts++)
            {
                // Ground above the ramp is walkable too, but it must not hide the door.
                if (Range(parts - 1).High > level || Range(parts - .5).High > level)
                    return null;
                var end = Range(parts);
                if (end.High <= level && end.Low >= level - parts * OutpostPart.RampSine + Buried)
                    return parts;
            }
            return null;

            (double Low, double High) Range(double way)
            {
                var (low, high) = (double.MaxValue, double.MinValue);
                for (var side = -.5; side <= .5; side += .5)
                {
                    var height = ground.At(x * Cell + outX * way * OutpostPart.RampCosine - outZ * side,
                        z * Cell + outZ * way * OutpostPart.RampCosine + outX * side);
                    (low, high) = (Math.Min(low, height), Math.Max(high, height));
                }
                return (low, high);
            }
        }

        private bool Furnish(Building site, RoomPlan[] rooms, int door, int ramp)
        {
            var (width, depth) = (site.Tiles, site.TilesDeep);
            var back = site.Depth - 1;
            for (var tile = 0; tile < width; tile++)
            {
                // Below the floor the outer walls are the foundation.
                Add(site, OutpostPartKind.Wall, tile * Tile, -Skirt, 0);
                Add(site, OutpostPartKind.Wall, tile * Tile, -Skirt, back);
                for (var row = 0; row < depth; row++)
                    Add(site, OutpostPartKind.Plate, tile * Tile, -1, 1 + row * Tile);
            }
            for (var row = 0; row < depth; row++)
                foreach (var end in new[] { 0, site.Length - 1 })
                    Add(site, OutpostPartKind.Wall, end, -1 - WallHeight, 1 + row * Tile, across: true);

            var doors = new List<Spot> { new(door * Tile, 0, (door + 1) * Tile, 1) };
            Facade(site, width, door, tile => (tile * Tile, 0), across: false);
            Facade(site, width, -1, tile => (tile * Tile, back), across: false);
            Facade(site, depth, -1, row => (0, 1 + row * Tile), across: true);
            Facade(site, depth, -1, row => (site.Length - 1, 1 + row * Tile), across: true);
            foreach (var room in rooms.Skip(1))
            {
                var (wall, open) = (room.First * Tile, _random.Next(depth));
                for (var row = 0; row < depth; row++)
                    AddField(site, row == open ? Field.Door : Field.Solid, wall, 1 + row * Tile, across: true);
                doors.Add(new(wall, 1 + open * Tile, wall + 1, 1 + (open + 1) * Tile));
            }

            for (var tile = 0; tile < width; tile++)
            {
                for (var half = 0; half < 2; half++)
                    foreach (var side in new[] { 0, back })
                        if (!_random.Chance(.05 + .5 * _decay))
                            Add(site, OutpostPartKind.Beam, tile * Tile + 2 * half, WallHeight, side, loose: true);
                for (var row = 0; row < depth; row++)
                    if (!_random.Chance(.5 * _decay * _decay))
                        Add(site, OutpostPartKind.Plate, tile * Tile, WallHeight, 1 + row * Tile, loose: true);
            }
            var (x, z) = site.Place(door * Tile + Tile / 2, 0);
            for (var part = 0; part < ramp; part++)
                _parts.Add(new(OutpostPartKind.Ramp, (short)x, (short)site.Floor, (short)z, (byte)site.Turn, (byte)part));

            foreach (var room in rooms)
                if (!FurnishRoom(site, room, doors))
                    return false;
            return true;
        }

        private bool FurnishRoom(Building site, RoomPlan room, List<Spot> doors)
        {
            // The wall on the left belongs to this room, the one on the right to the next, unless it is the end of the building.
            var inner = new Spot(room.First * Tile + 1, 1, (room.First + room.Tiles) * Tile - (room.First + room.Tiles == site.Tiles ? 1 : 0), site.Depth - 1);
            var area = site.Area(inner.Left, inner.Near, inner.Right, inner.Far);
            _rooms.Add(new(room.Kind, area.MinX, area.MinZ, area.MaxX, area.MaxZ, site.Floor));
            // One metre before and behind every door stays free.
            var taken = doors.Select(door => new Spot(door.Left - Tile, door.Near - Tile, door.Right + Tile, door.Far + Tile)).ToList();
            switch (room.Kind)
            {
                case OutpostRoomKind.Living:
                    if (!Put(OutpostPartKind.Bed))
                        return false;
                    Put(OutpostPartKind.Heater);
                    if (_random.Next(2) == 0)
                        Put(OutpostPartKind.Crate);
                    break;
                case OutpostRoomKind.Power:
                    if (!Put(OutpostPartKind.Generator))
                        return false;
                    for (var count = 1 + _random.Next(2); count > 0; count--)
                        Put(OutpostPartKind.Battery);
                    Put(OutpostPartKind.Junction);
                    break;
                default:
                    if (!Put(OutpostPartKind.Crate))
                        return false;
                    for (var count = _random.Next(3); count > 0; count--)
                        Put(OutpostPartKind.Crate);
                    if (_random.Next(2) == 0)
                        Put(OutpostPartKind.Workbench);
                    break;
            }
            return true;

            // Things stand with their back to a wall.
            bool Put(OutpostPartKind kind)
            {
                var (length, _, width) = OutpostPart.Size(kind);
                for (var attempt = 0; attempt < 16; attempt++)
                {
                    var side = _random.Next(4);
                    var across = side >= 2;
                    var (sizeU, sizeW) = across ? (width, length) : (length, width);
                    var (freeU, freeW) = (inner.Right - inner.Left - sizeU, inner.Far - inner.Near - sizeW);
                    if (freeU < 0 || freeW < 0)
                        continue;
                    var (u, w) = side switch
                    {
                        0 => (inner.Left + _random.Next(freeU + 1), inner.Near),
                        1 => (inner.Left + _random.Next(freeU + 1), inner.Far - sizeW),
                        2 => (inner.Left, inner.Near + _random.Next(freeW + 1)),
                        _ => (inner.Right - sizeU, inner.Near + _random.Next(freeW + 1)),
                    };
                    var spot = new Spot(u, w, u + sizeU, w + sizeW);
                    if (taken.Any(spot.Overlaps))
                        continue;
                    taken.Add(spot);
                    Add(site, kind, u, 0, w, across);
                    return true;
                }
                return false;
            }
        }

        private void Facade(Building site, int count, int door, Func<int, (int U, int W)> place, bool across)
        {
            Span<Field> fields = stackalloc Field[count];
            fields.Clear();
            if (door >= 0)
                fields[door] = Field.Door;
            // Corners stay solid.
            for (var index = 1; index < count - 1; index++)
            {
                if (index == door)
                    continue;
                var wish = _random.Next(100) is var roll && roll < 35 ? Field.Window : roll < 35 + 15 * _decay ? Field.Breach : Field.Solid;
                if (MayStandBeside(fields[index - 1], wish) && MayStandBeside(wish, fields[index + 1]))
                    fields[index] = wish;
            }
            for (var index = 0; index < count; index++)
            {
                var (u, w) = place(index);
                AddField(site, fields[index], u, w, across);
            }
        }

        private void AddField(Building site, Field field, int u, int w, bool across)
        {
            switch (field)
            {
                case Field.Solid:
                    Add(site, OutpostPartKind.Wall, u, 0, w, across);
                    return;
                case Field.Door:
                    Course(DoorHeight);
                    return;
                case Field.Breach:
                    Add(site, OutpostPartKind.HalfWall, u, 0, w, across);
                    return;
                default:
                    Add(site, OutpostPartKind.HalfWall, u, 0, w, across);
                    Course(WallHeight - 2);
                    Course(WallHeight - 1);
                    return;
            }

            void Course(int height)
            {
                for (var half = 0; half < 2; half++)
                    Add(site, OutpostPartKind.Beam, across ? u : u + 2 * half, height, across ? w + 2 * half : w, across);
            }
        }

        private void Add(Building site, OutpostPartKind kind, int u, int y, int w, bool across = false, bool loose = false)
        {
            var (length, _, width) = OutpostPart.Size(kind);
            var (sizeU, sizeW) = across ? (width, length) : (length, width);
            var area = site.Area(u, w, u + sizeU, w + sizeW);
            var part = new OutpostPart(kind, (short)area.MinX, (short)(site.Floor + y), (short)area.MinZ, (byte)((site.Turn + (across ? 1 : 0)) & 3));
            _parts.Add(part);
            if (loose)
                _loose.Add(part);
        }

        /// <summary>Follows the parts that touch each other from the ground up. Loose parts that nothing carries have fallen and are gone.</summary>
        private bool RestsOnGround()
        {
            var carried = new bool[_parts.Count];
            var bounds = new ConstructionGridBounds[_parts.Count];
            var open = new Stack<int>();
            for (var index = 0; index < bounds.Length; index++)
            {
                var part = _parts[index];
                // FindRamp checked that a ramp ends in the ground.
                if (part.Kind == OutpostPartKind.Ramp)
                {
                    carried[index] = true;
                    continue;
                }
                var box = bounds[index] = part.Bounds;
                if (box.MinY * Cell <= ground.Range(new(box.MinX, box.MinZ, box.MaxX, box.MaxZ)).Low)
                {
                    carried[index] = true;
                    open.Push(index);
                }
            }
            while (open.TryPop(out var index))
                for (var other = 0; other < bounds.Length; other++)
                    if (!carried[other] && Touches(bounds[index], bounds[other]))
                    {
                        carried[other] = true;
                        open.Push(other);
                    }
            var standing = new List<OutpostPart>(_parts.Count);
            for (var index = 0; index < carried.Length; index++)
                if (carried[index])
                    standing.Add(_parts[index]);
                else if (!_loose.Contains(_parts[index]))
                    return false;
            _parts.Clear();
            _parts.AddRange(standing);
            return true;
        }
    }

    /// <summary>Whether two parts share more than an edge.</summary>
    internal static bool Touches(ConstructionGridBounds a, ConstructionGridBounds b)
    {
        var x = Math.Min(a.MaxX, b.MaxX) - Math.Max(a.MinX, b.MinX);
        var y = Math.Min(a.MaxY, b.MaxY) - Math.Max(a.MinY, b.MinY);
        var z = Math.Min(a.MaxZ, b.MaxZ) - Math.Max(a.MinZ, b.MinZ);
        return x >= 0 && y >= 0 && z >= 0 && (x > 0 ? 1 : 0) + (y > 0 ? 1 : 0) + (z > 0 ? 1 : 0) >= 2;
    }

    /// <summary>A building before its turn: U runs along the front with the door at W = 0.</summary>
    private readonly record struct Building(int Tiles, int TilesDeep, int Turn, int X, int Z, int Floor)
    {
        internal int Length => Tiles * Tile;
        internal int Depth => TilesDeep * Tile + 2;
        internal (int X, int Z) Size => (Turn & 1) == 0 ? (Length, Depth) : (Depth, Length);

        internal (int X, int Z) Place(int u, int w) => Turn switch
        {
            0 => (X + u, Z + w),
            1 => (X + w, Z + Length - u),
            2 => (X + Length - u, Z + Depth - w),
            _ => (X + Depth - w, Z + u),
        };

        internal OutpostArea Area(int u0, int w0, int u1, int w1)
        {
            var (a, b) = (Place(u0, w0), Place(u1, w1));
            return new(Math.Min(a.X, b.X), Math.Min(a.Z, b.Z), Math.Max(a.X, b.X), Math.Max(a.Z, b.Z));
        }
    }
}
