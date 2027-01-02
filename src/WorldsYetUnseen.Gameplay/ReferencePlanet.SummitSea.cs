using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Summit Sea: continents, mountain ranges, rivers, mountain lakes and a sea at the reference radius, with a climate for each place.</summary>
public sealed partial class ReferencePlanet
{
    public const string SummitSeaRecipeId = "wyu.summit-sea.v1";
    public const string AlpineSummitSeaRecipeId = "wyu.summit-sea.v2";
    public const string SummitSeaName = "Summit Sea";
    public const int SummitSeaRadiusMeters = 8192;
    public static Guid SummitSeaId { get; } = new("7c1e53a4-0d0e-4f6b-9a52-3a6f0c1b8d27");

    private static readonly PlanetLandscapeShape Smooth = new()
    {
        ContinentScaleCells = 6144,
        RangeScaleCells = 3072,
        RidgeScaleCells = 300,
        HillScaleCells = 320,
        SeaPermille = 520,
        MountainPermille = 350,
        SeaDepthCells = 60,
        PlainHeightCells = 20,
        HillHeightCells = 12,
        MountainHeightCells = 125,
        DetailHeightCells = 3,
        RiverScaleCells = 2560,
        RiverWidthCells = 112,
        RiverDepthCells = 10,
        LakeScaleCells = 448,
        LakeWidthCells = 112,
        LakeDepthCells = 14,
    };

    // Saved worlds keep the recipe they began with. Each of them has its own hash and is never changed.
    private static readonly PlanetDepositRecipe SmoothGround = AddDeposits(Smooth);
    // One metre stands for 2.8 m of the real massifs, 800 m for 2,250 m. Spurs stand 900 m apart at their feet.
    private static readonly Lazy<PlanetDepositRecipe> AlpineGround = new(static () => AddDeposits(Smooth with
    {
        RidgeScaleCells = 900,
        MountainPermille = 450,
        MountainHeightCells = 800,
        ReliefScaleCells = 1280,
        Reliefs = ReferenceReliefs.All,
    }));

    /// <summary>The ground of Summit Sea without any crash.</summary>
    public static PlanetDepositRecipe GroundOf(ReferenceWorld world) => world == ReferenceWorld.SummitSea ? SmoothGround : AlpineGround.Value;

    // Ore belongs to the mountains and coal to the plains, so a base needs both kinds of land. Beaches have neither.
    private static PlanetDepositRecipe AddDeposits(PlanetLandscapeShape shape) => new(
        new(shape, 48, (ushort)ReferenceTerrainMaterial.Basalt, (ushort)ReferenceTerrainMaterial.OchreStone),
        new()
        {
            Material = (ushort)ReferenceTerrainMaterial.EmberOre,
            ScaleCells = 256,
            LowestGroundCells = 4,
            LowlandPermille = 150,
            HighlandCells = 60,
            HighlandPermille = 1000,
            FewestCells = 60,
            MostCells = 150,
            ThicknessCells = 5,
            LeastDepthCells = 2,
            GreatestDepthCells = 9,
        },
        new()
        {
            Material = (ushort)ReferenceTerrainMaterial.Coal,
            ScaleCells = 256,
            LowestGroundCells = 4,
            LowlandPermille = 900,
            HighlandCells = 60,
            HighlandPermille = 0,
            PolarPermille = 400,
            FewestCells = 40,
            MostCells = 100,
            ThicknessCells = 3,
            LeastDepthCells = 2,
            GreatestDepthCells = 8,
        }, polarAxis: 0);

    /// <summary>A new game finds ore and coal within this distance, and the scanner points to deposits as far away.</summary>
    public const double DepositReachMeters = 300;

    // About one place for each quarter kilometre of the planet, visited in a scattered order.
    private const int Places = 16384;
    private const int PlaceStride = 6765;
    private const double LowestStart = 3, HighestStart = 40;

    /// <summary>No ground of this world is higher, in metres above the sea.</summary>
    public const int SummitSeaHighestGround = 870;

    /// <summary>Whether the mountains of this world rise to 800 m instead of 150 m. Its air, clouds, climate and flights leave room for them.</summary>
    public bool HasHighMountains => World is ReferenceWorld.AlpineSummitSea;

    /// <summary>Height of a flight around the planet, above its air and its mountains.</summary>
    public double OrbitMeters => HasHighMountains ? 1900 : 160 * Descriptor.RadiusMeters / RadiusMeters;

    /// <summary>Height of the air and everything in it, as a multiple of that on Far Horizon.</summary>
    public double AirScale => HasHighMountains ? 16 : Descriptor.RadiusMeters / RadiusMeters;

