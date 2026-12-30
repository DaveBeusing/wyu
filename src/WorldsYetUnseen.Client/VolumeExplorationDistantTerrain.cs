using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Covers the farthest visible ground in more than 90 % of the surveyed directions.
    private const double DistantTerrainRangeMeters = 400;
    // Flights near the ground see farther. The hills must reach the horizon up to the change to the globe,
    // or the horizon jumps there.
    private const double FlightDistantTerrainRangeMeters = 800;
    // The composite shows haze only where a depth lies surely in front of the far plane. With a near plane of 8 cm it is
    // no longer sure near the far plane: at 920 m, hills beyond 580 m stayed without haze.
    private const float DistantTerrainFarPlane = 3 * (float)FlightDistantTerrainRangeMeters;
    private PlanetDistantTerrain? _distantTerrain;

    private bool DrawsDistantTerrain => volumeAurora?.PreviewDistantTerrain == true && reference is not null;

    private float NearViewFarPlane => DrawsDistantTerrain ? DistantTerrainFarPlane : 150;
    private float FlightViewFarPlane => DrawsDistantTerrain ? DistantTerrainFarPlane : 210;

    private static double DistantTerrainRange(int supportCells) => supportCells >= LandingFootprint.SupportCells
        ? FlightDistantTerrainRangeMeters : DistantTerrainRangeMeters;

    /// <summary>Builds the drawn hills around a terrain window beside its terrain work, or reuses them for the same window.</summary>
    private Task<PlanetDistantTerrain>? PrepareDistantTerrain(VolumeStreamingSelection selection, int supportCells,
        CancellationToken token)
    {
        if (!DrawsDistantTerrain)
            return null;
        _ = Props?.PrepareDistant(selection, token);
        var range = DistantTerrainRange(supportCells);
        return _distantTerrain is { } current && current.RangeMeters >= range &&
            current.Surrounds(Descriptor, selection.Minimum, selection.Width)
            ? Task.FromResult(current)
            : Task.Run(() => PlanetDistantTerrain.Build(Field, selection, range, token), token);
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
