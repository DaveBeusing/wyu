using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

// Trees and stones on the hills outside the terrain window. They use the candidates, models and tints of the near
// placement, so a tree keeps its place when the window reaches it. Only its foot changes from landform to mesh.
internal sealed partial class ReferenceProps
{
    internal const double DistantTreeRangeMeters = ReferenceCanopy.TreeRangeMeters;
    internal const double DistantStoneRangeMeters = 192;
    // Every candidate stands up to this distance. Farther out the share falls with the square of the distance.
    internal const double DistantFullDensityMeters = ReferenceCanopy.FullTreesMeters;
    // Trees on grass places only close the groups of a forest. Farther out the others are enough.
    internal const double DistantFilledRangeMeters = ReferenceCanopy.FilledTreesMeters;
    internal const int DistantInstanceCapacity = 6144;
    internal const int DistantCellCapacity = 576;
    // All cells of one terrain window. The hills begin at its edge, so the near placement has to reach it too.
    internal const int WindowCellCapacity = 320;
    // Placement cells take layers 0 to 5 and construction uses 6 to 10.
    internal const int DistantLayer = 16;
    private const int DistantCellSpan = 4;
    // Three of the eight places of a cell can stand on the hills. With a climate every place can hold a tree.
    private int DistantCandidates => DistantCellSpan * DistantCellSpan * (planet.Climate is null ? 3 : Candidates);
    private const int DistantCellsPerPump = 96;

    internal sealed record DistantCell(PropCellKey Key, PropPoint Origin, PropPlacement[] Placements)
    {
        internal bool SameContent(DistantCell other) => Origin == other.Origin &&
            (ReferenceEquals(Placements, other.Placements) || Placements.AsSpan().SequenceEqual(other.Placements));

        /// <summary>This cell plus the props that are only shown so far, or null if everything of this cell is shown.</summary>
        internal DistantCell? Union(DistantCell shown)
        {
            var known = shown.Placements.Select(prop => prop.Ordinal).ToHashSet();
            if (Placements.All(prop => known.Contains(prop.Ordinal)))
                return null;
            known.ExceptWith(Placements.Select(prop => prop.Ordinal));
            var offset = shown.Origin.RelativeTo(Origin);
            var move = new Vector3((float)offset.X, (float)offset.Y, (float)offset.Z);
            return this with
            {
                Placements = [.. Placements.Concat(shown.Placements.Where(prop => known.Contains(prop.Ordinal))
                    .Select(prop => prop with { Translation = prop.Translation + move })).OrderBy(prop => prop.Ordinal)],
            };
        }
    }

    /// <summary>Immutable placement around one terrain window. It depends only on the planet and the window.</summary>
    internal sealed record DistantPlan(LatticeBrick Minimum, int Width, (PropCellKey Key, PlanetVector Center)[] Window, DistantCell[] Cells)
    {
        internal bool Surrounds(VolumeStreamingSelection selection) => Minimum == selection.Minimum && Width == selection.Width;
    }

    /// <summary>The cells to stage so that a plan replaces what is shown. Vanished cells are shown but not in the plan.</summary>
    internal sealed record DistantStep(DistantPlan Plan, DistantCell[] Additions, DistantCell[] Changes, PropCellKey[] Vanished)
    {
        internal static DistantStep Compare(DistantPlan plan, Dictionary<PropCellKey, DistantCell> shown)
        {
            var (additions, changes) = (new List<DistantCell>(), new List<DistantCell>());
            var planned = new HashSet<PropCellKey>(plan.Cells.Length);
            foreach (var cell in plan.Cells)
            {
                planned.Add(cell.Key);
                if (!shown.TryGetValue(cell.Key, out var staged))
                    additions.Add(cell);
                else if (!staged.SameContent(cell))
                {
                    // Props that just left the window appear at once. Those that it reached stay for the near placement.
                    if (cell.Union(staged) is { } union)
                        additions.Add(union);
                    changes.Add(cell);
                }
            }
            return new(plan, [.. additions], [.. changes], [.. shown.Keys.Where(key => !planned.Contains(key))]);
        }
    }

    private Task<DistantPlan>? _distantWork;
    // The comparison with the cells shown when the work started. Another version of them needs a new comparison.
    private Task<DistantStep>? _distantStep;
    private int _distantVersion;
    private int _distantStepVersion;
    private DistantAhead? _distantAhead;

