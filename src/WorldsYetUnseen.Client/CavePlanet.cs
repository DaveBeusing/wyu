using System.Numerics;
using System.Runtime.CompilerServices;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>The shipped V2 geology recipe and bounded entrance route.</summary>
internal sealed class CavePlanet
{
    internal const ulong Seed = 42;
    internal const string Name = "Ember Caves";
    internal const ushort ShallowRock = 21;
    internal const ushort MiddleRock = 22;
    internal const ushort DeepRock = 24;
    internal const ushort Ore = 26;
    internal const ushort Coal = 28;
    internal const double Radius = 4148;
    internal static readonly PlanetVector SurfaceProbe = new(Radius, 55, 35);
    internal static readonly PlanetVector Entrance = new(Radius, 52, 35);
    internal static readonly PlanetVector Heading = new(0, -1, 0);
    private static readonly Guid PlanetId = new("a15674a1-cc47-49fc-8c0a-abd0ae90e036");
    private static readonly PlanetGeologyRecipe Recipe = new(
        new PlanetLandformRecipe(61, 0, 0, new(17, 0), new(11, 0), new(5, 0), 13, 7, 19),
        4, 92, 19, 1, 7, 0, 8, 104, 65536, 65536, ShallowRock, MiddleRock, DeepRock, Ore);

    internal const string ConnectedName = "Ember Ridges";
    private const int ConnectedRidgeAmplitude = 512;
    internal const double MaximumConnectedRelief = ConnectedRidgeAmplitude / (double)PlanetDensityField.UnitsPerCell;
    private static readonly PlanetConnectedRecipe ConnectedRecipe = new(Recipe, 2, ConnectedRidgeAmplitude, 384, 256, 128);

    // The ground of Ember Ridges. Coal takes about a twentieth of the slate, together with the ore that would be there.
    internal const string SeamedName = "Ember Seams";
    private static readonly PlanetSeamRecipe SeamRecipe = new(ConnectedRecipe, 12, 16500, 10, Coal);

    internal CavePlanet(Guid world, ulong seed, bool connected = false, bool coal = false)
    {
        connected |= coal;
        if (!connected && seed != Seed)
            throw new ArgumentOutOfRangeException(nameof(seed), "Ember Caves uses the verified seed 42.");
        Connected = connected;
        HasCoal = coal;
        var (generator, recipe) = coal ? (PlanetGeologyField.SeamGeneratorVersion, SeamRecipe.ParameterSha256) :
            connected ? (PlanetGeologyField.ConnectedGeneratorVersion, ConnectedRecipe.ParameterSha256) :
            (PlanetGeologyField.GeneratorVersion, Recipe.ParameterSha256);
        Descriptor = new(world, PlanetId, seed, generator, PlanetDensityField.TerrainSchemaVersion, 2, recipe, Radius);
        Field = coal ? PlanetTerrainGenerator.CreateSeamed(Descriptor, SeamRecipe) :
            connected ? PlanetTerrainGenerator.CreateConnected(Descriptor, ConnectedRecipe) : new(Descriptor, Recipe);
    }

    internal PlanetDescriptor Descriptor { get; }
    internal PlanetGeologyField Field { get; }

    /// <summary>Whether the ground has the connected relief of Ember Ridges. Every world with coal has it.</summary>
    internal bool Connected { get; }
    internal bool HasCoal { get; }
    internal string DisplayName => HasCoal ? SeamedName : Connected ? ConnectedName : Name;

    /// <summary>Whether the generated ramp reaches the sky. In about one connected world of twenty a ridge lies over its end.</summary>
    internal bool HasOpenMouth => IsMouthOpen(vertex => Field.SampleDensity(vertex)) == true;

    /// <summary>Middle of the ramp's end, where the rock over a closed mouth is thinnest.</summary>
    internal static readonly PlanetVector MouthRoof = new(Radius, 52, 32);

    /// <summary>Looks for one column of air from the floor of the ramp to above the highest ridge.
    /// In a survey of 1,000 seeds this agreed with walking into the cave. The answer is null while terrain is missing.</summary>
    internal static bool? IsMouthOpen(Func<LatticeCoordinate, long?> density)
    {
        const int rampX = 4128, rampY = 32, rampEndX = 4144, sky = 4152;
        var known = true;
        for (var y = 44; y <= 58; y++)
        for (var z = 26; z <= 38; z++)
        {
            // The ramp rises 16 m over 20 m.
            var x = Math.Min(rampX + (y - rampY) * 4 / 5, rampEndX);
            long? air = 1;
            while (x <= sky && (air = density(new(x, y, z))) > 0)
                x++;
            if (x > sky)
                return true;
            known &= air is not null;
        }
        return known ? false : null;
    }

