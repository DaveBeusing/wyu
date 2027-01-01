using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Versioned Far Horizon placement in a planet-centred lattice.</summary>
internal sealed partial class ReferenceProps(ReferencePlanet planet, bool orbitBoulder = false, bool observeBoulder = false, bool texturedStones = false,
    bool distant = false, bool shadows = false, bool plants = false)
{
    static ReferenceProps() { }
    private const uint Recipe = 1;
    private const int CellSize = 8;
    private const int Radius = 12;
    private const int CellCount = 128;
    private const int Candidates = 8;
    private const int GrassModelIndex = 0;
    private const int StoneModelIndex = 1;
    // The sampling ray reaches this far above and below the expected ground.
    private const double SampleReach = 7;
    private const double MinimumSlope = 0.75;
    internal const int RenderCellCapacity = CellCount;
    internal const int RenderInstancesPerCell = Candidates;
    private static readonly Lazy<D3D12PropAsset> Spruce = new(static () => new(new(3, 3, 4.5f, 128, 22, 28), ReferenceFoliage.Tree(0), ReferenceFoliage.Tree(1)));
    private static readonly Lazy<D3D12PropAsset[]> Assets = new(CreateAssets);
    private static readonly Lazy<D3D12PropAsset[]> OrbitAssets = new(() => CreateOrbitAssets(false));
    private static readonly Lazy<D3D12PropAsset[]> UvOrbitAssets = new(() => CreateOrbitAssets(true));
    private static readonly Lazy<D3D12PropAsset[]> StoneAssets = new(() =>
        [Assets.Value[0], ReferenceStones.Boulder, TreeUvMaterials.Enabled ? ReferenceFoliage.TexturedTree : Assets.Value[2], ReferenceStones.ScreeAsset]);
    private readonly D3D12PropAsset[] _assets = SelectAssets(orbitBoulder, texturedStones, distant, plants || planet.Climate is not null, shadows);
    private D3D12PropAsset[]? _rendered;
    internal static ReadOnlySpan<D3D12PropAsset> PlainStones => new[] { Assets.Value[StoneModelIndex], Assets.Value[3] };
    internal static D3D12PropAsset PlainTree => Spruce.Value;
    private readonly ReferenceBiomes _biomes = new(planet);
    private readonly ReferenceGroves _groves = new(planet.Descriptor.Seed, planet.Descriptor.RadiusMeters);
    private readonly Dictionary<PropCellKey, LatticeCoordinate[]> _supports = [];
    private readonly Dictionary<PropCellKey, PlanetVector>? _observedBoulders = orbitBoulder && observeBoulder ? [] : null;
    private D3D12PropCells? _stream;
    private VolumePublicationInfo _previous;
    private VolumeStreamingSelection? _selection;
    private PlacementWork? _pending;
    private PlacementRun? _running;
    private PropReveal? _reveal;
    private int _revealNear;
    private PropCellKey[] _renderCoverage = [];
    internal Task? PlacementGateForSmoke { get; set; }
    /// <summary>Lets a proof without a renderer install what a frame would install.</summary>
    internal Action<PropCellRequest, bool>? StagedForProof { get; set; }
    internal TimeProvider Clock { get; init; } = TimeProvider.System;
    /// <summary>A placement is sampled, or its cells are still being shown.</summary>
    internal bool PlacementActive => _running is not null;
    internal int Failed { get; private set; }

    internal int CoverageCount { get; private set; }
    /// <summary>Cells hidden by the last publication, or null if it hid none.</summary>
    internal IReadOnlySet<PropCellKey>? Hidden { get; private set; }
    internal int Staged { get; private set; }
    internal int Retired { get; private set; }
    internal D3D12PropStatistics Read() => _stream?.ReadStatistics() ?? default;
    /// <summary>The models as the renderer gets them, alone or beside the building blocks.</summary>
    internal ReadOnlySpan<D3D12PropAsset> RenderAssets => _rendered ??= SelectRendered();
    internal ReadOnlySpan<PropCellKey> RenderCoverage => _renderCoverage;
    internal ulong RenderSeed => planet.Descriptor.Seed;
    /// <summary>The same terrain revision in the same renderer. Placed props stay visible until their cell is placed again.</summary>
    internal bool CanCarry(VolumePublicationInfo publication) => _previous.TerrainRevision != 0 &&
        _previous.TerrainRevision == publication.TerrainRevision && _previous.View.RendererEpoch == publication.View.RendererEpoch;
    internal bool HasPublished(VolumePublicationInfo publication) => _previous == publication;

    /// <summary>Stones and wood show a texture of their own. It needs a device with the textures of <see cref="ReferenceGround"/>.</summary>
    internal bool ShowsSurfaces { get; init; }
    /// <summary>Leaves and needles have their outline. Needs <see cref="ShowsSurfaces"/>.</summary>
    internal bool ShowsLeaves { get; init; }

    private D3D12PropAsset[] SelectRendered()
    {
        var assets = ShowsSurfaces ? ReferenceSurfaces.Apply(_assets, ShowsLeaves) : _assets;
        return BlendsModels && Fade.IsEnabled ? WithBlends(assets, BlendsCover) : assets;
    }

    /// <summary>Near and far models blend where they change. Only props that appear softly can.</summary>
    internal bool BlendsModels { get; init; }

    /// <summary>Ground cover blends too. Its thin blades need <see cref="ImageEffects.SteadyDetail"/>: without it the pattern of
    /// the blend is less steady than the change at once.</summary>
    internal bool BlendsCover { get; init; }

    // The renderer blends at most 256 instances in one frame. ReferenceStonesVerification counts how many the worlds need.
    private static D3D12PropAsset[] WithBlends(D3D12PropAsset[] assets, bool cover) =>
        [.. assets.Select((asset, index) => index >= FirstCoverModel && !cover || asset.Transparent ? asset : asset with { BlendsMeshes = true })];

    internal void Attach(D3D12Renderer renderer)
    {
        var stream = new D3D12PropCells(new(CellCapacity, CellCapacity, InstanceCapacity, InstanceCapacity, 2 * _assets.Length),
            InstancesPerCell, planet.Descriptor.Seed, Recipe, RenderAssets, Fade);
        renderer.AttachPropCells(stream);
        UseAttachedStream(stream);
    }

    internal void UseAttachedStream(D3D12PropCells stream)
    {
        _stream = stream;
        _previous = default;
        _selection = null;
        _renderCoverage = [];
        _reveal = null;
        Supersede();
        _supports.Clear();
        _soft.Clear();
        _rebuilt.Clear();
        _observedBoulders?.Clear();
        ForgetShown();
        _distantStaged.Clear();
        _distantVersion++;
        _distantUnconfirmed.Clear();
        _distantAdditions.Clear();
        _distantChanges.Clear();
        (_revealNear, _distantRevealed) = (0, 0);
    }

    internal void Refresh(VolumeStreamingCoordinator terrain, VolumePublicationInfo publication,
        VolumeStreamingSelection selection, PlanetVector position, VolumeBrushIntent? edit, CancellationToken token,
        bool gradual = false)
    {
        if (_stream is not { } stream)
            return;
        // A later publication of the same landing continues the running reveal.
        if (gradual && _reveal is null)
        {
            _reveal = new(Clock);
            ForgetShown();
        }
        if (_previous.View.RendererEpoch != publication.View.RendererEpoch)
            ForgetShown();

        QualificationReset();
        Supersede();
        // Cells on the hills never belong to an edit: they stand outside the terrain window.
        var held = new List<PropCellKey>();
        var cells = distant ? DistantCoverage(position, selection, publication, held) : Coverage(position);
        var carried = CanCarry(publication);
        var coverage = cells.ToArray();
        LeaveNear(coverage);
        // A coverage change can change collision detail, so every cell is sampled again. The ground itself is the same
        // within one revision: the old placement stays visible until the renderer replaces it.
        var sameCut = SameCollisionCut(_selection, selection);
        var canReuse = edit.HasValue && _previous.View.RendererEpoch == publication.View.RendererEpoch &&
            publication.TerrainRevision == _previous.TerrainRevision + 1 && sameCut;
        HashSet<PropCellKey>? invalidated = null;
        if (canReuse)
        {
            var change = edit!.Value;
            invalidated = [];
            foreach (var key in coverage)
                // A visible cell whose new sample is still pending has no known support.
                if (!_supports.TryGetValue(key, out var supports) || supports.Any(point => Affects(point, change)))
                    invalidated.Add(key);
        }
        else if (!carried)
            invalidated = new(coverage);
        PropCellKey[] published = held.Count == 0 ? coverage : [.. coverage, .. held];
        stream.Publish(new(terrain.WorldIdentity, publication.View.RendererEpoch, publication.TerrainRevision, publication.Generation),
            published, invalidated);
        _renderCoverage = published;
        Hidden = invalidated;
        var next = new Dictionary<PropCellKey, LatticeCoordinate[]>();
        var wanted = new List<PropCellKey>(coverage.Length);
        foreach (var key in coverage)
        {
            if (canReuse && invalidated is not null && !invalidated.Contains(key) && _supports.TryGetValue(key, out var prior))
                next.Add(key, prior);
            else
                wanted.Add(key);
        }
        CoverageCount = coverage.Length;
        Retired += _supports.Keys.Count(key => !coverage.Contains(key) || !carried && !next.ContainsKey(key));
        if (_observedBoulders is { } observed)
            foreach (var key in observed.Keys)
                if (!next.ContainsKey(key))
                    observed.Remove(key);
        _supports.Clear();
        foreach (var (key, supports) in next)
            _supports.Add(key, supports);
        foreach (var key in _soft.Keys)
            if (!next.ContainsKey(key))
                _soft.Remove(key);
        _previous = publication;
        _selection = selection;
        _pending = new(terrain, stream, publication, wanted, CoveredCells(coverage, position), PlacementGateForSmoke, token);
        Pump();
    }

    internal void Pump()
    {
        PumpPlacement();
        MakeRoom();
        StageDistant();
        if (_distantAdditions.Count == 0)
            _leavingNear.Clear();
        ReportPeakDraws();
        // The reveal of a landing ends when near ground and hills stand.
        if (_running is null && _pending is null && _distantAdditions.Count == 0)
        {
            _reveal = null;
            (_revealNear, _distantRevealed) = (0, 0);
        }
    }

    private void PumpPlacement()
    {
        if (_running is { } run)
        {
            if (!run.Result.IsCompleted)
                return;
            Finish(run);
            if (_running is not null)
                return;
        }

        if (_pending is not { } work)
            return;
        _pending = null;
        var requests = new List<PropCellRequest>(work.Cells.Count);
        foreach (var key in work.Cells)
            if (work.Stream.TryRequest(key, CellPlaces, out var request) == PropCellResult.Accepted)
                requests.Add(request);
        if (requests.Count == 0)
            return;

        var cancel = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
        var timing = BeginPlacementTiming(requests, work.Gate is not null);
        var result = Task.Run(async () =>
        {
            timing?.WorkerStarted();
            try
            {
                if (work.Gate is { } gate)
                {
                    timing?.GateStarted();
                    try { await gate.WaitAsync(cancel.Token).ConfigureAwait(false); }
                    finally { timing?.GateFinished(); }
                }
                timing?.SampleStarted();
                try { return Sample(work.Terrain, work.Publication, requests, work.Covered, cancel.Token); }
                finally { timing?.SampleFinished(); }
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                timing?.SetOutcome("Cancelled");
                throw;
            }
            catch
            {
                timing?.SetOutcome("Failed");
                throw;
            }
            finally { timing?.WorkerFinished(); }
        }, cancel.Token);
        _running = new(work, requests, cancel, result, timing);
    }

    // Stage the cells that are due. The run stays active, with its reservations, until none is left.
    private void Finish(PlacementRun run)
    {
        _running = null;
        try
        {
            var sample = run.Result.GetAwaiter().GetResult();
            if (run.Cancel.IsCancellationRequested || run.Work.Publication != _previous ||
                run.Work.Stream != _stream || sample.Count == 0)
                return;
            _revealNear = sample.Count;
            ReadBuildings();
            var due = _reveal is { } reveal
                ? Math.Min(sample.Count, reveal.Due(sample.Count + _distantRevealed + _distantAdditions.Count))
                : sample.Count;
            while (run.Handled < due)
            {
                var cell = sample[run.Handled++];
                var fadeIn = FadesInNear(cell.Request.Cell);
                if (run.Work.Stream.TryStage(cell.Request, new(cell.Origin.X, cell.Origin.Y, cell.Origin.Z), WithoutBuilt(cell), fadeIn)
                    != PropCellResult.Accepted)
                    continue;
                ShowNear(cell.Request.Cell, cell.Placements.Length != 0);
                StagedForProof?.Invoke(cell.Request, fadeIn);
                if (cell.Placements.Length == 0)
                    continue;
                QualificationRecord(cell);
                _supports[cell.Request.Cell] = cell.Supports;
                if (GrowsCover)
                {
                    _soft[cell.Request.Cell] = cell;
                    _rebuilt.Remove(cell.Request.Cell);
                }
                if (_observedBoulders is { } observed)
                    foreach (var placement in cell.Placements)
                        if (_assets[placement.ModelIndex].Model.Model == OrbitDemoPreset.BoulderModel)
                        {
                            var offset = placement.Translation;
                            var foot = Add(cell.Origin, new(offset.X, offset.Y, offset.Z));
                            observed[cell.Request.Cell] = Add(foot, Scale(Unit(foot), 0.45));
                            break;
                        }
                Staged++;
            }
            if (run.Handled < sample.Count)
                _running = run;
        }
        catch (OperationCanceledException) when (run.Cancel.IsCancellationRequested) { }
        catch (Exception)
        {
            Failed++;
            // Without a new sample, a carried placement has no confirmed support.
            if (run.Work.Publication == _previous && run.Work.Stream == _stream)
                foreach (var request in run.Requests)
                {
                    run.Work.Stream.TryEvict(request.Cell);
                    ShowNear(request.Cell, false);
                }
        }
        finally
        {
            if (_running is null)
            {
                // A cancelled Task.Run may never execute its delegate. Preserve missing
                // intervals rather than reporting zero worker or sampling durations.
                run.Timing?.FinishUnstarted(run.Result.IsCanceled ? "Cancelled" : "Failed");
                foreach (var request in run.Requests)
                    run.Work.Stream.CompleteWorker(request);
                run.Cancel.Dispose();
            }
        }
    }

    internal bool TryFindVisibleBoulder(VolumeStreamingLease terrain, PlanetVector eye, out PlanetVector target)
    {
        target = default;
        if (_observedBoulders is not { Count: > 0 } boulders || terrain.Info != _previous)
            return false;
        double nearest = 96;
        var found = false;
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        foreach (var position in boulders.Values)
        {
            var distance = Length(Subtract(position, eye));
            if (distance <= 3 || distance >= nearest || terrain.Raycast(eye, position, hits).Status != VolumeQueryStatus.Clear)
                continue;
            nearest = distance;
            target = position;
            found = true;
        }
        return found;
    }

    private void Supersede()
    {
        _pending = null;
        _running?.Cancel.Cancel();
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

    internal static bool SameCollisionCut(VolumeStreamingSelection? previous, VolumeStreamingSelection next) =>
        previous is not null && previous.Descriptor == next.Descriptor && previous.Minimum == next.Minimum && previous.Width == next.Width &&
        previous.RequiresFineCoverage == next.RequiresFineCoverage && previous.Requests.SequenceEqual(next.Requests);

    private sealed record PlacementWork(VolumeStreamingCoordinator Terrain, D3D12PropCells Stream,
        VolumePublicationInfo Publication, List<PropCellKey> Cells, HashSet<PropCellKey>? Covered, Task? Gate, CancellationToken Token);
    private sealed record PlacementRun(PlacementWork Work, List<PropCellRequest> Requests,
        CancellationTokenSource Cancel, Task<List<Cell>> Result, PlacementTiming? Timing)
    {
        internal int Handled { get; set; }
    }
    private static List<PropCellKey> Coverage(PlanetVector position)
    {
        // Face coordinates are half-open. A chart owns a candidate only when its signed dominant axis matches.
        var face = Face(position);
        var (u, v) = (face / 2) switch
        {
            0 => (position.Y, position.Z),
            1 => (position.X, position.Z),
            _ => (position.X, position.Y),
        };
        var x = (long)Math.Floor(u / CellSize);
        var y = (long)Math.Floor(v / CellSize);
        // At most 128 cells in the active terrain window, sorted nearest-first.
        return (from du in Enumerable.Range(-Radius, 2 * Radius + 1)
                from dv in Enumerable.Range(-Radius, 2 * Radius + 1)
                orderby du * du + dv * dv, du, dv
                select new PropCellKey(x + du, y + dv, face)).Take(CellCount).ToList();
    }

    private List<Cell> Sample(VolumeStreamingCoordinator terrain, VolumePublicationInfo publication,
        List<PropCellRequest> requests, HashSet<PropCellKey>? covered, CancellationToken token)
    {
        using var lease = terrain.TryRead();
        if (lease is null || lease.Info != publication)
            return [];
        var result = new List<Cell>();
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        foreach (var request in requests)
        {
            token.ThrowIfCancellationRequested();
            var key = request.Cell;
            var placements = new List<PropPlacement>(Candidates);
            var supports = new List<LatticeCoordinate>(Candidates);
            var origin = default(PlanetVector);
            for (uint ordinal = 0; ordinal < Candidates; ordinal++)
            {
                if (!TryCandidate(key, ordinal, out var hash, out var surface))
                    continue;
                var radius = planet.Descriptor.RadiusMeters;
                var up = Unit(surface);
                var elevation = ExpectedElevation(surface);
                supports.Add(planet.Descriptor.SampleAt(Scale(up, radius + elevation)).Vertex);
                if (!TryStand(lease, ordinal, hash, up, elevation, hits, out var kind, out var size, out var foot, out var ground))
                    continue;
                if (placements.Count == 0)
                    origin = foot;
                var prop = Place(ordinal, kind, size, hash, up, foot, origin, ground);
                // Between the cover a clump in the old fixed green would stand out.
                placements.Add(kind == GrassModelIndex && covered is not null
                    ? prop with { Tint = CoverTint(ReferenceCoverKind.TallGrass, _biomes.Climate(foot), foot, ground, hash) } : prop);
            }
            if (covered?.Contains(key) == true)
                SampleCover(lease, key, placements, supports, ref origin, hits);
            result.Add(new(request, origin, placements.ToArray(), supports.ToArray(), plants && planet.Climate is null));
        }
        return result;
    }

    /// <summary>What a candidate becomes on the published ground, if anything. Drawing and collision share this answer.</summary>
    private bool TryStand(VolumeStreamingLease lease, uint ordinal, ulong hash, PlanetVector up, double elevation,
        Span<VolumeRayHit> hits, out int kind, out float size, out PlanetVector foot, out PlanetVector ground)
    {
        (kind, size, foot, ground) = (0, Size(hash), default, default);
        var radius = planet.Descriptor.RadiusMeters;
        var ray = lease.Raycast(Scale(up, radius + elevation + SampleReach), Scale(up, radius + elevation - SampleReach), hits);
        if (ray.Status != VolumeQueryStatus.Contact || Dot(up, hits[0].Normal) < MinimumSlope)
            return false;
        (foot, ground) = (hits[0].Position, hits[0].Normal);
        if (StaysClear(foot))
            return false;
        if (planet.Climate is { } climate)
        {
            // The generated ground decides, not the mesh. So a plant stays the same when the window reaches it or a player digs beside it.
            kind = (int)ReferencePlants.Choose(climate.Evaluate(Scale(up, radius + elevation)), _groves, up,
                elevation - climate.WaterLevel(up), ordinal, hash, out var tree);
            if (tree > 0)
                size = tree;
            return kind != (int)ReferencePlant.None;
        }
        var biome = _biomes.Evaluate(foot).Dominant;
        kind = Kind(ordinal, biome);
        if (kind == GrassModelIndex && biome == ReferenceBiome.Highland && (hash & 1) == 0)
            return false;
        kind = Dress(kind, up, hash);
        return true;
    }

    // The place on the reference radius decides, so a tree is the same on the hills and in the window.
    private int Dress(int kind, PlanetVector up, ulong hash) => !plants || planet.Climate is not null ? kind
        : (int)ReferencePlants.Dress((ReferencePlant)kind, _biomes.Climate(Scale(up, planet.Descriptor.RadiusMeters)), _groves, up, hash);

    /// <summary>The place of one candidate on the sphere. A candidate outside its own planet face does not exist.</summary>
    private bool TryCandidate(PropCellKey key, uint ordinal, out ulong hash, out PlanetVector surface)
    {
        hash = Hash(key, ordinal);
        var u = key.X * CellSize + ((ordinal % 4) + 0.15 + (hash & 255) / 366d) * (CellSize / 4d);
        var v = key.Y * CellSize + ((ordinal / 4) + 0.15 + ((hash >> 8) & 255) / 366d) * (CellSize / 2d);
        return TrySurface(key, u, v, out surface);
    }

    private ulong Hash(PropCellKey key, uint ordinal) => Mix(planet.Descriptor.Seed ^ Mix((ulong)key.X) ^ Mix((ulong)key.Y + 31) ^
        Mix((ulong)key.Z + 67) ^ Mix(ordinal + 101));

    private bool TrySurface(PropCellKey key, double u, double v, out PlanetVector surface)
    {
        surface = default;
        var radius = planet.Descriptor.RadiusMeters;
        var normal = radius * radius - u * u - v * v;
        if (normal <= 0)
            return false;
        var axis = Math.Sqrt(normal) * ((key.Z & 1) == 0 ? 1 : -1);
        surface = OnFace(key.Z, axis, u, v);
        return Face(surface) == key.Z;
    }

    private static PlanetVector OnFace(long face, double axis, double u, double v) => (face / 2) switch
    {
        0 => new(axis, u, v),
        1 => new(u, axis, v),
        _ => new(u, v, axis),
    };

    private static int Kind(uint ordinal, ReferenceBiome biome) => ordinal < 5 ? 0 : ordinal == 5 ? 1 : biome switch
    {
        ReferenceBiome.Meadow => 2,
        ReferenceBiome.Steppe => ordinal == 6 ? 2 : 3,
        _ => 3,
    };

    // Keep the initial landing/launch footprint clear.
    private bool ClearsLandingPad(PlanetVector foot) => planet.HasSea
        ? planet.PredictSpawn() is { } start && Length(Subtract(foot, start)) < 6
        : Math.Abs(foot.X - 16) < 6 && Math.Abs(foot.Z - 16) < 6 && foot.Y > 0;

    /// <summary>Abandoned outposts that plants and rocks stay away from, or null for a world without any.</summary>
    internal OutpostSites? Outposts { get; init; }

    private bool StaysClear(PlanetVector foot) => ClearsLandingPad(foot) || Outposts?.Covers(foot) == true;

    private PropPlacement Place(uint ordinal, int kind, float scale, ulong hash, PlanetVector up, PlanetVector foot, PlanetVector origin,
        PlanetVector ground)
    {
        var normalVector = Vector3.Normalize(new((float)up.X, (float)up.Y, (float)up.Z));
        var tilt = ReferenceStones.Tilt(normalVector);
        var spin = Spin(hash);
        var delta = Subtract(foot, origin);
        var tint = PlantTint(kind, hash);
        var rotation = tilt * spin;
        var offset = Vector3.Zero;
        if (texturedStones && kind is (1 or 3))
        {
            (rotation, offset) = ReferenceStones.Rest(Vector3.Normalize(new((float)ground.X, (float)ground.Y, (float)ground.Z)), spin, scale);
            tint = ReferenceStones.Tint(hash);
        }
        // A fallen trunk, the ground cover and most small things lie along the slope.
        else if (kind == (int)ReferencePlant.DeadWood || kind >= FirstCoverModel && !ReferenceFoliage.IsUpright((ReferenceDetailKind)(kind - FirstDetailModel)))
            rotation = ReferenceStones.Tilt(Vector3.Normalize(new((float)ground.X, (float)ground.Y, (float)ground.Z))) * spin;
        return new(ordinal, kind, new Vector3((float)delta.X, (float)delta.Y, (float)delta.Z) + offset, rotation, scale, tint);
    }

    private uint PlantTint(int kind, ulong hash)
    {
        // The Orbit Demo boulder keeps its single color, because its mesh holds no light.
        var tint = orbitBoulder && kind == 1 ? 0xff8d8e99u : ReferenceFoliage.Tint(kind, hash);
        return TreeUvMaterials.InstanceTint(_assets[kind], PropUvMaterials.InstanceTint(_assets[kind], tint));
    }

    private static Quaternion Spin(ulong hash) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)((hash >> 16 & 255) * (Math.Tau / 256)));

    private static float Size(ulong hash) => 0.7f + (hash >> 24 & 255) / 512f;

    private static bool Affects(LatticeCoordinate point, VolumeBrushIntent edit)
    {
        // The placement ray extends seven cells each way. Allow four more cells
        // for rounding, meshing support and the 2:1 transition.
        const int halo = 11;
        return point.X >= edit.Minimum.X - halo && point.X <= edit.Maximum.X + halo &&
            point.Y >= edit.Minimum.Y - halo && point.Y <= edit.Maximum.Y + halo &&
            point.Z >= edit.Minimum.Z - halo && point.Z <= edit.Maximum.Z + halo;
    }

    private static int Face(PlanetVector point)
    {
        var x = Math.Abs(point.X);
        var y = Math.Abs(point.Y);
        var z = Math.Abs(point.Z);
        return x >= y && x >= z ? (point.X < 0 ? 1 : 0) :
            y >= z ? (point.Y < 0 ? 3 : 2) : (point.Z < 0 ? 5 : 4);
    }

    private static ulong Mix(ulong value)
    {
        value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
        value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
        return value ^ (value >> 31);
    }

    private static D3D12PropAsset[] SelectAssets(bool orbitBoulder, bool texturedStones, bool distant, bool undergrowth, bool shadows)
    {
        var assets = texturedStones ? StoneAssets.Value : orbitBoulder ? (PropUvMaterials.Enabled ? UvOrbitAssets.Value : OrbitAssets.Value) : Assets.Value;
        if (undergrowth)
            assets = [.. assets, .. ReferenceFoliage.Undergrowth, .. ReferenceFoliage.WarmTrees, .. ReferenceFoliage.Cover, .. ReferenceFoliage.Detail];
        if (distant)
            assets = WithDistantRange(assets);
        return shadows ? WithShadows(assets) : assets;
    }

    // Grass and ground cover cast none: their blades are thinner than a texel of the shadow maps.
    private static D3D12PropAsset[] WithShadows(D3D12PropAsset[] assets) =>
        [.. assets.Select(static (asset, index) => index == GrassModelIndex || index >= FirstCoverModel ? asset : asset with { CastsShadow = true })];

    private static D3D12PropAsset[] CreateAssets() =>
    [
        new(new(1, 1, 0.65f, 32, 10, 14), ReferenceFoliage.Grass(0), ReferenceFoliage.Grass(1)),
        new(new(2, 2, 1.35f, 128, 18, 23), ReferenceFoliage.Rock(0), ReferenceFoliage.Rock(1)),
        TreeUvMaterials.Enabled ? TreeUvMaterials.Asset() : Spruce.Value,
        new(new(4, 4, 0.9f, 128, 17, 22), ReferenceFoliage.Scree(0), ReferenceFoliage.Scree(1)),
    ];

    private static D3D12PropAsset[] CreateOrbitAssets(bool uvMaterials)
    {
        var assets = (D3D12PropAsset[])Assets.Value.Clone();
        var near = uvMaterials ? PropUvMaterials.Boulder(0) : OrbitDemoPreset.LoadUnmappedBoulder(0);
        var far = uvMaterials ? PropUvMaterials.Boulder(1) : OrbitDemoPreset.LoadUnmappedBoulder(1);
        assets[1] = new(new(OrbitDemoPreset.BoulderModel, OrbitDemoPreset.BoulderMaterial, 1.35f, 128, 18, 23),
            near.Mesh, far.Mesh) { NearAttributes = uvMaterials ? near.Attributes : null, FarAttributes = uvMaterials ? far.Attributes : null };
        return assets;
    }

    internal static RenderMesh UnmappedTree(int sides) => LayeredTree(sides);

    private static RenderMesh Cone(float radius, float bottom, float top, int sides)
    {
        var vertices = new Vector3[sides + 1];
        var indices = new uint[sides * 3];
        vertices[^1] = new(radius * 0.18f, top, 0);
        for (var i = 0; i < sides; i++)
        {
            var angle = i * MathF.Tau / sides;
            vertices[i] = new(MathF.Cos(angle) * radius, bottom, MathF.Sin(angle) * radius);
            indices[3 * i] = (uint)i;
            indices[3 * i + 1] = (uint)sides;
            indices[3 * i + 2] = (uint)((i + 1) % sides);
        }
        return RenderMesh.Create(vertices, indices);
    }

    private sealed record Cell(PropCellRequest Request, PlanetVector Origin, PropPlacement[] Placements, LatticeCoordinate[] Supports, bool Crowns)
    {
        internal double SoftReach { get; } = ReferenceProps.SoftReach(Placements, Crowns);
    }
}
