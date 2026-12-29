using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private static readonly bool TakeoffPrebuild = Environment.GetEnvironmentVariable("WYU_TAKEOFF_PREBUILD") != "off";

    /// <summary>Builds the takeoff terrain ahead while the walking view keeps presenting.</summary>
    /// <remarks>The result is only a donor. The takeoff load selects, admits and publishes its own terrain and samples
    /// everything itself when this returns <see langword="null"/> or the donor no longer matches.</remarks>
    private async Task<VolumeStreamingWork?> PrepareTakeoffTerrainAsync(VolumeStreamingCoordinator terrain,
        D3D12Renderer renderer, PlanetWalkState player, VolumeStreamingSelection selection, CancellationToken token)
    {
        var work = TryStageTakeoffTerrain(terrain, selection);
        if (work is null)
            return null;
        var build = ExecuteTerrainAsync(work, token, "takeoff-prebuild");
        try
        {
            using var cadence = new PeriodicTimer(TimeSpan.FromSeconds(1d / 60));
            while (!build.IsCompleted)
            {
                // A closing or minimized window skips the frame. The takeoff load applies its usual checks afterwards.
                if (renderer.Read() is { FirstFault: null, Lifecycle: RendererLifecycle.Running, Surface: RenderSurfaceState.Drawable })
                    RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, ++_sequence,
                        SkyMeasurements.Submit(Camera(terrain.View, player.Position, player.Heading))));
                Drain(terrain);
                await Task.WhenAny(build, cadence.WaitForNextTickAsync(token).AsTask()).ConfigureAwait(false);
            }
            await ((Task)build).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            token.ThrowIfCancellationRequested();
            return work;
        }
        catch
        {
            work.Dispose();
            await ((Task)build).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }
    }

    private VolumeStreamingWork? TryStageTakeoffTerrain(VolumeStreamingCoordinator terrain, VolumeStreamingSelection selection)
    {
        // R09 prices the unassisted load. Loose rocks in caves have no memory left for another generation.
        var revision = _published.TerrainRevision;
        if (!TakeoffPrebuild || MeasureR09 || revision == 0 || LooseBodySession && cave is not null)
            return null;
        return terrain.TryStagePrivateAhead(VolumeWorkClass.Speculative, selection, revision, revision,
            MeshBytes, Charge(selection), Field, out var work) == VolumeAdmission.Accepted ? work : null;
    }
}
