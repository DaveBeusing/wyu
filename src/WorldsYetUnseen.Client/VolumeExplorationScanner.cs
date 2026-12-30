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
            return $"Scanner: {rock}\nThis world has no ore. The Ember worlds have some.";
        }

        using var lease = terrain.TryRead();
        if (lease is null || lease.Info != _published ||
            !InventoryOrePreview.TryScan(lease, cave.Field, state.Position, CavePlanet.Ore, out var ore))
            return ScanHeldNotice;
        OreScan? coal = null;
        if (cave.HasCoal)
        {
            if (!InventoryOrePreview.TryScan(lease, cave.Field, state.Position, CavePlanet.Coal, out var seam))
                return ScanHeldNotice;
            coal = seam;
        }
        return DescribeScan(ore, coal, state.Position, () => ReadLookDirection(state));
    }

    private static string RefusedScanNotice(VolumeQueryStatus status, string scanKey) => status switch
    {
        VolumeQueryStatus.CoverageUnavailable => $"Scan held. The ground around you is still loading. Press {scanKey} again.",
        VolumeQueryStatus.BudgetExceeded => "Scan reached its work limit. Aim at closer terrain.",
        VolumeQueryStatus.Invalid => "Scan is invalid. Reopen the world from its last checkpoint.",
        _ => $"Scan was refused. Move or aim elsewhere, then press {scanKey} again.",
    };

    /// <param name="coal">The coal in range, or null in a world without coal.</param>
    private static string DescribeScan(OreScan ore, OreScan? coal, PlanetVector foot, Func<PlanetVector> look)
    {
        var found = string.Join('\n', new[] { DescribeDeposit("Ember ore", "ore", ore, foot, look),
            DescribeDeposit("Coal", "coal", coal ?? default, foot, look) }.OfType<string>());
        return found.Length > 0 ? $"Scanner: {found}" : FormattableString.Invariant(
            $"Scanner: no ore{(coal is null ? "" : " or coal")} within {OreScanner.ReachMeters:0} m");
    }

    private static string? DescribeDeposit(string name, string cells, OreScan scan, PlanetVector foot, Func<PlanetVector> look)
    {
        if (scan.Nearest is not { } nearest || PlanetBearing.Measure(foot, nearest, look) is not { } bearing)
            return null;
        var direction = bearing.Direction?.TrimEnd('.') ?? "At your feet";
        // A straight direction already says above or below.
        if (direction.StartsWith("Bearing", StringComparison.Ordinal))
            direction += Math.Abs(bearing.Altitude) < .5 ? " · level with you" : FormattableString.Invariant(
                $" · {Math.Abs(bearing.Altitude):0.0} m {(bearing.Altitude > 0 ? "above" : "below")}");
        return FormattableString.Invariant(
            $"{name} {bearing.Distance:0.0} m\n{direction}\n{scan.Cells} {cells} {(scan.Cells == 1 ? "cell" : "cells")} within {OreScanner.ReachMeters:0} m");
    }
}
