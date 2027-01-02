using System.Collections.Immutable;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public enum ReferenceTerrainMaterial : ushort
{
    Basalt = 1,
    OchreStone = 2,
    /// <summary>The deposits have the numbers of the Ember worlds, so the inventory knows them.</summary>
    EmberOre = 26,
    Coal = 28,
}

public readonly record struct ReferenceSpawn(PlanetVector Foot, VolumePublicationInfo Terrain);

/// <summary>Worlds without caves. The first one is Far Horizon, whose ground never changes.</summary>
public enum ReferenceWorld : byte
{
    FarHorizon,
    /// <summary>Summit Sea with low, smooth mountains, as older worlds keep it.</summary>
    SummitSea,
    /// <summary>Summit Sea as new games get it, with mountains of up to 800 m after the relief of real ones.</summary>
    AlpineSummitSea,
}

public sealed partial class ReferencePlanet
{
    public const string RecipeId = "wyu.reference-planet.v1";
    public const uint MaterialCatalogVersion = 1;
    /// <summary>Radius of Far Horizon. Other worlds have their own, see <see cref="Descriptor"/>.</summary>
    public const int RadiusMeters = 4096;
    public const string DisplayName = "Far Horizon";
    public const int MaximumStartOffset = 512;
    public static Guid PlanetId { get; } = new("144ad5db-7b9f-48fc-b316-beb39905c48e");

    private const double MaximumFootprintStep = 0.5;
    private const int Units = PlanetDensityField.UnitsPerCell;
    private static readonly PlanetLandformRecipe Recipe = new(1024, -24 * Units, 32 * Units,
        new(192, 24 * Units), new(96, 12 * Units), new(24, 2 * Units), 48,
        (ushort)ReferenceTerrainMaterial.Basalt, (ushort)ReferenceTerrainMaterial.OchreStone);

    private static readonly (int X, int Z)[] SearchOrder =
        [(16, 16), (48, 16), (16, 48), (-16, 16), (16, -16), (-48, 16), (16, -48), (-16, -16)];

    // Few seeds have no start in the search order. These places around it follow by distance.
    private static readonly (int X, int Z)[] WideSearchOrder =
    [
        (-48, -16), (-16, -48), (-16, 48), (48, -16),
        (-48, -48), (-48, 48), (48, -48), (48, 48),
        (-80, -16), (-80, 16), (-16, -80), (-16, 80), (16, -80), (16, 80), (80, -16), (80, 16),
        (-80, -48), (-80, 48), (-48, -80), (-48, 80), (48, -80), (48, 80), (80, -48), (80, 48),
        (-80, -80), (-80, 80), (80, -80), (80, 80),
    ];

    /// <param name="wrecks">Whether crash sites are part of the ground. Only a world with a sea can have them, and a saved world keeps
    /// what it was created with.</param>
    public ReferencePlanet(Guid worldId, ulong seed, ReferenceWorld world = ReferenceWorld.FarHorizon, bool wrecks = false)
    {
        World = world;
        // The search reads many places, and the beacon, the plants and the start all ask for it.
        _shore = new(() => FindShores().Cast<PlanetVector?>().FirstOrDefault());
        if (HasSea)
        {
            var ground = GroundOf(world);
            if (wrecks)
                Crashes = WreckCrash.Find(new(worldId, seed, world));
            if (Crashes.IsEmpty)
            {
                Descriptor = Describe(PlanetDensityField.DepositGeneratorVersion, ground.ParameterSha256);
                Field = PlanetTerrainGenerator.CreateLandscape(Descriptor, ground);
            }
            else
            {
                var shaped = new PlanetShapeRecipe(ground, Crashes.SelectMany(static (crash, index) => crash.Shapes((uint)index * 2, SummitSeaRadiusMeters)));
                Descriptor = Describe(shaped.GeneratorVersion, shaped.ParameterSha256);
                Field = PlanetTerrainGenerator.CreateLandscape(Descriptor, shaped);
                _wrecks = new(Crashes, SummitSeaRadiusMeters);
            }
            Climate = new(seed, SummitSeaRadiusMeters, place => Field.SampleLandscape(Descriptor.SampleAt(place).Vertex).Inland, FindLakes, HasHighMountains);
            return;
        }
        if (world != ReferenceWorld.FarHorizon || wrecks)
            throw new ArgumentOutOfRangeException(nameof(world));
        Descriptor = new(worldId, PlanetId, seed, PlanetDensityField.GeneratorVersion,
            PlanetDensityField.TerrainSchemaVersion, MaterialCatalogVersion, Recipe.ParameterSha256, RadiusMeters);
        Field = new PlanetDensityField(Descriptor, Recipe);

        PlanetDescriptor Describe(uint generator, string recipe) => new(worldId, SummitSeaId, seed, generator,
            PlanetDensityField.TerrainSchemaVersion, MaterialCatalogVersion, recipe, SummitSeaRadiusMeters);
    }

