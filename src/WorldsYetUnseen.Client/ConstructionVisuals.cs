using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Publishes committed blocks and the placement ghost through the same native depth-tested prop pass.</summary>
internal sealed class ConstructionVisuals
{
    internal const uint ReadyPreviewTint = 0x665ef485;
    internal const uint RejectedPreviewTint = 0x666b74ed;
    private const int CableLayer = 9;
    private const uint FirstModelId = 5;
    internal const int CablePlacements = 5;
    private const float CableRadius = 0.02f;
    private const uint CableTint = 0xff5a5148;
    // Every size that a block can have in its grid. Model IDs 1 to 4 belong to the decorative props on this stream.
    // Ghosts of boxes that are turns of each other share one model, because a stream has at most 64.
    private static readonly Vector3[] GhostExtents = [.. BlockExtents(Enum.GetValues<ConstructionBlockType>())
        .Aggregate(new List<Vector3>(), static (kept, extent) =>
        {
            if (!kept.Exists(other => ConstructionModels.TryTurn(other, extent, out _)))
                kept.Add(extent);
            return kept;
        })];
    // Sizes of the plain blocks. Devices and the bed have their own shapes, and only their ghosts are boxes.
    private static readonly Vector3[] PlainExtents = BlockExtents([ConstructionBlockType.Cube, ConstructionBlockType.Long]);
    // Two of the longest pieces cover the longest cable. The others make up the rest in steps of 25 cm.
    private static readonly float[] CableLengths = [4, 2, 1, 0.5f, 0.25f];
    private const int ConstructionCellLayer = 6;
    private static readonly PropCellKey PreviewCell = new(0, 0, ConstructionCellLayer + 1);
    private static readonly Lazy<RenderMesh> LegacyBlockTemplate = new(CreateLegacyBlockTemplate);
    private static readonly Lazy<RenderMesh> BlockTemplate = new(() => CookedStaticAsset.WithLegacyFallback("ConstructionBlock",
        LoadCookedBlockTemplate, LegacyBlockTemplate));

    private D3D12PropCells? _stream;
    private ReferenceProps? _props;
    private CaveProps? _caveProps;
    private int _firstModel;
    private Vector3 _colorGain = Vector3.One;
    private PropPublication _publication;
    private ConstructionState? _built;
    private System.Collections.Immutable.ImmutableArray<PowerCable> _cables = [];
    private ConstructionBox? _preview;
    private uint _previewColor;
    private ulong _sceneRevision;
    private bool _ready;
    private ModularCraftState? _craft;
    internal bool CraftEnabled { get; init; }
    internal bool LooseBodiesEnabled { get; init; }
    /// <summary>Visible loose bodies; only the unqualified frame-gate route raises the game limit.</summary>
    internal int LooseBodyCapacity { get; init; } = LooseBodyCheckpoint.MaximumBodies;
    private ulong _looseSequence;
    private readonly List<LooseBodySnapshot> _shownLoose = [];
    private int _looseModel;
    private const int LooseLayer = 10;
    private const int OutpostLayer = 11;
    // Neighboring parts share a cell, so one that is taken down restages few others.
    private const int WearLayer = 12;
    private const int OutpostCellParts = 24;
    private const int OutpostCells = (NearOutposts.Maximum - 1) * ((OutpostPlan.MaximumParts + OutpostCellParts - 1) / OutpostCellParts) +
        (WreckPlanner.MaximumParts + OutpostCellParts - 1) / OutpostCellParts +
        (NearOutposts.Maximum - 1) * ((RuinWear.MaximumPatches + OutpostCellParts - 1) / OutpostCellParts);
    private OutpostScene? _outposts;
    /// <summary>Adds the models of old outposts. Worlds without any keep their stream as it was.</summary>
    internal bool OutpostsEnabled { get; set; }
    /// <summary>Cells of outposts that the last change drew again.</summary>
    internal int StagedOutpostCells { get; private set; }

    internal void Attach(D3D12Renderer renderer, ReferenceProps? props = null, CaveProps? caveProps = null)
    {
        var stream = CreateStream(props, caveProps);
        renderer.AttachPropCells(stream);
        props?.UseAttachedStream(stream);
        caveProps?.UseAttachedStream(stream);
    }

