using System.Security.Cryptography;
using Groundwork.Rendering;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class ReferenceProps
{
    // Explicitly opt-in; ordinary sessions allocate no receipt collections.
    internal bool EnableQualificationReceipts { get; init; }
    private Dictionary<PropCellKey, byte[]>? _qualificationReceipts;
    internal int QualificationInstances { get; private set; }
    private (PropInstanceId Id, LatticeCoordinate Support, PlanetVector Position)? _qualificationTree;
    internal int QualificationPendingRequests => _running?.Requests.Count ?? 0;
    internal (PropInstanceId Id, LatticeCoordinate Support, PlanetVector Position) QualificationTree => _qualificationTree
        ?? throw new InvalidOperationException("The actual reference sampler produced no tree support target.");

    private void QualificationReset()
    {
        if (!EnableQualificationReceipts) return;
        _qualificationReceipts ??= [];
        _qualificationReceipts.Clear();
        QualificationInstances = 0;
        _qualificationTree = null;
    }

    private void QualificationRecord(Cell cell)
    {
        if (!EnableQualificationReceipts) return;
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var placement in cell.Placements.OrderBy(p => p.Ordinal))
        {
            // These are actual accepted sampler outputs, not regenerated expected values.
            var id = new PropInstanceId(planet.Descriptor.Seed, Recipe, cell.Request.Cell, placement.Ordinal);
            writer.Write(id.Seed); writer.Write(id.Recipe);
            writer.Write(id.Cell.X); writer.Write(id.Cell.Y); writer.Write(id.Cell.Z); writer.Write(id.Ordinal);
            writer.Write(placement.ModelIndex);
            writer.Write(cell.Origin.X); writer.Write(cell.Origin.Y); writer.Write(cell.Origin.Z);
            writer.Write(placement.Translation.X); writer.Write(placement.Translation.Y); writer.Write(placement.Translation.Z);
            writer.Write(placement.Orientation.X); writer.Write(placement.Orientation.Y);
            writer.Write(placement.Orientation.Z); writer.Write(placement.Orientation.W);
            writer.Write(placement.Scale); writer.Write(placement.Tint);
            if (placement.ModelIndex == 2 && _qualificationTree is null)
            {
                var foot = new PlanetVector(cell.Origin.X + placement.Translation.X,
                    cell.Origin.Y + placement.Translation.Y, cell.Origin.Z + placement.Translation.Z);
                _qualificationTree = (id, planet.Descriptor.SampleAt(foot).Vertex, foot);
            }
        }
        _qualificationReceipts![cell.Request.Cell] = buffer.ToArray();
        QualificationInstances += cell.Placements.Length;
    }

    internal string QualificationDigest()
    {
        if (!EnableQualificationReceipts || _qualificationReceipts is not { Count: > 0 } receipts || QualificationInstances == 0)
            throw new InvalidOperationException("No accepted reference prop placement receipts.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var pair in receipts.OrderBy(p => p.Key.X).ThenBy(p => p.Key.Y).ThenBy(p => p.Key.Z))
            hash.AppendData(pair.Value);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
