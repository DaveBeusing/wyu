using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public enum ReferenceTerrainMaterial : ushort
{
    Basalt = 1,
    OchreStone = 2,
}

public readonly record struct ReferenceSpawn(PlanetVector Foot, VolumePublicationInfo Terrain);

public sealed class ReferencePlanet
{
    public const string RecipeId = "wyu.reference-planet.v1";
    public const uint MaterialCatalogVersion = 1;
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

    public ReferencePlanet(Guid worldId, ulong seed)
    {
        Descriptor = new(worldId, PlanetId, seed, PlanetDensityField.GeneratorVersion,
            PlanetDensityField.TerrainSchemaVersion, MaterialCatalogVersion, Recipe.ParameterSha256, RadiusMeters);
        Field = new PlanetDensityField(Descriptor, Recipe);
    }

    public PlanetDescriptor Descriptor { get; }
    public PlanetDensityField Field { get; }

    /// <summary>Bounded candidate search on the positive-Y face. A host must confirm collision coverage before spawning.
    /// The first places keep their order, because the start of a world follows from its seed. Places after them only
    /// appear on level ground, so that a host does not load terrain that <see cref="TryConfirmSpawn"/> refuses.</summary>
    public IEnumerable<PlanetVector> FindSpawnCandidates()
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
    public PlanetVector? PredictSpawn()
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
        if (Math.Abs((long)x) > MaximumStartOffset || Math.Abs((long)z) > MaximumStartOffset)
            return null;
        return FindSurface(x, z) is { } height ? new PlanetVector(x, height, z) : null;
    }

    /// <summary>
    /// Confirms the spawn and landing footprint against the coordinator's published collision.
    /// Use the coordinator for this planet's initial terrain and revalidate the returned terrain at spawn publication.
    /// </summary>
    public bool TryConfirmSpawn(VolumeStreamingCoordinator coordinator, PlanetVector candidate, out ReferenceSpawn spawn)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        spawn = default;
        using var terrain = coordinator.TryRead();
        if (terrain is null || terrain.EditLineage is { } lineage &&
            (lineage != Descriptor || terrain.EditOverlayBytes != 8) || !IsStart(candidate))
            return false;
        var key = Descriptor.SampleAt(candidate);
        if (!terrain.TryReadDensity(key, out var density) || density != Field.SampleDensity(key))
            return false;

        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[4];
        Span<double> heights = stackalloc double[9];
        var index = 0;
        // Nine points across a 4 m by 4 m footprint, with an unobstructed approach from 12 m above.
        for (var z = -2; z <= 2; z += 2)
        for (var x = -2; x <= 2; x += 2)
        {
            var px = candidate.X + x;
            var pz = candidate.Z + z;
            var result = terrain.Raycast(new(px, candidate.Y + 12, pz), new(px, candidate.Y - 2, pz), hits);
            if (result.Status != VolumeQueryStatus.Contact || result.Count != 1 || hits[0].Normal.Y < 0.94)
                return false;
            heights[index++] = hits[0].Position.Y;
        }

        var center = heights[4];
        foreach (var height in heights)
            if (Math.Abs(height - center) > MaximumFootprintStep)
                return false;

        var lower = new PlanetVector(candidate.X, center + 0.8, candidate.Z);
        var upper = new PlanetVector(candidate.X, center + 2.0, candidate.Z);
        if (terrain.Sweep(new VolumeCapsule(lower, upper, 0.5), new(0, 8, 0)).Status != VolumeQueryStatus.Clear)
            return false;

        spawn = new ReferenceSpawn(new PlanetVector(candidate.X, center + 0.3, candidate.Z), terrain.Info);
        return true;
    }

    private bool IsStart(PlanetVector candidate) => Math.Abs(candidate.X) <= MaximumStartOffset &&
        Math.Abs(candidate.Z) <= MaximumStartOffset && FindStart((int)candidate.X, (int)candidate.Z) == candidate;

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
