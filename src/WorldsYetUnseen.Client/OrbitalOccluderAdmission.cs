namespace WorldsYetUnseen.Client;

// An eligibility statement from a trusted world/geometry proof producer, not a proof generator.
// The current live-world builder has no such producer and always uses default (unavailable).
// In particular, geometric mesh closure or a nominal planet radius cannot create this authority.
internal readonly record struct OrbitalOccluderAdmission(
    Guid World, Guid Planet, ulong SnapshotRevision, ulong CurrentRevision,
    ulong SnapshotEpoch, ulong CurrentEpoch, bool HasAuthoritativeProof,
    bool CompleteBounds, bool CompleteCoverage, bool Opaque,
    bool HasDestructiveChanges, bool HasOpenings)
{
    internal OrbitalOccluderReason Evaluate(Guid world, Guid planet)
    {
        if (!HasAuthoritativeProof) return OrbitalOccluderReason.NoAuthoritativeProof;
        if (world == Guid.Empty || planet == Guid.Empty || World != world || Planet != planet)
            return OrbitalOccluderReason.IdentityMismatch;
        if (SnapshotRevision != CurrentRevision) return OrbitalOccluderReason.StaleRevision;
        if (SnapshotEpoch == 0 || SnapshotEpoch != CurrentEpoch) return OrbitalOccluderReason.StaleEpoch;
        if (!CompleteBounds) return OrbitalOccluderReason.IncompleteBounds;
        if (!CompleteCoverage) return OrbitalOccluderReason.IncompleteCoverage;
        if (HasDestructiveChanges) return OrbitalOccluderReason.DestructiveChanges;
        if (HasOpenings) return OrbitalOccluderReason.Openings;
        if (!Opaque) return OrbitalOccluderReason.UnprovenOpacity;
        return OrbitalOccluderReason.Eligible;
    }
}

internal enum OrbitalOccluderReason
{
    NotRequested, NoAuthoritativeProof, IdentityMismatch, StaleRevision, StaleEpoch,
    IncompleteBounds, IncompleteCoverage, DestructiveChanges, Openings,
    UnprovenOpacity, IncompleteGeometry, Eligible
}