    public ReferenceWorld World { get; }
    public string Name => HasSea ? SummitSeaName : DisplayName;
    /// <summary>The sea lies at the reference radius. Far Horizon has none, its valleys below that radius are dry.</summary>
    public bool HasSea => World is ReferenceWorld.SummitSea or ReferenceWorld.AlpineSummitSea;
    /// <summary>Height of the water at a place in metres above the reference radius: that of a mountain lake, or 0 for the sea.
    /// Water fills every place below it. Null for a world without water.</summary>
    public double? WaterLevel(PlanetVector place) => HasSea ? Climate!.WaterLevel(place) : null;

    /// <summary>Lakes that come closer to a place than this distance, measured at the reference radius.</summary>
    /// <param name="lakes">The nearest first. If there are more than fit, the farthest are left out.</param>
    public int FindLakes(PlanetVector place, double meters, Span<PlanetLake> lakes) =>
        Field.FindLakes(Descriptor.SampleAt(place).Vertex, meters, lakes);

    private PlanetLake[]? FindLakes(PlanetVector place, double meters)
    {
        Span<PlanetLake> lakes = stackalloc PlanetLake[8];
        var count = FindLakes(place, meters, lakes);
        return count == 0 ? null : lakes[..count].ToArray();
    }

    /// <summary>Natural deposits around a place, measured along the ground. They stay in this list after a player has mined them.</summary>
    /// <param name="deposits">The nearest first. If there are more than fit, the farthest are left out.</param>
    public int FindDeposits(PlanetVector place, double meters, Span<PlanetDeposit> deposits) =>
        HasDeposits ? Field.FindDeposits(Descriptor.SampleAt(place).Vertex, meters, deposits) : 0;

    private bool HasOreAndCoal(PlanetVector place)
    {
        Span<PlanetDeposit> found = stackalloc PlanetDeposit[32];
        var (ore, coal) = (false, false);
        foreach (ref readonly var deposit in found[..FindDeposits(place, DepositReachMeters, found)])
            if (deposit.Material == (ushort)ReferenceTerrainMaterial.EmberOre) ore = true;
            else coal = true;
        return ore && coal;
    }

    // A new player should not have to swim. Places 10 m apart on the rough ground are enough to see rivers, lakes and bays.
    private bool CanWalkToOreAndCoal(PlanetVector place)
    {
        const double step = 10;
        const int reach = 45, width = 2 * reach + 1;
        Span<PlanetDeposit> found = stackalloc PlanetDeposit[32];
        found = found[..FindDeposits(place, DepositReachMeters, found)];
        var (up, east, north) = Axes(place);
        Span<(int X, int Y, bool Ore)> goals = stackalloc (int, int, bool)[found.Length];
        for (var index = 0; index < found.Length; index++)
        {
            var direction = new PlanetVector(found[index].X, found[index].Y, found[index].Z);
            var scale = Descriptor.RadiusMeters / Dot(direction, up) / step;
            goals[index] = ((int)Math.Round(Dot(direction, east) * scale), (int)Math.Round(Dot(direction, north) * scale),
                found[index].Material == (ushort)ReferenceTerrainMaterial.EmberOre);
        }

        // Most ways are straight and dry.
        var (ore, coal) = (false, false);
        foreach (var goal in goals)
            if (!(goal.Ore ? ore : coal) && IsStraightWayDry(goal.X, goal.Y))
                if (goal.Ore) ore = true;
                else coal = true;
        if (ore && coal)
            return true;

        var seen = new bool[width * width];
        var open = new Queue<(int X, int Y, double Height)>();
        open.Enqueue((0, 0, Ground(0, 0)));
        seen[reach * width + reach] = true;
        while (open.TryDequeue(out var at))
        {
            foreach (var goal in goals)
                if (Math.Abs(goal.X - at.X) <= 1 && Math.Abs(goal.Y - at.Y) <= 1)
                    if (goal.Ore) ore = true;
                    else coal = true;
            if (ore && coal)
                return true;
            for (var turn = 0; turn < 4; turn++)
            {
                var (x, y) = (at.X + (turn == 0 ? 1 : turn == 1 ? -1 : 0), at.Y + (turn == 2 ? 1 : turn == 3 ? -1 : 0));
                if (x * x + y * y > reach * reach)
                    continue;
                ref var known = ref seen[(y + reach) * width + x + reach];
                if (known)
                    continue;
                var height = Ground(x, y);
                // A wall may have a way around it, so only reached places are known.
                if (!CanStep(at.Height, height, 1))
                    continue;
                known = true;
                open.Enqueue((x, y, height));
            }
        }
        return false;

        bool IsStraightWayDry(int x, int y)
        {
            var count = Math.Max(Math.Abs(x), Math.Abs(y));
            var last = Ground(0, 0);
            for (var part = 1; part <= count; part++)
            {
                var (dx, dy) = (x * (double)part / count, y * (double)part / count);
                var next = Ground(dx, dy);
                if (!CanStep(last, next, Math.Sqrt(x * x + y * y) / count))
                    return false;
                last = next;
            }
            return true;
        }

        // Walking ends at 45 degrees. The low mountains are never that steep for long, and their starts must not change.
        bool CanStep(double from, double to, double steps) => to > double.NegativeInfinity && (!HasHighMountains || Math.Abs(to - from) < .8 * step * steps);

        double Ground(double x, double y)
        {
            var ground = Move(Move(place, east, x * step), north, y * step);
            var height = DistantHeight(ground);
            return height - WaterLevel(ground) > -.5 ? height : double.NegativeInfinity;
        }
    }

