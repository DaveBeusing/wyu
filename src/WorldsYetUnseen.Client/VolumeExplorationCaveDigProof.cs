using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Digs and fills in the cave worlds with the real edits, terrain worker and streaming budget.
// There is no renderer, so it says nothing about the length of the hold in the game.
internal static partial class GameHost
{
    internal static void VerifyCaveDigging()
    {
        // The deep place is in the upper shaft, whose window holds the most rock surface.
        foreach (var (connected, depth) in new[] { (false, 0d), (false, 40d), (true, 0d) })
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var full = RunEditProofWorld(world => VolumeExploration.DigCaveAsync(world, connected, depth, reuse: false, cancel.Token));
            var reused = RunEditProofWorld(world => VolumeExploration.DigCaveAsync(world, connected, depth, reuse: true, cancel.Token));
            VolumeExploration.VerifyCaveDigs(full, reused);
            Console.WriteLine(FormattableString.Invariant(
                $"PASS: {(connected ? CavePlanet.ConnectedName : CavePlanet.Name)}, {depth:F0} m deep: {full.Count} edits equal to full builds. ") +
                FormattableString.Invariant($"Median build {Median(full):F0} ms, with reuse {Median(reused):F0} ms. No renderer."));
        }

        static double Median(List<VolumeExploration.CaveDig> digs) => digs.Select(static dig => dig.Milliseconds).Order().ElementAt(digs.Count / 2);
    }
}

internal sealed partial class VolumeExploration
{
    internal sealed record CaveDig(LocalEditReuseMesh[] Meshes, VolumeTriangle[][] Triangles, VolumeRayHit[] Hits, int Shared, double Milliseconds);

    internal static void VerifyCaveDigs(List<CaveDig> full, List<CaveDig> reused)
    {
        Check(full.Count == reused.Count, "Reuse changed what the player can dig.");
        for (var index = 0; index < full.Count; index++)
        {
            var (expected, actual) = (full[index], reused[index]);
            Check(expected.Meshes.SequenceEqual(actual.Meshes) && expected.Hits.SequenceEqual(actual.Hits), $"Edit {index} has other terrain or collision.");
            for (var mesh = 0; mesh < expected.Triangles.Length; mesh++)
                Check(expected.Triangles[mesh].AsSpan().SequenceEqual(actual.Triangles[mesh]), $"Edit {index} differs in terrain region {mesh}.");
            Check(expected.Shared == 0 && actual.Shared > expected.Meshes.Length / 2, $"Edit {index} rebuilt {expected.Meshes.Length - actual.Shared} regions.");
        }
    }

    /// <summary>Digs into the rock around one place and fills some of the holes again.</summary>
    internal static async Task<List<CaveDig>> DigCaveAsync(WorldSafetyPorts world, bool connected, double depth, bool reuse, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, null, null!, null, null, null, null, freeTestWorld: true)
        {
            UnsavedCave = new(new Guid("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11"), CavePlanet.Seed, connected)
        };
        using var terrain = exploration.CreateTerrain(restore: false);
        var eye = depth > 0 ? new(CavePlanet.Radius - depth, 32, 35) : CavePlanet.SurfaceProbe with { X = CavePlanet.Radius + 3 };
        await exploration.PublishCaveFallbackTerrainAsync(terrain, eye, CavePlanet.Heading, 1, token).ConfigureAwait(false);
        var digs = new List<CaveDig>();
        for (var turn = 0; digs.Count < 6; turn++)
        {
            Check(turn < 24, "The digs found too little ground.");
            var (sin, cos) = Math.SinCos(turn * Math.PI * 7 / 24);
            LatticeCoordinate center;
            using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The cave is unavailable."))
            {
                var hits = new VolumeRayHit[8];
                var ray = lease.Raycast(eye, Add(eye, new(turn % 3 * 6 - 12, 20 * sin, 20 * cos)), hits);
                if (ray is not { Status: VolumeQueryStatus.Contact, Count: > 0 })
                    continue;
                center = exploration.Descriptor.SampleAt(Subtract(hits[0].Position, Scale(new(hits[0].Normal.X, hits[0].Normal.Y, hits[0].Normal.Z), .75))).Vertex;
            }
            // A dig module makes the larger hole. In the ore of the shaft it would overload the player.
            digs.Add(await exploration.DigCaveAsync(terrain, eye, center, depth > 0 ? 1 : 1 + turn % 2, VolumeBrushOperation.Remove, reuse, token).ConfigureAwait(false));
            if (digs.Count is 1 or 4)
                digs.Add(await exploration.DigCaveAsync(terrain, eye, center, 1, VolumeBrushOperation.Add, reuse, token).ConfigureAwait(false));
        }
        Check(terrain.Statistics is { Readers: 0, Generations: 1 }, "Digging kept old terrain.");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return digs;
    }

    private async Task<CaveDig> DigCaveAsync(VolumeStreamingCoordinator terrain, PlanetVector eye, LatticeCoordinate center, int halfWidth,
        VolumeBrushOperation operation, bool reuse, CancellationToken token)
    {
        using var source = terrain.TryRead() ?? throw new InvalidOperationException("The cave is unavailable.");
        var old = _published;
        var tick = _tick;
        var brush = new VolumeBrushIntent(tick, 1, old.TerrainRevision, Corner(center, -halfWidth), Corner(center, halfWidth), operation,
            operation == VolumeBrushOperation.Add ? CavePlanet.ShallowRock : (ushort)0);
        Check(terrain.SealEditTick(tick, Descriptor, [brush]) == VolumeAdmission.Accepted, "A cave edit was refused.");
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        var view = terrain.ChangeView(old.View.Frame, old.View.RendererEpoch);
        Check(terrain.ConfirmMask(view), "A cave edit mask was refused.");
        var selection = SelectTerrain(eye, CavePlanet.Heading, brush);
        var (work, admission) = await AdmitTerrainAsync(terrain, new(VolumeWorkClass.FirstEdit, view, old.TerrainRevision,
            old.TerrainRevision + 1, selection, brush), Stopwatch.GetTimestamp(), token).ConfigureAwait(false);
        Check(admission == VolumeAdmission.Accepted && work is not null, "Cave edit work was refused.");
        using var owned = work!;
        var started = Stopwatch.GetTimestamp();
        Check(await ExecuteTerrainAsync(owned, token, reuseCommittedEditBase: reuse).ConfigureAwait(false), "A cave edit did not build.");
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        await PublishLocalEditCpuWork(terrain, owned, view, token).ConfigureAwait(false);
        Check(_published.TerrainRevision == old.TerrainRevision + 1, "A cave edit was not published.");
        using var published = terrain.TryRead() ?? throw new InvalidOperationException("The dug cave is unavailable.");
        var meshes = new LocalEditReuseMesh[published.Meshes.Length];
        var triangles = new VolumeTriangle[meshes.Length][];
        for (var index = 0; index < meshes.Length; index++)
        {
            var mesh = published.Meshes[index];
            (meshes[index], triangles[index]) = (new(mesh.Origin, mesh.LodMask, mesh.Triangles.Length), mesh.Triangles.ToArray());
        }
        // Collision reads its own hierarchy, which a reused region takes over.
        var hits = new List<VolumeRayHit>();
        var found = new VolumeRayHit[8];
        for (var y = -8; y <= 8; y += 2)
        for (var z = -8; z <= 8; z += 2)
            hits.AddRange(found.AsSpan(0, published.Raycast(eye, Add(eye, new(-10, y, z)), found).Count));
        return new(meshes, triangles, [.. hits], SharedLocalEditTriangleRanges(source, published), elapsed);
    }
}