    /// <summary>Builds every model and the bounded stream. Needs no graphics device.</summary>
    internal D3D12PropCells CreateStream(ReferenceProps? props = null, CaveProps? caveProps = null)
    {
        var decorativeAssets = props is not null ? props.RenderAssets : caveProps is null ? [] : CaveStones.Assets;
        var assets = new D3D12PropAsset[decorativeAssets.Length + PlainExtents.Length + GhostExtents.Length + CableLengths.Length +
            ConstructionModels.Shapes.Length + (OutpostsEnabled ? OutpostModels.Count + WreckModels.Count + WearModels.Count : 0) + (LooseBodiesEnabled ? 1 : 0)];
        decorativeAssets.CopyTo(assets);
        _firstModel = decorativeAssets.Length;
        _colorGain = caveProps is not null && ReferenceSunlight.Enabled ? ConstructionModels.CaveGain : Vector3.One;
        for (var shape = 0; shape < PlainExtents.Length; shape++)
            assets[_firstModel + shape] = ConstructionModels.BlockAsset(FirstModelId + (uint)shape, PlainExtents[shape], BuildMesh(PlainExtents[shape]));
        for (var shape = 0; shape < GhostExtents.Length; shape++)
        {
            var extent = GhostExtents[shape];
            var mesh = ConstructionModels.Scale(BuildMesh(extent), _colorGain);
            assets[FirstGhostModel + shape] = new(new(FirstModelId + (uint)(PlainExtents.Length + shape), 6, extent.Length() * 1.00001f, 12, 4, 6), mesh, mesh)
                { Transparent = true };
        }
        for (var piece = 0; piece < CableLengths.Length; piece++)
        {
            var extent = new Vector3(CableLengths[piece] / 2, CableRadius, CableRadius);
            var mesh = ConstructionModels.Scale(BuildMesh(extent), _colorGain);
            assets[FirstCableModel + piece] = new(new(FirstModelId + (uint)(FirstCableModel - _firstModel + piece), 5,
                extent.Length() * 1.00001f, 1000, 32, 40), mesh, mesh);
        }

        for (var shape = 0; shape < ConstructionModels.Shapes.Length; shape++)
            assets[FirstShapeModel + shape] = ConstructionModels.Asset(FirstModelId + (uint)(FirstShapeModel - _firstModel + shape),
                ConstructionModels.Shapes[shape], _colorGain);

        for (var shape = 0; OutpostsEnabled && shape < OutpostModels.Count; shape++)
            assets[FirstOutpostModel + shape] = OutpostModels.Asset(FirstModelId + (uint)(FirstOutpostModel - _firstModel + shape), shape);
        for (var shape = 0; OutpostsEnabled && shape < WreckModels.Count; shape++)
            assets[FirstWreckModel + shape] = WreckModels.Asset(FirstModelId + (uint)(FirstWreckModel - _firstModel + shape), shape);
        for (var shape = 0; OutpostsEnabled && shape < WearModels.Count; shape++)
            assets[FirstWearModel + shape] = WearModels.Asset(FirstModelId + (uint)(FirstWearModel - _firstModel + shape), shape);

        if (LooseBodiesEnabled)
        {
            _looseModel = assets.Length - 1;
            var mesh = ConstructionModels.Scale(RenderMesh.Create([new(0.18f,0,0),new(-0.18f,0,0),new(0,0.18f,0),new(0,-0.18f,0),new(0,0,0.18f),new(0,0,-0.18f)],
                [0,2,4,2,1,4,1,3,4,3,0,4,2,0,5,1,2,5,3,1,5,0,3,5],
                [0xff99958c,0xff8a8882,0xffaaa69c,0xff7c7b76,0xffb3afa5,0xff77756e]), _colorGain);
            assets[_looseModel] = new(new(FirstModelId + (uint)(_looseModel - _firstModel), 5, 0.181f, 1000, 32, 40), mesh, mesh);
        }
        const int cableInstances = CablePlacements * PowerState.MaximumCables;
        var decorativeCells = props?.CellCapacity ?? (caveProps is null ? 0 : CavePlacement.CellCapacity);
        var maxCells = decorativeCells + ConstructionState.MaximumBlocks + PowerState.MaximumCables + 1 + (OutpostsEnabled ? OutpostCells : 0) + (CraftEnabled ? 6 : 0) + (LooseBodiesEnabled ? LooseBodyCapacity : 0);
        var maxInstances = (props?.InstanceCapacity ?? (caveProps is null ? 0 : CaveProps.InstanceCapacity)) + ConstructionState.MaximumBlocks + cableInstances + 1 + (OutpostsEnabled ? OutpostCells * OutpostCellParts : 0) + (CraftEnabled ? 6 : 0) + (LooseBodiesEnabled ? LooseBodyCapacity : 0);
        var perCell = Math.Max(OutpostsEnabled ? OutpostCellParts : CablePlacements, props?.InstancesPerCell ?? (caveProps is null ? 1 : CavePlacement.InstancesPerCell));
        _stream = new(new(maxCells, maxCells, maxInstances, maxInstances, assets.Length * 2),
            perCell, props?.RenderSeed ?? 0, 1, assets, props?.Fade ?? (caveProps is null ? default : ReferenceProps.GameFade));
        _props = props;
        _caveProps = caveProps;
        _publication = default;
        _built = null;
        _cables = [];
        _outposts = null;
        _preview = null;
        _sceneRevision = 0;
        _ready = false;
        return _stream;
    }

