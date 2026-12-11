using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

/// <summary>Game/save capacity follows intended membership, including commands retained across rejected ticks.</summary>
internal sealed class LooseBodyDemoState(LooseBodyFleet fleet)
{
    internal LooseBodySnapshot[] Snapshots { get; } = new LooseBodySnapshot[LooseBodyCheckpoint.MaximumBodies];
    internal int CommittedCount { get; private set; }
    internal int IntendedCount { get; private set; }
    internal bool HasPendingChanges { get; private set; }
    internal bool Ready => fleet.Publication.Sequence != 0;

    internal bool TryRestore(ReadOnlySpan<LooseBodySnapshot> restored)
    {
        if (Ready || HasPendingChanges || restored.Length > LooseBodyCheckpoint.MaximumBodies || !fleet.TryQueueRestore(restored)) return false;
        IntendedCount = restored.Length; HasPendingChanges = true; return true;
    }
    internal bool TryAdd(LooseSphereState body, LooseSphereSettings settings)
    {
        if (IntendedCount >= LooseBodyCheckpoint.MaximumBodies || !fleet.TryQueueAdd(body, settings, out _)) return false;
        IntendedCount++; HasPendingChanges = true; return true;
    }
    internal bool TryReset()
    {
        // A queued addition cannot be removed through the committed-only removal API.
        // Retain every existing command until its adoption instead of pretending it was cancelled.
        if (!Ready || HasPendingChanges) return false;
        for (int i = 0; i < CommittedCount; i++)
            if (!fleet.TryQueueRemove(Snapshots[i].Id)) throw new InvalidOperationException("Committed loose body cannot be removed in serialized host.");
        IntendedCount = 0; HasPendingChanges = true; return true;
    }
    internal void Adopted()
    {
        RefreshCommitted();
        if (CommittedCount != IntendedCount) throw new InvalidOperationException("Adopted loose-body membership differs from the admitted game capacity.");
        HasPendingChanges = false;
    }
    internal void RefreshCommitted()
    {
        if (!Ready || !fleet.CopySnapshot(fleet.Publication, Snapshots, out var count))
            throw new InvalidOperationException("No committed loose-body publication is available.");
        CommittedCount = count;
    }
    internal byte[] CaptureCommitted()
    {
        RefreshCommitted();
        var data = new byte[LooseBodyCheckpoint.HeaderBytes + CommittedCount * LooseBodyCheckpoint.RecordBytes];
        if (LooseBodyCheckpoint.Write(Snapshots.AsSpan(0, CommittedCount), data) != data.Length)
            throw new InvalidDataException("Loose body checkpoint exceeds its bounded section.");
        return data;
    }
}