    private readonly WreckMap? _wrecks;

    /// <summary>The crashes whose craters are part of this ground.</summary>
    public ImmutableArray<WreckCrash> Crashes { get; } = [];

    /// <summary>Whether an impact is so close that no game begins and no outpost stands here.</summary>
    public bool IsNearCrash(PlanetVector place) => _wrecks?.Find(place) is not null;

    /// <summary>Place in <see cref="Crashes"/> of the crash that is as close, or -1.</summary>
    internal int FindCrash(PlanetVector place) => _wrecks?.FindIndex(place) ?? -1;

    /// <summary>How much fire and impact of a crash left at a place, from 0 to 1.</summary>
    public double Scorch(PlanetVector place) => _wrecks?.Find(place) is { } crash ? crash.Scorch(place, Descriptor.RadiusMeters) : 0;

    private readonly Lazy<PlanetVector?> _shore;

    /// <summary>Whether the ground holds ember ore and coal that a player can mine.</summary>
    public bool HasDeposits => Field.Deposits is not null;

    /// <summary>Whether a saved change of the ground can hold this material.</summary>
    public bool SupportsMaterial(ushort material) => (ReferenceTerrainMaterial)material is ReferenceTerrainMaterial.Basalt or
        ReferenceTerrainMaterial.OchreStone || HasDeposits && IsDeposit(material);

    /// <summary>Whether this ground is mined into the inventory as ore or coal.</summary>
    public static bool IsDeposit(ushort material) => (ReferenceTerrainMaterial)material is ReferenceTerrainMaterial.EmberOre or ReferenceTerrainMaterial.Coal;

    public PlanetDescriptor Descriptor { get; }
    public PlanetDensityField Field { get; }

    /// <summary>Bounded candidate search on the positive-Y face. A host must confirm collision coverage before spawning.
    /// The first places keep their order, because the start of a world follows from its seed. Places after them only
    /// appear on level ground, so that a host does not load terrain that <see cref="TryConfirmSpawn"/> refuses.</summary>
    public IEnumerable<PlanetVector> FindSpawnCandidates() => HasSea ? FindStarts() : FindFlatPlaces();

    private IEnumerable<PlanetVector> FindFlatPlaces()
    {
        foreach (var (x, z) in SearchOrder)
            if (FindStart(x, z) is { } candidate)
                yield return candidate;
        foreach (var (x, z) in WideSearchOrder)
            if (FindStart(x, z) is { } candidate && IsLevel(candidate))
                yield return candidate;
    }

    /// <summary>The first candidate whose generated ground is level enough for <see cref="TryConfirmSpawn"/>. It needs no
    /// published terrain and is a guide only: few seeds start at a later candidate, so a host must not spawn here.</summary>
    public PlanetVector? PredictSpawn() => HasSea ? _shore.Value : PredictFlatPlace();

    private PlanetVector? PredictFlatPlace()
    {
        PlanetVector? first = null;
        foreach (var candidate in FindSpawnCandidates())
        {
            first ??= candidate;
            if (IsLevel(candidate))
                return candidate;
        }
        return first;
    }

    private bool IsLevel(PlanetVector candidate)
    {
        for (var z = -2; z <= 2; z += 2)
        for (var x = -2; x <= 2; x += 2)
            if (FindSurface((int)candidate.X + x, (int)candidate.Z + z) is not { } height ||
                Math.Abs(height - candidate.Y) > MaximumFootprintStep)
                return false;
        return true;
    }

    /// <summary>The generated surface at one place on the positive-Y face, as a candidate for <see cref="TryConfirmSpawn"/>.
    /// Farther out the ground leans too much for its upright footprint checks.</summary>
    public PlanetVector? FindStart(int x, int z)
    {
        if (HasSea || Math.Abs((long)x) > MaximumStartOffset || Math.Abs((long)z) > MaximumStartOffset)
            return null;
        return FindSurface(x, z) is { } height ? new PlanetVector(x, height, z) : null;
    }

