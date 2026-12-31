using System.Globalization;
using System.Numerics;
using System.Reflection;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Windowless checks for the temporary memory and camera-only budgets of wyu #40.</summary>
/// <remarks>
/// All bytes that the process allocates during a globe build and an overlapping near pack bound the peak of both,
/// whatever their timing and the collector do.
/// </remarks>
internal static class BiomeBudgetProof
{
    private const long LimitBytes = 4L * 1024 * 1024;
    private const int Rounds = 5;
    private const int Evaluations = 1_000_000;
    private static readonly PlanetVector Pad = new(21, 4105, 16);

    private delegate RenderMeshRegion? Pack(ReadOnlySpan<PlanetVolumeMesh> meshes, PlanetLocalFrame origin,
        long nativeLimit, long packingBytes, VolumeTerrainSurfaceEvaluator? evaluator, out bool rejected, bool appearance);

    internal static void Run()
    {
        VerifyCounters();
        // The engine does not expose the packer. Its public callers need a window.
        var pack = typeof(D3D12Renderer).GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .Single(static method => method.Name == "PackVolumeTerrain" && method.GetParameters().Length == 7)
            .CreateDelegate<Pack>();
        ProceduralGlobe.Prepare();
        foreach (var seed in new ulong[] { 42, 20261111 })
        {
            var planet = new ReferencePlanet(new Guid("d89e4d83-1228-4780-b2c4-1af37f48468e"), seed);
            var meshes = BuildMeshes(planet.Field, VolumeAuroraProfile.Select(planet.Descriptor, Pad, new(1, 0, 0),
                LandingFootprint.SupportCells));

            // Includes the shared palette unless an earlier proof already created it.
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var biomes = new ReferenceBiomes(planet);
            VolumeTerrainSurfaceEvaluator color = (position, normal, material) => biomes.Color(position, normal, material);
            _ = color(default, Vector3.UnitY, 1);
            var setup = GC.GetTotalAllocatedBytes(precise: true) - before;

            before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < Evaluations; i++)
                _ = color(new(i % 4096, 4096, i % 511), Vector3.UnitY, (ushort)(1 + i % 2));
            var evaluated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (evaluated != 0)
                throw new InvalidOperationException($"The biome evaluator allocated {evaluated} bytes in {Evaluations} calls.");

            long off = 0, on = 0;
            // The first round settles lazy initialization.
            for (var round = -1; round < Rounds; round++)
            {
                var plain = Concurrent(null, null);
                var colored = Concurrent(biomes, color);
                Compare(plain.Near, colored.Near);
                if (round < 0)
                    continue;
                off = Math.Max(off, plain.Bytes);
                on = Math.Max(on, colored.Bytes);
            }
            var added = on - off + setup;
            if (added > LimitBytes)
                throw new InvalidOperationException($"Biomes added {added} temporary bytes, more than {LimitBytes}.");
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"PASS: WP13 biome budgets seed={seed}, globe and near pack off={off} on={on} setup={setup} added={added} limit={LimitBytes}, evaluator bytes={evaluated}."));

            (long Bytes, RenderMeshRegion Near) Concurrent(ReferenceBiomes? palette, VolumeTerrainSurfaceEvaluator? terrain)
            {
                using var start = new Barrier(2);
                var allocated = GC.GetTotalAllocatedBytes(precise: true);
                var orbit = Task.Run(() =>
                {
                    start.SignalAndWait();
                    return ProceduralGlobe.Build(planet, Pad, palette, CancellationToken.None);
                });
                start.SignalAndWait();
                var near = pack(meshes, PlanetLocalFrame.Create(Pad), long.MaxValue, long.MaxValue, terrain, out var rejected, false);
                GC.KeepAlive(orbit.GetAwaiter().GetResult());
                var bytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
                return !rejected && near is not null ? (bytes, near) : throw new InvalidOperationException("The near pack was rejected.");
            }
        }
    }

    private static PlanetVolumeMesh[] BuildMeshes(IPlanetBrickSource field, VolumeStreamingSelection selection)
    {
        var store = new PlanetBrickStore(field, (long)selection.Requests.Length * PlanetBrickStore.BrickPayloadBytes, selection.Requests.Length);
        foreach (var request in selection.Requests)
            if (!store.TryGenerate(request.Brick))
                throw new InvalidOperationException("A terrain brick was not generated.");
        using var plan = VolumeMeshPlan.TryCreate(store, selection.Requests, 1, long.MaxValue) ??
            throw new InvalidOperationException("The mesh plan was refused.");
        var meshes = new List<PlanetVolumeMesh>();
        for (var z = 0; z < plan.Depth; z += 2)
        for (var y = 0; y < plan.Height; y += 2)
        for (var x = 0; x < plan.Width; x += 2)
            meshes.Add(PlanetVolumeMesher.Build(plan, new(plan.Minimum.X + x, plan.Minimum.Y + y, plan.Minimum.Z + z), 32L * 1024 * 1024) ??
                throw new InvalidOperationException("A terrain mesh exceeded its payload limit."));
        return [.. meshes];
    }

    // One draw per instance: equal instances and geometry mean equal draws and upload sizes.
    private static void Compare(RenderMeshRegion plain, RenderMeshRegion colored)
    {
        var same = plain.Instances.Length == colored.Instances.Length;
        var changed = false;
        for (var i = 0; same && i < plain.Instances.Length; i++)
        {
            var (a, b) = (plain.Instances[i].Mesh, colored.Instances[i].Mesh);
            same = a.Positions.SequenceEqual(b.Positions) && a.Indices.SequenceEqual(b.Indices) && a.Colors.Length == b.Colors.Length;
            changed |= !a.Colors.SequenceEqual(b.Colors);
        }
        if (!same || !changed)
            throw new InvalidOperationException("Biomes must change near colors and never instances or geometry.");
    }

    private static void VerifyCounters()
    {
        var good = new BiomeQueryCounters();
        var color = good.Count(static (_, _, _) => 1u);
        good.AddUpload();
        _ = color(default, Vector3.UnitY, 1);
        good.Frame("ground", 1, 1, globeIdle: true);
        good.Frame("ground", 1, 1, globeIdle: true);
        good.Verify("ground");

        // New content may evaluate and upload. The next frame of the same content may not.
        good.AddUpload();
        _ = color(default, Vector3.UnitY, 1);
        good.Frame("ground", 1, 2, globeIdle: true);
        good.Verify("ground");
        _ = color(default, Vector3.UnitY, 1);
        good.Frame("ground", 1, 2, globeIdle: true);
        Refuses(() => good.Verify("ground"), "a query");

        var upload = new BiomeQueryCounters();
        upload.AddUpload();
        upload.Frame("ground", 1, 1, globeIdle: true);
        upload.AddUpload();
        upload.Frame("ground", 1, 1, globeIdle: true);
        Refuses(() => upload.Verify("ground"), "an upload");

        // The globe may build behind near flight frames, but not behind orbit frames.
        var globe = new BiomeQueryCounters();
        globe.AddUpload();
        globe.Frame("flight-near", 1, 1, globeIdle: false);
        globe.AddGlobe(5);
        globe.Frame("flight-near", 1, 1, globeIdle: false);
        globe.Verify("flight-near");
        Refuses(() => globe.Verify("orbit"), "a missing phase");
        globe.Frame("orbit", 2, 0, globeIdle: true);
        globe.AddGlobe(5);
        globe.Frame("orbit", 2, 0, globeIdle: true);
        Refuses(() => globe.Verify("orbit"), "a globe query");

        var blind = new BiomeQueryCounters();
        blind.Count(static (_, _, _) => 1u);
        blind.AddUpload();
        blind.Frame("ground", 1, 1, globeIdle: true);
        blind.Frame("ground", 1, 1, globeIdle: true);
        Refuses(() => blind.Verify("ground"), "an unused evaluator");

        static void Refuses(Action write, string cause)
        {
            try { write(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException($"The biome counters accepted {cause}.");
        }
    }
}
