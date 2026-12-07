using System.Collections.Concurrent;
using Groundwork.Core;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal readonly record struct LooseBodyFleetStep(VolumePhysicsReadStatus ReadStatus, LooseBodyFleetProposal Proposal);

/// <summary>One dedicated worker and one pending operation; the host serializes edits, lifecycle and adoption.</summary>
internal sealed class LooseBodyFleetOwner : IDisposable
{
    private readonly BlockingCollection<Request> requests = new(1);
    private readonly Thread worker;
    private int busy;
    private bool disposed;
    internal LooseBodyFleet Fleet { get; } = new();
    internal LooseBodyFleetOwner()
    {
        worker = new Thread(Run) { IsBackground = true, Name = "WYU loose bodies" };
        worker.Start();
    }
    internal Task<LooseBodyFleetStep> PrepareAsync(VolumeStreamingCoordinator terrain, BarrierStamp stamp)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0)
            throw new InvalidOperationException("Only one fleet proposal may be pending.");
        var completion = new TaskCompletionSource<LooseBodyFleetStep>(TaskCreationOptions.RunContinuationsAsynchronously);
        try { requests.Add(new(terrain, stamp, completion)); }
        catch { Volatile.Write(ref busy, 0); throw; }
        return completion.Task;
    }
    private void Run()
    {
        foreach (var request in requests.GetConsumingEnumerable())
        {
            LooseBodyFleetStep result = default; Exception? error = null;
            var scratch = new Scratch(Fleet);
            try
            {
                var read = request.Terrain.ReadPhysicsTick(request.Stamp, ref scratch,
                    static (scoped VolumePhysicsRead terrain, ref Scratch scratch) => scratch.Fleet.Prepare(terrain, out scratch.Proposal));
                if (read != VolumePhysicsReadStatus.Completed) Fleet.Cancel(scratch.Proposal);
                result = new(read, scratch.Proposal);
            }
            catch (Exception failure) { Fleet.Cancel(scratch.Proposal); error = failure; }
            finally { Volatile.Write(ref busy, 0); }
            if (error is null) request.Completion.TrySetResult(result);
            else request.Completion.TrySetException(error);
        }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; requests.CompleteAdding(); worker.Join(); requests.Dispose();
    }
    private sealed record Request(VolumeStreamingCoordinator Terrain, BarrierStamp Stamp, TaskCompletionSource<LooseBodyFleetStep> Completion);
    private struct Scratch(LooseBodyFleet fleet)
    {
        internal LooseBodyFleet Fleet = fleet;
        internal LooseBodyFleetProposal Proposal;
    }
}
