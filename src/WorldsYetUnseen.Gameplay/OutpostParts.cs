using System.Collections.Immutable;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>What an abandoned outpost is built of. A saved change names a part by its place in the plan, so a new plan needs a new
/// <see cref="OutpostPlanner.Version"/>.</summary>
public enum OutpostPartKind : byte
{
    /// <summary>One metre of wall, 2.5 m high.</summary>
    Wall,
    /// <summary>One square metre of floor or roof.</summary>
    Plate,
    /// <summary>The lowest metre of a wall, below a window or left of a broken one.</summary>
    HalfWall,
    Beam,
    /// <summary>One metre of the way up to a door. The last one ends in the ground.</summary>
    Ramp,
    Crate,
    Bed,
    Heater,
    Workbench,
    Generator,
    Battery,
    Junction,
    // Parts of a wreck. They lie as they fell, away from the grid.
    /// <summary>A piece of a hull with a torn edge.</summary>
    HullPanel,
    /// <summary>A piece of a floor with a torn corner.</summary>
    HullPlate,
    Rib,
    /// <summary>A whole section of a hull, open where it broke off.</summary>
    Section,
    Capsule,
    Engine,
    Tank,
    /// <summary>A burned tree that the impact knocked over.</summary>
    Trunk
}

/// <summary>Where a part of a wreck lies in the frame of its site, in metres.</summary>
/// <param name="X">The middle of the part.</param>
/// <param name="Along">Its own first axis. The third one follows from both.</param>
public sealed record PartPose(double X, double Y, double Z, PlanetVector Along, PlanetVector Up)
{
    internal ConstructionBox Box(ConstructionFrame frame, PlanetVector half)
    {
        var (x, y) = (Turn(Along), Turn(Up));
        return new(frame.ToWorld(new(X, Y, Z)), x, y, ConstructionMath.Cross(x, y), half);

        PlanetVector Turn(PlanetVector axis) => ConstructionMath.Subtract(frame.ToWorld(axis), frame.Origin);
    }
}

