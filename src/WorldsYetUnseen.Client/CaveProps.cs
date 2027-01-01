using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Shows the dripstones and loose stones of a cave world on the prop stream of the buildings. A worker samples
/// the published ground. The game thread only stages finished cells and keeps them away from buildings.</summary>
internal sealed class CaveProps(CavePlanet cave)
{
    internal const int InstanceCapacity = 4096;
    // Rooms often enclose bare floor, so the stones keep this distance to every block.
    private const double BuildingDistance = 4;
    // Boulders end before the walking body reaches their center from the next cell.
    private const double SolidReach = 2;
    private const double SolidDepth = 0.4;
    internal static readonly bool EnabledUnlessOff = Environment.GetEnvironmentVariable("WYU_CAVE_STONES") != "off";
    private readonly CavePlacement _placement = new(cave);
    private readonly Dictionary<PropCellKey, List<CaveStone>> _stones = [];
    // Cells whose stones the renderer shows, or will show in one of the next frames.
    private readonly HashSet<PropCellKey> _shown = [];
    private readonly HashSet<PropCellKey> _stale = [];
    private D3D12PropCells? _stream;
    private VolumePublicationInfo _previous;
    private VolumeStreamingSelection? _selection;
    private PropCellKey[] _coverage = [];
    private Run? _running;
    private Work? _pending;
    private ConstructionState? _buildings;
    private ConstructionBox[] _boxes = [];

    /// <summary>The buildings of the player. The stones make room for them.</summary>
    internal Func<ConstructionState?> Buildings { get; set; } = static () => null;
    /// <summary>Stones show a texture. It needs a device with the textures of <see cref="ReferenceGround"/>.</summary>
    internal bool ShowsSurfaces { get; init; }
    internal ReadOnlySpan<D3D12PropAsset> RenderAssets => ShowsSurfaces ? CaveStones.Textured : CaveStones.Assets;
    internal int Failed { get; private set; }
    /// <summary>Lets a proof without a renderer see how many stones a cell received.</summary>
    internal Action<PropCellKey, int>? StagedForProof { get; init; }
    internal bool Sampling => _running is not null || _pending is not null;
    internal IReadOnlyDictionary<PropCellKey, List<CaveStone>> Stones => _stones;
    internal ReadOnlySpan<PropCellKey> RenderCoverage => _coverage;
    internal bool HasPublished(VolumePublicationInfo publication) => _previous == publication;
    /// <summary>The ground is the same, so the stones stay visible until their cell is sampled again.</summary>
    internal bool CanCarry(VolumePublicationInfo publication) => _previous.TerrainRevision != 0 &&
        _previous.TerrainRevision == publication.TerrainRevision && _previous.View.RendererEpoch == publication.View.RendererEpoch;

    internal void UseAttachedStream(D3D12PropCells stream)
    {
        _stream = stream;
        _previous = default;
        _selection = null;
        _coverage = [];
        _stones.Clear();
        _shown.Clear();
        _stale.Clear();
        Supersede();
    }

    internal void Refresh(VolumeStreamingCoordinator terrain, VolumePublicationInfo publication,
        VolumeStreamingSelection selection, PlanetVector position, VolumeBrushIntent? edit, CancellationToken token)
    {
        if (_stream is not { } stream)
            return;
        Supersede();
        var coverage = _placement.Cover(position).ToArray();
        var carried = CanCarry(publication);
        // One edit changes the ground only around its brush.
        var local = edit is not null && _previous.View.RendererEpoch == publication.View.RendererEpoch &&
            publication.TerrainRevision == _previous.TerrainRevision + 1 && ReferenceProps.SameCollisionCut(_selection, selection);
        HashSet<PropCellKey>? invalidated = null;
        var wanted = new List<PropCellKey>();
        foreach (var key in coverage)
            if (!local || !_stones.ContainsKey(key) || _stale.Contains(key) || CavePlacement.Affects(cave.Descriptor, key, edit!.Value))
                wanted.Add(key);
        if (!carried)
            invalidated = [.. wanted];
        stream.Publish(new(terrain.WorldIdentity, publication.View.RendererEpoch, publication.TerrainRevision, publication.Generation),
            coverage, invalidated);
        var covered = coverage.ToHashSet();
        foreach (var key in _stones.Keys.Where(key => !covered.Contains(key)).ToArray())
            _stones.Remove(key);
        _shown.RemoveWhere(key => !covered.Contains(key) || invalidated?.Contains(key) == true);
        _stale.Clear();
        _stale.UnionWith(wanted);
        (_coverage, _previous, _selection) = (coverage, publication, selection);
        _pending = new(terrain, publication, wanted, token);
        Pump();
    }

    internal void Pump()
    {
        if (_running is { } run)
        {
            if (!run.Result.IsCompleted)
                return;
            Finish(run);
        }
        if (_pending is { } work)
        {
            _pending = null;
            var cancel = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
            _running = new(work, cancel, Task.Run(() =>
            {
                using var lease = work.Terrain.TryRead();
                return lease is null || lease.Info != work.Publication ? null :
                    _placement.Sample(lease, work.Cells, cancel.Token);
            }, cancel.Token));
        }
        MakeRoom();
    }

    internal async Task StopAsync()
    {
        Supersede();
        if (_running is { } run)
        {
            await ((Task)run.Result).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            Finish(run);
        }
    }

