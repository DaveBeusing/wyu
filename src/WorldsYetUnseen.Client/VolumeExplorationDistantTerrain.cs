using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Covers the farthest visible ground in more than 90 % of the surveyed directions.
    private const double DistantTerrainRangeMeters = 400;
    // The eye can stand up to one half window diagonal from the centre of the sheet.
    private const float DistantTerrainFarPlane = 520;
    private PlanetDistantTerrain? _distantTerrain;

    private bool DrawsDistantTerrain => volumeAurora?.PreviewDistantTerrain == true && reference is not null;

    private float NearViewFarPlane => DrawsDistantTerrain ? DistantTerrainFarPlane : 150;
    private float FlightViewFarPlane => DrawsDistantTerrain ? DistantTerrainFarPlane : 210;

    /// <summary>Builds the drawn hills around a terrain window beside its terrain work, or reuses them for the same window.</summary>
    private Task<PlanetDistantTerrain>? PrepareDistantTerrain(VolumeStreamingSelection selection, CancellationToken token)
    {
        if (!DrawsDistantTerrain)
            return null;
        return _distantTerrain is { } current && current.Surrounds(Descriptor, selection.Minimum, selection.Width)
            ? Task.FromResult(current)
            : Task.Run(() => PlanetDistantTerrain.Build(Field, selection, DistantTerrainRangeMeters, token), token);
    }

    private async Task<MeshReplacementSubmissionResult> StageNearTerrainAsync(D3D12Renderer renderer, ulong generation,
        PlanetVector position, Task<PlanetDistantTerrain>? distantTerrain)
    {
        NorthGroundFogFootprint? fog = volumeAurora?.PreviewGroundFog == true &&
            VolumeGroundFogProfile.TryFootprint(position, Descriptor.RadiusMeters, out var footprint) ? footprint : null;
        if (distantTerrain is not null)
        {
            _distantTerrain = await distantTerrain.ConfigureAwait(false);
            return renderer.TryStageVolumeTerrain(generation, fog, _distantTerrain, out _);
        }
        return fog is { } prepared ? renderer.TryStageVolumeTerrain(generation, prepared) : renderer.TryStageVolumeTerrain(generation);
    }
}
