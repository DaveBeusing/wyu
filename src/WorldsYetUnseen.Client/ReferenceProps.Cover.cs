using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

// Low growth between the plants near the player, for worlds with a climate. It takes the ordinals after the candidates
// of a cell, so places, collision and hills of the other props stay as they are.
internal sealed partial class ReferenceProps
{
    private const int CoverColumns = 4, CoverRows = ReferenceCover.Places / CoverColumns;
    // The next terrain window comes before the player has walked the difference, so the edge is never in view.
    private const double CoverReachMeters = ReferenceFoliage.CoverRange + 18;
    // Cells of a disk of that radius, and those on its rim.
    internal const int CoverCellCapacity = 220;
    // Half the width of a patch. Its blades may touch a wall but not grow through a floor.
    private const double CoverBuildingMeters = 1.1;
    internal static readonly int FirstCoverModel = (int)ReferencePlant.None;

    private readonly ReferenceCover _cover = new(planet.Descriptor.Seed, planet.Descriptor.RadiusMeters);
    // Complete samples of the cells that carry cover, so that a removed block brings it back.
    private readonly Dictionary<PropCellKey, Cell> _soft = [];
    private ConstructionState? _coverBuildings;
    private ConstructionBox[] _coverBoxes = [];

    /// <summary>Whether worlds with a climate grow ground cover.</summary>
    internal bool Cover { get; init; } = true;
    /// <summary>The buildings that keep soft plants away.</summary>
    internal Func<ConstructionState?> Buildings { get; init; } = static () => null;

    private int CellPlaces => planet.Climate is null ? Candidates : Candidates + ReferenceCover.Places;
    private int CoverCapacity => planet.Climate is null ? 0 : CoverCellCapacity * ReferenceCover.Places;

    private HashSet<PropCellKey>? CoveredCells(ReadOnlySpan<PropCellKey> coverage, PlanetVector position)
    {
        if (planet.Climate is null || !Cover)
            return null;
        var here = Scale(Unit(position), planet.Descriptor.RadiusMeters);
        var result = new HashSet<PropCellKey>();
        // The coverage is sorted by distance.
        foreach (var key in coverage)
            if (result.Count < CoverCellCapacity && TryCellCenter(key, out var middle) && Length(Subtract(middle, here)) < CoverReachMeters)
                result.Add(key);
        return result;
    }

    private void SampleCover(VolumeStreamingLease lease, PropCellKey key, List<PropPlacement> placements, List<LatticeCoordinate> supports,
        ref PlanetVector origin, Span<VolumeRayHit> hits)
    {
        var climate = planet.Climate!;
        var radius = planet.Descriptor.RadiusMeters;
        for (var place = 0; place < ReferenceCover.Places; place++)
        {
            var ordinal = (uint)(Candidates + place);
            var hash = Hash(key, ordinal);
            var u = (key.X + (place % CoverColumns + .1 + (hash & 255) / 320d) / CoverColumns) * CellSize;
            var v = (key.Y + (place / CoverColumns + .1 + (hash >> 8 & 255) / 320d) / CoverRows) * CellSize;
            if (!TrySurface(key, u, v, out var surface))
                continue;
            var up = Unit(surface);
            // The ray finds the ground, so the quick height is enough.
            var elevation = planet.DistantHeight(surface);
            var ray = lease.Raycast(Scale(up, radius + elevation + SampleReach), Scale(up, radius + elevation - SampleReach), hits);
            if (ray.Status != VolumeQueryStatus.Contact || ClearsLandingPad(hits[0].Position))
                continue;
            var (foot, ground) = (hits[0].Position, hits[0].Normal);
            var water = climate.WaterLevel(up);
            var sample = climate.Evaluate(foot);
            var kind = _cover.Choose(sample, up, Length(foot) - radius - water, water > 0, Dot(up, ground), hash);
            if (kind == ReferenceCoverKind.None)
                continue;
            if (placements.Count == 0)
                origin = foot;
            supports.Add(planet.Descriptor.SampleAt(foot).Vertex);
            // A patch lies on the slope. Reeds stand upright in the water.
            placements.Add(Place(ordinal, FirstCoverModel + (int)kind, .8f + (hash >> 16 & 255) / 640f, hash, up, foot, origin,
                kind == ReferenceCoverKind.Reeds ? up : ground) with { Tint = CoverTint(kind, sample, foot, ground, hash) });
        }
    }

    private uint CoverTint(ReferenceCoverKind kind, in ClimateSample climate, PlanetVector foot, PlanetVector normal, ulong hash) =>
        ReferenceFoliage.CoverTint(kind, climate, _biomes.Color(foot, ProceduralGlobe.Float(normal), (ushort)ReferenceTerrainMaterial.Basalt), hash);

    // A new block hides the soft plants around it, a removed block brings them back.
    private void MakeRoom()
    {
        // A running placement holds the requests of its cells. Its result comes first.
        if (_soft.Count == 0 || PlacementActive || _stream is not { } stream)
            return;
        var before = _coverBoxes;
        if (!ReadBuildings())
            return;
        var refused = false;
        foreach (var (key, cell) in _soft)
        {
            if (!cell.Placements.Any(prop => IsFree(cell, prop, before) != IsFree(cell, prop, _coverBoxes)))
                continue;
            var left = WithoutBuilt(cell);
            if (stream.TryRequest(key, Math.Max(1, left.Length), out var request) != PropCellResult.Accepted)
            {
                refused = true;
                continue;
            }
            if (stream.TryStage(request, new(cell.Origin.X, cell.Origin.Y, cell.Origin.Z), left, false) == PropCellResult.Accepted)
                StagedForProof?.Invoke(request, false);
            else
            {
                stream.CompleteWorker(request);
                refused = true;
            }
        }
        // The next frame compares with the same boxes again.
        if (refused)
            (_coverBoxes, _coverBuildings) = (before, ConstructionState.Empty with { });
    }

    private bool ReadBuildings()
    {
        var buildings = Buildings();
        if (ReferenceEquals(buildings, _coverBuildings))
            return false;
        _coverBuildings = buildings;
        _coverBoxes = buildings is null ? [] : [.. buildings.BuildBoxes()];
        return true;
    }

    private PropPlacement[] WithoutBuilt(Cell cell) => _coverBoxes.Length == 0 || planet.Climate is null ? cell.Placements
        : [.. cell.Placements.Where(prop => IsFree(cell, prop, _coverBoxes))];

    internal static bool IsSoft(int model) => model is GrassModelIndex or (int)ReferencePlant.Fern || model >= FirstCoverModel;

    private static bool IsFree(Cell cell, in PropPlacement prop, ReadOnlySpan<ConstructionBox> buildings)
    {
        if (!IsSoft(prop.ModelIndex))
            return true;
        var foot = Add(cell.Origin, new(prop.Translation.X, prop.Translation.Y, prop.Translation.Z));
        foreach (var box in buildings)
        {
            var away = Subtract(foot, box.Center);
            if (Math.Abs(Dot(away, box.XAxis)) < box.HalfExtent.X + CoverBuildingMeters &&
                Math.Abs(Dot(away, box.YAxis)) < box.HalfExtent.Y + CoverBuildingMeters &&
                Math.Abs(Dot(away, box.ZAxis)) < box.HalfExtent.Z + CoverBuildingMeters)
                return false;
        }
        return true;
    }
}
