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
    private const int SolidModelCount = 4;
    private const int ConstructionCellLayer = 6;
    private static readonly PropCellKey PreviewCell = new(0, 0, ConstructionCellLayer + 1);
    private static readonly Lazy<RenderMesh> LegacyBlockTemplate = new(CreateLegacyBlockTemplate);
    private static readonly Lazy<RenderMesh> BlockTemplate = new(() => CookedStaticAsset.WithLegacyFallback("ConstructionBlock",
        LoadCookedBlockTemplate, LegacyBlockTemplate));

    private D3D12PropCells? _stream;
    private ReferenceProps? _props;
    private int _firstModel;
    private PropPublication _publication;
    private ConstructionState? _built;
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

    internal void Attach(D3D12Renderer renderer, ReferenceProps? props = null)
    {
        var decorativeAssets = props is null ? ReadOnlySpan<D3D12PropAsset>.Empty : props.RenderAssets;
        var assets = new D3D12PropAsset[decorativeAssets.Length + 2 * SolidModelCount + (LooseBodiesEnabled ? 1 : 0)];
        decorativeAssets.CopyTo(assets);
        _firstModel = decorativeAssets.Length;
        for (var shape = 0; shape < SolidModelCount; shape++)
        {
            var extent = shape == 0 ? new Vector3(0.125f) : new Vector3(
                shape == 1 ? 0.25f : 0.125f, shape == 2 ? 0.25f : 0.125f, shape == 3 ? 0.25f : 0.125f);
            var mesh = BuildMesh(extent);
            var radius = extent.Length() * 1.00001f;
            // Model IDs 1–4 are used by decorative props on this stream.
            assets[_firstModel + shape] = new(new((uint)(5 + shape), 5, radius, 1000, 32, 40), mesh, mesh);
            assets[_firstModel + SolidModelCount + shape] = new(new((uint)(9 + shape), 6, radius, 12, 4, 6), mesh, mesh)
                { Transparent = true };
        }

        if (LooseBodiesEnabled)
        {
            _looseModel = assets.Length - 1;
            var mesh = RenderMesh.Create([new(0.18f,0,0),new(-0.18f,0,0),new(0,0.18f,0),new(0,-0.18f,0),new(0,0,0.18f),new(0,0,-0.18f)],
                [0,2,4,2,1,4,1,3,4,3,0,4,2,0,5,1,2,5,3,1,5,0,3,5],
                [0xff99958c,0xff8a8882,0xffaaa69c,0xff7c7b76,0xffb3afa5,0xff77756e]);
            assets[_looseModel] = new(new(13, 5, 0.181f, 1000, 32, 40), mesh, mesh);
        }
        var decorativeCells = props?.CellCapacity ?? 0;
        var maxCells = decorativeCells + ConstructionState.MaximumBlocks + 1 + (CraftEnabled ? 6 : 0) + (LooseBodiesEnabled ? LooseBodyCapacity : 0);
        var maxInstances = (props?.InstanceCapacity ?? 0) + ConstructionState.MaximumBlocks + 1 + (CraftEnabled ? 6 : 0) + (LooseBodiesEnabled ? LooseBodyCapacity : 0);
        var perCell = props?.InstancesPerCell ?? 1;
        _stream = new(new(maxCells, maxCells, maxInstances, maxInstances, assets.Length * 2),
            perCell, props?.RenderSeed ?? 0, 1, assets, props?.Fade ?? default);
        renderer.AttachPropCells(_stream);
        props?.UseAttachedStream(_stream);
        _props = props;
        _publication = default;
        _built = null;
        _preview = null;
        _sceneRevision = 0;
        _ready = false;
    }

    internal bool Update(Guid world, VolumePublicationInfo terrain, ConstructionState construction,
        ConstructionBox? preview = null, uint previewColor = ReadyPreviewTint, ModularCraftState? craft = null, ReadOnlySpan<LooseBodySnapshot> looseBodies = default, ulong looseSequence = 0)
    {
        if (_stream is not { } stream || world == Guid.Empty || terrain.Generation == 0 || craft is not null && !CraftEnabled)
            return false;
        var publication = new PropPublication(world, terrain.View.RendererEpoch, terrain.TerrainRevision, terrain.Generation);
        var newCut = publication != _publication;
        var sameBlocks = ReferenceEquals(_built, construction);
        var samePreview = _preview == preview && (preview is null || _previewColor == previewColor);
        if (!looseBodies.IsEmpty && !LooseBodiesEnabled || looseBodies.Length > LooseBodyCapacity) return false;
        var sameLoose = _looseSequence == looseSequence;
        var sameCraft = _craft == craft;
        if (!newCut && _ready && sameBlocks && samePreview && sameCraft && sameLoose)
            return true;

        if (newCut)
        {
            // Decorative terrain workers own their publication when both features share the stream.
            if (_props is { } props)
            {
                if (!props.HasPublished(terrain))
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
        var required = new PropCellKey[looseStart + looseBodies.Length];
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
        var decorative = _props is null ? ReadOnlySpan<PropCellKey>.Empty : _props.RenderCoverage;
        var coverage = new PropCellKey[decorative.Length + required.Length];
        decorative.CopyTo(coverage);
        required.AsSpan().CopyTo(coverage.AsSpan(decorative.Length));

        _publication = publication;
        _built = construction;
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
                if (!TryStage(stream, required[index], boxes[index], preview: false, uint.MaxValue))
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

    private bool TryStage(D3D12PropCells stream, PropCellKey key, ConstructionBox box, bool preview, uint tint)
    {
        if (stream.TryRequest(key, 1, out var request) != PropCellResult.Accepted)
            return false;
        var center = new PropPoint(box.Center.X, box.Center.Y, box.Center.Z);
        var model = _firstModel + (box.HalfExtent.X > 0.1875 ? 1 : box.HalfExtent.Y > 0.1875 ? 2 : box.HalfExtent.Z > 0.1875 ? 3 : 0);
        if (preview)
            model += SolidModelCount;
        var x = box.XAxis;
        var y = box.YAxis;
        var z = box.ZAxis;
        var basis = new Matrix4x4(
            (float)x.X, (float)x.Y, (float)x.Z, 0,
            (float)y.X, (float)y.Y, (float)y.Z, 0,
            (float)z.X, (float)z.Y, (float)z.Z, 0,
            0, 0, 0, 1);
        var orientation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(basis));
        Span<PropPlacement> placement = [new(0, model, Vector3.Zero, orientation, 1, tint)];
        // Plants and stones on this stream fade in. Blocks, craft parts and loose rocks are solid at once.
        if (stream.TryStage(request, center, placement, fadeIn: false) == PropCellResult.Accepted)
            return true;
        stream.CompleteWorker(request);
        return false;
    }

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
