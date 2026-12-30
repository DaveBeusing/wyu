using Groundwork.Core;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal readonly record struct LooseBodyFleetStep(VolumePhysicsReadStatus ReadStatus, LooseBodyFleetProposal Proposal);

/// <summary>Serial host-owned physics read and proposal; no worker, queued request or per-tick completion object.</summary>
internal sealed class LooseBodyFleetOwner : IDisposable
{
    private readonly VolumeStreamingCoordinator terrain;
    private bool disposed;
    /// <summary>Projected contact is the default. WYU_WP18_PROJECTED_CONTACT=0 selects the original path for comparisons; its trajectories differ.</summary>
    internal static bool ProjectedContactRequested { get; } = Environment.GetEnvironmentVariable("WYU_WP18_PROJECTED_CONTACT") != "0";
    /// <summary>Rocks of the demo collide with each other. WYU_WP18_BODY_CONTACTS=0 turns this off for comparisons, and the original path cannot do it.
    /// The frame gate stacks its sleepers on reused resting places, so its rocks must pass through each other.</summary>
    internal static bool BodyContactsRequested { get; } = ProjectedContactRequested && !LooseBodyGate.Enabled &&
        Environment.GetEnvironmentVariable("WYU_WP18_BODY_CONTACTS") != "0";
    internal LooseBodyFleet Fleet { get; }
    internal LooseBodyFleetOwner(VolumeStreamingCoordinator terrain, bool projectedContact, bool bodyContacts = false)
    {
        if (bodyContacts && !projectedContact) throw new ArgumentException("Rocks collide with each other only with projected contact.", nameof(bodyContacts));
        this.terrain = terrain;
        Fleet = bodyContacts ? LooseBodyFleet.CreateWithBodyContacts() : projectedContact ? LooseBodyFleet.CreateWithProjectedContact() : LooseBodyFleet.CreateWithOriginalContact();
        if (!Fleet.TryBindPublicationValues(terrain))
            throw new InvalidOperationException("Loose body value participant must bind before the first BeginTick.");
    }
    internal static ResourceQuota WithPublicationQuota(ResourceQuota quota)
    {
        var shape = new PublicationQuota(1, LooseBodyFleet.PublicationPayloadBytes, quota.Jobs.ReceiptRecords, 0);
        return quota with { Publication = shape with { BackingBytes = PublicationStorageLayout.RequiredBackingBytes(shape, quota.Jobs) } };
    }
    internal LooseBodyFleetStep Prepare(BarrierStamp stamp)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var scratch = new Scratch(Fleet);
        try
        {
            var read = terrain.ReadPhysicsTick(stamp, ref scratch,
                static (scoped VolumePhysicsRead read, ref Scratch state) => state.Fleet.Prepare(read, out state.Proposal));
            if (read != VolumePhysicsReadStatus.Completed) Fleet.Cancel(scratch.Proposal);
            return new(read, scratch.Proposal);
        }
        catch { Fleet.Cancel(scratch.Proposal); throw; }
    }
    public void Dispose() => disposed = true;
    private struct Scratch(LooseBodyFleet fleet)
    {
        internal LooseBodyFleet Fleet = fleet;
        internal LooseBodyFleetProposal Proposal;
    }
}