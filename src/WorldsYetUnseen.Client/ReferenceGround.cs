using System.Buffers.Binary;
using System.Numerics;
using Groundwork.Rendering.Textures;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Real ground instead of a plain color: grass, soil, rock, sand, snow and gravel on planets. The set also holds bark for
/// <see cref="ReferenceSurfaces"/>.</summary>
internal static class ReferenceGround
{
    /// <summary>The setting of the player, which is off at first because GPU time and look in the game are not approved.
    /// WYU_GROUND_TEXTURES=on or off replaces it. The textures take the place of the fine structure and need it to be on.</summary>
    internal static bool IsShown(bool setting) =>
        ReferenceSunlight.Grain && Choose(setting, Environment.GetEnvironmentVariable("WYU_GROUND_TEXTURES"));

    internal static bool Choose(bool setting, string? mode) => mode switch { "on" => true, "off" => false, _ => setting };

    private static readonly Lazy<Task<GroundTextureSet>> Creation = new(() => Task.Run(Create));

    /// <summary>Starts to compute the textures, which takes less time than the window needs to open.</summary>
    internal static void Start() => _ = Creation.Value;

    /// <summary>The textures for a new device. Waits for them when they are not ready.</summary>
    internal static GroundTextureSet Read() => Creation.Value.GetAwaiter().GetResult();

    internal static ReferenceBiomes CreateBiomes(ReferencePlanet planet, bool textures) => new(planet, textures ? GroundTextureSet.Blend : null);

    private static GroundTextureSet Create()
    {
        var grounds = GroundTextures.Create();
        return new([.. grounds.Append(GroundTextures.CreateBark()).Append(GroundTextures.CreateLeaves()).Select((ground, index) => new Groundwork.Rendering.Textures.GroundTexture(Cook(ground.Pixels), ground.Tone, ground.Slope,
            ground.Structure, ground.Repeats, ground.Larger) { Cutout = index == ReferenceSurfaces.Leaves })]);
    }

    private static CookedTexture Cook(byte[] pixels)
    {
        const int header = 18;
        var source = new byte[header + pixels.Length];
        // An uncompressed image from top to bottom with eight bits of alpha.
        (source[2], source[16], source[17]) = (2, 32, 0x28);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(12), GroundTextures.Size);
        BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(14), GroundTextures.Size);
        for (var at = 0; at < pixels.Length; at += 4)
            (source[header + at], source[header + at + 1], source[header + at + 2], source[header + at + 3]) =
                (pixels[at + 2], pixels[at + 1], pixels[at], pixels[at + 3]);
        var levels = BitOperations.Log2(GroundTextures.Size) + 1;
        var error = TextureCooker.CookTga32(source, new(TextureColorSpace.Linear, TextureSemantic.Data, levels),
            new(2 * 1024 * 1024, 2 * 1024 * 1024, 2 * 1024 * 1024, GroundTextures.Size, levels), out var texture);
        return error == TextureCookError.None && texture is not null ? texture
            : throw new InvalidOperationException($"A ground texture could not be prepared: {error}.");
    }

    internal static void Verify()
    {
        Require(!AlphaSettings.Defaults.Image.Ground && !Choose(false, null) && Choose(true, null) && Choose(false, "on") && !Choose(true, "off"),
            "Ground textures must stay a choice of the player.");
        Require(GroundTextures.Kinds == GroundTextureSet.Count && GroundTextures.PeriodMeters == GroundTextureSet.PeriodMeters,
            "Game and engine count different kinds of ground.");
        // The set itself refuses textures that would change the color of distant ground.
        var set = Create();
        Require(set.Textures.Length == ReferenceSurfaces.Leaves + 1 && set.Textures[ReferenceSurfaces.Leaves].Cutout, "Bark and leaves must follow the kinds of ground.");
        var texture = set.Textures[(int)GroundKind.Rock].Texture;
        Require(texture.Payload[..4].SequenceEqual(GroundTextures.Create(GroundKind.Rock).Pixels.AsSpan(0, 4)), "Cooking changed the order of the channels.");

        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42, ReferenceWorld.SummitSea);
        var biomes = new ReferenceBiomes(planet, GroundTextureSet.Blend);
        var plain = new ReferenceBiomes(planet);
        var place = new Groundwork.Voxels.PlanetVector(0, planet.Descriptor.RadiusMeters + 30, 0);
        var wall = biomes.Surface(place, Vector3.UnitX, (ushort)ReferenceTerrainMaterial.Basalt);
        Require(biomes.HasGroundKinds && GroundTextureSet.Read((byte)(wall >> 24)) is { } kinds &&
            (kinds.Share < .5f ? kinds.First : kinds.Second) == (int)GroundKind.Rock, "A wall did not show rock.");
        Require((wall & 0xffffff) == (plain.Surface(place, Vector3.UnitX, (ushort)ReferenceTerrainMaterial.Basalt) & 0xffffff),
            "The kinds of ground changed its color.");
        Console.WriteLine("PASS: six ground textures, their kinds on a wall and the unchanged ground color.");

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
