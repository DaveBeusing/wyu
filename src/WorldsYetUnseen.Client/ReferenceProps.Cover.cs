using System.Numerics;
using System.Runtime.InteropServices;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

// Low growth between the plants near the player. It takes the ordinals after the candidates
// of a cell, so places, collision and hills of the other props stay as they are.
internal sealed partial class ReferenceProps
{
    private const int CoverColumns = 4, DetailColumns = 3;
    // Patches of the cover and small things between them.
    private const int SoftPlaces = ReferenceCover.Places + ReferenceDetail.Places;
    // The next terrain window comes before the player has walked the difference, so the edge is never in view.
    private const double CoverReachMeters = ReferenceFoliage.CoverRange + 18;
    // Cells of a disk of that radius, and those on its rim.
    internal const int CoverCellCapacity = 220;
    // Half the width of a patch. Its blades may touch a wall but not grow through a floor.
    private const double CoverBuildingMeters = 1.1;
    // Reeds against tall grass.
    private const float ReedSize = 1.6f;
    // Cover stays away where the ground is this far from the generated one, as in a fresh pit.
    private const double CoverDugMeters = .6;
    private const float PaleGroundShare = .45f;
    internal static readonly int FirstCoverModel = (int)ReferencePlant.None;
    internal static readonly int FirstDetailModel = FirstCoverModel + (int)ReferenceCoverKind.Reeds;

    private readonly ReferenceCover _cover = new(planet.Descriptor.Seed, planet.Descriptor.RadiusMeters);
    private readonly ReferenceDetail _detail = new(planet.Descriptor.Seed, planet.Descriptor.RadiusMeters);
    // Complete samples of the cells that carry cover, so that a removed block brings it back.
    private readonly Dictionary<PropCellKey, Cell> _soft = [];
    // The cells whose plants changed with the buildings and are not drawn that way yet.
    private readonly HashSet<PropCellKey> _rebuilt = [];
    private readonly List<ConstructionBox> _nearBoxes = [];
    private ConstructionState _coverBuildings = ConstructionState.Empty;
    // In the order of the blocks.
    private ConstructionBox[] _coverBoxes = [];
    // A sphere around each run of boxes. Blocks that follow each other mostly stand together.
    private const int BoundedBoxes = 32;
    private (PlanetVector Center, double Radius)[] _coverBounds = [];
    // Middle, half height and radius of the crowns of size 1 that are wider than a spruce.
    private static readonly Vector3 RoundCrown = new(2.75f, 1.55f, 1.50f), FlatCrown = new(4.15f, .75f, 3.15f);

    // Scripted runs of Far Horizon keep its four old models, so their draws and hashes stay comparable.
    private bool GrowsCover => plants || planet.Climate is not null;

    /// <summary>Whether worlds with these plants grow ground cover.</summary>
    internal bool Cover { get; init; } = true;
    /// <summary>The buildings that keep soft plants away.</summary>
    internal Func<ConstructionState?> Buildings { get; init; } = static () => null;

    private int CellPlaces => GrowsCover ? Candidates + SoftPlaces : Candidates;
    private int CoverCapacity => GrowsCover ? CoverCellCapacity * SoftPlaces : 0;

