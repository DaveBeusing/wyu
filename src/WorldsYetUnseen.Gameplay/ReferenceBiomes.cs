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
    private readonly ColorEntry[] _palette = Palette;
    private readonly double _x;
    private readonly double _y;
    private readonly double _z;

    public ReferenceBiomes(ReferencePlanet planet)
    {
        ArgumentNullException.ThrowIfNull(planet);
        _climate = planet.Climate;
        var seed = Mix(planet.Descriptor.Seed);
        var angle = (seed & 0xffff) * (Math.Tau / 65536);
        var scale = 256 / planet.Descriptor.RadiusMeters;
        _x = Math.Cos(angle) * scale;
        _y = ((int)((seed >> 16) & 0xff) - 128) / 512.0 * scale;
        _z = Math.Sin(angle) * scale;
    }

    public ReferenceBiomeBlend Evaluate(PlanetVector position) =>
        _climate is { } climate ? Join(climate.Evaluate(position)) : _palette[Index(position)].Blend;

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
        ? climate.Color(position, material, Level(position, normal)) : Color(position, material);

    /// <summary>The same color with the strength of the fine structure in the top byte. Ground without a climate shows all of it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint Surface(PlanetVector position, Vector3 normal, ushort material) => _climate is { } climate
        ? climate.Surface(position, material, Level(position, normal)) : Color(position, material);

    /// <summary>Like <see cref="Color(PlanetVector, ushort)"/>, for the globe, whose cells are wider than the patches on a shore.</summary>
    public uint GlobeColor(PlanetVector position, ushort material) => _climate is { } climate
        ? climate.WideColor(position, material) : Color(position, material);

    private static double Level(PlanetVector position, Vector3 normal)
    {
        var along = position.X * normal.X + position.Y * normal.Y + position.Z * normal.Z;
        var square = (position.X * position.X + position.Y * position.Y + position.Z * position.Z) * normal.LengthSquared();
        // An overhang counts as a wall.
        return square > 0 && along > 0 ? along / Math.Sqrt(square) : square > 0 ? 0 : 1;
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