    internal bool Update(Guid world, VolumePublicationInfo terrain, ConstructionState construction,
        ConstructionBox? preview = null, uint previewColor = ReadyPreviewTint, ModularCraftState? craft = null, ReadOnlySpan<LooseBodySnapshot> looseBodies = default, ulong looseSequence = 0,
        PowerState? power = null, OutpostScene? outposts = null)
    {
        if (_stream is not { } stream || world == Guid.Empty || terrain.Generation == 0 || outposts is not null && !OutpostsEnabled || craft is not null && !CraftEnabled)
            return false;
        var publication = new PropPublication(world, terrain.View.RendererEpoch, terrain.TerrainRevision, terrain.Generation);
        var newCut = publication != _publication;
        var sameBlocks = ReferenceEquals(_built, construction);
        var samePreview = _preview == preview && (preview is null || _previewColor == previewColor);
        if (!looseBodies.IsEmpty && !LooseBodiesEnabled || looseBodies.Length > LooseBodyCapacity) return false;
        var sameLoose = _looseSequence == looseSequence;
        var sameCraft = _craft == craft;
        var cables = power?.Cables ?? [];
        // A step of the supply keeps its cable array.
        var sameCables = _cables == cables;
        var sameOutposts = ReferenceEquals(_outposts, outposts);
        if (!newCut && _ready && sameOutposts && sameCables && sameBlocks && samePreview && sameCraft && sameLoose)
            return true;

        if (newCut)
        {
            // Decorative terrain workers own their publication when both features share the stream.
            if (_props is { } props)
            {
                if (!props.HasPublished(terrain))
                    return false;
            }
            else if (_caveProps is { } caveProps)
            {
                if (!caveProps.HasPublished(terrain))
                    return false;
            }
            else
                stream.Publish(publication, []);
        }

        var previous = _built;
        var restageBlocks = newCut || !_ready || !sameBlocks;
        var restagePreview = newCut || !_ready || !samePreview;
        var craftCount = craft.HasValue ? ModularCraftFixture.Definition.Elements.Length : 0;
        var craftStart = construction.Blocks.Length + (preview is null ? 0 : 1);
        var looseStart = craftStart + craftCount;
        var cableStart = looseStart + looseBodies.Length;
        var outpostStart = cableStart + cables.Length;
        var outpostCells = PlanOutpostCells(outposts);
        var required = new PropCellKey[outpostStart + outpostCells.Count];
        var invalidated = new List<PropCellKey>();
        var toStage = new List<int>();
        for (var i = 0; i < construction.Blocks.Length; i++)
        {
            var block = construction.Blocks[i];
            var key = new PropCellKey(block.Id, 0, ConstructionCellLayer);
            required[i] = key;
            if (restageBlocks && (newCut || !_ready || previous is null ||
                !previous.TryGetBlock(block.Id, out var old) || old != block))
            {
                invalidated.Add(key);
                toStage.Add(i);
            }
        }
        if (preview is not null)
        {
            required[construction.Blocks.Length] = PreviewCell;
            if (restagePreview)
                invalidated.Add(PreviewCell);
        }

        for (int i = 0; i < craftCount; i++)
        {
            var key = new PropCellKey((long)ModularCraftFixture.Definition.Elements[i].Id, 0, ConstructionCellLayer + 2);
            required[craftStart + i] = key;
            if (newCut || !_ready || !sameCraft) invalidated.Add(key);
        }

        // Resting bodies keep their resident instance; only a new or moved body is staged again.
        var restageLoose = newCut || !_ready;
        var looseToStage = new List<int>();
        for (int i = 0; i < looseBodies.Length; i++)
        {
            var body = looseBodies[i];
            var key = new PropCellKey(body.Id.Slot, unchecked((long)body.Id.Generation), LooseLayer);
            required[looseStart + i] = key;
            if (!restageLoose && i < _shownLoose.Count && SameVisual(_shownLoose[i], body)) continue;
            invalidated.Add(key);
            looseToStage.Add(i);
        }
        // Blocks never move, so a cable between the same two devices stays as it is.
        var cablesToStage = new List<int>();
        for (var i = 0; i < cables.Length; i++)
        {
            var key = new PropCellKey(cables[i].First, cables[i].Second, CableLayer);
            required[cableStart + i] = key;
            if (!newCut && _ready && _cables.Contains(cables[i])) continue;
            invalidated.Add(key);
            cablesToStage.Add(i);
        }
        var outpostsToStage = new List<int>();
        for (var i = 0; i < outpostCells.Count; i++)
        {
            var (site, first, worn) = outpostCells[i];
            var key = new PropCellKey(site.Number, first / OutpostCellParts, worn ? WearLayer : OutpostLayer);
            required[outpostStart + i] = key;
            if (!newCut && _ready && IsShownOutpostCell(site, first, worn, outposts!.Changes)) continue;
            invalidated.Add(key);
            outpostsToStage.Add(i);
        }
        StagedOutpostCells = outpostsToStage.Count;
        var decorative = _props is not null ? _props.RenderCoverage : _caveProps is null ? [] : _caveProps.RenderCoverage;
        var coverage = new PropCellKey[decorative.Length + required.Length];
        decorative.CopyTo(coverage);
        required.AsSpan().CopyTo(coverage.AsSpan(decorative.Length));

        _publication = publication;
        _built = construction;
        _cables = cables;
        var shownOutposts = _outposts;
        _outposts = outposts;
        _preview = preview;
        _craft = craft;
        _looseSequence = looseSequence;
        _previewColor = previewColor;
        _ready = false;
        // Every distinct ghost, including a tint change or removal, needs its own real Present.
        var revision = ++_sceneRevision;
        if (!stream.TryReviseCoverage(publication, coverage, invalidated.ToArray(), required, revision,
                preview is null ? null : PreviewCell))
            return false;
        if (toStage.Count > 0)
        {
            var boxes = construction.BuildBoxes();
            foreach (var index in toStage)
                if (!TryStageBlock(stream, required[index], boxes[index], construction.Blocks[index]))
                    return false;
        }
        foreach (var i in cablesToStage)
            if (!TryStageCable(stream, required[cableStart + i], construction, cables[i]))
                return false;
        foreach (var i in outpostsToStage)
        {
            var (site, first, worn) = outpostCells[i];
            // An outpost that comes near appears gradually. One that lost a part stays in view.
            var fadeIn = shownOutposts?.Sites.Contains(site) != true;
            if (!(worn ? TryStageWear(stream, required[outpostStart + i], site, first, outposts!.Changes, fadeIn) :
                    TryStageOutpost(stream, required[outpostStart + i], site, first, outposts!.Changes, fadeIn)))
                return false;
        }
        if (restagePreview && preview is { } box && !TryStage(stream, PreviewCell, box, preview: true, previewColor))
            return false;

        if (craft is { } flying && (newCut || !sameCraft || !_ready))
        {
            var q = flying.Body.Orientation;
            foreach (var element in ModularCraftFixture.Definition.Elements)
            {
                var center = FlightVector.Add(flying.Body.Anchor, CraftPose.Rotate(q, element.LocalCenter));
                var craftBox = new ConstructionBox(center, CraftPose.Rotate(q, new(1,0,0)), CraftPose.Rotate(q, new(0,1,0)),
                    CraftPose.Rotate(q, new(0,0,1)), new(0.125,0.125,0.125));
                uint tint = element.Id == 5 ? 0xfff0a448u : element.Id == 6 ? 0xff5fe6e9u : 0xffffffffu;
                if (!TryStage(stream, new((long)element.Id, 0, ConstructionCellLayer + 2), craftBox, preview: false, tint)) return false;
            }
        }
        foreach (var i in looseToStage)
        {
            var body = looseBodies[i]; var key = required[looseStart + i];
            if (stream.TryRequest(key, 1, out var request) != PropCellResult.Accepted) return false;
            Span<PropPlacement> placement = [new(0, _looseModel, Vector3.Zero, body.State.Orientation,
                (float)(body.Settings.Radius / 0.18), uint.MaxValue)];
            var p = body.State.Position;
            if (stream.TryStage(request, new(p.X,p.Y,p.Z), placement, fadeIn: false) != PropCellResult.Accepted)
            { stream.CompleteWorker(request); return false; }
        }
        _shownLoose.Clear();
        _shownLoose.AddRange(looseBodies);
        _ready = true;
        return true;
    }

