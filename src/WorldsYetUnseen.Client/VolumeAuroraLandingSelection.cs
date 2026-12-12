using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal static partial class VolumeAuroraProfile
{
    // Only the saved-landing startup path opts into this planning preference.
    // Rebind to the actual midpoint and retain the preference only when the
    // engine's existing support-halo test covers both protected endpoints.
    internal static VolumeStreamingSelection SelectRestoredLanding(PlanetDescriptor descriptor,
        PlanetVector player, PlanetVector foot)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        _ = descriptor.SampleAt(player);
        _ = descriptor.SampleAt(foot);
        var midpoint = new PlanetVector((player.X + foot.X) / 2,
            (player.Y + foot.Y) / 2, (player.Z + foot.Z) / 2);
        var east = new PlanetVector(1, 0, 0);
        const int supportCells = 12;
        var baseline = Select(descriptor, midpoint, east, supportCells);
        var halfBrick = descriptor.CellSizeMeters * (PlanetDescriptor.BrickEdge / 2d);
        VolumeStreamingSelection preferred;
        try
        {
            preferred = VolumeStreamingSelection.Select(descriptor,
                new(midpoint.X + halfBrick, midpoint.Y + halfBrick, midpoint.Z + halfBrick),
                east, width: SelectionWidth, supportCells: supportCells);
        }
        catch (ArgumentOutOfRangeException)
        {
            // A valid original window near the density domain edge can have
            // an unsupported shifted planning focus. Preserve the baseline.
            return baseline;
        }
        var rebound = VolumeStreamingSelection.Select(descriptor, midpoint, east,
            width: SelectionWidth, supportCells: supportCells, previous: preferred);
        if (rebound.Minimum != preferred.Minimum || rebound.Camera != baseline.Camera ||
            rebound.SupportCells != baseline.SupportCells || !Retains(player) || !Retains(foot))
            return baseline;
        return rebound.WithFineMeshes();

        // With width four and support twelve, the default floor-anchored
        // window also encloses its supplied quantized point's halo (the point
        // lies 64..95 cells from its origin). Thus a matching minimum proves
        // coverage even if Select used its default instead of retaining previous.
        bool Retains(PlanetVector point)
        {
            try
            {
                return VolumeStreamingSelection.Select(descriptor, point, east,
                    width: SelectionWidth, supportCells: supportCells, previous: rebound).Minimum == rebound.Minimum;
            }
            catch (ArgumentOutOfRangeException)
            {
                // A rejected endpoint halo can make the planner's default
                // window cross the density-domain edge. Keep the baseline.
                return false;
            }
        }
    }
}
