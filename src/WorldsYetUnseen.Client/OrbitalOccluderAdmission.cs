using Groundwork.Rendering;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

// These are the two opaque terrain factories used by ProceduralRenderHost, never prop pipelines.
// Both disable blending and write depth. PBR terrain returns alpha=1 without discard; vertex
// terrain also writes every covered sample. Texture alpha is not an opacity control on either path.
internal enum OrbitalTerrainProfile { Unknown, OpaqueVertexTerrain, OpaquePbrTerrain }

internal readonly struct OrbitalOccluderAdmission
{
    private readonly PlanetSolidCoreCertificate? _proof;
    private readonly OrbitalTerrainProfile _profile;
    internal ulong DestinationEpoch { get; }
    internal double RadiusMeters => _proof?.RadiusMeters ?? 0;
    // Immutable diagnostic sidecar only; carries no charged lease or native resource.
    internal PlanetSolidCoreCertificate? CaptureProof => _proof;
    internal VolumePublicationInfo Source => _proof?.Terrain ?? default;

    private OrbitalOccluderAdmission(PlanetSolidCoreCertificate proof, ulong destinationEpoch, OrbitalTerrainProfile profile)
    {
        _proof = proof;
        DestinationEpoch = destinationEpoch;
        _profile = profile;
    }

    // Only the existing charged reader can issue a proof for the complete immutable edit snapshot.
    // Shallow cavities/removals shrink its radius; a destroyed core simply supplies no proof.
    internal static OrbitalOccluderAdmission FromCommitted(VolumeStreamingLease lease, PlanetDescriptor descriptor,
        VolumePublicationInfo current, ulong destinationEpoch, OrbitalTerrainProfile profile)
    {
        if (lease.Info != current || !lease.TryGetSolidCoreCertificate(out var proof) || proof is null ||
            !proof.Matches(descriptor, current) || current.View.RendererEpoch == ulong.MaxValue ||
            destinationEpoch != current.View.RendererEpoch + 1 || !IsOpaque(profile))
            return default;
        return new(proof, destinationEpoch, profile);
    }

    internal OrbitalOccluderReason Evaluate(PlanetDescriptor descriptor, VolumePublicationInfo? current,
        ulong destinationEpoch, OrbitalTerrainProfile profile)
    {
        if (_proof is null) return OrbitalOccluderReason.NoAuthoritativeProof;
        if (_proof.Descriptor != descriptor) return OrbitalOccluderReason.IdentityMismatch;
        if (current is not { } publication || publication != _proof.Terrain)
            return OrbitalOccluderReason.StalePublication;
        if (destinationEpoch == 0 || destinationEpoch != DestinationEpoch)
            return OrbitalOccluderReason.StaleEpoch;
        if (!IsOpaque(profile) || profile != _profile) return OrbitalOccluderReason.UnprovenOpacity;
        return OrbitalOccluderReason.Eligible;
    }

    internal RenderFrame Guard(RenderFrame frame, PlanetDescriptor descriptor, VolumePublicationInfo? current,
        ulong destinationEpoch, OrbitalTerrainProfile profile) =>
        Evaluate(descriptor, current, destinationEpoch, profile) == OrbitalOccluderReason.Eligible ? frame : Suppress(frame);

    internal static bool IsOpaque(OrbitalTerrainProfile profile) =>
        profile is OrbitalTerrainProfile.OpaqueVertexTerrain or OrbitalTerrainProfile.OpaquePbrTerrain;

    internal static RenderFrame Suppress(RenderFrame frame) => frame.Scene is { } scene
        ? frame with { Scene = scene with { SuppressOrbitalHorizon = true } } : frame;
}

internal enum OrbitalOccluderReason
{
    NotRequested, NoAuthoritativeProof, IdentityMismatch, StalePublication, StaleEpoch,
    UnprovenOpacity, IncompleteGeometry, Eligible
}