    private sealed record DistantAhead(LatticeBrick Minimum, int Width, int Version, Task<DistantStep> Step)
    {
        internal bool Covers(VolumeStreamingSelection selection) => Minimum == selection.Minimum && Width == selection.Width;
    }

    // What the stream holds, as far as it was staged.
    private readonly Dictionary<PropCellKey, DistantCell> _distantStaged = [];
    private readonly List<PropCellKey> _distantUnconfirmed = [];
    private readonly Queue<DistantCell> _distantAdditions = [];
    private readonly Queue<DistantCell> _distantChanges = [];
    // Hill groups that the running reveal of a landing has shown.
    private int _distantRevealed;

    internal int CellCapacity => distant ? WindowCellCapacity + DistantCellCapacity : CellCount;
    internal int InstanceCapacity => CoverCapacity + (distant ? WindowCellCapacity * Candidates + DistantInstanceCapacity : CellCount * Candidates);
    internal int InstancesPerCell => distant ? Math.Max(DistantCandidates, CellPlaces) : CellPlaces;
    /// <summary>Ends with the placement that the next publication shows. After a failure the hills stay bare.</summary>
    internal Task DistantReady => _distantWork ?? Task.CompletedTask;
    internal bool DistantStagingPending => _distantAdditions.Count + _distantChanges.Count != 0;

    // Only the draw range differs from the near models. The distance is measured from the eye, which can stand off-centre.
    private static D3D12PropAsset[] WithDistantRange(D3D12PropAsset[] assets)
    {
        var result = (D3D12PropAsset[])assets.Clone();
        result[StoneModelIndex] = Extend(result[StoneModelIndex], (float)DistantStoneRangeMeters + 96);
        result[TreeModelIndex] = Extend(result[TreeModelIndex], (float)DistantTreeRangeMeters + 96);
        for (var model = BroadleafModelIndex; model < result.Length && IsTree(model); model++)
            result[model] = Extend(result[model], (float)DistantTreeRangeMeters + 96);
        return result;

        static D3D12PropAsset Extend(D3D12PropAsset asset, float range) => asset with { Model = asset.Model with { Range = range } };
    }

    /// <summary>Places the props around a terrain window on a worker, or reuses them for the same window.</summary>
    internal Task PrepareDistant(VolumeStreamingSelection selection, CancellationToken token)
    {
        if (!distant)
            return Task.CompletedTask;
        if (_distantWork is { IsCompletedSuccessfully: true } work && work.Result.Surrounds(selection))
            return work;
        var next = _distantAhead is { Step.IsFaulted: false, Step.IsCanceled: false } ahead && ahead.Covers(selection)
            ? ahead : StartDistant(selection, token);
        _distantAhead = null;
        (_distantStep, _distantStepVersion) = (next.Step, next.Version);
        return _distantWork = PlanAsync(next.Step);

        static async Task<DistantPlan> PlanAsync(Task<DistantStep> step) => (await step.ConfigureAwait(false)).Plan;
    }

    /// <summary>Places the hills of an expected window while the current one is still shown and may still be edited.</summary>
    /// <remarks>The result is used only if <see cref="PrepareDistant"/> asks for the same window next.</remarks>
    internal void PrepareDistantAhead(VolumeStreamingSelection selection, CancellationToken token)
    {
        if (distant && !(_distantWork is { IsCompletedSuccessfully: true } work && work.Result.Surrounds(selection)) &&
            _distantAhead?.Covers(selection) != true)
            _distantAhead = StartDistant(selection, token);
    }

    // Movement waits during the refresh, so the worker also prepares what the refresh has to stage.
    private DistantAhead StartDistant(VolumeStreamingSelection selection, CancellationToken token)
    {
        var shown = new Dictionary<PropCellKey, DistantCell>(_distantStaged);
        return new(selection.Minimum, selection.Width, _distantVersion,
            Task.Run(() => DistantStep.Compare(PlaceDistant(selection, token), shown), token));
    }