    /// <summary>Climate of a world that has one.</summary>
    public ReferenceClimate? Climate { get; }

    /// <summary>Height of the generated ground above the reference radius in metres.</summary>
    public double GroundHeight(PlanetVector place) =>
        Field.SampleLandform(Descriptor.SampleAt(place).Vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;

    /// <summary>Height for places that lie far apart, such as the globe and maps. The exact ground of a lone place costs
    /// hundreds of times more on Summit Sea, because it is built from its whole neighbourhood. This one differs by a few metres.</summary>
    public double DistantHeight(PlanetVector place) => Field.SampleDistantElevation(Descriptor.SampleAt(place).Vertex);

    /// <summary>The place on the distant ground, or on the sea, for any height above it.</summary>
    internal PlanetVector SettleDistant(PlanetVector place)
    {
        var level = Move(default, place, Descriptor.RadiusMeters / Math.Sqrt(Dot(place, place)));
        return Move(level, level, Math.Max(0, DistantHeight(level)) / Descriptor.RadiusMeters);
    }

    /// <summary>The same as a landform, for meshes that show the whole planet.</summary>
    public PlanetLandform SampleDistantLandform(LatticeCoordinate vertex) => HasSea
        ? new(0, (long)Math.Round(Field.SampleDistantElevation(vertex) * PlanetDensityField.UnitsPerCell), 0, 0, 0) : Field.SampleLandform(vertex);

    /// <summary>Height above the reference radius from which a flight counts its clearance: the ground of Summit Sea, whose
    /// mountains are higher than the whole take-off of Far Horizon.</summary>
    public double FlightFloor(PlanetVector place) => HasSea ? Math.Max(0, Height(Settle(place))) : 0;

    /// <summary>Direction of the first look. On Summit Sea it leads to a high mountain or else to the water.</summary>
    public PlanetVector StartHeading(PlanetVector foot)
    {
        if (!HasSea)
            return new(1, 0, 0);
        var (_, east, north) = Axes(foot);
        return ((HasHighMountains ? FindMountain(foot) : null) ?? FindWater(foot)) is { } angle ? Turn(east, north, angle) : east;
    }

    /// <summary>The ground at a fixed viewpoint and the direction of its look. Null on a world without a sea.</summary>
    public (PlanetVector Foot, PlanetVector Heading)? FindViewpoint(SummitSeaViewpoint viewpoint)
    {
        if (!HasSea)
            return null;
        var foot = Settle(viewpoint.Place);
        var (_, east, north) = Axes(foot);
        return (foot, Turn(east, north, viewpoint.Heading));
    }

    /// <summary>Searches the start of Summit Sea in the background, so that it is known when the terrain, the plants or the home
    /// beacon ask for it. Whoever asks earlier waits for the rest of the same search. Other worlds find their start at once.</summary>
    public Task PrepareStartAsync() => HasSea ? Task.Run(() => _shore.Value) : Task.CompletedTask;

    // The first place comes from the shared search. Only a host that refuses it, which is rare, searches again for the others.
    private IEnumerable<PlanetVector> FindStarts()
    {
        if (_shore.Value is not { } first)
            yield break;
        yield return first;
        foreach (var candidate in FindShores().Skip(1))
            yield return candidate;
    }

    // Dry, level places in a mild climate, from where a player can walk to ore and coal. Those between the sea and the mountains come first.
    private IEnumerable<PlanetVector> FindShores()
    {
        var coast = new List<PlanetVector>();
        var plain = new List<PlanetVector>();
        // Without ore or coal, or with water on the way to it.
        var bareCoast = new List<PlanetVector>();
        var barePlain = new List<PlanetVector>();
        var start = (int)(Descriptor.Seed % Places);
        for (var step = 0; step < Places; step++)
        {
            var index = (int)((start + (long)step * PlaceStride) % Places);
            if (!TryPickDirection(index, Places, out var direction))
                continue;
            var rough = DistantHeight(Move(default, direction, Descriptor.RadiusMeters));
            if (rough is < LowestStart or > HighestStart || !IsMildClimate(Move(default, direction, Descriptor.RadiusMeters + rough)))
                continue;
            var candidate = Settle(direction);
            if (!IsMild(candidate))
                continue;
            var sea = FindWater(candidate) is not null;
            // A high mountain is the better first view. The sea may lie behind the player.
            var scenic = (sea || HasHighMountains) && HasMountainsNear(candidate);
            var supplied = HasOreAndCoal(candidate);
            scenic &= supplied;
            var rest = sea ? supplied ? coast : bareCoast : supplied ? plain : barePlain;
            if (!scenic && rest.Count == 16 || IsNearCrash(candidate) || !IsLevelGround(candidate))
                continue;
            if (supplied && !CanWalkToOreAndCoal(candidate))
            {
                scenic = false;
                rest = sea ? bareCoast : barePlain;
                if (rest.Count == 16)
                    continue;
            }
            if (scenic)
                yield return candidate;
            else
                rest.Add(candidate);
        }
        // About one seed of five has no such place in front of a high mountain, and one of seven none at the sea. A finer search
        // finds one for most of them.
        if (HasHighMountains)
            foreach (var candidate in FindSuppliedAnywhere(HasMountainsNear))
                yield return candidate;
        if (coast.Count == 0)
            foreach (var candidate in FindSuppliedAnywhere(place => FindWater(place) is not null))
                yield return candidate;
        foreach (var candidate in coast.Concat(plain))
            yield return candidate;
        // About one seed of a thousand has ore and coal together only in a few places between those above.
        if (coast.Count == 0 && plain.Count == 0)
            foreach (var candidate in FindSuppliedAnywhere(null))
                yield return candidate;
        foreach (var candidate in bareCoast.Concat(barePlain))
            yield return candidate;
    }

    // Spreads the places evenly over the planet and leaves out those where no game begins.
    private static bool TryPickDirection(int index, int places, out PlanetVector direction)
    {
        var x = (2 * index + 1) / (double)places - 1;
        var ring = Math.Sqrt(1 - x * x);
        var (sine, cosine) = Math.SinCos(index * 2.399963229728653);
        direction = new(x, ring * cosine, ring * sine);
        // The poles lie on the X axis. Between these latitudes the sea is neither frozen nor the land a desert.
        // A game begins at noon, when the sun stands over the positive Y axis. Mist and clouds are made for this side too.
        return Math.Abs(x) is >= .3 and <= .66 && direction.Y >= .7;
    }

    // Eight times as many places. The deposits rule out most of them before the exact ground, which costs much more.
    private IEnumerable<PlanetVector> FindSuppliedAnywhere(Func<PlanetVector, bool>? hasView)
    {
        const int places = Places * 8;
        for (var index = 0; index < places; index++)
        {
            if (!TryPickDirection(index, places, out var direction))
                continue;
            var rough = Move(default, direction, Descriptor.RadiusMeters);
            if (DistantHeight(rough) is < LowestStart or > HighestStart || !HasOreAndCoal(rough) || hasView?.Invoke(rough) == false)
                continue;
            var candidate = Settle(rough);
            if (IsMild(candidate) && !IsNearCrash(candidate) && hasView?.Invoke(candidate) != false && IsLevelGround(candidate) && CanWalkToOreAndCoal(candidate))
                yield return candidate;
        }
    }

    private bool IsMild(PlanetVector place) => Height(place) is >= LowestStart and <= HighestStart &&
        Height(place) - WaterLevel(place) >= LowestStart && IsMildClimate(place);

    private bool IsMildClimate(PlanetVector place)
    {
        var climate = Climate!.Evaluate(place);
        return climate.Temperature is >= 8 and <= 22 &&
            climate.Dominant is ClimateZone.Meadow or ClimateZone.TemperateForest or ClimateZone.Savanna or ClimateZone.Steppe;
    }

    private bool IsLevelGround(PlanetVector candidate)
    {
        if (!IsLevelFootprint(candidate))
            return false;
        // The first steps stay dry as well.
        var (_, east, north) = Axes(candidate);
        for (var turn = 0; turn < 8; turn++)
        {
            var step = Move(candidate, Turn(east, north, turn * Math.Tau / 8), 16);
            if (GroundHeight(step) - WaterLevel(step) < 1.5)
                return false;
        }
        return true;
    }

    private bool IsLevelFootprint(PlanetVector candidate)
    {
        var (up, east, north) = Axes(candidate);
        var center = Dot(candidate, up);
        for (var z = -2; z <= 2; z++)
        for (var x = -2; x <= 2; x++)
            if (Math.Abs(Dot(Settle(Move(Move(candidate, east, x), north, z)), up) - center) > MaximumFootprintStep - .1)
                return false;
        return true;
    }

    /// <summary>Angle from east to the nearest coast between 80 and 400 metres with open sea behind it, or null. Rivers do not count.</summary>
    private double? FindWater(PlanetVector place)
    {
        var (_, east, north) = Axes(place);
        for (var distance = 80; distance <= 400; distance += 80)
        for (var turn = 0; turn < 16; turn++)
        {
            var angle = turn * Math.Tau / 16;
            if (IsSea(distance) && IsSea(distance + 100) && IsSea(distance + 250) && IsSea(distance + 500))
                return angle;

            bool IsSea(double meters) => DistantHeight(Move(place, Turn(east, north, angle), meters)) < -3;
        }
        return null;
    }

    private bool HasMountainsNear(PlanetVector place)
    {
        if (HasHighMountains)
            return FindMountain(place) is not null;
        var (_, east, north) = Axes(place);
        for (var distance = 400; distance <= 1200; distance += 400)
        for (var turn = 0; turn < 12; turn++)
            if (DistantHeight(Move(place, Turn(east, north, turn * Math.Tau / 12), distance)) > 60)
                return true;
        return false;
    }

    // Angle from east to the ground that stands highest in the view, if it fills a good part of it: 14 degrees above the horizon.
    private double? FindMountain(PlanetVector place)
    {
        const int turns = 24;
        var (_, east, north) = Axes(place);
        var own = DistantHeight(place);
        var highest = .25;
        double? found = null;
        for (var distance = 800; distance <= 3200; distance += 200)
        for (var turn = 0; turn < turns; turn++)
        {
            var angle = turn * Math.Tau / turns;
            var rise = (DistantHeight(Move(place, Turn(east, north, angle), distance)) - own) / distance - distance / (2 * Descriptor.RadiusMeters);
            if (rise > highest)
                (highest, found) = (rise, angle);
        }
        return found;
    }

    private bool IsShore(PlanetVector candidate) =>
        double.IsFinite(candidate.X) && double.IsFinite(candidate.Y) && double.IsFinite(candidate.Z) &&
        Math.Abs(Math.Sqrt(Dot(candidate, candidate)) - SummitSeaRadiusMeters) <= HighestStart &&
        Math.Abs(Height(candidate) - GroundHeight(candidate)) < 1 && IsMild(candidate) && !IsNearCrash(candidate) && IsLevelGround(candidate);

    // Unlike a start, a viewpoint may lie in the snow, in a gorge or directly at the water.
    private bool IsViewpoint(PlanetVector candidate) =>
        double.IsFinite(candidate.X) && double.IsFinite(candidate.Y) && double.IsFinite(candidate.Z) &&
        Math.Abs(Math.Sqrt(Dot(candidate, candidate)) - SummitSeaRadiusMeters) <= SummitSeaHighestGround &&
        Math.Abs(Height(candidate) - GroundHeight(candidate)) < 1 &&
        Height(candidate) - WaterLevel(candidate) > .5 && IsLevelFootprint(candidate);

    private double Height(PlanetVector place) => Math.Sqrt(Dot(place, place)) - Descriptor.RadiusMeters;

    /// <summary>The place on the generated ground above or below a point.</summary>
    private PlanetVector Settle(PlanetVector place)
    {
        var up = Move(default, place, 1 / Math.Sqrt(Dot(place, place)));
        var result = Move(default, up, Descriptor.RadiusMeters);
        // The ground also varies with the height, so its height follows in a few passes.
        for (var pass = 0; pass < 3; pass++)
            result = Move(default, up, Descriptor.RadiusMeters + GroundHeight(result));
        return result;
    }

    private static PlanetVector Turn(PlanetVector east, PlanetVector north, double angle)
    {
        var (sine, cosine) = Math.SinCos(angle);
        return Move(Move(default, east, cosine), north, sine);
    }
}