    private static bool SameVisual(in LooseBodySnapshot shown, in LooseBodySnapshot body) =>
        shown.Id == body.Id && shown.State.Position == body.State.Position && shown.State.Orientation == body.State.Orientation &&
        shown.Settings.Radius == body.Settings.Radius;

    internal bool IsPresented(VolumePublicationInfo terrain, ulong constructionRevision, ulong minimumSequence) =>
        _preview is null && HasPresentedScene(terrain, constructionRevision, minimumSequence);

    internal bool HasPresentedPreview(VolumePublicationInfo terrain, ulong constructionRevision, ConstructionBox preview,
        uint previewColor = ReadyPreviewTint) =>
        _preview == preview && _previewColor == previewColor && HasPresentedScene(terrain, constructionRevision, 0);

    private bool HasPresentedScene(VolumePublicationInfo terrain, ulong constructionRevision, ulong minimumSequence) =>
        _ready && _stream is { } stream &&
        _built?.Revision == constructionRevision &&
        _publication.RendererEpoch == terrain.View.RendererEpoch && _publication.TerrainRevision == terrain.TerrainRevision &&
        _publication.CoverageGeneration == terrain.Generation &&
        stream.HasPresentedScene(_publication, _sceneRevision, minimumSequence);

    private bool TryStageBlock(D3D12PropCells stream, PropCellKey key, ConstructionBox box, ConstructionBlock block) =>
        ConstructionModels.Find(block.Type, Narrow(box.HalfExtent), out var rotation) is >= 0 and var shape
            ? TryStage(stream, key, box, FirstShapeModel + shape, rotation, uint.MaxValue)
            : TryStage(stream, key, box, preview: false, ConstructionModels.BlockTint(block.Type, block.Id, _colorGain));

