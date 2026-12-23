using Groundwork.Core;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Loads real cave terrain through the host's own budget and admission, without a renderer.</summary>
    internal static void VerifyLooseBodyCaveBudget()
    {
        foreach (var connected in new[] { false, true })
        foreach (var loose in connected ? new[] { true } : [true, false])
        {
            var triangles = RunEditProofWorld(world => VolumeExploration.VerifyLooseBodyCaveAsync(world, connected, loose, CancellationToken.None));
            if (loose) Console.WriteLine($"WP18 cave budget: {(connected ? CavePlanet.ConnectedName : CavePlanet.Name)} loaded {triangles} triangles and held back a fourth generation.");
        }
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>With three generations in use, a loose-rock session waits until one is released. An ordinary session does not.</summary>
    internal static async Task<int> VerifyLooseBodyCaveAsync(WorldSafetyPorts world, bool connected, bool loose, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, null, null!, null, null, null, null, freeTestWorld: true)
        {
            UnsavedCave = new(Guid.NewGuid(), CavePlanet.Seed, connected),
            LooseBodySession = loose
        };
        Check(exploration.MeshBytes == (loose ? LooseBodyMemory.CaveMeshBytes : 32L * 1024 * 1024), "Cave mesh budget");
        using var terrain = exploration.CreateTerrain(restore: false);
        var position = CavePlanet.SurfaceProbe;
        var selection = exploration.SelectTerrain(position, East);
        var memory = LooseBodyMemory.InCave(selection);
        if (loose) Console.WriteLine($"WP18 memory bound in cave worlds: {memory}");
        Check(memory.PeakBytes <= LooseBodyMemory.LimitBytes, $"Loose rocks can need more than 8 MiB in cave worlds: {memory}");
        Check(terrain.View.Frame.TryRebase(position, out var frame), "Cave budget frame");
        var view = terrain.ChangeView(frame, 1);
        Check(terrain.ConfirmMask(view), "Cave budget mask");
        int triangles = 0;
        using (var first = Stage(VolumeWorkClass.Movement, 0))
        {
            Check(await ExecuteTerrainAsync(first, token).ConfigureAwait(false), "Cave terrain exceeds its mesh budget");
            await exploration.PublishLocalEditCpuWork(terrain, first, view, token).ConfigureAwait(false);
        }
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Cave budget terrain is not published."))
            foreach (var mesh in lease.Meshes) triangles += mesh.Triangles.Length;
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));

        using var recovery = Stage(VolumeWorkClass.Recovery, 1);
        using var speculative = Stage(VolumeWorkClass.Speculative, 1);
        Check(terrain.Statistics.Generations == LooseBodyMemory.CaveGenerations, "Cave budget generations");
        var admission = exploration.AdmitTerrainAsync(terrain, new(VolumeWorkClass.Movement, view, 1, 1, selection, null),
            System.Diagnostics.Stopwatch.GetTimestamp(), token);
        Check(admission.IsCompleted != loose, "Fourth cave generation");
        Check(terrain.Statistics.Generations == LooseBodyMemory.CaveGenerations + (loose ? 0 : 1), "Cave generations after the fourth request");
        speculative.Dispose();
        var (work, result) = await admission.ConfigureAwait(false);
        using (work)
            Check(result == VolumeAdmission.Accepted && work is not null && terrain.Statistics.Generations == LooseBodyMemory.CaveGenerations, "Cave admission after a release");
        return triangles;

        VolumeStreamingWork Stage(VolumeWorkClass kind, ulong revision)
        {
            Check(terrain.TryStage(kind, selection, revision, 1, exploration.MeshBytes, exploration.Charge(selection), exploration.Field, out var staged) ==
                VolumeAdmission.Accepted && staged is not null, $"Cave budget admission ({kind})");
            return staged!;
        }
    }
}