    /// <summary>What the display says about the mouth. Null means that its terrain was not read yet, so only the distance is certain.</summary>
    internal static string DescribeMouth(bool? open, PlanetVector position, string digKey, string walkKey)
    {
        var distance = FlightVector.Length(FlightVector.Subtract(open == false ? MouthRoof : Entrance, position));
        var place = FormattableString.Invariant($"Cave mouth {distance:F1} m");
        return open switch
        {
            true => $"{place}\nFollow the ramp ahead | {walkKey} to walk",
            false => $"{place}, closed by thin rock\n{digKey} dig down there to open it",
            null => place,
        };
    }

    /// <summary>Draws the seed of a new connected world. Seeds with a closed mouth are drawn again.</summary>
    internal static ulong DrawSeed(Func<ulong> next)
    {
        // The identity of the world does not shape its ground.
        var seed = next();
        for (var attempt = 1; attempt < 64 && !new CavePlanet(PlanetId, seed, connected: true).HasOpenMouth; attempt++)
            seed = next();
        return seed;
    }

    /// <summary>Metres below the uncarved ground, negative above it. Reads the landform recipe, never published terrain.</summary>
    internal double Depth(PlanetVector position) => Radius - FlightVector.Length(position) +
        Field.SampleLandform(Descriptor.SampleAt(position).Vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;

    /// <summary>Share of the cave sound: silent down to half a metre below the ground, full from two and a half.</summary>
    internal float Enclosure(PlanetVector position) => (float)Math.Clamp((Depth(position) - .5) / 2, 0, 1);

    /// <summary>Both basalts share the basalt step. Ember ore and coal sit in slate and sound like it.</summary>
    internal static bool TryFootstep(ushort publishedMaterial, out GameplaySound sound)
    {
        sound = publishedMaterial is MiddleRock or Ore or Coal ? GameplaySound.SlateFootstep : GameplaySound.BasaltFootstep;
        return SupportsMaterial(publishedMaterial);
    }

    internal static bool SupportsMaterial(ushort material) => material is ShallowRock or MiddleRock or DeepRock or Ore or Coal;

    // Linear RGB albedo in 1/255. The scene color output encodes it for the display.
    private static readonly Vector3 ShallowAlbedo = new(56, 45, 36);
    private static readonly Vector3 SlateAlbedo = new(39, 42, 45);
    private static readonly Vector3 DeepAlbedo = new(38, 30, 34);
    private static readonly Vector3 OreAlbedo = new(60, 26, 11);
    private static readonly Vector3 CoalAlbedo = new(7, 6, 6);
    // Clay and dust that settled on level rock. A ceiling stays bare and dark.
    private static readonly Vector3 DustAlbedo = new(84, 71, 54);
    private const float DustShare = 0.9f, CeilingShade = 0.5f;

    private const double PatchFrequency = 1 / 3.1;
    private const double LayerFrequency = 1 / 2.6;
    // The globe has no light of its own. This is the light of CaveLight on level ground.
    private const float GlobeGain = 1.5f;

    /// <summary>The mean color of level ground on the globe, whose corners lie too far apart for layers and patches.
    /// It continues the ground beside the player, so it has the same dust.</summary>
    internal static uint GlobeColor(ushort material) => Pack(GlobeGain *
        (material is Ore or Coal ? Albedo(material) : Vector3.Lerp(Albedo(material), DustTone(0.5f), DustShare)));

    /// <summary>The same color for the ground that is not loaded below a flight.</summary>
    internal static Vector4 GlobeGround { get; } = ToColor(GlobeColor(ShallowRock));

    private static Vector4 ToColor(uint packed) => new Vector4(packed & 255, packed >> 8 & 255, packed >> 16 & 255, 255) / 255;

    /// <summary>The color of the globe at one place. Wide patches with more or less dust let a flight show the movement over the ground.
    /// Around the landing pad the color stays at the mean, so it does not jump when the globe replaces the ground.</summary>
    internal static uint GlobeColor(PlanetVector position, ushort material, PlanetVector pad)
    {
        var fade = Smooth(Math.Clamp((FlightVector.Length(FlightVector.Subtract(position, pad)) - GlobePlainMeters) / GlobePlainMeters, 0, 1));
        if (fade == 0 || material is Ore or Coal)
            return GlobeColor(material);
        // The corners of the globe lie about 100 m apart, so narrower patches would not show.
        var patches = 0.6f * Noise(position.X / 700, position.Y / 700, position.Z / 700) +
            0.4f * Noise(position.X / 280, position.Y / 280, position.Z / 280);
        // From -1, bare rock, to 1, pale dust.
        var change = fade * Math.Clamp(4 * (patches - 0.5f), -1, 1);
        return Pack(GlobeGain * Vector3.Lerp(Albedo(material), DustTone(0.5f + 0.5f * change), DustShare + 0.4f * Math.Min(change, 0)));
    }

    private const double GlobePlainMeters = 150;

    private static Vector3 DustTone(float patches) => DustAlbedo * (0.8f + 0.3f * patches);

    /// <summary>The color of bare rock, as a wall shows it.</summary>
    internal static uint? Color(PlanetVector position, ushort material) => Color(position, Vector3.Zero, material);

    /// <summary>The color of a stone that belongs to the rock around a deposit, never to the deposit. Lime and dust cover a share of it.</summary>
    internal static uint StoneColor(PlanetVector position, ushort material, float cover) =>
        Paint(position, Vector3.Zero, Vector3.Lerp(Albedo(Host(material)), DustAlbedo, cover), default, 0);

    /// <summary>Rock color with layers and patches, so that a wall shows its shape and the player's own movement. Pale dust
    /// marks the floor and a dark tone the ceiling, so that a passage shows where it leads.
    /// It reads only its arguments, so every renderer and every reload gets the same color.</summary>
    internal static uint? Color(PlanetVector position, Vector3 normal, ushort material) => IsDeposit(material)
        ? Paint(position, normal, SlateAlbedo, Albedo(material), 1) : Paint(position, normal, Albedo(material), default, 0);

    /// <summary>The color of the terrain. The rocks run into each other over about three metres. With one color per
    /// material their border would follow the one-metre lattice in steps.</summary>
    internal uint? Surface(PlanetVector position, Vector3 normal, ushort material)
    {
        // A terrain mesh asks for every corner once per triangle, about six times in short order.
        var memory = _memory;
        if (memory?.Owner != this)
            _memory = memory = new(this);
        var hash = BitConverter.DoubleToUInt64Bits(position.X) ^ BitOperations.RotateLeft(BitConverter.DoubleToUInt64Bits(position.Y), 21) ^
            BitOperations.RotateLeft(BitConverter.DoubleToUInt64Bits(position.Z), 42);
        ref var known = ref memory.Corners[(int)(unchecked(hash * 0x9E3779B97F4A7C15UL) >> (64 - CornerBits))];
        if (known.Color != 0 && known.Position == position && known.Normal == normal && known.Material == material)
            return known.Color;
        var color = Blend(position, normal, material);
        known = new(position, normal, color, material);
        return color;
    }

    private const int CornerBits = 10, CellBits = 15;
    [ThreadStatic] private static Memory? _memory;
    // Every thread that packs terrain fills the same table. One word holds a cell and its material, so a read is never torn,
    // and a lost write only costs another question.
    private long[]? _cells;

    private sealed class Memory(CavePlanet owner)
    {
        internal readonly CavePlanet Owner = owner;
        internal readonly Known[] Corners = new Known[1 << CornerBits];
    }

    private readonly record struct Known(PlanetVector Position, Vector3 Normal, uint Color, ushort Material);

    // Ore and coal keep at least three quarters of their color and slate takes at most a third, so that a player finds single
    // pieces and slate beside an emptied deposit does not pass for ore.
    private const float OwnShare = 0.4f, SampleShare = (1 - OwnShare) / 4, SampleReach = 1.5f, SampleDepth = 2f, LeastDeposit = 0.75f, MostInSlate = 0.35f;

    private uint Blend(PlanetVector position, Vector3 normal, ushort material)
    {
        if (normal == Vector3.Zero)
            return Color(position, normal, material)!.Value;
        // Four places around the corner, inside the rock: the generator has no ore in the air of a cave.
        var side = Vector3.Normalize(Vector3.Cross(normal, MathF.Abs(normal.X) < 0.7f ? Vector3.UnitX : Vector3.UnitY));
        var other = Vector3.Cross(normal, side);
        var (share, sum) = IsDeposit(material) ? (OwnShare, OwnShare * Albedo(material)) : (0, Vector3.Zero);
        var (host, pure) = (OwnShare * Albedo(Host(material)), true);
        for (var index = 0; index < 4; index++)
        {
            var offset = (index < 2 ? side : other) * ((index & 1) == 0 ? SampleReach : -SampleReach) - SampleDepth * normal;
            var near = Generated(new(Even(position.X + offset.X), Even(position.Y + offset.Y), Even(position.Z + offset.Z)));
            pure &= near == material;
            host += SampleShare * Albedo(Host(near));
            // Ore and coal do not mix, because a little ore makes coal look like dark ore. Basalt beside them takes the slate alone.
            if (IsDeposit(material) && IsDeposit(near))
                near = material;
            if (!IsDeposit(near) || !IsSlateOrDeposit(material))
                continue;
            share += SampleShare;
            sum += SampleShare * Albedo(near);
        }
        if (pure)
            return Color(position, normal, material)!.Value;
        if (share == 0)
            return Paint(position, normal, host, default, 0);
        return Paint(position, normal, host, sum / share, IsDeposit(material) ? Math.Clamp(share, LeastDeposit, 1) : Math.Min(share, MostInSlate));
    }

    // Every second cell is enough for a soft border, and the corners around it share the answer.
    private static long Even(double meters) => 2 * (long)Math.Round(meters / 2);

    // The generated material never changes, so a reload or a neighboring mesh gets the same colors even after digging.
    private ushort Generated(LatticeCoordinate place)
    {
        var cells = _cells ??= new long[1 << CellBits];
        // The planet fits into 14 bits for each axis. A material is never zero, so an empty word matches no cell.
        var key = (place.X + 8192) << 28 | (place.Y + 8192) << 14 | (place.Z + 8192);
        ref var cell = ref cells[(int)(unchecked((ulong)key * 0x9E3779B97F4A7C15UL) >> (64 - CellBits))];
        var known = Volatile.Read(ref cell);
        if (known >> 16 == key && (ushort)known != 0)
            return (ushort)known;
        var material = Field.SampleMaterial(place);
        Volatile.Write(ref cell, key << 16 | material);
        return material;
    }

    private static ushort Host(ushort material) => IsDeposit(material) ? MiddleRock : material;
    private static bool IsDeposit(ushort material) => material is Ore or Coal;
    private static bool IsSlateOrDeposit(ushort material) => material is MiddleRock or Ore or Coal;

    // The share of a deposit from 0 to 1 covers the rock around it.
    // Inlined into its callers it took up to three times as long.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint Paint(PlanetVector position, Vector3 normal, in Vector3 rock, in Vector3 deposit, float share)
    {
        // One noise serves both: it runs for every corner that is packed.
        var patches = Noise(position.X * PatchFrequency, position.Y * PatchFrequency, position.Z * PatchFrequency);
        // Layers follow the radius. The noise bends them by up to four metres.
        var radius = FlightVector.Length(position);
        var layer = radius * LayerFrequency + 1.5 * patches;
        var shade = 0.70f + 0.36f * patches + 0.24f * Smooth(Math.Abs(layer - 2 * Math.Floor(layer / 2) - 1));
        var color = Vector3.Lerp(rock, deposit, share) * shade;
        // 1 on level ground, 0 on a wall and -1 on a ceiling.
        var level = (float)((position.X * normal.X + position.Y * normal.Y + position.Z * normal.Z) / radius);
        if (level < 0)
            return Pack(color * (1 - CeilingShade * Smooth(Math.Min(1, -level / 0.8))));
        // Ore and coal have no dust, so that a player finds them on the floor too. The patches let the edge of the dust climb and fall on the slopes.
        var dust = (1 - share) * DustShare * Smooth(Math.Clamp((level + 0.3 * patches - 0.55) / 0.3, 0, 1));
        return Pack(color + dust * (DustTone(patches) - rock * shade));
    }

    private static Vector3 Albedo(ushort material) => material switch
    {
        Coal => CoalAlbedo,
        MiddleRock => SlateAlbedo,
        DeepRock => DeepAlbedo,
        Ore => OreAlbedo,
        _ => ShallowAlbedo,
    };

    private static uint Pack(Vector3 color) => 0xff000000u | Channel(color.X) | Channel(color.Y) << 8 | Channel(color.Z) << 16;

    private static uint Channel(float value) => (uint)Math.Clamp(value + 0.5f, 0, 255);

    private static float Smooth(double value) => (float)(value * value * (3 - 2 * value));

    // Smooth value noise from zero to one with a period of one unit.
    internal static float Noise(double x, double y, double z)
    {
        var (cellX, cellY, cellZ) = (Math.Floor(x), Math.Floor(y), Math.Floor(z));
        var (i, j, k) = ((int)cellX, (int)cellY, (int)cellZ);
        var (u, v, w) = (Smooth(x - cellX), Smooth(y - cellY), Smooth(z - cellZ));
        return Mix(Mix(Mix(Value(i, j, k), Value(i + 1, j, k), u), Mix(Value(i, j + 1, k), Value(i + 1, j + 1, k), u), v),
            Mix(Mix(Value(i, j, k + 1), Value(i + 1, j, k + 1), u), Mix(Value(i, j + 1, k + 1), Value(i + 1, j + 1, k + 1), u), v), w);

        static float Mix(float a, float b, float t) => a + (b - a) * t;

        static float Value(int i, int j, int k)
        {
            var hash = (uint)i * 0x8da6b343u ^ (uint)j * 0xd8163841u ^ (uint)k * 0xcb1ab31fu;
            hash = (hash ^ (hash >> 15)) * 0x2c1b3c6du;
            hash = (hash ^ (hash >> 12)) * 0x297a2d39u;
            return ((hash ^ (hash >> 15)) & 0xffff) / 65535f;
        }
    }
}
