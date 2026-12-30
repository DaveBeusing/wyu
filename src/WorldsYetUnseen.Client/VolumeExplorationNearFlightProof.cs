using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Runs the terrain events of near flight frames with the streaming limits of the game. There is no renderer.
internal static partial class GameHost
{
    internal static void VerifyNearFlightFrames()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyNearFlightFrames(world, cancel.Token)));
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<string> VerifyNearFlightFrames(WorldSafetyPorts world, CancellationToken token)
    {
        const int frames = 3000;
        var planet = new ReferencePlanet(new Guid("9b0b8cfe-00e1-42e7-b651-709edf108998"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var position = planet.FindSpawnCandidates().First();
        _ = await exploration.PublishPropProofTerrain(terrain, planet, position, exploration.SelectTerrain(position, East), 1, token)
            .ConfigureAwait(false);
        using var installed = terrain.TryRegisterFrame(exploration._published.Generation, terrain.View, ++exploration._sequence)
            ?? throw new InvalidOperationException("Near flight frame registration refused.");
        Check(terrain.AcknowledgeFrame(installed), "Near flight frame acknowledgment refused.");

        for (var frame = 0; frame < frames; frame++)
        {
            exploration.PumpNearFlight(terrain);
            Check(Submit(), $"Near flight frame {frame + 1} was refused.");
        }
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));

        // The same frames without the pump must stop the terrain. Otherwise this proof no longer covers the fault.
        var unread = 0;
        while (unread < frames && Submit())
            unread++;
        Check(unread is > 0 and < frames && terrain.Statistics.Stopped, "Unread flight events no longer stop the terrain.");
        return FormattableString.Invariant(
            $"PASS: {frames} near flight frames kept the terrain open. Without reading its events it stopped after {unread}. No renderer.");

        // The checks of the renderer for a camera frame.
        bool Submit() => terrain.IsCurrentFrame(installed) && terrain.AuthorizeCameraFrame(installed, ++exploration._sequence);
    }
}