    /// <summary>
    /// Confirms the spawn and landing footprint against the coordinator's published collision.
    /// Use the coordinator for this planet's initial terrain and revalidate the returned terrain at spawn publication.
    /// </summary>
    /// <param name="viewpoint">Accepts any climate and a place close to trees or water, for <see cref="FindViewpoint"/>.
    /// The ground still has to be level and open to the sky.</param>
    public bool TryConfirmSpawn(VolumeStreamingCoordinator coordinator, PlanetVector candidate, out ReferenceSpawn spawn, bool viewpoint = false)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        spawn = default;
        using var terrain = coordinator.TryRead();
        if (terrain is null || terrain.EditLineage is { } lineage &&
            (lineage != Descriptor || terrain.EditOverlayBytes != 8) || !(viewpoint && HasSea ? IsViewpoint(candidate) : IsStart(candidate)))
            return false;
        var key = Descriptor.SampleAt(candidate);
        if (!terrain.TryReadDensity(key, out var density) || density != Field.SampleDensity(key))
            return false;
        var (up, east, north) = Axes(candidate);

        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[4];
        Span<double> heights = stackalloc double[9];
        var index = 0;
        // Nine points across a 4 m by 4 m footprint, with an unobstructed approach from 12 m above.
        for (var z = -2; z <= 2; z += 2)
        for (var x = -2; x <= 2; x += 2)
        {
            var place = Move(Move(candidate, east, x), north, z);
            var result = terrain.Raycast(Move(place, up, 12), Move(place, up, -2), hits);
            if (result.Status != VolumeQueryStatus.Contact || result.Count != 1 || Dot(hits[0].Normal, up) < 0.94)
                return false;
            heights[index++] = Dot(hits[0].Position, up);
        }

        var center = heights[4];
        foreach (var height in heights)
            if (Math.Abs(height - center) > MaximumFootprintStep)
                return false;

        var ground = HasSea ? Move(candidate, up, center - Dot(candidate, up)) : candidate with { Y = center };
        if (terrain.Sweep(new VolumeCapsule(Move(ground, up, 0.8), Move(ground, up, 2.0), 0.5), Move(default, up, 8)).Status !=
            VolumeQueryStatus.Clear)
            return false;

        spawn = new ReferenceSpawn(Move(ground, up, 0.3), terrain.Info);
        return true;
    }

    private bool IsStart(PlanetVector candidate) => HasSea ? IsShore(candidate) : Math.Abs(candidate.X) <= MaximumStartOffset &&
        Math.Abs(candidate.Z) <= MaximumStartOffset && FindStart((int)candidate.X, (int)candidate.Z) == candidate;

    // Far Horizon starts beside its positive Y axis and checks upright. Elsewhere upwards is away from the centre.
    private (PlanetVector Up, PlanetVector East, PlanetVector North) Axes(PlanetVector place)
    {
        if (!HasSea)
            return (new(0, 1, 0), new(1, 0, 0), new(0, 0, 1));
        var up = Move(default, place, 1 / Math.Sqrt(Dot(place, place)));
        // Starts are far from the poles, which lie on the X axis.
        var along = new PlanetVector(0, -up.Z, up.Y);
        var east = Move(default, along, 1 / Math.Sqrt(Dot(along, along)));
        return (up, east, new(east.Y * up.Z - east.Z * up.Y, east.Z * up.X - east.X * up.Z, east.X * up.Y - east.Y * up.X));
    }

    private static PlanetVector Move(PlanetVector place, PlanetVector direction, double distance) =>
        new(place.X + direction.X * distance, place.Y + direction.Y * distance, place.Z + direction.Z * distance);

    private static double Dot(PlanetVector a, PlanetVector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private double? FindSurface(int x, int z)
    {
        // The sphere falls away from the pole. Close to it this is exactly the radius.
        var level = (int)Math.Round(Math.Sqrt((double)RadiusMeters * RadiusMeters - (double)x * x - (double)z * z));
        var above = Field.SampleDensity(new LatticeCoordinate(x, level + 64, z));
        if (above < 0)
            return null;
        for (var y = level + 63; y >= level - 48; y--)
        {
            var density = Field.SampleDensity(new LatticeCoordinate(x, y, z));
            if (density < 0)
                return y + (double)-density / (above - density);
            above = density;
        }
        return null;
    }
}
