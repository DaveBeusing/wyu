using System.Collections.Concurrent;
using Groundwork.Core;
using Groundwork.Physics.Bepu;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal readonly record struct CraftSolverStep(SolverStatus Status, VolumePhysicsReadStatus ReadStatus,
    BarrierStamp Stamp, VolumePublicationInfo Terrain, AggregateBodyState Body,
    int Contacts, int ScannedTriangles, int TerrainSweeps, long PoolCapacityBytes, long WorkerAllocatedBytes = 0);

/// <summary>One bounded physical owner for BEPU. The caller serializes all terrain and Core changes
/// while awaiting SolveAsync, then performs a late terrain check before its atomic game-root commit.</summary>
internal sealed class CraftSolverOwner : IDisposable
{
    private readonly BlockingCollection<Request> requests = new(1);
    private readonly ManualResetEventSlim started = new();
    private readonly Thread thread;
    private Exception? startupFailure;
    private int busy;
    private bool disposed;

    internal CraftSolverOwner()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "WYU craft solver" };
        thread.Start(); started.Wait();
        if (startupFailure is { } failure)
        {
            thread.Join(); requests.Dispose(); started.Dispose();
            throw new InvalidOperationException("Could not start the craft solver owner.", failure);
        }
    }

    internal Task<CraftSolverStep> SolveAsync(VolumeStreamingCoordinator terrain, BarrierStamp stamp,
        ModularCraftState state, AggregateWrench wrench, PlanetVector gravity)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(terrain);
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0)
            throw new InvalidOperationException("Only one serialized craft proposal may be pending.");
        var completion = new TaskCompletionSource<CraftSolverStep>(TaskCreationOptions.RunContinuationsAsynchronously);
        try { requests.Add(new(terrain, stamp, state, wrench, gravity, completion)); }
        catch { Volatile.Write(ref busy, 0); throw; }
        return completion.Task;
    }

    private void Run()
    {
        SolverAdapter? adapter = null;
        try
        {
            adapter = new SolverAdapter(maximumRetainedPoolBytes: 16 * 1024 * 1024);
        }
        catch (Exception failure) { startupFailure = failure; }
        finally { started.Set(); }
        if (adapter is null) return;
        using (adapter)
        {
            var definitions = new[] { new SolverBody(ModularCraftFixture.Definition) };
            var states = new AggregateBodyState[1]; var forces = new AggregateWrench[1];
            var output = new AggregateBodyState[1]; var contacts = new SolverContact[SolverAdapter.MaximumContacts];
            foreach (var request in requests.GetConsumingEnumerable())
            {
                CraftSolverStep result = default;
                Exception? error = null;
                try
                {
                    long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
                    states[0] = request.State.Body; forces[0] = request.Wrench;
                    var data = new Scratch(adapter, definitions, states, forces, request.Gravity);
                    var read = request.Terrain.ReadPhysicsTick(request.Stamp, ref data,
                        static (scoped VolumePhysicsRead terrain, ref Scratch scratch) => scratch.Proposal = scratch.Adapter.Propose(
                            terrain, scratch.Definitions, scratch.States, scratch.Forces, scratch.Gravity));
                    var proposal = data.Proposal;
                    var copied = adapter.TryCopyProposal(proposal, read, request.Terrain, output, contacts);
                    var status = copied ? SolverStatus.Ready : read == VolumePhysicsReadStatus.Completed
                        ? proposal.Status == SolverStatus.Ready ? SolverStatus.StaleTerrain : proposal.Status
                        : SolverStatus.CoverageUnavailable;
                    result = new(status, read, request.Stamp, proposal.Terrain,
                        copied ? output[0] : request.State.Body, copied ? proposal.ContactCount : 0,
                        proposal.ScannedTriangles, proposal.TerrainSweeps, adapter.PoolCapacityBytes,
                        GC.GetAllocatedBytesForCurrentThread() - allocatedBefore);
                }
                catch (Exception failure) { error = failure; }
                finally { Volatile.Write(ref busy, 0); }
                if (error is null) request.Completion.TrySetResult(result);
                else request.Completion.TrySetException(error);
            }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true; requests.CompleteAdding();
        // Every admitted solver operation has finite geometry/topology/iteration bounds.
        thread.Join(); requests.Dispose(); started.Dispose();
    }

    private sealed record Request(VolumeStreamingCoordinator Terrain, BarrierStamp Stamp, ModularCraftState State,
        AggregateWrench Wrench, PlanetVector Gravity, TaskCompletionSource<CraftSolverStep> Completion);
    private struct Scratch(SolverAdapter adapter, SolverBody[] definitions, AggregateBodyState[] states,
        AggregateWrench[] forces, PlanetVector gravity)
    {
        internal SolverAdapter Adapter = adapter;
        internal SolverBody[] Definitions = definitions;
        internal AggregateBodyState[] States = states;
        internal AggregateWrench[] Forces = forces;
        internal PlanetVector Gravity = gravity;
        internal SolverProposal Proposal;
    }
}