    // The ghost of a placement is the box that has to be free.
    private bool TryStage(D3D12PropCells stream, PropCellKey key, ConstructionBox box, bool preview, uint tint) =>
        preview ? TryStage(stream, key, box, FirstGhostModel + GhostModel(box.HalfExtent, out var rotation), rotation, tint) :
            TryStage(stream, key, box, _firstModel + PlainModel(box.HalfExtent), Quaternion.Identity, tint);

    private static bool TryStage(D3D12PropCells stream, PropCellKey key, ConstructionBox box, int model, Quaternion rotation, uint tint)
    {
        if (stream.TryRequest(key, 1, out var request) != PropCellResult.Accepted)
            return false;
        var center = new PropPoint(box.Center.X, box.Center.Y, box.Center.Z);
        Span<PropPlacement> placement = [new(0, model, Vector3.Zero, Orientation(box) * rotation, 1, tint)];
        // Plants and stones on this stream fade in. Blocks, cables, craft parts and loose rocks are solid at once.
        if (stream.TryStage(request, center, placement, fadeIn: false) == PropCellResult.Accepted)
            return true;
        stream.CompleteWorker(request);
        return false;
    }

    private int FirstGhostModel => _firstModel + PlainExtents.Length;
    private int FirstCableModel => FirstGhostModel + GhostExtents.Length;
    private int FirstShapeModel => FirstCableModel + CableLengths.Length;

