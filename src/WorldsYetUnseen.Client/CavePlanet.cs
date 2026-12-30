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

    internal CavePlanet(Guid world, ulong seed, bool connected = false)
    {
        if (!connected && seed != Seed)
            throw new ArgumentOutOfRangeException(nameof(seed), "Ember Caves uses the verified seed 42.");
        Descriptor = new(world, PlanetId, seed,
            connected ? PlanetGeologyField.ConnectedGeneratorVersion : PlanetGeologyField.GeneratorVersion,
            PlanetDensityField.TerrainSchemaVersion, 2, connected ? ConnectedRecipe.ParameterSha256 : Recipe.ParameterSha256, Radius);
        Field = connected ? PlanetTerrainGenerator.CreateConnected(Descriptor, ConnectedRecipe) : new(Descriptor, Recipe);
    }

    internal PlanetDescriptor Descriptor { get; }
    internal PlanetGeologyField Field { get; }

    /// <summary>Metres below the uncarved ground, negative above it. Reads the landform recipe, never published terrain.</summary>
    internal double Depth(PlanetVector position) => Radius - FlightVector.Length(position) +
        Field.SampleLandform(Descriptor.SampleAt(position).Vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;

    /// <summary>Share of the cave sound: silent down to half a metre below the ground, full from two and a half.</summary>
    internal float Enclosure(PlanetVector position) => (float)Math.Clamp((Depth(position) - .5) / 2, 0, 1);

    /// <summary>Both basalts share the basalt step. Ember ore sits in slate and sounds like it.</summary>
    internal static bool TryFootstep(ushort publishedMaterial, out GameplaySound sound)
    {
        sound = publishedMaterial is MiddleRock or Ore ? GameplaySound.SlateFootstep : GameplaySound.BasaltFootstep;
        return SupportsMaterial(publishedMaterial);
    }

    internal static bool SupportsMaterial(ushort material) => material is ShallowRock or MiddleRock or DeepRock or Ore;
}