    private HashSet<PropCellKey>? CoveredCells(ReadOnlySpan<PropCellKey> coverage, PlanetVector position)
    {
        if (!GrowsCover || !Cover)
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
        var climate = planet.Climate;
        var radius = planet.Descriptor.RadiusMeters;
        for (var index = 0; index < SoftPlaces; index++)
        {
            var ordinal = (uint)(Candidates + index);
            var hash = Hash(key, ordinal);
            var (place, columns, places) = index < ReferenceCover.Places ? (index, CoverColumns, ReferenceCover.Places)
                : (index - ReferenceCover.Places, DetailColumns, ReferenceDetail.Places);
            var u = (key.X + (place % columns + .1 + (hash & 255) / 320d) / columns) * CellSize;
            var v = (key.Y + (place / columns + .1 + (hash >> 8 & 255) / 320d) / (places / columns)) * CellSize;
            if (!TrySurface(key, u, v, out var surface))
                continue;
            var up = Unit(surface);
            // The ray finds the ground, so the quick height is enough.
            var elevation = climate is null ? ExpectedElevation(surface) : planet.DistantHeight(surface);
            var ray = lease.Raycast(Scale(up, radius + elevation + SampleReach), Scale(up, radius + elevation - SampleReach), hits);
            if (ray.Status != VolumeQueryStatus.Contact || StaysClear(hits[0].Position))
                continue;
            var (foot, ground) = (hits[0].Position, hits[0].Normal);
            // The quick height is close enough for nearly all places. Only the others pay for the exact one.
            var found = Length(foot) - radius;
            if (Math.Abs(found - elevation) > CoverDugMeters / 2 && Math.Abs(found - ExpectedElevation(foot)) > CoverDugMeters)
                continue;
            var water = climate?.WaterLevel(up) ?? found - ReferencePlants.InlandMeters;
            var sample = _biomes.Climate(foot);
            var (height, lake, level) = (found - water, climate is not null && water > 0, Dot(up, ground));
            var size = (.8f + (hash >> 16 & 255) / 640f) * Growth(up);
            int model;
            uint tint;
            if (index < ReferenceCover.Places)
            {
                var kind = _cover.Choose(sample, up, height, lake, level, hash);
                if (kind == ReferenceCoverKind.None)
                    continue;
                (model, tint) = (CoverModel(kind), CoverTint(kind, sample, foot, ground, hash));
                if (kind == ReferenceCoverKind.Reeds)
                    size *= ReedSize;
            }
            else
            {
                var kind = _detail.Choose(sample, up, height, lake, level, hash);
                if (kind == ReferenceDetailKind.None)
                    continue;
                (model, tint) = (FirstDetailModel + (int)kind, ReferenceFoliage.DetailTint(kind, sample, GroundColor(foot, ground), height < ReferencePlants.ShoreMeters, hash));
            }
            if (placements.Count == 0)
                origin = foot;
            supports.Add(planet.Descriptor.SampleAt(foot).Vertex);
            placements.Add(Place(ordinal, model, size, hash, up, foot, origin, ground) with { Tint = tint });
        }
    }

    /// <summary>Model and color of a plant that grows on an old building, or null where this world has none.</summary>
    internal (int Model, uint Tint)? Plant(ReferenceCoverKind kind, PlanetVector foot, ulong hash) => !GrowsCover || !Cover ? null :
        (CoverModel(kind), CoverTint(kind, _biomes.Climate(foot), foot, Unit(foot), hash));

    private static int CoverModel(ReferenceCoverKind kind) =>
        FirstCoverModel + (int)(kind == ReferenceCoverKind.Reeds ? ReferenceCoverKind.TallGrass : kind);

    private uint CoverTint(ReferenceCoverKind kind, in ClimateSample climate, PlanetVector foot, PlanetVector normal, ulong hash)
    {
        // The ground of Far Horizon is pale, and grass as pale looks like frost.
        return ReferenceFoliage.CoverTint(kind, climate, GroundColor(foot, normal), hash, planet.Climate is null ? PaleGroundShare : ReferenceFoliage.GroundShare);
    }

    private Vector3 GroundColor(PlanetVector foot, PlanetVector normal)
    {
        var ground = ReferenceFoliage.Read(_biomes.Color(foot, ProceduralGlobe.Float(normal), (ushort)ReferenceTerrainMaterial.Basalt));
        // With texture maps the ground is darker than its biome color.
        return texturedStones ? ground * OrbitTerrainMaterials.RockColor : ground;
    }