    internal DistantPlan PlaceDistant(VolumeStreamingSelection selection, CancellationToken token)
    {
        var planetRadius = planet.Descriptor.RadiusMeters;
        var cellSize = planet.Descriptor.CellSizeMeters;
        var low = selection.Minimum.Vertex(0, 0, 0);
        var edge = selection.Width * PlanetDescriptor.BrickEdge * cellSize;
        var minimum = new PlanetVector(low.X * cellSize, low.Y * cellSize, low.Z * cellSize);
        var maximum = new PlanetVector(minimum.X + edge, minimum.Y + edge, minimum.Z + edge);
        var center = Scale(Unit(Scale(Add(minimum, maximum), 0.5)), planetRadius);
        var window = new List<(PropCellKey, PlanetVector)>(WindowCellCapacity);
        var groups = new Dictionary<PropCellKey, List<(uint Ordinal, int Kind, float Size, ulong Hash, PlanetVector Up, PlanetVector Foot, PlanetVector Normal)>>();

        var filled = planet.Climate is not null;

        for (var axis = 0; axis < 3; axis++)
        {
            var (height, u, v) = axis switch
            {
                0 => (center.X, center.Y, center.Z),
                1 => (center.Y, center.X, center.Z),
                _ => (center.Z, center.X, center.Y),
            };
            var face = 2 * axis + (height < 0 ? 1 : 0);
            for (var x = Cell(u - DistantTreeRangeMeters); x <= Cell(u + DistantTreeRangeMeters); x++)
            {
                token.ThrowIfCancellationRequested();
                for (var y = Cell(v - DistantTreeRangeMeters); y <= Cell(v + DistantTreeRangeMeters); y++)
                    PlaceCell(new(x, y, face));
            }
        }

        var cells = new List<DistantCell>(groups.Count);
        var instances = 0;
        // Nearest groups first, so that a capacity limit would only cut the farthest ones.
        foreach (var (key, group) in groups.OrderBy(pair => Length(Subtract(pair.Value[0].Foot, center)))
            .ThenBy(pair => pair.Key.X).ThenBy(pair => pair.Key.Y).ThenBy(pair => pair.Key.Z))
        {
            if (cells.Count == DistantCellCapacity || instances + group.Count > DistantInstanceCapacity)
                break;
            group.Sort((left, right) => left.Ordinal.CompareTo(right.Ordinal));
            var origin = group[0].Foot;
            cells.Add(new(key, new(origin.X, origin.Y, origin.Z),
                group.ConvertAll(prop => Place(prop.Ordinal, prop.Kind, prop.Size, prop.Hash, prop.Up, prop.Foot, origin, prop.Normal)).ToArray()));
            instances += group.Count;
        }
        return new(selection.Minimum, selection.Width, NearestFirst(window, center).ToArray(), cells.ToArray());

        static long Cell(double meters) => (long)Math.Floor(meters / CellSize);

        void PlaceCell(PropCellKey key)
        {
            // No candidate lies more than half a cell diagonal from the middle, stretched where the face is steep.
            if (!TryCellCenter(key, out var middle) || Length(Subtract(middle, center)) > DistantTreeRangeMeters + 2 * CellSize)
                return;
            var inWindow = false;
            // Stones and trees come first: one of them inside the window settles the cell without the grass.
            for (var ordinal = (int)Candidates - 1; ordinal >= 0; ordinal--)
            {
                if (ordinal < 5 && inWindow && !filled || !TryCandidate(key, (uint)ordinal, out var hash, out var surface))
                    continue;
                var distance = Length(Subtract(surface, center));
                if (distance > (ordinal < 5 ? filled ? DistantFilledRangeMeters : DistantFullDensityMeters : ordinal == 5 ? DistantStoneRangeMeters : DistantTreeRangeMeters) ||
                    distance > DistantFullDensityMeters && Rank(hash) * distance * distance > DistantFullDensityMeters * DistantFullDensityMeters)
                    continue;
                var up = Unit(surface);
                // Reading the ground costs most, so sort out grass places first.
                if (ordinal < 5 && filled && (inWindow || distance > DistantFullDensityMeters) && !_groves.MayFill(up, hash))
                    continue;
                // The near placement takes exactly the candidates whose whole sampling ray lies in the window.
                var expected = planetRadius + ExpectedElevation(surface);
                var foot = Scale(up, expected);
                if (Inside(Scale(up, expected + SampleReach)) && Inside(Scale(up, expected - SampleReach)))
                {
                    if (!inWindow)
                        window.Add((key, foot));
                    inWindow = true;
                    continue;
                }
                if (ordinal < 5 && !filled)
                    continue;
                var (kind, size) = (StoneModelIndex, 0f);
                if (planet.Climate is { } climate)
                    kind = (int)ReferencePlants.Choose(climate.Evaluate(foot), _groves, up,
                        expected - planetRadius - climate.WaterLevel(up), (uint)ordinal, hash, out size);
                if (kind != StoneModelIndex && !IsTree(kind))
                    continue;
                foot = Scale(up, planetRadius + Ground(foot, up, out var normal));
                if (Dot(up, normal) < MinimumSlope || StaysClear(foot))
                    continue;
                if (planet.Climate is null)
                    kind = Dress(Kind((uint)ordinal, _biomes.Evaluate(foot).Dominant), up, hash);
                if (kind != StoneModelIndex && !IsTree(kind))
                    continue;
                var owner = DistantGroup(key);
                if (!groups.TryGetValue(owner, out var group))
                    groups.Add(owner, group = []);
                group.Add((DistantMember(key) * Candidates + (uint)ordinal, kind, size > 0 ? size : Size(hash), hash, up, foot, normal));
            }
        }

        bool Inside(PlanetVector point) => point.X >= minimum.X && point.X <= maximum.X && point.Y >= minimum.Y &&
            point.Y <= maximum.Y && point.Z >= minimum.Z && point.Z <= maximum.Z;
    }

