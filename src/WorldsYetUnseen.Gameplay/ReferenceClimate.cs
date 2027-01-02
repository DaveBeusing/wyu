using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public enum ClimateZone : byte { Ice, Tundra, Taiga, Steppe, Meadow, TemperateForest, Desert, Savanna, TropicalForest }

/// <summary>Weights of the nine zones, which sum to 255.</summary>
[InlineArray(ReferenceClimate.Zones)]
public struct ClimateWeights
{
    private byte _first;
}

/// <summary>Climate of one place.</summary>
/// <param name="Temperature">Yearly mean of the air in degrees Celsius.</param>
/// <param name="Moisture">0 is desert air, 1 is rain forest.</param>
/// <param name="Snow">Part of level ground under snow, from 0 to 1.</param>
public readonly record struct ClimateSample(double Temperature, double Moisture, double Snow, ClimateZone Dominant, ClimateWeights Weights);

/// <summary>
/// Climate zones that follow from the place on the planet. The poles lie on the X axis, around which the sun moves.
/// Temperature falls towards them and with the height above the sea. Moisture follows wide belts, regional weather and
/// the distance from the coast. Near ground, distant ground and the globe use the same evaluator, which reads no camera
/// and no render origin.
/// </summary>
public sealed class ReferenceClimate
{
    public const string RecipeId = "wyu.climate.v1";
    public const int Zones = 9;
    /// <summary>Loss of the yearly mean per metre above the sea. The planet is small, so its mountains cool faster than real ones.</summary>
    public const double LossPerMeter = .16;
    /// <summary>The same for mountains of up to 800 m. In mild land snow starts near 300 m and covers everything from 400 m.</summary>
    public const double HighMountainLossPerMeter = .05;
    public const double RainLoss = 4;
    /// <summary>Below this mean the ground starts to turn white. It is white throughout six degrees lower.</summary>
    public const double SnowStart = 1;
    private const double SnowRange = 6;
    private const double RockStart = .90, RockRange = .14;

    // Zones lie in a table over temperature and moisture. The edges are wide enough that neighbours always blend.
    private const int TemperatureSteps = 256, MoistureSteps = 64;
    private const double Coldest = -32, Hottest = 32;
    // Part of the ground color that a closed group of trees replaces.
    private const double FloorShare = .85;
    // Part of the fine structure that shows on sand and on snow. Rock, soil and grass show all of it.
    private const double SandGrain = .45, SnowGrain = .3;
    // Metres above the water where no patch of sand reaches and where the last seaweed grows.
    private const double ShoreTop = 3.05, WeedEnd = -22;
    // Depth in metres where seaweed starts, and the mean part of the floor that it covers.
    private const double WeedStart = 1.2, WeedShare = .3;
    // Linear values like the rock of the Ember worlds: rust brown and almost black.
    private const uint OreColor = 0xff0e2048, CoalColor = 0xff060607;
    private const int CellSize = 64, CellSlots = 1024;
    private static readonly Entry[] Table = CreateTable();
    // The palette and its blends are display values. The scene lights and fogs linear ones.
    private static readonly byte[] Linear = [.. Enumerable.Range(0, 256).Select(value =>
        (byte)Math.Round(255 * (value <= 10 ? value / 255d / 12.92 : Math.Pow((value / 255d + .055) / 1.055, 2.4))))];

    private readonly uint _seed;
    private readonly double _radius, _lossPerMeter, _layerMeters;
    private readonly bool _highMountains;
    private readonly ReferenceGroves _groves;
    private readonly Func<PlanetVector, double>? _inland;
    private readonly Func<PlanetVector, double, PlanetLake[]?>? _lakes;
    // Immutable cells of pure function values. A lost race only repeats work.
    private readonly Cell?[] _cells = new Cell?[CellSlots];
    [ThreadStatic] private static Recent? _recent;

