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
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyReturnToGroundAsync(world, cancel.Token)));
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

    // A captured place on natural ground. The plain sweep uses up its budget there, but the player can stand and walk.
    // The step after a landing must admit such a place too. Otherwise the game ends right after the touchdown.
    internal static async Task<string> VerifyReturnToGroundAsync(WorldSafetyPorts world, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, null, null!, null, null, null, null, freeTestWorld: true)
        {
            UnsavedCave = new(new Guid("0d6fd1b4-7a55-4a5e-9f0c-3c1f3a0f5a11"), 314_229, true)
        };
        using var terrain = exploration.CreateTerrain(restore: false);
        var player = new PlanetWalkState(new(4148.568082527132, 55.30171297804142, 34.11912790744065), CavePlanet.Heading,
            new(0.28530370192552157, 1.284236844873297, -3.7746428260378417));
        _ = await exploration.PublishScanTerrainAsync(terrain, player.Position, token).ConfigureAwait(false);
        _ = terrain.TryPlanMovement(player, 0, 0, out var plain);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        var returned = await exploration.PublishLandingAsync(terrain, player,
            new(player.Position, exploration._published.TerrainRevision, 1), token).ConfigureAwait(false);
        Check(FlightVector.Length(FlightVector.Subtract(returned.Position, player.Position)) < 0.1,
            "The return to the ground moved the player.");
        return $"PASS: the player returned to the ground where the plain sweep ends with {plain}. No renderer.";
    }
}
