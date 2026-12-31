using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Summit Sea: continents, mountain ranges, rivers, mountain lakes and a sea at the reference radius, with a climate for each place.</summary>
public sealed partial class ReferencePlanet
{
    public const string SummitSeaRecipeId = "wyu.summit-sea.v1";
    public const string SummitSeaName = "Summit Sea";
    public const int SummitSeaRadiusMeters = 8192;
    public static Guid SummitSeaId { get; } = new("7c1e53a4-0d0e-4f6b-9a52-3a6f0c1b8d27");

    private static readonly PlanetLandscapeRecipe Landscape = new(new()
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
    }, 48, (ushort)ReferenceTerrainMaterial.Basalt, (ushort)ReferenceTerrainMaterial.OchreStone);

    // Ore belongs to the mountains and coal to the plains, so a base needs both kinds of land. Beaches have neither.
    private static readonly PlanetDepositRecipe Ground = new(Landscape,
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
    public const int SummitSeaHighestGround = 160;

    public ReferenceWorld World { get; }
    public string Name => HasSea ? SummitSeaName : DisplayName;
    /// <summary>The sea lies at the reference radius. Far Horizon has none, its valleys below that radius are dry.</summary>
    public bool HasSea => World == ReferenceWorld.SummitSea;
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

    /// <summary>Climate of a world that has one.</summary>
    public ReferenceClimate? Climate { get; }

    /// <summary>Height of the generated ground above the reference radius in metres.</summary>
    public double GroundHeight(PlanetVector place) =>
        Field.SampleLandform(Descriptor.SampleAt(place).Vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;

    /// <summary>Height for places that lie far apart, such as the globe and maps. The exact ground of a lone place costs
    /// hundreds of times more on Summit Sea, because it is built from its whole neighbourhood. This one differs by a few metres.</summary>
    public double DistantHeight(PlanetVector place) => Field.SampleDistantElevation(Descriptor.SampleAt(place).Vertex);

    /// <summary>The same as a landform, for meshes that show the whole planet.</summary>
    public PlanetLandform SampleDistantLandform(LatticeCoordinate vertex) => HasSea
        ? new(0, (long)Math.Round(Field.SampleDistantElevation(vertex) * PlanetDensityField.UnitsPerCell), 0, 0, 0) : Field.SampleLandform(vertex);

    /// <summary>Height above the reference radius from which a flight counts its clearance: the ground of Summit Sea, whose
    /// mountains are higher than the whole take-off of Far Horizon.</summary>
    public double FlightFloor(PlanetVector place) => HasSea ? Math.Max(0, Height(Settle(place))) : 0;

    /// <summary>Direction of the first look. On Summit Sea it leads to the water.</summary>
    public PlanetVector StartHeading(PlanetVector foot)
    {
        if (!HasSea)
            return new(1, 0, 0);
        var (_, east, north) = Axes(foot);
        return FindWater(foot) is { } angle ? Turn(east, north, angle) : east;
    }

    // Dry, level places in a mild climate with ore and coal. Those between the sea and the mountains come first.
    private IEnumerable<PlanetVector> FindShores()
    {
        var coast = new List<PlanetVector>();
        var plain = new List<PlanetVector>();
        // Without ore or coal nearby.
        var bareCoast = new List<PlanetVector>();
        var barePlain = new List<PlanetVector>();
        var start = (int)(Descriptor.Seed % Places);
        for (var step = 0; step < Places; step++)
        {
            var index = (int)((start + (long)step * PlaceStride) % Places);
            var x = (2 * index + 1) / (double)Places - 1;
            // The poles lie on the X axis. Between these latitudes the sea is neither frozen nor the land a desert.
            if (Math.Abs(x) is < .3 or > .66)
                continue;
            var ring = Math.Sqrt(1 - x * x);
            var (sine, cosine) = Math.SinCos(index * 2.399963229728653);
            // A game begins at noon, when the sun stands over the positive Y axis. Mist and clouds are made for this side too.
            if (ring * cosine < .7)
                continue;
            var direction = new PlanetVector(x, ring * cosine, ring * sine);
            var rough = DistantHeight(Move(default, direction, Descriptor.RadiusMeters));
            if (rough is < LowestStart or > HighestStart || !IsMildClimate(Move(default, direction, Descriptor.RadiusMeters + rough)))
                continue;
            var candidate = Settle(direction);
            if (!IsMild(candidate))
                continue;
            var sea = FindWater(candidate) is not null;
            var scenic = sea && HasMountainsNear(candidate);
            var supplied = HasOreAndCoal(candidate);
            scenic &= supplied;
            var rest = sea ? supplied ? coast : bareCoast : supplied ? plain : barePlain;
            if (!scenic && rest.Count == 16 || !IsLevelGround(candidate))
                continue;
            if (scenic)
                yield return candidate;
            else
                rest.Add(candidate);
        }
        // About one seed of seven has no such place at the sea. A few steps along the coast there is one.
        if (coast.Count == 0)
            foreach (var candidate in bareCoast.SelectMany(FindSuppliedNear))
                yield return candidate;
        foreach (var candidate in coast.Concat(plain).Concat(bareCoast).Concat(barePlain))
            yield return candidate;
    }

    // The same part of the planet as in the search above.
    private static bool IsBrightLatitude(PlanetVector place)
    {
        var length = Math.Sqrt(Dot(place, place));
        return Math.Abs(place.X) / length is >= .3 and <= .66 && place.Y / length >= .7;
    }

    private IEnumerable<PlanetVector> FindSuppliedNear(PlanetVector place)
    {
        var (_, east, north) = Axes(place);
        for (var distance = 100; distance <= 600; distance += 100)
        for (var turn = 0; turn < 12; turn++)
        {
            var rough = Move(place, Turn(east, north, turn * Math.Tau / 12), distance);
            // The exact ground costs much more than the deposits.
            if (!HasOreAndCoal(rough))
                continue;
            var candidate = Settle(rough);
            if (IsBrightLatitude(candidate) && IsMild(candidate) && FindWater(candidate) is not null && IsLevelGround(candidate))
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
        var (up, east, north) = Axes(candidate);
        var center = Dot(candidate, up);
        for (var z = -2; z <= 2; z++)
        for (var x = -2; x <= 2; x++)
            if (Math.Abs(Dot(Settle(Move(Move(candidate, east, x), north, z)), up) - center) > MaximumFootprintStep - .1)
                return false;
        // The first steps stay dry as well.
        for (var turn = 0; turn < 8; turn++)
        {
            var step = Move(candidate, Turn(east, north, turn * Math.Tau / 8), 16);
            if (GroundHeight(step) - WaterLevel(step) < 1.5)
                return false;
        }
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
        var (_, east, north) = Axes(place);
        for (var distance = 400; distance <= 1200; distance += 400)
        for (var turn = 0; turn < 12; turn++)
            if (DistantHeight(Move(place, Turn(east, north, turn * Math.Tau / 12), distance)) > 60)
                return true;
        return false;
    }

    private bool IsShore(PlanetVector candidate) =>
        double.IsFinite(candidate.X) && double.IsFinite(candidate.Y) && double.IsFinite(candidate.Z) &&
        Math.Abs(Math.Sqrt(Dot(candidate, candidate)) - SummitSeaRadiusMeters) <= HighestStart &&
        Math.Abs(Height(candidate) - GroundHeight(candidate)) < 1 && IsMild(candidate) && IsLevelGround(candidate);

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