    /// <param name="inland">0 at the coast and 1 deep inside a continent. Called from several threads for a sparse grid.</param>
    /// <param name="lakes">Lakes that come closer to a place than a distance in metres, or null. Called like the first one.</param>
    /// <param name="highMountains">Mountains of several hundred metres: the air cools less with the height, and their walls have
    /// thicker layers of rock with slopes of fallen stones below them.</param>
    public ReferenceClimate(ulong seed, double radiusMeters, Func<PlanetVector, double>? inland = null,
        Func<PlanetVector, double, PlanetLake[]?>? lakes = null, bool highMountains = false)
    {
        if (!double.IsFinite(radiusMeters) || radiusMeters < 256)
            throw new ArgumentOutOfRangeException(nameof(radiusMeters));
        _seed = unchecked((uint)Mix(seed ^ 0x434C494D415445UL));
        _radius = radiusMeters;
        _highMountains = highMountains;
        _lossPerMeter = highMountains ? HighMountainLossPerMeter : LossPerMeter;
        _layerMeters = highMountains ? 48 : 15;
        _groves = new(seed, radiusMeters);
        _inland = inland;
        _lakes = lakes;
    }

    public ClimateSample Evaluate(PlanetVector position)
    {
        ReadPlace(position, out var temperature, out var moisture, out _, out _);
        ref readonly var entry = ref Table[Index(temperature, moisture)];
        return new(temperature, moisture, Snow(temperature), entry.Dominant, entry.Weights);
    }

    /// <summary>Height of the water at a place in metres above the sea: that of a lake, or 0 where only the sea can be.
    /// Water fills every place below this height.</summary>
    public double WaterLevel(PlanetVector position)
    {
        var scale = _radius / Radius(position) / CellSize;
        return LakeLevel(Read((int)Math.Floor(position.X * scale), (int)Math.Floor(position.Y * scale), (int)Math.Floor(position.Z * scale)), position, scale);
    }

    /// <summary>The opaque ground color without the strength of the fine structure. See <see cref="Surface"/>.</summary>
    public uint Color(PlanetVector position, ushort material, double level = 1) => 0xff000000u | Surface(position, material, level);

    /// <summary>Ground color for the terrain vertices, which hold linear values. The top byte is the strength of the fine structure,
    /// 255 for all of it. The height of the position above the sea or its lake
    /// decides about beach, floor and snow.</summary>
    /// <param name="level">1 on level ground, 0 on a vertical wall. Steep ground shows rock and holds no snow.</param>
    public uint Surface(PlanetVector position, ushort material, double level = 1)
    {
        // Ore and coal lie bare wherever they show, also below snow and leaves. A player must find them again.
        if (ReferencePlanet.IsDeposit(material))
            return material == (ushort)ReferenceTerrainMaterial.Coal ? CoalColor : OreColor;
        // A terrain mesh asks for every vertex once per triangle, about six times in short order.
        ref var known = ref RecentValue(position);
        if (known.Color != 0 && known.Position == position && known.Material == material && known.Level == level)
            return known.Color;
        var color = Paint(position, material, level);
        // A different explicit level invalidates the remembered normal as well as its color.
        known = new(position, level, color, material);
        return color;
    }

    internal uint SurfaceColor(PlanetVector position, Vector3 normal, ushort material)
    {
        if (ReferencePlanet.IsDeposit(material))
            return material == (ushort)ReferenceTerrainMaterial.Coal ? CoalColor : OreColor;
        ref var known = ref RecentValue(position);
        if (known.Color != 0 && known.HasNormal && known.Position == position &&
            known.Material == material && known.Normal == normal)
            return known.Color;
        // Keep the original slope arithmetic; only identical complete inputs avoid repeating it.
        var level = Level(position, normal);
        var color = known.Color != 0 && known.Position == position && known.Material == material && known.Level == level
            ? known.Color : Paint(position, material, level);
        known = new(position, level, color, material, normal, true);
        return color;
    }

