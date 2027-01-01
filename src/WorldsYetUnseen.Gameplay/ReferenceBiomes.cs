using System.Numerics;
using System.Runtime.CompilerServices;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public enum ReferenceBiome : byte { Meadow, Steppe, Highland }

public readonly record struct ReferenceBiomeBlend(ReferenceBiome Dominant, byte Meadow, byte Steppe, byte Highland);

/// <summary>Versioned visual zones in canonical planet space, shared by near and orbital meshes.</summary>
public sealed class ReferenceBiomes
{
    public const string RecipeId = "wyu.reference-biomes.v1";
    private const int TableSize = 1024;
    private const int Midpoint = TableSize / 2;
    private const int BlendWidth = 32;
    private static readonly ColorEntry[] Palette = CreatePalette();
    // Highland stands for cold and for dry ground without trees.
    private static readonly ReferenceBiome[] ZoneBiomes =
    [
        ReferenceBiome.Highland, ReferenceBiome.Highland, ReferenceBiome.Meadow, ReferenceBiome.Steppe, ReferenceBiome.Meadow,
        ReferenceBiome.Meadow, ReferenceBiome.Highland, ReferenceBiome.Steppe, ReferenceBiome.Meadow,
    ];
    // Highland has almost no rain clouds. Cold ground needs a part of the meadow weather, or no snow would ever fall on it.
    // Of 256, in the order of the zones.
    private static ReadOnlySpan<byte> CloudyParts => [168, 208, 0, 0, 0, 0, 0, 0, 0];
    private readonly ReferenceClimate? _climate;
    private readonly ReferencePlanet? _planet;
    private readonly ColorEntry[] _palette = Palette;
    // Top bytes for the kinds of ground in a world without a climate.
    private readonly byte[]? _kinds;
    private readonly double _x;
    private readonly double _y;
    private readonly double _z;

    /// <param name="groundKinds">See <see cref="ReferenceClimate.WithGroundKinds"/>. Null keeps the strength of the fine structure
    /// in <see cref="Surface"/>.</param>
    public ReferenceBiomes(ReferencePlanet planet, Func<int, int, float, byte>? groundKinds = null)
    {
        ArgumentNullException.ThrowIfNull(planet);
        _climate = groundKinds is null ? planet.Climate : planet.Climate?.WithGroundKinds(groundKinds);
        _kinds = groundKinds is null || _climate is not null ? null : GroundWeights.CreateTable(groundKinds);
        HasGroundKinds = groundKinds is not null;
        _planet = _climate is null ? null : planet;
        var seed = Mix(planet.Descriptor.Seed);
        var angle = (seed & 0xffff) * (Math.Tau / 65536);
        var scale = 256 / planet.Descriptor.RadiusMeters;
        _x = Math.Cos(angle) * scale;
        _y = ((int)((seed >> 16) & 0xff) - 128) / 512.0 * scale;
        _z = Math.Sin(angle) * scale;
    }

    /// <summary>The top byte of <see cref="Surface"/> names kinds of ground instead of the strength of the fine structure.</summary>
    public bool HasGroundKinds { get; }

    public ReferenceBiomeBlend Evaluate(PlanetVector position) =>
        _climate is { } climate ? Join(climate.Evaluate(position)) : _palette[Index(position)].Blend;

    /// <summary>The climate that the plants of a place follow. Far Horizon has none. There each biome stands for zones that suit its ground.</summary>
    public ClimateSample Climate(PlanetVector position)
    {
        if (_climate is { } climate)
            return climate.Evaluate(position);
        var blend = Evaluate(position);
        var weights = new ClimateWeights();
        // A meadow of Far Horizon is open woodland, its steppe is ochre and has scattered trees, its highland is cold and has none.
        weights[(int)ClimateZone.TemperateForest] = (byte)(blend.Meadow / 2);
        weights[(int)ClimateZone.Meadow] = (byte)(blend.Meadow - blend.Meadow / 2);
        weights[(int)ClimateZone.Steppe] = (byte)(blend.Steppe / 4);
        weights[(int)ClimateZone.Savanna] = (byte)(blend.Steppe - blend.Steppe / 4);
        weights[(int)ClimateZone.Tundra] = blend.Highland;
        return new((12 * blend.Meadow + 19 * blend.Steppe + 2 * blend.Highland) / 255d, (.55 * blend.Meadow + .3 * blend.Steppe + .4 * blend.Highland) / 255, 0,
            blend.Dominant switch { ReferenceBiome.Meadow => ClimateZone.Meadow, ReferenceBiome.Steppe => ClimateZone.Savanna, _ => ClimateZone.Tundra }, weights);
    }

