using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private Thunder? _thunder;

    /// <summary>Runs once for each committed tick with sound. Thunder belongs to the rain clouds, so it follows the same switch.</summary>
    private void ObserveThunder(GameplayAudioRuntime audio, PlanetVector foot)
    {
        if (!RainEnabled) return;
        _thunder ??= new(new(reference!));
        if (_thunder.Update(_environmentTick, foot) is not { } clap) return;
        // Roofs and rock that keep the rain off also make the thunder dull. The map is measured while a bolt is on its way.
        var open = IsUnderWater(foot) ? 0 : _rainShelter?.Exposure(foot) ?? 1;
        audio.Thunder(clap, Thunder.Mix(clap.DistanceMeters, 1 - open));
    }
}