    /// <summary>1 on level ground and 0 on a wall. An overhang counts as a wall.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double Level(PlanetVector position, Vector3 normal)
    {
        var along = position.X * normal.X + position.Y * normal.Y + position.Z * normal.Z;
        var square = (position.X * position.X + position.Y * position.Y + position.Z * position.Z) * normal.LengthSquared();
        return square > 0 && along > 0 ? along / Math.Sqrt(square) : square > 0 ? 0 : 1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref Known RecentValue(PlanetVector position)
    {
        var recent = _recent;
        if (recent is null || recent.Owner != this)
            _recent = recent = new(this);
        var hash = BitConverter.DoubleToUInt64Bits(position.X) ^ BitOperations.RotateLeft(BitConverter.DoubleToUInt64Bits(position.Y), 21) ^
            BitOperations.RotateLeft(BitConverter.DoubleToUInt64Bits(position.Z), 42);
        return ref recent.Values[(int)(unchecked(hash * 0x9E3779B97F4A7C15UL) >> 54)];
    }

    /// <summary>Color for a vertex that stands for a much wider piece of ground than one patch on a shore.
    /// It has the mean of the patches, which would be random spots at such distances.</summary>
    public uint WideColor(PlanetVector position, ushort material, double level = 1) =>
        ReferencePlanet.IsDeposit(material) ? Color(position, material) : 0xff000000u | Paint(position, material, level, wide: true, double.PositiveInfinity, region: 1, out _);

    /// <summary>Ground color with the crowns of the trees that stand there, for a view that draws no trees. See <see cref="ReferenceCanopy"/>.</summary>
    /// <param name="wide">Without the patches that only near ground can show.</param>
    public uint WoodedColor(PlanetVector position, ushort material, double level, bool wide) =>
        ReferencePlanet.IsDeposit(material) ? Color(position, material) : 0xff000000u | Paint(position, material, level, wide, double.PositiveInfinity, region: 0, out _);

    /// <summary>Ground behind the single trees of a view: color, with the strength of the fine structure in the top byte, and rise in metres.
    /// The crowns of the trees that are missing there lie over the color of near ground.</summary>
    /// <param name="distance">Metres to the middle of the terrain window.</param>
    /// <param name="cell">Width of the cells of the ground in metres.</param>
    public (uint Color, float Rise) DistantSurface(PlanetVector position, Vector3 normal, ushort material, double distance, double cell)
    {
        // Ground below single trees stays where it is, or it would bury them.
        const double rising = 100;
        if (ReferencePlanet.IsDeposit(material))
            return (SurfaceColor(position, normal, material), 0);
        // Groups of trees are about 40 m wide, so wide cells cannot show them.
        var color = Paint(position, material, Level(position, normal), wide: false, distance, Smooth((cell - 16) / 32), out var rise);
        return (color, (float)(rise * Smooth((distance - ReferenceCanopy.TreeRangeMeters) / rising)));
    }

    private uint Paint(PlanetVector position, ushort material, double level) => Paint(position, material, level, wide: false, 0, 0, out _);

    /// <param name="wide">Without the patches that only near ground can show.</param>
    /// <param name="distance">Crowns stand for the trees that are missing this far from the middle of the terrain window. None is missing at 0.</param>
    /// <param name="region">0 shows the groups and clearings of a forest, 1 their mean.</param>
    /// <param name="rise">Mean height of these crowns in metres.</param>
    private uint Paint(PlanetVector position, ushort material, double level, bool wide, double distance, double region, out double rise)
    {
        rise = 0;
        ReadPlace(position, out var temperature, out var moisture, out var height, out var water);
        height -= water;
        ref readonly var entry = ref Table[Index(temperature, moisture)];
        double red = entry.Red, green = entry.Green, blue = entry.Blue, grain = 1;

        if (height > .4)
        {
            // Places with more and with less water, as wide as a hill and as wide as a house. Dry ones turn to straw and bare earth.
            var thirst = wide ? 0 : .6 * Noise(position.X * (1 / 61d), position.Y * (1 / 61d), position.Z * (1 / 61d), 7) +
                .5 * Noise(position.X * (1 / 13d), position.Y * (1 / 13d), position.Z * (1 / 13d), 8);
            var light = 1 - .16 * thirst;
            (red, green, blue) = (red * (1 + .05 * thirst) * light, green * (1 - .02 * thirst) * light, blue * light);
            // Slopes lose their soil long before rock shows.
            var bare = Smooth((.96 - level + .03 * thirst) / .11) + .5 * Smooth((thirst - .42) / .25) * Smooth((.62 - moisture) / .3);
            Blend(ref red, ref green, ref blue, 120, 104, 82, .55 * Math.Min(1, bare));
        }

        // Needles, dead leaves and shade under the groups of trees. Beach, rock and snow lie on top of it.
        var trees = height > .4 && level > .62 ? TreeShare(temperature, moisture) : 0;
        if (trees > 0)
        {
            var density = region >= 1 ? 0 : _groves.Density(position, trees);
            density += region <= 0 ? 0 : (ReferenceCanopy.MeanDensity(trees) - density) * region;
            var shade = FloorShare * Math.Min(1, 2 * trees) * density;
            Blend(ref red, ref green, ref blue, 66, 58, 38, shade);
        }

        if (height < ShoreTop)
            PaintShore(position, temperature, height, level, wide, ref red, ref green, ref blue, ref grain);
        // Rock shows from a slope of 26 degrees and covers everything from 41 degrees.
        var edge = level;
        if (!wide && level > (_highMountains ? .45 : .6) && level < .97)
            edge += .05 * Noise(position.X * (1 / 11d), position.Y * (1 / 11d), position.Z * (1 / 11d), 9);
        if (edge < RockStart)
        {
            var rock = Smooth((RockStart - edge) / RockRange);
            PaintRock(position, temperature, moisture, height + water, wide, out var r, out var g, out var b);
            if (_highMountains)
                PaintScree(position, edge, height, wide, ref r, ref g, ref b);
            Blend(ref red, ref green, ref blue, r, g, b, rock);
            grain += (1 - grain) * rock;
        }
        // Waves keep the lowest metre almost free of snow.
        if (temperature < SnowStart && height > .4)
        {
            var snow = Snow(temperature) * (_highMountains ? Smooth((edge - .53) / .17) : Smooth((level - .62) / .16)) * Smooth((height - .4) / 2.4);
            Blend(ref red, ref green, ref blue, 236, 241, 248, snow);
            grain += (SnowGrain - grain) * snow;
        }
        if (material == (ushort)ReferenceTerrainMaterial.OchreStone)
            red = Math.Min(255, red + 8);
        if (distance > ReferenceCanopy.FullTreesMeters && trees > 0)
        {
            // Crowns stand above everything else, also above snow.
            var canopy = region >= 1 ? default : ReferenceCanopy.At(entry.Weights, trees, _groves, position, height, level, distance);
            if (region > 0)
            {
                var mean = ReferenceCanopy.Mean(entry.Weights, trees, position, height, level);
                canopy = region >= 1 ? mean : new(canopy.Cover + (mean.Cover - canopy.Cover) * region,
                    Vector3.Lerp(canopy.Color, mean.Color, (float)region), canopy.Rise + (mean.Rise - canopy.Rise) * region);
            }
            rise = canopy.Rise;
            return (uint)(255 * grain + .5) << 24 | Under(red, canopy.Cover, canopy.Color.X) | Under(green, canopy.Cover, canopy.Color.Y) << 8 |
                Under(blue, canopy.Cover, canopy.Color.Z) << 16;
        }
        return (uint)(255 * grain + .5) << 24 | Display(red) | Display(green) << 8 | Display(blue) << 16;
    }

    // Patterns can lighten ice and snow beyond white.
    private static uint Display(double value) => Linear[Math.Min(255, (int)(value + .5))];

    // Crowns have linear values already. Light adds up in those, not in display values.
    private static uint Under(double ground, double cover, double crown) => (uint)(Display(ground) * (1 - cover) + 255 * crown * cover + .5);

    // Layers of lighter and darker stone that lie almost level, with stains that water has drawn downwards.
    // Hot dry land has red sandstone, cold land blue-gray stone.
    private void PaintRock(PlanetVector position, double temperature, double moisture, double height, bool wide,
        out double red, out double green, out double blue)
    {
        var warm = Smooth((temperature - 12) / 12) * Smooth((.62 - moisture) / .3);
        var cold = Smooth((6 - temperature) / 10);
        (red, green, blue) = (110 + 38 * warm - 12 * cold, 105 + 3 * warm - 5 * cold, 99 - 21 * warm + 5 * cold);
        // Gneiss and granite, dark beside the snow.
        if (_highMountains)
            (red, green, blue) = (.78 * red, .78 * green, .80 * blue);
        if (wide)
            return;
        var fold = Noise(position.X * (1 / 90d), position.Y * (1 / 90d), position.Z * (1 / 90d), 10);
        // One layer after the other, each with its own tone.
        var layer = height / _layerMeters + 1.4 * fold;
        var tone = Noise(layer, .5, .5, 13) + .4 * Noise(layer * 2.6, .5, .5, 14);
        // The same direction from the planet center has the same stain at every height.
        var scale = _radius / (height + _radius) / 9;
        var stain = Noise(position.X * scale, position.Y * scale, position.Z * scale, 15);
        var light = 1 + .34 * tone - .18 * Smooth(stain);
        (red, green, blue) = (red * light * (1 + .05 * tone), green * light, blue * light * (1 - .05 * tone));
    }

    // Stones that fell from the walls lie at 28 to 38 degrees, paler than the wall because they broke a short time ago.
    // Streaks run down the slope, the same direction from the planet center has the same one.
    private void PaintScree(PlanetVector position, double level, double height, bool wide, ref double red, ref double green, ref double blue)
    {
        var scree = Smooth((level - .76) / .06) * Smooth((height - 30) / 40);
        if (scree <= 0)
            return;
        var light = 1d;
        if (!wide)
        {
            var scale = _radius / (height + _radius);
            light += .13 * Noise(position.X * scale / 5, position.Y * scale / 5, position.Z * scale / 5, 16) +
                .09 * Noise(position.X * scale / 31, position.Y * scale / 31, position.Z * scale / 31, 17);
        }
        var mean = (red + green + blue) / 3;
        // Most of the pattern of the wall is gone. Its tint stays.
        Blend(ref red, ref green, ref blue, (112 + .25 * (red - mean)) * light, (108 + .25 * (green - mean)) * light, (102 + .25 * (blue - mean)) * light, .75 * scree);
    }

    // Sand from the sea to about two metres above it, colder shores are gravel. More would cover whole plains, because flat
    // coasts rise slowly. The patches keep its edges from following one height.
    private void PaintShore(PlanetVector position, double temperature, double height, double level, bool wide,
        ref double red, ref double green, ref double blue, ref double grain)
    {
        double patches = 0, tufts = 0;
        if (height > WeedEnd && !wide)
        {
            patches = Noise(position.X * (1 / 7d), position.Y * (1 / 7d), position.Z * (1 / 7d), 4);
            if (height > -WeedStart)
                tufts = Noise(position.X * (1 / 3.2), position.Y * (1 / 3.2), position.Z * (1 / 3.2), 5);
        }
        var shore = 1 - Smooth((height + .6 * patches + .35 * tufts - .9) / 1.3);
        if (shore <= 0)
            return;
        var warm = Smooth((temperature + 2) / 10);
        // It darkens with the depth. Waves keep a strip above the water wet. In shallow water the sun plays on the sand.
        var light = 1 - .55 * Smooth(-height / 30) - .24 * Smooth((.55 + .25 * patches - height) / .4) * Smooth((height + 2.5) / 2.5);
        double r = (128 + 82 * warm) * light, g = (128 + 62 * warm) * light, b = (126 + 20 * warm) * light;
        if (height > 0)
        {
            // What the highest waves left behind lies in pieces along one line. Steep ground does not hold it.
            var line = Smooth(1 - Math.Abs(height + .3 * patches - .9) / .22) * Smooth((tufts + .1) / .7) * Smooth((level - .83) / .07);
            Blend(ref r, ref g, ref b, 92, 78, 56, .5 * line);
        }
        else if (height is > WeedEnd and < -WeedStart)
        {
            // Meadows of seaweed, which need light and a mild sea. They are wider than the triangles of distant ground,
            // so that they do not turn into random spots there. The small patches only shape their edges.
            var meadow = wide ? WeedShare
                : Smooth((Noise(position.X * (1 / 32d), position.Y * (1 / 32d), position.Z * (1 / 32d), 6) + .2 * patches + .05) / .6);
            var weed = meadow * Smooth((-height - WeedStart) / 1.5) * Smooth((height - WeedEnd) / 8) * (.35 + .65 * warm);
            Blend(ref r, ref g, ref b, 52, 74, 44, .7 * weed);
        }
        Blend(ref red, ref green, ref blue, r, g, b, shore);
        grain += (SandGrain - grain) * shore;
    }

    /// <summary>Air temperature at a time of the day. Dry air changes more between day and night.</summary>
    /// <param name="sunElevation">From -1 at midnight to 1 at noon.</param>
    /// <param name="rain">Rain or snow that reaches the player, from 0 to 1.</param>
    public static double AirTemperature(in ClimateSample climate, double sunElevation, double rain)
    {
        if (!(sunElevation is >= -1.001 and <= 1.001))
            throw new ArgumentOutOfRangeException(nameof(sunElevation));
        if (rain is not (>= 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(rain));
        return climate.Temperature + (12 - 8 * climate.Moisture) * sunElevation - RainLoss * rain;
    }

    /// <summary>Part of the precipitation that falls as snow: none from 3 °C, all of it from -2 °C.</summary>
    public static double SnowShare(double airTemperature) => 1 - Smooth((airTemperature + 2) / 5);

    private static double Snow(double temperature) => Smooth((SnowStart - temperature) / SnowRange);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Blend(ref double red, ref double green, ref double blue, double r, double g, double b, double share)
    {
        red += (r - red) * share;
        green += (g - green) * share;
        blue += (b - blue) * share;
    }

    private void ReadPlace(PlanetVector position, out double temperature, out double moisture, out double height, out double water)
    {
        var radius = Radius(position);
        height = radius - _radius;
        // The climate at the sea level below the place. All heights of one place share it.
        var scale = _radius / radius / CellSize;
        double x = position.X * scale, y = position.Y * scale, z = position.Z * scale;
        double fx = Math.Floor(x), fy = Math.Floor(y), fz = Math.Floor(z);
        float tx = (float)(x - fx), ty = (float)(y - fy), tz = (float)(z - fz);
        var cell = Read((int)fx, (int)fy, (int)fz);
        water = LakeLevel(cell, position, scale);
        temperature = Join(cell.Temperature, tx, ty, tz) - _lossPerMeter * Math.Max(0, height);
        moisture = Join(cell.Moisture, tx, ty, tz);
        // Small patches break up the snow line and the edges of the zones.
        var patches = Noise(position.X * (1 / 23d), position.Y * (1 / 23d), position.Z * (1 / 23d), 3);
        temperature += 1.1 * patches;
        moisture = Math.Clamp(moisture + .035 * patches, 0, 1);
    }

    private static double Radius(PlanetVector position)
    {
        var radius = Math.Sqrt(position.X * position.X + position.Y * position.Y + position.Z * position.Z);
        return radius > 0 && double.IsFinite(radius) ? radius : throw new ArgumentOutOfRangeException(nameof(position));
    }

    private double LakeLevel(Cell cell, PlanetVector position, double scale)
    {
        if (cell.Lakes is not { } lakes)
            return 0;
        scale *= CellSize;
        foreach (var lake in lakes)
        {
            double x = position.X * scale - lake.X * _radius, y = position.Y * scale - lake.Y * _radius, z = position.Z * scale - lake.Z * _radius;
            if (x * x + y * y + z * z < lake.RadiusCells * lake.RadiusCells)
                return lake.LevelCells;
        }
        return 0;
    }

    private Cell Read(int x, int y, int z)
    {
        var hash = unchecked((uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ (uint)z * 0xCB1AB31Fu);
        ref var slot = ref _cells[(hash ^ (hash >> 15)) & (CellSlots - 1)];
        var cell = Volatile.Read(ref slot);
        if (cell is not null && cell.X == x && cell.Y == y && cell.Z == z)
            return cell;
        Span<float> temperature = stackalloc float[8], moisture = stackalloc float[8];
        for (var corner = 0; corner < 8; corner++)
            Regional((x + (corner & 1)) * (double)CellSize, (y + (corner >> 1 & 1)) * (double)CellSize, (z + (corner >> 2)) * (double)CellSize,
                out temperature[corner], out moisture[corner]);
        cell = new(x, y, z, Vector256.Create<float>(temperature), Vector256.Create<float>(moisture),
            _lakes?.Invoke(new((x + .5) * CellSize, (y + .5) * CellSize, (z + .5) * CellSize), CellSize));
        Volatile.Write(ref slot, cell);
        return cell;
    }

    private void Regional(double x, double y, double z, out float temperature, out float moisture)
    {
        var length = Math.Max(1, Math.Sqrt(x * x + y * y + z * z));
        var pole = Math.Abs(x) / length;
        var square = pole * pole;
        // 28 °C at the equator, 11 °C halfway to the pole and -14 °C at it.
        var warmth = 28 - 42 * square * (.55 + .45 * square);
        var wide = 1 / (_radius * .32);
        var narrow = wide * 2.7;
        temperature = (float)(warmth + 5 * Noise(x * wide, y * wide, z * wide, 0) + 2 * Noise(x * narrow, y * narrow, z * narrow, 1));

        // Wet at the equator and in the middle latitudes, dry between them and at the poles.
        // The polynomial is the cosine of six times the latitude, without functions that differ between processors.
        var belts = 1 + square * (-18 + square * (48 - 32 * square));
        var regional = .7 * Noise(x * wide, y * wide, z * wide, 11) + .3 * Noise(x * narrow, y * narrow, z * narrow, 12);
        var inland = _inland is null ? .4 : Math.Clamp(_inland(new(x, y, z)), 0, 1);
        moisture = (float)Math.Clamp(.60 + .20 * belts + .62 * regional - .22 * inland, 0, 1);
    }

    private static int Index(double temperature, double moisture)
    {
        var t = (int)((temperature - Coldest) * ((TemperatureSteps - 1) / (Hottest - Coldest)) + .5);
        var m = (int)(moisture * (MoistureSteps - 1) + .5);
        return Math.Clamp(t, 0, TemperatureSteps - 1) * MoistureSteps + m;
    }

    // The share of trees moves the edge of a group, so one step of the table would show on the ground. This joins the steps.
    private static double TreeShare(double temperature, double moisture)
    {
        var t = Math.Clamp((temperature - Coldest) * ((TemperatureSteps - 1) / (Hottest - Coldest)), 0, TemperatureSteps - 1.001);
        var m = Math.Clamp(moisture * (MoistureSteps - 1), 0, MoistureSteps - 1.001);
        var index = (int)t * MoistureSteps + (int)m;
        double low = Table[index].Trees, high = Table[index + MoistureSteps].Trees;
        low += (Table[index + 1].Trees - low) * (m - (int)m);
        high += (Table[index + MoistureSteps + 1].Trees - high) * (m - (int)m);
        return low + (high - low) * (t - (int)t);
    }

    private static Entry[] CreateTable()
    {
        ReadOnlySpan<(double Red, double Green, double Blue)> colors =
        [
            (222, 230, 240), (124, 122, 98), (80, 94, 66), (146, 138, 90), (104, 124, 64), (80, 100, 52),
            (198, 170, 124), (160, 144, 88), (62, 94, 42),
        ];
        var table = new Entry[TemperatureSteps * MoistureSteps];
        Span<double> shares = stackalloc double[Zones];
        for (var t = 0; t < TemperatureSteps; t++)
        for (var m = 0; m < MoistureSteps; m++)
        {
            var temperature = Coldest + (Hottest - Coldest) * t / (TemperatureSteps - 1);
            var moisture = m / (double)(MoistureSteps - 1);
            // Every product splits the whole, so the shares always sum to one.
            double tundra = Edge(temperature, -7, 4), taiga = Edge(temperature, 0, 4), mild = Edge(temperature, 7, 4), warm = Edge(temperature, 18, 5);
            shares.Clear();
            shares[(int)ClimateZone.Ice] = 1 - tundra;
            shares[(int)ClimateZone.Tundra] = tundra * (1 - taiga);
            var cool = tundra * taiga * (1 - mild);
            var coolWet = Edge(moisture, .36, .16);
            shares[(int)ClimateZone.Taiga] = cool * coolWet;
            shares[(int)ClimateZone.Steppe] = cool * (1 - coolWet);
            var middle = tundra * taiga * mild * (1 - warm);
            double green = Edge(moisture, .40, .14), forest = Edge(moisture, .62, .12);
            shares[(int)ClimateZone.Steppe] += middle * (1 - green);
            shares[(int)ClimateZone.Meadow] = middle * green * (1 - forest);
            shares[(int)ClimateZone.TemperateForest] = middle * green * forest;
            var hot = tundra * taiga * mild * warm;
            double grass = Edge(moisture, .38, .14), jungle = Edge(moisture, .66, .12);
            shares[(int)ClimateZone.Desert] = hot * (1 - grass);
            shares[(int)ClimateZone.Savanna] = hot * grass * (1 - jungle);
            shares[(int)ClimateZone.TropicalForest] = hot * grass * jungle;

            var weights = new ClimateWeights();
            int dominant = 0, rest = 255;
            double red = 0, greenChannel = 0, blue = 0;
            for (var zone = 0; zone < Zones; zone++)
            {
                if (shares[zone] > shares[dominant])
                    dominant = zone;
                weights[zone] = (byte)(255 * shares[zone]);
                rest -= weights[zone];
                red += shares[zone] * colors[zone].Red;
                greenChannel += shares[zone] * colors[zone].Green;
                blue += shares[zone] * colors[zone].Blue;
            }
            weights[dominant] += (byte)rest;
            table[t * MoistureSteps + m] = new((ClimateZone)dominant, weights, (float)red, (float)greenChannel, (float)blue, (float)ReferencePlants.TreeShare(weights));
        }
        return table;

        static double Edge(double value, double middle, double width) => Smooth((value - middle) / width + .5);
    }

    private static double Smooth(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // Joins the eight corners of a cube. The lanes count in x, then in y, then in z.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Join(Vector256<float> corners, float tx, float ty, float tz)
    {
        var low = corners.GetLower();
        var plane = low + (corners.GetUpper() - low) * tz;
        var first = plane.GetElement(0) + (plane.GetElement(1) - plane.GetElement(0)) * tx;
        var second = plane.GetElement(2) + (plane.GetElement(3) - plane.GetElement(2)) * tx;
        return first + (second - first) * ty;
    }

    // Smooth value noise in [-1, 1]. Only plain operations, so every processor gives the same result.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private double Noise(double x, double y, double z, uint layer)
    {
        double fx = Math.Floor(x), fy = Math.Floor(y), fz = Math.Floor(z);
        float tx = (float)(x - fx), ty = (float)(y - fy), tz = (float)(z - fz);
        const uint a = 0x8DA6B343, b = 0xD8163841, c = 0xCB1AB31F;
        unchecked
        {
            var hash = (Vector256.Create((uint)(int)fx * a) + Vector256.Create(0, a, 0, a, 0, a, 0, a)) ^
                (Vector256.Create((uint)(int)fy * b) + Vector256.Create(0, 0, b, b, 0, 0, b, b)) ^
                (Vector256.Create((uint)(int)fz * c) + Vector256.Create(0, 0, 0, 0, c, c, c, c)) ^ Vector256.Create(_seed ^ layer * 0x9E3779B1);
            hash = (hash ^ (hash >> 15)) * 0x2C1B3C6D;
            // The conversion keeps the high bits, which the multiplication mixes best.
            var corners = Vector256.ConvertToSingle(hash.AsInt32()) * (1f / 2147483648f);
            return Join(corners, tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty), tz * tz * (3 - 2 * tz));
        }
    }

    private static ulong Mix(ulong value)
    {
        value = unchecked((value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL);
        value = unchecked((value ^ (value >> 27)) * 0x94d049bb133111ebUL);
        return value ^ (value >> 31);
    }

    // Colors of one thread and one planet.
    private sealed class Recent(ReferenceClimate owner)
    {
        internal readonly ReferenceClimate Owner = owner;
        internal readonly Known[] Values = new Known[1024];
    }

    private readonly record struct Known(PlanetVector Position, double Level, uint Color, ushort Material,
        Vector3 Normal = default, bool HasNormal = false);

    private sealed record Cell(int X, int Y, int Z, Vector256<float> Temperature, Vector256<float> Moisture, PlanetLake[]? Lakes);

    private readonly record struct Entry(ClimateZone Dominant, ClimateWeights Weights, float Red, float Green, float Blue, float Trees);
}