/// <summary>One part on the 25 cm grid of its outpost.</summary>
/// <param name="X">Lowest corner in cells, or the middle of the upper end of a whole <see cref="OutpostPartKind.Ramp"/>.</param>
/// <param name="Turn">Quarter turns around the vertical axis.</param>
/// <param name="Step">Place of a ramp part on its way down.</param>
public readonly record struct OutpostPart(OutpostPartKind Kind, short X, short Y, short Z, byte Turn, byte Step = 0)
{
    private const double Cell = ConstructionGridBounds.CellMeters;

    /// <summary>A part of a wreck has one instead of a place on the grid.</summary>
    public PartPose? Pose { get; init; }

    /// <summary>A ramp goes down 0.4 m for each metre, far less than the steepest walkable ground.</summary>
    internal const double RampCosine = 0.9284766908852594, RampSine = 0.3713906763541037;

    /// <summary>Length, height and width in cells before the turn.</summary>
    public static (int X, int Y, int Z) Size(OutpostPartKind kind) => kind switch
    {
        OutpostPartKind.Wall => (4, 10, 1),
        OutpostPartKind.Plate or OutpostPartKind.Ramp => (4, 1, 4),
        OutpostPartKind.HalfWall => (4, 4, 1),
        OutpostPartKind.Beam => (2, 1, 1),
        OutpostPartKind.Crate => (3, 2, 2),
        OutpostPartKind.HullPanel => (8, 1, 6),
        OutpostPartKind.HullPlate => (6, 1, 4),
        OutpostPartKind.Rib => (10, 1, 1),
        OutpostPartKind.Section => (14, 10, 10),
        OutpostPartKind.Capsule => (9, 10, 9),
        OutpostPartKind.Engine => (6, 4, 4),
        OutpostPartKind.Tank => (7, 3, 3),
        OutpostPartKind.Trunk => (16, 1, 1),
        _ when BlockType(kind) is { } type && ConstructionBlocks.TryGet(type, out var block) => (block.SizeX, block.SizeY, block.SizeZ),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The block that looks the same, or null for a part that only outposts have.</summary>
    public static ConstructionBlockType? BlockType(OutpostPartKind kind) => kind switch
    {
        OutpostPartKind.Beam => ConstructionBlockType.StoneLong,
        OutpostPartKind.Bed => ConstructionBlockType.Bed,
        OutpostPartKind.Heater => ConstructionBlockType.Heater,
        OutpostPartKind.Workbench => ConstructionBlockType.Workbench,
        OutpostPartKind.Generator => ConstructionBlockType.FuelGenerator,
        OutpostPartKind.Battery => ConstructionBlockType.Battery,
        OutpostPartKind.Junction => ConstructionBlockType.Junction,
        _ => null,
    };

    /// <summary>What a player gets for taking the part down. It is less than the same building costs, because it is old.</summary>
    public static ImmutableArray<InventoryAmount> Salvage(OutpostPartKind kind) => kind switch
    {
        OutpostPartKind.Wall => WallSalvage,
        OutpostPartKind.Plate or OutpostPartKind.HalfWall or OutpostPartKind.Ramp => PlateSalvage,
        OutpostPartKind.Beam => BeamSalvage,
        OutpostPartKind.Crate or OutpostPartKind.Junction => ScrapSalvage,
        OutpostPartKind.Bed => WallSalvage,
        OutpostPartKind.Heater => HeaterSalvage,
        OutpostPartKind.Workbench => BenchSalvage,
        OutpostPartKind.Generator => GeneratorSalvage,
        OutpostPartKind.Battery => HeaterSalvage,
        OutpostPartKind.HullPanel => PanelSalvage,
        OutpostPartKind.HullPlate or OutpostPartKind.Rib => RibSalvage,
        OutpostPartKind.Section or OutpostPartKind.Capsule => SectionSalvage,
        OutpostPartKind.Engine => EngineSalvage,
        OutpostPartKind.Tank => TankSalvage,
        OutpostPartKind.Trunk => TrunkSalvage,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static readonly ImmutableArray<InventoryAmount> WallSalvage = [new(InventoryItem.Stone, 10)];
    private static readonly ImmutableArray<InventoryAmount> PlateSalvage = [new(InventoryItem.Stone, 4)];
    private static readonly ImmutableArray<InventoryAmount> BeamSalvage = [new(InventoryItem.Stone, 1)];
    private static readonly ImmutableArray<InventoryAmount> ScrapSalvage = [new(InventoryItem.Ore, 1)];
    private static readonly ImmutableArray<InventoryAmount> HeaterSalvage = [new(InventoryItem.Ore, 2), new(InventoryItem.Metal, 2)];
    private static readonly ImmutableArray<InventoryAmount> BenchSalvage = [new(InventoryItem.Ore, 4), new(InventoryItem.Stone, 10)];
    private static readonly ImmutableArray<InventoryAmount> PanelSalvage = [new(InventoryItem.Metal, 2)];
    private static readonly ImmutableArray<InventoryAmount> RibSalvage = [new(InventoryItem.Metal, 1)];
    private static readonly ImmutableArray<InventoryAmount> SectionSalvage = [new(InventoryItem.Metal, 8), new(InventoryItem.Ore, 4)];
    private static readonly ImmutableArray<InventoryAmount> EngineSalvage = [new(InventoryItem.Metal, 5), new(InventoryItem.Ore, 3)];
    private static readonly ImmutableArray<InventoryAmount> TankSalvage = [new(InventoryItem.Metal, 3)];
    private static readonly ImmutableArray<InventoryAmount> TrunkSalvage = [new(InventoryItem.Coal, 2)];
    private static readonly ImmutableArray<InventoryAmount> GeneratorSalvage = [new(InventoryItem.Ore, 6)];

    /// <summary>The space on the grid of every part but a ramp, which leans.</summary>
    public ConstructionGridBounds Bounds
    {
        get
        {
            var (x, y, z) = Size(Kind);
            if ((Turn & 1) != 0)
                (x, z) = (z, x);
            return new(X, Y, Z, X + x, Y + y, Z + z);
        }
    }

    /// <summary>Way out of a building whose front has this turn.</summary>
    internal static (int X, int Z) Outward(int turn) => (turn & 3) switch { 0 => (0, -1), 1 => (-1, 0), 2 => (0, 1), _ => (1, 0) };

    public ConstructionBox Box(ConstructionFrame frame)
    {
        if (Pose is { } pose)
        {
            var (x, y, z) = Size(Kind);
            return pose.Box(frame, new(x * Cell / 2, y * Cell / 2, z * Cell / 2));
        }
        if (Kind != OutpostPartKind.Ramp)
            return Bounds.Box(frame);
        var (outX, outZ) = Outward(Turn);
        var out3 = Axis(frame, outX, 0, outZ);
        var side = Axis(frame, -outZ, 0, outX);
        var along = Mix(out3, RampCosine, frame.YAxis, -RampSine);
        var up = Mix(out3, RampSine, frame.YAxis, RampCosine);
        var top = frame.ToWorld(new(X * Cell, Y * Cell, Z * Cell));
        var center = Mix(Mix(top, 1, along, Step + .5), 1, up, -Cell / 2);
        return new(center, along, up, ConstructionMath.Cross(along, up), new(.5, Cell / 2, .5));

        static PlanetVector Mix(PlanetVector a, double x, PlanetVector b, double y) =>
            new(a.X * x + b.X * y, a.Y * x + b.Y * y, a.Z * x + b.Z * y);

        static PlanetVector Axis(ConstructionFrame frame, int x, int y, int z) =>
            Mix(Mix(frame.XAxis, x, frame.YAxis, y), 1, frame.ZAxis, z);
    }
}

public enum OutpostRoomKind : byte { Living, Power, Storage }

/// <summary>The inner space of a room between its walls, in cells. The floor is at <paramref name="Level"/>.</summary>
public readonly record struct OutpostRoom(OutpostRoomKind Kind, int MinX, int MinZ, int MaxX, int MaxZ, int Level);

/// <summary>Ground that a building and its way to the door take, in cells.</summary>
public readonly record struct OutpostArea(int MinX, int MinZ, int MaxX, int MaxZ)
{
    internal bool Intersects(OutpostArea other, int gap) => MinX < other.MaxX + gap && other.MinX < MaxX + gap &&
        MinZ < other.MaxZ + gap && other.MinZ < MaxZ + gap;

    private const double PlantMargin = 2;

    internal bool Covers(double x, double z) => x > Meters(MinX) - PlantMargin && x < Meters(MaxX) + PlantMargin &&
        z > Meters(MinZ) - PlantMargin && z < Meters(MaxZ) + PlantMargin;

    private static double Meters(int cells) => cells * ConstructionGridBounds.CellMeters;

    internal bool IsWithin(int reach) => MinX >= -reach && MinZ >= -reach && MaxX <= reach && MaxZ <= reach;
}

/// <summary>A finished outpost around its origin. It follows from its seed and the ground alone.</summary>
/// <param name="Attempt">Attempts that were dropped before this one.</param>
public sealed record OutpostPlan(ulong Seed, int Attempt, ImmutableArray<OutpostPart> Parts, ImmutableArray<OutpostRoom> Rooms,
    ImmutableArray<OutpostArea> Areas)
{
    public const int MaximumParts = 384;

    /// <summary>What a crate holds as long as nobody took it.</summary>
    public ImmutableArray<InventoryAmount> Contents(int part)
    {
        if ((uint)part >= Parts.Length || Parts[part].Kind != OutpostPartKind.Crate)
            return [];
        var random = new OutpostRandom(Seed ^ 0x6C6F6F74UL ^ (ulong)part << 32);
        // One crate of sixteen holds something that a player would otherwise make at a workbench.
        if (random.Next(16) == 0)
            return [new(random.Next(2) == 0 ? InventoryItem.ScannerModule : InventoryItem.DigModule, 1)];
        return random.Next(4) switch
        {
            0 => [new(InventoryItem.Coal, 8 + random.Next(13))],
            1 => [new(InventoryItem.Ore, 6 + random.Next(9))],
            2 => [new(InventoryItem.Metal, 4 + random.Next(7))],
            _ => [new(InventoryItem.Metal, 2 + random.Next(4)), new(InventoryItem.Coal, 4 + random.Next(7))],
        };
    }
}

internal struct OutpostRandom(ulong seed)
{
    private ulong _state = seed;

    internal ulong Next()
    {
        var value = _state += 0x9E3779B97F4A7C15UL;
        value = (value ^ value >> 30) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ value >> 27) * 0x94D049BB133111EBUL;
        return value ^ value >> 31;
    }

    internal int Next(int count) => (int)((UInt128)Next() * (ulong)count >> 64);

    internal bool Chance(double share) => (Next() >> 11) * (1d / (1UL << 53)) < share;
}
