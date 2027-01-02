using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Covers the farthest visible ground in more than 90 % of the surveyed directions.
    private const double DistantTerrainRangeMeters = 400;
    // Flights near the ground see farther. The hills must reach the horizon up to the change to the globe,
    // or the horizon jumps there.
    private const double FlightDistantTerrainRangeMeters = 800;
    // Summit Sea has a farther horizon and higher mountains. This is the largest range of the engine.
    private const double SummitFlightDistantTerrainRangeMeters = PlanetDistantTerrain.MaximumRangeCells;
    // High mountains show from several kilometres away, so the ground continues to the horizon. Together with the sheet and
    // the near window it fits the memory of one terrain generation.
    private const int SheetTriangles = 45_000, HorizonTriangles = 160_000;
    // Behind the farthest ground that can rise over the horizon.
    private const float HorizonFarPlane = 24_000;
    // The support radius of a load without a flight.
    private const int WalkSupportCells = 8;
    // Two bricks below the ground. The window follows the player to within half a brick.
    private const double DeepMeters = 32;
    private PlanetDistantTerrain? _distantTerrain;
    // Keeps the far ground between windows.
    private PlanetHorizon? _horizon;
    private DistantTerrainAhead? _distantAhead;

    private sealed record DistantTerrainAhead(LatticeBrick Minimum, int Width, double RangeMeters, Task<PlanetDistantTerrain> Build);

    private bool DrawsDistantTerrain => cave is not null ? !LooseBodySession : volumeAurora?.PreviewDistantTerrain == true && reference is not null;

    // The composite shows haze only where a depth lies surely in front of the far plane. With a near plane of 8 cm it is
    // no longer sure near the far plane: at 920 m, hills beyond 580 m stayed without haze. Three times the farthest hills
    // is enough on both worlds.
    private float DistantTerrainFarPlane => reference?.HasHighMountains == true ? HorizonFarPlane : 3 * (float)FlightDistantTerrainRange(reference);
    private float NearViewFarPlane => DrawsDistantTerrain ? DistantTerrainFarPlane : 150;
    private float FlightViewFarPlane => DrawsDistantTerrain ? DistantTerrainFarPlane : 210;

    private double DistantTerrainRange(int supportCells) => supportCells >= LandingFootprint.SupportCells
        ? FlightDistantTerrainRange(reference) : DistantTerrainRangeMeters;

    internal static double FlightDistantTerrainRange(ReferencePlanet? planet) => planet?.HasSea == true
        ? SummitFlightDistantTerrainRangeMeters : FlightDistantTerrainRangeMeters;

    /// <summary>Whether a terrain window lies so deep in a cave that nobody sees the ground around it.</summary>
    private bool IsDeep(VolumeStreamingSelection selection)
    {
        if (cave is null)
            return false;
        var half = selection.Width * PlanetDescriptor.BrickEdge / 2d;
        var low = selection.Minimum.Vertex(0, 0, 0);
        return cave.Depth(Scale(new(low.X + half, low.Y + half, low.Z + half), Descriptor.CellSizeMeters)) > DeepMeters;
    }

    /// <summary>Builds the drawn hills around a terrain window beside its terrain work, or reuses them for the same window.</summary>
    private Task<PlanetDistantTerrain>? PrepareDistantTerrain(VolumeStreamingSelection selection, int supportCells,
        CancellationToken token)
    {
        if (!DrawsDistantTerrain || IsDeep(selection))
            return null;
        _ = Props?.PrepareDistant(selection, token);
        var range = DistantTerrainRange(supportCells);
        return _distantTerrain is { } current && current.RangeMeters >= range &&
            current.Surrounds(Descriptor, selection.Minimum, selection.Width)
            ? Task.FromResult(current)
            : BuildDistantTerrain(selection, range, token);
    }

    /// <summary>Builds the hills of the next terrain window and their trees and rocks while the player walks. It keeps at most one window.</summary>
    private void PrepareDistantAhead(VolumeStreamingSelection selection, CancellationToken token)
    {
        if (MeasureR09 || !DrawsDistantTerrain || IsDeep(selection))
            return;
        Props?.PrepareDistantAhead(selection, token);
        if (_distantTerrain?.Surrounds(Descriptor, selection.Minimum, selection.Width) == true)
            return;
        var range = DistantTerrainRange(WalkSupportCells);
        _distantAhead = new(selection.Minimum, selection.Width, range, BuildDistantTerrain(selection, range, token));
    }

    // A load that comes before the hills are finished waits for the rest of the same build.
    private Task<PlanetDistantTerrain> BuildDistantTerrain(VolumeStreamingSelection selection, double range, CancellationToken token) =>
        _distantAhead is { Build: { IsFaulted: false, IsCanceled: false } build } ahead && ahead.RangeMeters >= range &&
        ahead.Minimum == selection.Minimum && ahead.Width == selection.Width
            ? build
            : Task.Run(() => BuildDistantTerrain(reference, Field, ref _horizon, selection, range, token), token);

    internal static PlanetDistantTerrain BuildDistantTerrain(ReferencePlanet? planet, IPlanetBrickSource field, ref PlanetHorizon? horizon,
        VolumeStreamingSelection selection, double range, CancellationToken token)
    {
        if (planet?.HasHighMountains != true)
            return PlanetDistantTerrain.Build(field, selection, range, token);
        if (Volatile.Read(ref horizon) is not { } patches)
            patches = Interlocked.CompareExchange(ref horizon, patches = new(field, hasSea: true), null) ?? patches;
        return PlanetDistantTerrain.Build(patches, selection, range, SheetTriangles, HorizonTriangles, token);
    }

    private async Task<MeshReplacementSubmissionResult> StageNearTerrainAsync(D3D12Renderer renderer, ulong generation,
        PlanetVector position, Task<PlanetDistantTerrain>? distantTerrain)
    {
        NorthGroundFogFootprint? fog = volumeAurora?.PreviewGroundFog == true &&
            VolumeGroundFogProfile.TryFootprint(position, Descriptor.RadiusMeters, out var footprint) ? footprint : null;
        if (distantTerrain is not null)
        {
            _distantTerrain = await distantTerrain.ConfigureAwait(false);
            if (Props is { } props)
                await props.DistantReady.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            return renderer.TryStageVolumeTerrain(generation, fog, _distantTerrain, out _);
        }
        return fog is { } prepared ? renderer.TryStageVolumeTerrain(generation, prepared) : renderer.TryStageVolumeTerrain(generation);
    }
}