    /// <summary>The boulders next to the player, or null if there is none. Smaller stones and dripstones stay passable,
    /// so they never close a narrow cave.</summary>
    internal SolidProps? FindSolid(PlanetVector foot)
    {
        List<ConstructionBox>? near = null;
        foreach (var key in _shown)
            foreach (var stone in _stones[key])
                if (stone.Kind == CaveStones.Boulder && Length(Subtract(stone.Foot, foot)) < SolidReach && IsFree(stone))
                    (near ??= []).Add(SolidBox(stone));
        return near is null ? null : new([.. near]);
    }

    internal static ConstructionBox SolidBox(in CaveStone stone)
    {
        var (x, y) = (Axis(Vector3.UnitX, stone.Rotation), Axis(Vector3.UnitY, stone.Rotation));
        x = Unit(Subtract(x, Scale(y, Dot(x, y))));
        var z = new PlanetVector(x.Y * y.Z - x.Z * y.Y, x.Z * y.X - x.X * y.Z, x.X * y.Y - x.Y * y.X);
        var size = CaveStones.BoulderShape * stone.Scale;
        return new(Add(stone.Foot, Scale(y, (size.Y - SolidDepth) / 2)), x, y, z, new(size.X, (size.Y + SolidDepth) / 2, size.Z));

        static PlanetVector Axis(Vector3 axis, Quaternion rotation)
        {
            var turned = Vector3.Transform(axis, rotation);
            return Unit(new(turned.X, turned.Y, turned.Z));
        }
    }

    private void Finish(Run run)
    {
        _running = null;
        try
        {
            if (run.Result.GetAwaiter().GetResult() is not { } sample || run.Cancel.IsCancellationRequested || run.Work.Publication != _previous)
                return;
            ReadBuildings();
            foreach (var (key, stones) in sample)
            {
                _stones[key] = stones;
                _stale.Remove(key);
                Stage(key, stones);
            }
        }
        catch (OperationCanceledException) when (run.Cancel.IsCancellationRequested) { }
        catch (Exception)
        {
            // The caves stay playable without stones. Those on unconfirmed ground must not stay visible.
            Failed++;
            if (run.Work.Publication == _previous)
                foreach (var key in run.Work.Cells)
                {
                    _stream?.TryEvict(key);
                    _shown.Remove(key);
                }
        }
        finally { run.Cancel.Dispose(); }
    }

    private bool ReadBuildings()
    {
        var buildings = Buildings();
        if (ReferenceEquals(buildings, _buildings))
            return false;
        _buildings = buildings;
        _boxes = buildings is null ? [] : [.. buildings.BuildBoxes()];
        return true;
    }

    // A new block hides the stones around it, a removed block brings them back.
    private void MakeRoom()
    {
        var before = _boxes;
        if (!ReadBuildings())
            return;
        foreach (var key in _shown.ToArray())
        {
            var stones = _stones[key];
            if (stones.Any(stone => IsFree(stone, before) != IsFree(stone)))
                Stage(key, stones);
        }
    }

    private bool IsFree(in CaveStone stone) => IsFree(stone, _boxes);

    internal static bool IsFree(in CaveStone stone, ReadOnlySpan<ConstructionBox> buildings)
    {
        foreach (var box in buildings)
        {
            var away = Subtract(stone.Foot, box.Center);
            // Most blocks of a large base are far away and need no square root.
            if (Math.Abs(away.X) < BuildingDistance + box.HalfExtent.X + box.HalfExtent.Y + box.HalfExtent.Z &&
                Length(away) < BuildingDistance + Length(box.HalfExtent))
                return false;
        }
        return true;
    }

    private void Stage(PropCellKey key, List<CaveStone> stones)
    {
        if (_stream is not { } stream)
            return;
        var placements = new List<PropPlacement>(stones.Count);
        var origin = stones.Count == 0 ? default : stones[0].Foot;
        for (var index = 0; index < stones.Count; index++)
        {
            var stone = stones[index];
            if (!IsFree(stone))
                continue;
            var offset = Subtract(stone.Foot, origin);
            placements.Add(new((uint)index, stone.Kind, new((float)offset.X, (float)offset.Y, (float)offset.Z),
                stone.Rotation, stone.Scale, stone.Tint));
        }
        StagedForProof?.Invoke(key, placements.Count);
        var shown = _shown.Contains(key);
        // A cell that still waits for its upload refuses a second request, so the second attempt starts from an empty cell.
        for (var attempt = 0; attempt < 2 && placements.Count != 0; attempt++)
        {
            if (stream.TryRequest(key, placements.Count, out var request) == PropCellResult.Accepted)
            {
                if (stream.TryStage(request, new(origin.X, origin.Y, origin.Z), placements.ToArray(), fadeIn: !shown) == PropCellResult.Accepted)
                {
                    _shown.Add(key);
                    return;
                }
                stream.CompleteWorker(request);
            }
            stream.TryEvict(key);
        }
        if (shown)
            stream.TryEvict(key);
        // An empty cell counts as shown, so that it fills again when a block goes away.
        if (placements.Count == 0)
            _shown.Add(key);
        else
            _shown.Remove(key);
    }

    private void Supersede()
    {
        _pending = null;
        _running?.Cancel.Cancel();
    }

    private sealed record Work(VolumeStreamingCoordinator Terrain, VolumePublicationInfo Publication, List<PropCellKey> Cells,
        CancellationToken Token);

    private sealed record Run(Work Work, CancellationTokenSource Cancel, Task<Dictionary<PropCellKey, List<CaveStone>>?> Result);
}
