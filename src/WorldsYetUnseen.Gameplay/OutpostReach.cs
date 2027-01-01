namespace WorldsYetUnseen.Gameplay;

/// <summary>
/// Walks an outpost on its 25 cm grid. The body of a player is two cells wide, so it can stand on a corner of the grid when the
/// four cells around it are free from the floor to the head.
/// </summary>
internal sealed class OutpostReach
{
    private const int Half = OutpostGround.Reach * 4, Width = 2 * Half, Corners = Width + 1;
    private const int BodyCells = 7;
    private const double SteepestGround = 0.45;
    // A player uses a thing from at most this many cells away.
    private const int Arm = 3;

    private readonly bool[] _blocked = new bool[Width * Width];
    private readonly bool[] _reached = new bool[Corners * Corners];
    private readonly Queue<int> _open = new();

    /// <summary>Whether somebody who comes from outside reaches every room and everything in it. The rooms of a building
    /// form a chain with one way in, so this passes every door.</summary>
    internal static bool IsWalkable(List<OutpostPart> parts, List<OutpostRoom> rooms, List<(OutpostArea Area, int Turn)> ramps, OutpostGround ground)
    {
        var walk = new OutpostReach();
        walk.Block(parts, rooms, ramps, ground);
        walk.Flood();
        foreach (var room in rooms)
            if (!walk.IsReached(room.MinX + 1, room.MinZ + 1, room.MaxX - 1, room.MaxZ - 1))
                return false;
        foreach (var part in parts)
            if (part.Kind >= OutpostPartKind.Crate && part.Bounds is var box && Find(rooms, part) is { } home &&
                !walk.IsReached(Math.Max(home.MinX, box.MinX - Arm), Math.Max(home.MinZ, box.MinZ - Arm),
                    Math.Min(home.MaxX, box.MaxX + Arm), Math.Min(home.MaxZ, box.MaxZ + Arm)))
                return false;
        return true;
    }

    private void Block(List<OutpostPart> parts, List<OutpostRoom> rooms, List<(OutpostArea Area, int Turn)> ramps, OutpostGround ground)
    {
        for (var z = -OutpostGround.Reach; z < OutpostGround.Reach; z++)
            for (var x = -OutpostGround.Reach; x < OutpostGround.Reach; x++)
            {
                var (low, high) = ground.Range(new(x * 4, z * 4, x * 4 + 1, z * 4 + 1));
                if (high - low > SteepestGround)
                    Fill(x * 4, z * 4, x * 4 + 4, z * 4 + 4, true);
            }
        // The sides of a ramp are too high to step on. Its lower end is open.
        foreach (var (area, turn) in ramps)
        {
            Fill(area.MinX - 1, area.MinZ - 1, area.MaxX + 1, area.MaxZ + 1, true);
            var (outX, outZ) = OutpostPart.Outward(turn);
            Fill(area.MinX + Math.Min(0, outX), area.MinZ + Math.Min(0, outZ), area.MaxX + Math.Max(0, outX), area.MaxZ + Math.Max(0, outZ), false);
        }
        // Floors and the tops of the foundation first, then everything that stands on them.
        foreach (var part in parts)
            if (part.Kind != OutpostPartKind.Ramp && part.Bounds is var box && Find(rooms, part) is { } room && box.MaxY == room.Level)
                Fill(box.MinX, box.MinZ, box.MaxX, box.MaxZ, false);
        foreach (var part in parts)
            if (part.Kind != OutpostPartKind.Ramp && part.Bounds is var box && Find(rooms, part) is { } room &&
                box.MinY < room.Level + BodyCells && box.MaxY > room.Level)
                Fill(box.MinX, box.MinZ, box.MaxX, box.MaxZ, true);
    }

    // The walls around a room count as well. Other buildings are farther away.
    private static OutpostRoom? Find(List<OutpostRoom> rooms, OutpostPart part)
    {
        var box = part.Bounds;
        foreach (var room in rooms)
            if (box.MinX <= room.MaxX && box.MaxX >= room.MinX && box.MinZ <= room.MaxZ && box.MaxZ >= room.MinZ)
                return room;
        return null;
    }

    private void Flood()
    {
        for (var at = 1; at < Width; at++)
        {
            Visit(at, 1);
            Visit(at, Width - 1);
            Visit(1, at);
            Visit(Width - 1, at);
        }
        while (_open.TryDequeue(out var at))
        {
            var (x, z) = (at % Corners, at / Corners);
            Visit(x - 1, z);
            Visit(x + 1, z);
            Visit(x, z - 1);
            Visit(x, z + 1);
        }
    }

    private void Visit(int x, int z)
    {
        if (x is < 1 or >= Width || z is < 1 or >= Width || _reached[z * Corners + x])
            return;
        var cell = z * Width + x;
        if (_blocked[cell] || _blocked[cell - 1] || _blocked[cell - Width] || _blocked[cell - Width - 1])
            return;
        _reached[z * Corners + x] = true;
        _open.Enqueue(z * Corners + x);
    }

    private bool IsReached(int minX, int minZ, int maxX, int maxZ)
    {
        for (var z = Math.Max(0, minZ + Half); z <= Math.Min(Width, maxZ + Half); z++)
            for (var x = Math.Max(0, minX + Half); x <= Math.Min(Width, maxX + Half); x++)
                if (_reached[z * Corners + x])
                    return true;
        return false;
    }

    private void Fill(int minX, int minZ, int maxX, int maxZ, bool value)
    {
        for (var z = Math.Max(0, minZ + Half); z < Math.Min(Width, maxZ + Half); z++)
            for (var x = Math.Max(0, minX + Half); x < Math.Min(Width, maxX + Half); x++)
                _blocked[z * Width + x] = value;
    }
}