    private bool TryStageCable(D3D12PropCells stream, PropCellKey key, ConstructionState construction, PowerCable cable)
    {
        if (!BaseOperations.TryGetCenter(construction, cable.First, out var start) ||
            !BaseOperations.TryGetCenter(construction, cable.Second, out var end))
            return false;
        Span<PropPlacement> pieces = stackalloc PropPlacement[CablePlacements];
        var count = PlaceCable(FlightVector.Subtract(end, start), FirstCableModel, pieces);
        if (stream.TryRequest(key, count, out var request) != PropCellResult.Accepted)
            return false;
        if (stream.TryStage(request, new(start.X, start.Y, start.Z), pieces[..count], fadeIn: false) == PropCellResult.Accepted)
            return true;
        stream.CompleteWorker(request);
        return false;
    }

    /// <summary>Fills a cable with whole pieces. What is too long, at most 25 cm, ends inside the two devices.</summary>
    internal static int PlaceCable(PlanetVector way, int firstModel, Span<PropPlacement> pieces)
    {
        var length = (float)FlightVector.Length(way);
        var direction = new Vector3((float)way.X, (float)way.Y, (float)way.Z) / length;
        var axis = Vector3.Cross(Vector3.UnitX, direction);
        var orientation = direction.X < -0.9999f ? new Quaternion(0, 1, 0, 0) :
            Quaternion.Normalize(new(axis, 1 + direction.X));
        var rest = MathF.Max(1, MathF.Ceiling(length / CableLengths[^1] - 0.001f)) * CableLengths[^1];
        var offset = (length - rest) / 2;
        var count = 0;
        for (var piece = 0; piece < CableLengths.Length; piece++)
        {
            for (; rest >= CableLengths[piece]; rest -= CableLengths[piece])
            {
                pieces[count] = new((uint)count, firstModel + piece, direction * (offset + CableLengths[piece] / 2), orientation, 1, CableTint);
                offset += CableLengths[piece];
                count++;
            }
        }
        return count;
    }

    private int FirstOutpostModel => FirstShapeModel + ConstructionModels.Shapes.Length;
    private int FirstWreckModel => FirstOutpostModel + OutpostModels.Count;
    private int FirstWearModel => FirstWreckModel + WreckModels.Count;

    private static List<(OutpostSite Site, int First, bool Worn)> PlanOutpostCells(OutpostScene? outposts)
    {
        var cells = new List<(OutpostSite, int, bool)>();
        foreach (var site in outposts?.Sites ?? [])
        {
            for (var first = 0; first < site.Plan.Parts.Length; first += OutpostCellParts)
                cells.Add((site, first, false));
            for (var first = 0; first < site.Wear.Patches.Length; first += OutpostCellParts)
                cells.Add((site, first, true));
        }
        return cells;
    }

    private bool IsShownOutpostCell(OutpostSite site, int first, bool worn, OutpostState changes)
    {
        if (_outposts?.Sites.Contains(site) != true)
            return false;
        var (before, after) = (_outposts.Changes.Find(site.Number), changes.Find(site.Number));
        if (before == after)
            return true;
        if (worn)
        {
            foreach (var patch in site.Wear.Patches.AsSpan(first..Math.Min(first + OutpostCellParts, site.Wear.Patches.Length)))
                if ((before?.IsTaken(patch.Part) == true) != (after?.IsTaken(patch.Part) == true))
                    return false;
            return true;
        }
        // A searched crate looks different.
        if (before?.Opened != after?.Opened)
            return false;
        for (var part = first; part < Math.Min(first + OutpostCellParts, site.Plan.Parts.Length); part++)
            if ((before?.IsTaken(part) == true) != (after?.IsTaken(part) == true))
                return false;
        return true;
    }

