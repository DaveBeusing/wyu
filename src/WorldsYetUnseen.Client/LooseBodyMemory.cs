using System.Runtime.CompilerServices;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

/// <summary>Upper bound of all additional CPU memory that loose rocks can need at once, for the WP18 limit of 8 MiB.
/// It follows from admission limits and data layouts, so it holds for every terrain within the given mesh budget on every machine.
/// Cave worlds have a larger mesh budget, whose bound exceeds the limit.</summary>
internal readonly record struct LooseBodyMemory(long CollisionBytesPerGeneration, long FleetBytes, long PublicationBytes, long SnapshotBytes)
{
    internal const long LimitBytes = 8 * 1024 * 1024;
    /// <summary>The streaming budget admits two retained generations and one for each of its four work classes.</summary>
    internal const int Generations = 6;
    // The engine's own memory check reserves the same stack for building the collision data and for a query.
    private const long StackBytes = 128 * 1024, ArrayHeaderBytes = 32;
    internal long CollisionBytes => checked(Generations * CollisionBytesPerGeneration);
    internal long PeakBytes => checked(CollisionBytes + FleetBytes + PublicationBytes + SnapshotBytes + StackBytes);

    /// <summary>The bound with the budgets that the game really uses for loose rocks on the reference planet.</summary>
    internal static LooseBodyMemory OnReferencePlanet(VolumeStreamingSelection selection) =>
        Bound(selection, VolumeExploration.ReferenceMeshBytes, LooseBodyFleetOwner.WithPublicationQuota(GameHost.WorldQuota).Publication.BackingBytes);

    /// <summary>Charges the mesh plan and the request records to the rocks as well, because the engine reports them only together
    /// with the collision data. The result is therefore slightly too large, never too small.</summary>
    internal static LooseBodyMemory Bound(VolumeStreamingSelection selection, long meshBytes, long publicationBytes) => new(
        VolumeStreamingCoordinator.RequiredCpuBytes(selection, meshBytes) - meshBytes - (long)selection.Requests.Length * PlanetBrickStore.BrickPayloadBytes,
        LooseBodyFleet.FixedStorageBytes,
        publicationBytes,
        // The committed snapshot and one comparison copy, both for a full fleet.
        2 * (ArrayHeaderBytes + (long)LooseBodyFleet.Capacity * Unsafe.SizeOf<LooseBodySnapshot>()));

    public override string ToString() => FormattableString.Invariant(
        $"peak={PeakBytes} limit={LimitBytes} generations={Generations} collision={CollisionBytes} fleet={FleetBytes} publication={PublicationBytes} snapshots={SnapshotBytes} stack={StackBytes}");
}