    /// <summary>Name of the ground at one place, as the console and the inspector show it.</summary>
    public string Describe(PlanetVector position) => _climate is { } climate
        ? climate.Evaluate(position).Dominant.ToString() : Evaluate(position).Dominant.ToString();

    // Weather, clouds and mist know three biomes. The nine zones of a climate join into them.
    private static ReferenceBiomeBlend Join(in ClimateSample sample)
    {
        Span<int> shares = stackalloc int[3];
        for (var zone = 0; zone < ReferenceClimate.Zones; zone++)
        {
            var cloudy = sample.Weights[zone] * CloudyParts[zone] >> 8;
            shares[(int)ReferenceBiome.Meadow] += cloudy;
            shares[(int)ZoneBiomes[zone]] += sample.Weights[zone] - cloudy;
        }
        var dominant = shares[0] >= shares[1] && shares[0] >= shares[2] ? ReferenceBiome.Meadow :
            shares[1] >= shares[2] ? ReferenceBiome.Steppe : ReferenceBiome.Highland;
        return new(dominant, (byte)shares[0], (byte)shares[1], (byte)shares[2]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint Color(PlanetVector position, ushort material)
    {
        if (_climate is { } climate)
            return climate.Color(position, material);
        // The generated radial relief contributes to the canonical position. The
        // existing material adds the same tint to both representations.
        ref readonly var entry = ref _palette[Index(position)];
        return material == (ushort)ReferenceTerrainMaterial.OchreStone ? entry.Ochre : entry.Basalt;
    }

    /// <summary>Color of ground that lies in the direction of this normal. Only a world with a climate shows rock where it is steep.</summary>
    /// <param name="normal">Outward and of any length but zero.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint Color(PlanetVector position, Vector3 normal, ushort material) => _climate is { } climate
        ? 0xff000000u | climate.SurfaceColor(position, normal, material) : Color(position, material);

    /// <summary>The same color with the strength of the fine structure in the top byte. Ground without a climate shows all of it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint Surface(PlanetVector position, Vector3 normal, ushort material) => _climate is { } climate
        ? climate.SurfaceColor(position, normal, material)
        : _kinds is { } kinds ? Color(position, material) & 0xffffff | (uint)kinds[Kinds(position, normal, material)] << 24 : Color(position, material);

    // The color of these worlds knows no slope. A wall still shows rock and no grass.
    private int Kinds(PlanetVector position, Vector3 normal, ushort material)
    {
        var blend = _palette[Index(position)].Blend;
        var weights = new GroundWeights(grass: (blend.Meadow + .65f * blend.Steppe) / 255, soil: .35f * blend.Steppe / 255,
            rock: .5f * blend.Highland / 255, gravel: .5f * blend.Highland / 255);
        if (material == (ushort)ReferenceTerrainMaterial.OchreStone)
            weights.Cover(GroundKind.Gravel, .6);
        else if (ReferencePlanet.IsDeposit(material))
            weights.Cover(GroundKind.Rock, 1);
        var along = position.X * normal.X + position.Y * normal.Y + position.Z * normal.Z;
        var square = (position.X * position.X + position.Y * position.Y + position.Z * position.Z) * normal.LengthSquared();
        weights.Cover(GroundKind.Rock, ReferenceClimate.BareRock(square > 0 ? Math.Max(0, along / Math.Sqrt(square)) : 1));
        return weights.Index();
    }

    /// <summary>Like <see cref="Color(PlanetVector, ushort)"/>, for the globe, whose cells are wider than the patches on a shore.</summary>
    public uint GlobeColor(PlanetVector position, ushort material) => _climate is { } climate
        ? climate.WideColor(position, material) : Color(position, material);

    /// <summary>Mean color of a wide piece of ground, as one vertex of the globe shows it. Its triangles are wider than most slopes,
    /// so the slopes come from the distant height of the generator.</summary>
    /// <param name="width">Edge of the piece in metres.</param>
    public uint WideColor(PlanetVector position, ushort material, double width)
    {
        // Lower ground has no slopes that are steep enough.
        const double lowest = 24, step = 12;
        if (_climate is not { } climate || _planet is not { } planet)
            return Color(position, material);
        // A narrow piece is one slope.
        var edge = width < 4 * step ? 1 : 3;
        var length = Math.Sqrt(position.X * position.X + position.Y * position.Y + position.Z * position.Z);
        if (length < planet.Descriptor.RadiusMeters + lowest)
            return climate.WideColor(position, material);
        double x = position.X / length, y = position.Y / length, z = position.Z / length;
        // Two axes along the ground.
        var turn = Math.Abs(z) < .9 ? 1 / Math.Sqrt(x * x + y * y) : 1 / Math.Sqrt(y * y + z * z);
        var east = Math.Abs(z) < .9 ? new PlanetVector(-y * turn, x * turn, 0) : new PlanetVector(0, -z * turn, y * turn);
        var north = new PlanetVector(y * east.Z - z * east.Y, z * east.X - x * east.Z, x * east.Y - y * east.X);
        int red = 0, green = 0, blue = 0;
        for (var index = 0; index < edge * edge; index++)
        {
            var (right, forward) = (((index % edge + .5) / edge - .5) * width, ((index / edge + .5) / edge - .5) * width);
            var height = Height(right, forward);
            var (slopeX, slopeY) = ((Height(right + step, forward) - height) / step, (Height(right, forward + step) - height) / step);
            // The same place at the height of this part, because the climate knows one place much faster than nine.
            var scale = (planet.Descriptor.RadiusMeters + height) / length;
            var color = climate.WideColor(new(position.X * scale, position.Y * scale, position.Z * scale), material, 1 / Math.Sqrt(1 + slopeX * slopeX + slopeY * slopeY));
            (red, green, blue) = (red + (int)(color & 255), green + (int)(color >> 8 & 255), blue + (int)(color >> 16 & 255));
        }
        var count = edge * edge;
        return 0xff000000u | (uint)((red + count / 2) / count | (green + count / 2) / count << 8 | (blue + count / 2) / count << 16);

        double Height(double right, double forward) => planet.DistantHeight(new(position.X + east.X * right + north.X * forward,
            position.Y + east.Y * right + north.Y * forward, position.Z + east.Z * right + north.Z * forward));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Index(PlanetVector position) =>
        Math.Clamp((int)(Midpoint + position.X * _x + position.Y * _y + position.Z * _z), 0, TableSize - 1);

    private static ColorEntry[] CreatePalette()
    {
        var table = new ColorEntry[TableSize];
        for (var i = 0; i < table.Length; i++)
        {
            var steppe = Transition(i, 500);
            var highland = Transition(i, 615);
            var meadow = 255 - steppe;
            steppe -= highland;
            var dominant = meadow >= steppe && meadow >= highland ? ReferenceBiome.Meadow :
                steppe >= highland ? ReferenceBiome.Steppe : ReferenceBiome.Highland;
            var red = (76 * meadow + 174 * steppe + 102 * highland) / 255;
            var green = (128 * meadow + 126 * steppe + 116 * highland) / 255;
            var blue = (77 * meadow + 65 * steppe + 145 * highland) / 255;
            var basalt = 0xff000000u | (uint)(red | (green << 8) | (blue << 16));
            table[i] = new(new(dominant, (byte)meadow, (byte)steppe, (byte)highland), basalt, basalt + 12u);
        }
        return table;
    }

    private static int Transition(int index, int center)
    {
        var t = Math.Clamp((index - center + BlendWidth / 2) / (double)BlendWidth, 0, 1);
        return (int)Math.Round(255 * t * t * (3 - 2 * t));
    }

    private static ulong Mix(ulong value)
    {
        value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
        value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
        return value ^ (value >> 31);
    }

    private readonly record struct ColorEntry(ReferenceBiomeBlend Blend, uint Basalt, uint Ochre);
}