    private bool TryStageOutpost(D3D12PropCells stream, PropCellKey key, OutpostSite site, int first, OutpostState changes, bool fadeIn)
    {
        Span<PropPlacement> placements = stackalloc PropPlacement[OutpostCellParts];
        var (count, origin) = (0, default(PlanetVector));
        var change = changes.Find(site.Number);
        for (var part = first; part < Math.Min(first + OutpostCellParts, site.Plan.Parts.Length); part++)
        {
            if (change?.IsTaken(part) == true)
                continue;
            var item = site.Plan.Parts[part];
            var box = item.Box(site.Frame);
            if (count == 0)
                origin = box.Center;
            var model = OutpostModels.Find(item.Kind, out var turn) is >= 0 and var own ? FirstOutpostModel + own :
                WreckModels.Find(item.Kind) is >= 0 and var torn ? FirstWreckModel + torn :
                item.Kind == OutpostPartKind.Beam ? _firstModel + Array.IndexOf(PlainExtents, new(0.25f, 0.125f, 0.125f)) :
                FirstShapeModel + ConstructionModels.FindUpright(OutpostPart.BlockType(item.Kind)!.Value);
            var searched = item.Kind == OutpostPartKind.Crate && changes.IsOpened(site.Number, OutpostOperations.CrateOf(site.Plan, part));
            placements[count++] = new((uint)(part - first), model, Narrow(FlightVector.Subtract(box.Center, origin)),
                (item.Kind == OutpostPartKind.Ramp || item.Pose is not null ? Orientation(box) : Quaternion.Normalize(FrameOrientation(site.Frame) * OutpostModels.Turn(item.Turn))) * turn,
                1, WreckModels.Find(item.Kind) >= 0 ? WreckModels.Tint(item.Kind, OutpostScene.PartId(site.Number, part), site.Wear.Colors[part]) :
                    OutpostModels.Tint(item.Kind, OutpostScene.PartId(site.Number, part), searched, site.Wear.Colors[part]));
        }
        if (stream.TryRequest(key, OutpostCellParts, out var request) != PropCellResult.Accepted)
            return false;
        if (stream.TryStage(request, new(origin.X, origin.Y, origin.Z), placements[..count], fadeIn) == PropCellResult.Accepted)
            return true;
        stream.CompleteWorker(request);
        return false;
    }

    private bool TryStageWear(D3D12PropCells stream, PropCellKey key, OutpostSite site, int first, OutpostState changes, bool fadeIn)
    {
        Span<PropPlacement> placements = stackalloc PropPlacement[OutpostCellParts];
        var origin = site.Frame.ToWorld(site.Wear.Patches[first].Place);
        var turn = FrameOrientation(site.Frame);
        var (count, change) = (0, changes.Find(site.Number));
        for (var number = first; number < Math.Min(first + OutpostCellParts, site.Wear.Patches.Length); number++)
        {
            var patch = site.Wear.Patches[number];
            if (change?.IsTaken(patch.Part) == true)
                continue;
            var place = site.Frame.ToWorld(patch.Place);
            var (model, tint) = (0, 0u);
            if (patch.Kind != WearKind.Plant)
                (model, tint) = (FirstWearModel + WearModels.Find(patch.Kind), ConstructionModels.Pack(patch.Color));
            else if (_props?.Plant(patch.Plant, place, site.Plan.Seed ^ (ulong)number * 0x9E3779B97F4A7C15UL) is { } plant)
                (model, tint) = plant;
            else
                continue;
            placements[count++] = new((uint)(number - first), model, Narrow(FlightVector.Subtract(place, origin)),
                Quaternion.Normalize(turn * Orientation(new(default, patch.Along, patch.Up, patch.Across, default))), patch.Scale, tint);
        }
        if (stream.TryRequest(key, OutpostCellParts, out var request) != PropCellResult.Accepted)
            return false;
        if (stream.TryStage(request, new(origin.X, origin.Y, origin.Z), placements[..count], fadeIn) == PropCellResult.Accepted)
            return true;
        stream.CompleteWorker(request);
        return false;
    }

    private static Quaternion FrameOrientation(ConstructionFrame frame) => Orientation(new(default, frame.XAxis, frame.YAxis, frame.ZAxis, default));

    private static Quaternion Orientation(ConstructionBox box)
    {
        var (x, y, z) = (Narrow(box.XAxis), Narrow(box.YAxis), Narrow(box.ZAxis));
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
    }

