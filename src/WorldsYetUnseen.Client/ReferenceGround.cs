using System.Buffers.Binary;
using System.Numerics;
using Groundwork.Rendering.Textures;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Real ground instead of a plain color: grass, soil, rock, sand, snow and gravel on worlds with a climate.</summary>
internal static class ReferenceGround
{
    /// <summary>Only WYU_GROUND_TEXTURES=on turns it on, because its GPU time and its look in the game are not approved.
    /// It takes the place of the fine structure and needs it to be on.</summary>
    internal static bool Requested { get; } = ReferenceSunlight.Grain && IsRequested(Environment.GetEnvironmentVariable("WYU_GROUND_TEXTURES"));

    internal static bool IsRequested(string? mode) => mode == "on";

    private static readonly Lazy<Task<GroundTextureSet>> Creation = new(() => Task.Run(Create));

    /// <summary>Starts to compute the textures, which takes less time than the window needs to open.</summary>
    internal static void Start()
    {
        if (Requested)
            _ = Creation.Value;
    }

    /// <summary>The textures for a new device, or null. Waits for them when they are not ready.</summary>
    internal static GroundTextureSet? Read() => Requested ? Creation.Value.GetAwaiter().GetResult() : null;

    internal static ReferenceBiomes CreateBiomes(ReferencePlanet planet) => new(planet, Requested ? GroundTextureSet.Blend : null);

    private static GroundTextureSet Create()
    {
        var grounds = GroundTextures.Create();
        return new([.. grounds.Select(ground => new Groundwork.Rendering.Textures.GroundTexture(Cook(ground.Pixels), ground.Tone, ground.Slope,
            ground.Structure, ground.Repeats, ground.Larger))]);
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
        Require(!IsRequested(null) && !IsRequested("1") && IsRequested("on"), "Ground textures must stay an explicit startup selection.");
        Require(GroundTextures.Kinds == GroundTextureSet.Count && GroundTextures.PeriodMeters == GroundTextureSet.PeriodMeters,
            "Game and engine count different kinds of ground.");
        // The set itself refuses textures that would change the color of distant ground.
        var set = Create();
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
        Require(!new ReferenceBiomes(new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42), GroundTextureSet.Blend).HasGroundKinds,
            "A world without a climate must keep its fine structure.");
        Console.WriteLine("PASS: six ground textures, their kinds on a wall and the unchanged ground color.");

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