    // A new block hides the soft plants around it, a removed block brings them back.
    private void MakeRoom()
    {
        ReadBuildings();
        // A running placement holds the requests of its cells. Its result comes first.
        if (_rebuilt.Count == 0 || PlacementActive || _stream is not { } stream)
            return;
        foreach (var key in _rebuilt)
        {
            // A refused cell stays for the next frame.
            if (_soft.TryGetValue(key, out var cell))
            {
                var left = WithoutBuilt(cell);
                if (stream.TryRequest(key, Math.Max(1, left.Length), out var request) != PropCellResult.Accepted)
                    continue;
                if (stream.TryStage(request, new(cell.Origin.X, cell.Origin.Y, cell.Origin.Z), left, false) != PropCellResult.Accepted)
                {
                    stream.CompleteWorker(request);
                    continue;
                }
                StagedForProof?.Invoke(request, false);
            }
            _rebuilt.Remove(key);
        }
    }

    // Keeps the boxes of unchanged blocks and marks the cells beside the others.
    private void ReadBuildings()
    {
        var next = Buildings() ?? ConstructionState.Empty;
        if (!GrowsCover || ReferenceEquals(next, _coverBuildings))
            return;
        var (before, boxes) = (_coverBuildings, new ConstructionBox[next.Blocks.Length]);
        // Both lists are sorted by ID.
        var old = 0;
        for (var index = 0; index < boxes.Length; index++)
        {
            var block = next.Blocks[index];
            while (old < before.Blocks.Length && before.Blocks[old].Id < block.Id)
                MarkRebuilt(_coverBoxes[old++]);
            if (old < before.Blocks.Length && before.Blocks[old] == block && SameAnchor(before, next, block.AnchorId))
            {
                boxes[index] = _coverBoxes[old++];
                continue;
            }
            if (old < before.Blocks.Length && before.Blocks[old].Id == block.Id)
                MarkRebuilt(_coverBoxes[old++]);
            MarkRebuilt(boxes[index] = next.TryGetAnchor(block.AnchorId, out var anchor) ? block.Box(anchor)
                : throw new InvalidOperationException("A block has no anchor."));
        }
        while (old < before.Blocks.Length)
            MarkRebuilt(_coverBoxes[old++]);
        (_coverBuildings, _coverBoxes) = (next, boxes);
        _coverBounds = [.. boxes.Chunk(BoundedBoxes).Select(Bound)];

        static bool SameAnchor(ConstructionState before, ConstructionState next, uint id) =>
            before.Anchors == next.Anchors || before.TryGetAnchor(id, out var old) && next.TryGetAnchor(id, out var anchor) && old == anchor;
    }

    private static (PlanetVector Center, double Radius) Bound(ConstructionBox[] boxes)
    {
        var middle = default(PlanetVector);
        foreach (var box in boxes)
            middle = Add(middle, Scale(box.Center, 1d / boxes.Length));
        return (middle, boxes.Max(box => Length(Subtract(box.Center, middle)) + Reach(box)));
    }

    private static double Reach(in ConstructionBox box) => box.HalfExtent.X + box.HalfExtent.Y + box.HalfExtent.Z;

    private void MarkRebuilt(ConstructionBox box)
    {
        foreach (var (key, cell) in _soft)
            if (IsNear(cell, box.Center, Reach(box)) && !_rebuilt.Contains(key) && cell.Placements.Any(prop => !IsFree(cell, prop, [box])))
                _rebuilt.Add(key);
    }

    private PropPlacement[] WithoutBuilt(Cell cell)
    {
        // Most blocks of a large base are far from a cell.
        _nearBoxes.Clear();
        if (cell.SoftReach >= 0)
            for (var part = 0; part < _coverBounds.Length; part++)
                if (IsNear(cell, _coverBounds[part].Center, _coverBounds[part].Radius))
                    foreach (var box in _coverBoxes.AsSpan(part * BoundedBoxes, Math.Min(BoundedBoxes, _coverBoxes.Length - part * BoundedBoxes)))
                        if (IsNear(cell, box.Center, Reach(box)))
                            _nearBoxes.Add(box);
        return _nearBoxes.Count == 0 ? cell.Placements : BesideBoxes(cell, CollectionsMarshal.AsSpan(_nearBoxes));
    }