    private static Vector3[] BlockExtents(ConstructionBlockType[] types)
    {
        var extents = new List<Vector3>();
        foreach (var type in types)
            for (byte orientation = 0; orientation < ConstructionOrientation.Count; orientation++)
            {
                if (!new ConstructionBlock(0, 0, 0, 0, 0, type, orientation).TryGetGridBounds(out var bounds))
                {
                    if (ConstructionBlocks.TryGet(type, out var definition) && definition.StaysLevel)
                        continue;
                    throw new InvalidOperationException("A block type has no size.");
                }
                var extent = new Vector3(bounds.MaxX - bounds.MinX, bounds.MaxY - bounds.MinY, bounds.MaxZ - bounds.MinZ) *
                    (float)(ConstructionGridBounds.CellMeters / 2);
                if (!extents.Contains(extent))
                    extents.Add(extent);
            }
        return [.. extents];
    }

    private static int PlainModel(PlanetVector halfExtent) =>
        Array.IndexOf(PlainExtents, Narrow(halfExtent)) is >= 0 and var model
            ? model : throw new ArgumentException("No block has this size.", nameof(halfExtent));

    private static int GhostModel(PlanetVector halfExtent, out Quaternion rotation)
    {
        for (var model = 0; model < GhostExtents.Length; model++)
            if (ConstructionModels.TryTurn(GhostExtents[model], Narrow(halfExtent), out rotation))
                return model;
        throw new ArgumentException("No block has this size.", nameof(halfExtent));
    }

    private static Vector3 Narrow(PlanetVector value) => new((float)value.X, (float)value.Y, (float)value.Z);

    internal static RenderMesh BuildMesh(Vector3 extent) =>
        ColorBlockTemplate((CookedStaticAsset.UseLegacy ? LegacyBlockTemplate : BlockTemplate).Value, extent);

    internal static RenderMesh LoadCookedBlockTemplate()
    {
        var template = CookedStaticAsset.LoadProp("ConstructionBlock", 12, 0.217f).Mesh;
        if (template.Positions.Length != 24 || template.Indices.Length != 36)
            throw new InvalidDataException("The construction block requires six ordered quad faces.");
        foreach (var position in template.Positions)
        {
            if (Vector3.Abs(position) != new Vector3(0.125f))
                throw new InvalidDataException("The construction mesh must match the centered 25 cm block.");
        }
        return template;
    }

    internal static RenderMesh ColorBlockTemplate(RenderMesh template, Vector3 extent)
    {
        ReadOnlySpan<uint> faceColors = [0xffa89d90, 0xffc0b7af, 0xffb0a697, 0xffc6bcb0, 0xff82796d, 0xffdcd3c8];
        var positions = new Vector3[24];
        var colors = new uint[24];
        Vector3 scale = extent * 8;
        for (int index = 0; index < positions.Length; index++)
        {
            positions[index] = template.Positions[index] * scale;
            colors[index] = faceColors[index / 4];
        }
        return RenderMesh.Create(positions, template.Indices, colors);
    }

    internal static RenderMesh CreateLegacyBlockTemplate()
    {
        const float h = 0.125f;
        ReadOnlySpan<Vector3> corners =
        [
            new(-h, -h, -h), new(h, -h, -h), new(-h, h, -h), new(h, h, -h),
            new(-h, -h, h), new(h, -h, h), new(-h, h, h), new(h, h, h),
        ];
        ReadOnlySpan<int> faceCorners = [0, 2, 3, 1, 4, 5, 7, 6, 0, 4, 6, 2, 1, 3, 7, 5, 0, 1, 5, 4, 2, 6, 7, 3];
        var positions = new Vector3[24];
        var indices = new uint[36];
        for (int face = 0; face < 6; face++)
        {
            uint vertex = (uint)(face * 4);
            for (int corner = 0; corner < 4; corner++)
                positions[vertex + corner] = corners[faceCorners[(int)vertex + corner]];
            uint[] winding = [vertex, vertex + 1, vertex + 2, vertex, vertex + 2, vertex + 3];
            winding.CopyTo(indices, face * 6);
        }
        CookedStaticAsset.Trace("legacy", "ConstructionBlock", 12);
        return RenderMesh.Create(positions, indices);
    }
}
