using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private string ScanClimbNotice => $"Scan held while you climb. Press {Keys.Name(GameKey.Scan)} at the surface.";
    private string ScanHeldNotice => RefusedScanNotice(VolumeQueryStatus.CoverageUnavailable, Keys.Name(GameKey.Scan));

    /// <summary>Reads the published terrain once. It never loads terrain and changes nothing.</summary>
    private string ScanTerrain(VolumeStreamingCoordinator terrain, PlanetWalkState state)
    {
        if (terrain.Statistics.Stopped)
            return TerrainClosedNotice;
        if (cave is null)
        {
            var hit = TraceTerrainAim(terrain, state, out var status, out _);
            if (status is not (VolumeQueryStatus.Contact or VolumeQueryStatus.Clear))
                return RefusedScanNotice(status, Keys.Name(GameKey.Scan));
            var rock = hit is null ? "no rock within 10 m of your aim" : (ReferenceTerrainMaterial)hit.Value.Material switch
            {
                ReferenceTerrainMaterial.Basalt => "basalt",
                ReferenceTerrainMaterial.OchreStone => "ochre stone",
                _ => "unknown rock",
            };
            return $"Scanner: {rock}\nThis world has no ore. Ember Caves and Ember Ridges have some.";
        }

        using var lease = terrain.TryRead();
        return lease is not null && lease.Info == _published && InventoryOrePreview.TryScan(lease, cave.Field, state.Position, out var scan)
            ? DescribeScan(scan, state.Position, () => ReadLookDirection(state)) : ScanHeldNotice;
    }

    private static string RefusedScanNotice(VolumeQueryStatus status, string scanKey) => status switch
    {
        VolumeQueryStatus.CoverageUnavailable => $"Scan held. The ground around you is still loading. Press {scanKey} again.",
        VolumeQueryStatus.BudgetExceeded => "Scan reached its work limit. Aim at closer terrain.",
        VolumeQueryStatus.Invalid => "Scan is invalid. Reopen the world from its last checkpoint.",
        _ => $"Scan was refused. Move or aim elsewhere, then press {scanKey} again.",
    };

    private static string DescribeScan(OreScan scan, PlanetVector foot, Func<PlanetVector> look)
    {
        if (scan.Nearest is not { } ore || PlanetBearing.Measure(foot, ore, look) is not { } bearing)
            return FormattableString.Invariant($"Scanner: no ore within {OreScanner.ReachMeters:0} m");
        var direction = bearing.Direction?.TrimEnd('.') ?? "At your feet";
        // A straight direction already says above or below.
        if (direction.StartsWith("Bearing", StringComparison.Ordinal))
            direction += Math.Abs(bearing.Altitude) < .5 ? " · level with you" : FormattableString.Invariant(
                $" · {Math.Abs(bearing.Altitude):0.0} m {(bearing.Altitude > 0 ? "above" : "below")}");
        return FormattableString.Invariant(
            $"Scanner: Ember ore {bearing.Distance:0.0} m\n{direction}\n{scan.Cells} ore {(scan.Cells == 1 ? "cell" : "cells")} within {OreScanner.ReachMeters:0} m");
    }
}