    // Soft plants make room for a building. A wide crown that a saved world did not have becomes the spruce again that stood there.
    private PropPlacement[] BesideBoxes(Cell cell, ReadOnlySpan<ConstructionBox> boxes)
    {
        var result = new List<PropPlacement>(cell.Placements.Length);
        foreach (var prop in cell.Placements)
            if (IsFree(cell, prop, boxes))
                result.Add(prop);
            else if (!IsSoft(prop.ModelIndex) && TryCandidate(cell.Request.Cell, prop.Ordinal, out var hash, out _))
                result.Add(prop with { ModelIndex = TreeModelIndex, Tint = PlantTint(TreeModelIndex, hash) });
        return [.. result];
    }

    // False only if the box cannot hide a plant of this cell.
    private static bool IsNear(Cell cell, PlanetVector center, double radius)
    {
        var away = Subtract(cell.Origin, center);
        var reach = cell.SoftReach + 2 * CoverBuildingMeters + radius;
        return cell.SoftReach >= 0 && Dot(away, away) < reach * reach;
    }

    // Distance from the origin of a cell to the farthest plant that changes beside a building, or -1 without one.
    private static double SoftReach(PropPlacement[] placements, bool crowns)
    {
        var reach = -1f;
        foreach (var prop in placements)
            if (IsSoft(prop.ModelIndex))
                reach = MathF.Max(reach, prop.Translation.Length());
            else if (crowns && Crown(prop.ModelIndex) is { } crown)
                reach = MathF.Max(reach, prop.Translation.Length() + (crown.X + crown.Y + crown.Z) * prop.Scale);
        return reach;
    }

    internal static Vector3? Crown(int model) => (ReferencePlant)model switch
    {
        ReferencePlant.Broadleaf => RoundCrown,
        ReferencePlant.Acacia => FlatCrown,
        _ => null,
    };

    internal static bool IsSoft(int model) => model is GrassModelIndex or (int)ReferencePlant.Fern or (int)ReferencePlant.Bush || model >= FirstCoverModel;

    private static bool IsFree(Cell cell, in PropPlacement prop, ReadOnlySpan<ConstructionBox> boxes)
    {
        var crown = cell.Crowns ? Crown(prop.ModelIndex) : null;
        if (!IsSoft(prop.ModelIndex) && crown is null)
            return true;
        var foot = Add(cell.Origin, new(prop.Translation.X, prop.Translation.Y, prop.Translation.Z));
        // A crown counts as an upright cylinder, a low plant as a ball.
        var up = crown is null ? default : Unit(foot);
        (double height, double radius) = crown is { } shape ? ((double)(shape.Y * prop.Scale), (double)(shape.Z * prop.Scale)) : (0d, CoverBuildingMeters);
        var middle = crown is { } tree ? Add(foot, Scale(up, tree.X * prop.Scale)) : foot;
        foreach (ref readonly var box in boxes)
        {
            var away = Subtract(middle, box.Center);
            var reach = height + 2 * radius + Reach(box);
            if (Dot(away, away) < reach * reach && !IsBeside(away, up, height, radius, box.XAxis, box.HalfExtent.X) &&
                !IsBeside(away, up, height, radius, box.YAxis, box.HalfExtent.Y) && !IsBeside(away, up, height, radius, box.ZAxis, box.HalfExtent.Z))
                return false;
        }
        return true;
    }

    private static bool IsBeside(PlanetVector away, PlanetVector up, double height, double radius, PlanetVector axis, double half)
    {
        var along = Dot(up, axis);
        return Math.Abs(Dot(away, axis)) >= half + height * Math.Abs(along) + radius * Math.Sqrt(Math.Max(0, 1 - along * along));
    }
}
