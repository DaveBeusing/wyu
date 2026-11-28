using Groundwork.Rendering;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

// Probe of the current untextured fixed-resolution ProceduralGlobe layout. The source pair and
// protected flight path remain usable when the layout changes or its meshes have been expanded for texturing.
internal static class OrbitGroupPartition
{
    private const int FaceCountPerHalf = 3;
    private const int TilesPerAxis = 1 << 2;
    private const int PatchIntervals = PlanetCoordinates.IntervalsPerPatch;
    private const int PatchesPerFace = TilesPerAxis * TilesPerAxis;
    internal const int PositionsPerFace = PatchesPerFace * (PatchIntervals + 1) * (PatchIntervals + 1);
    internal const int IndicesPerFace = PatchesPerFace * PatchIntervals * PatchIntervals * 6;
    private const int MarkerPositions = 4;
    private const int MarkerIndices = 6;

    internal static bool TryPartition(RenderMeshPair source, out RenderMeshRegion? region)
    {
        region = null;
        if (source.First.Mesh.Positions.Length != FaceCountPerHalf * PositionsPerFace ||
            source.First.Mesh.Indices.Length != FaceCountPerHalf * IndicesPerFace ||
            source.Second.Mesh.Positions.Length != FaceCountPerHalf * PositionsPerFace + MarkerPositions ||
            source.Second.Mesh.Indices.Length != FaceCountPerHalf * IndicesPerFace + MarkerIndices)
            return false;

        var groups = new RenderMeshInstance[2 * FaceCountPerHalf + 1];
        if (!TrySplitHalf(source.First, groups.AsSpan(0, FaceCountPerHalf)) ||
            !TrySplitHalf(source.Second, groups.AsSpan(FaceCountPerHalf, FaceCountPerHalf)) ||
            !TrySlice(source.Second, FaceCountPerHalf * PositionsPerFace, MarkerPositions,
                FaceCountPerHalf * IndicesPerFace, MarkerIndices, out groups[^1]))
            return false;

        region = new RenderMeshRegion(groups);
        return true;
    }

    private static bool TrySplitHalf(RenderMeshInstance source, Span<RenderMeshInstance> groups)
    {
        for (var face = 0; face < groups.Length; face++)
        {
            if (!TrySlice(source, face * PositionsPerFace, PositionsPerFace,
                face * IndicesPerFace, IndicesPerFace, out groups[face]))
                return false;
        }

        return true;
    }

    private static bool TrySlice(RenderMeshInstance source, int firstPosition, int positionCount,
        int firstIndex, int indexCount, out RenderMeshInstance group)
    {
        group = default;
        var mesh = source.Mesh;
        var positions = mesh.Positions.Slice(firstPosition, positionCount);
        var indices = mesh.Indices.Slice(firstIndex, indexCount);
        var colors = mesh.Colors.IsEmpty ? ReadOnlySpan<uint>.Empty : mesh.Colors.Slice(firstPosition, positionCount);
        var rebasedIndices = new uint[indexCount];
        for (var index = 0; index < indexCount; index++)
        {
            var relative = unchecked(indices[index] - (uint)firstPosition);
            if (relative >= (uint)positionCount)
                return false;

            rebasedIndices[index] = relative;
        }

        group = new RenderMeshInstance(RenderMesh.Create(positions, rebasedIndices, colors), source.Translation);
        return true;
    }
}