    private static PropCellKey DistantGroup(PropCellKey cell) => new(cell.X >> 2, cell.Y >> 2, cell.Z + DistantLayer);
    private static uint DistantMember(PropCellKey cell) => (uint)((cell.Y & 3) * DistantCellSpan + (cell.X & 3));
    private static PropCellKey DistantMemberCell(PropCellKey group, uint member) => new((group.X << 2) + (int)(member % DistantCellSpan),
        (group.Y << 2) + (int)(member / DistantCellSpan), group.Z - DistantLayer);

    private bool TryCellCenter(PropCellKey key, out PlanetVector middle)
    {
        var (u, v) = ((key.X + 0.5) * CellSize, (key.Y + 0.5) * CellSize);
        var normal = planet.Descriptor.RadiusMeters * planet.Descriptor.RadiusMeters - u * u - v * v;
        var axis = Math.Sqrt(Math.Max(0, normal)) * ((key.Z & 1) == 0 ? 1 : -1);
        middle = OnFace(key.Z, axis, u, v);
        return normal > 0;
    }

    // These hash bits decide nothing else, so the share is independent of place, spin and size.
    private static double Rank(ulong hash) => (hash >> 48) / 65536d;

    /// <summary>Height of the uncarved ground and its normal, as the drawn hills have it.</summary>
    private double Ground(PlanetVector expected, PlanetVector up, out PlanetVector normal)
    {
        var planetRadius = planet.Descriptor.RadiusMeters;
        // The landform varies along the ray too, so sample it at the expected ground.
        var vertex = planet.Descriptor.SampleAt(expected).Vertex;
        var elevation = Elevation(vertex);
        const int step = 2;
        var a = Elevation(new(vertex.X + step, vertex.Y + step, vertex.Z + step));
        var b = Elevation(new(vertex.X + step, vertex.Y - step, vertex.Z - step));
        var c = Elevation(new(vertex.X - step, vertex.Y + step, vertex.Z - step));
        var d = Elevation(new(vertex.X - step, vertex.Y - step, vertex.Z + step));
        var gradient = Scale(new(a + b - c - d, a - b + c - d, a - b - c + d), 0.25 / step);
        normal = Unit(Subtract(up, gradient));
        // Follow the slope from the sampled lattice vertex to the ray, as the drawn hills do.
        var rise = Dot(gradient, up);
        return Math.Abs(rise) < 0.75
            ? (planetRadius + elevation - Dot(gradient, new(vertex.X, vertex.Y, vertex.Z))) / (1 - rise) - planetRadius : elevation;
    }

    private double ExpectedElevation(PlanetVector surface) => Elevation(planet.Descriptor.SampleAt(surface).Vertex);

    private double Elevation(LatticeCoordinate point) =>
        planet.Field.SampleLandform(point).Elevation / (double)PlanetDensityField.UnitsPerCell;

    // Returns the near coverage and appends the distant cells that this publication may hold.
    private List<PropCellKey> DistantCoverage(PlanetVector position, VolumeStreamingSelection selection, VolumePublicationInfo publication,
        List<PropCellKey> held)
    {
        ConfirmDistant(publication);
        _distantAdditions.Clear();
        _distantChanges.Clear();
        if (_distantWork is not { IsCompletedSuccessfully: true } work || !work.Result.Surrounds(selection))
        {
            _distantStaged.Clear();
            _distantVersion++;
            return Coverage(position);
        }

        var plan = work.Result;
        var step = _distantStep is { IsCompletedSuccessfully: true } prepared && _distantStepVersion == _distantVersion &&
            ReferenceEquals(prepared.Result.Plan, plan) ? prepared.Result : DistantStep.Compare(plan, _distantStaged);
        foreach (var cell in plan.Cells)
            held.Add(cell.Key);
        foreach (var cell in step.Additions)
            _distantAdditions.Enqueue(cell);
        foreach (var cell in step.Changes)
            _distantChanges.Enqueue(cell);
        // A cell that the window reached completely also stays until the near placement stands.
        foreach (var key in step.Vanished)
        {
            if (held.Count < DistantCellCapacity)
            {
                held.Add(key);
                _distantChanges.Enqueue(new(key, default, []));
            }
            else
            {
                _distantStaged.Remove(key);
                _distantVersion++;
            }
        }
        return NearestFirst(plan.Window, position).Take(WindowCellCapacity).Select(cell => cell.Key).ToList();
    }

    private static IEnumerable<(PropCellKey Key, PlanetVector Center)> NearestFirst(
        IEnumerable<(PropCellKey Key, PlanetVector Center)> window, PlanetVector position) =>
        window.OrderBy(cell => Length(Subtract(cell.Center, position))).ThenBy(cell => cell.Key.X)
            .ThenBy(cell => cell.Key.Y).ThenBy(cell => cell.Key.Z);

    // A publication cancels work that no frame has installed yet. Forget it, so that it is staged again.
    private void ConfirmDistant(VolumePublicationInfo publication)
    {
        if (_previous.View.RendererEpoch != publication.View.RendererEpoch)
        {
            _distantStaged.Clear();
            _distantVersion++;
        }
        foreach (var key in _distantUnconfirmed)
        {
            if (!_distantStaged.ContainsKey(key))
                continue;
            if (_stream!.TryRequest(key, 1, out var probe) == PropCellResult.Accepted)
                // Nothing samples for the probe. A cancelled request would keep its place until a worker returns it.
                _stream.CompleteWorker(probe);
            else
            {
                _distantStaged.Remove(key);
                _distantVersion++;
            }
        }
        _distantUnconfirmed.Clear();
    }

    private void StageDistant()
    {
        if (_stream is not { } stream)
            return;
        // A landing shows one sequence from the near ground outwards. Hills that came first would leave a bare ring in between.
        var hidden = 0;
        if (_reveal is { } reveal && _distantAdditions.Count != 0)
        {
            if (_running is not null || _pending is not null)
                return;
            var cells = _revealNear + _distantRevealed + _distantAdditions.Count;
            hidden = Math.Min(_distantAdditions.Count, cells - reveal.Due(cells));
        }
        for (var count = 0; count < DistantCellsPerPump; count++)
        {
            // Additions cover new ground. Changes wait until the near placement stands.
            var next = _distantAdditions.Count > hidden ? _distantAdditions : _distantAdditions.Count != 0 ? null
                : _distantChanges.Count != 0 && _running is null && _pending is null ? _distantChanges : null;
            if (next is null)
                return;
            var cell = next.Peek();
            if (stream.TryRequest(cell.Key, Math.Max(1, cell.Placements.Length), out var request) != PropCellResult.Accepted)
                return;
            next.Dequeue();
            var fadeIn = !_leavingNear.Contains(cell.Key) && !StoodNear(cell);
            if (stream.TryStage(request, cell.Origin, cell.Placements, fadeIn) != PropCellResult.Accepted)
            {
                stream.CompleteWorker(request);
                Failed++;
                continue;
            }
            StagedForProof?.Invoke(request, fadeIn);
            _distantVersion++;
            if (cell.Placements.Length == 0)
                _distantStaged.Remove(cell.Key);
            else
            {
                _distantStaged[cell.Key] = cell;
                _distantUnconfirmed.Add(cell.Key);
            }
            if (_reveal is not null)
                _distantRevealed++;
        }
    }
}
