using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Groundwork.Rendering;
using Groundwork.Voxels;

// Windowless paired timing of the production globe build. Diagnostic only: the budgets of
// wyu #40 are decided by the measured flight route on the reference machine.
internal static class GlobeBuildBenchmark
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Guid World = new("d89e4d83-1228-4780-b2c4-1af37f48468e");
    private static readonly ulong[] Seeds = [42, 20261111];

    internal static void Run(string clientAssembly, int pairs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pairs, 1);
        var path = Path.GetFullPath(clientAssembly);
        var client = Assembly.LoadFrom(path);
        var gameplay = Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(path)!, "WorldsYetUnseen.Gameplay.dll"));
        var globe = client.GetType("WorldsYetUnseen.Client.ProceduralGlobe", true)!;
        var build = globe.GetMethods(Any).Single(method => method.Name == "Build" &&
            method.GetParameters()[0].ParameterType == typeof(PlanetDescriptor));
        var baseline = Enum.Parse(globe.GetNestedType("MeshMode", BindingFlags.NonPublic)!, "Baseline");
        var planetType = gameplay.GetType("WorldsYetUnseen.Gameplay.ReferencePlanet", true)!;
        var referenceWorld = Enum.Parse(gameplay.GetType("WorldsYetUnseen.Gameplay.ReferenceWorld", true)!, "FarHorizon");
        var biomesType = gameplay.GetType("WorldsYetUnseen.Gameplay.ReferenceBiomes", true)!;
        var caveType = client.GetType("WorldsYetUnseen.Client.CavePlanet", true)!;
        globe.GetMethod("Prepare", Any)!.Invoke(null, null);

        Console.WriteLine("Terrain,Seed,Pairs,OffP50Ms,OffP95Ms,OnP50Ms,OnP95Ms,P95Percent,OffBytes,OnBytes,Geometry,OffColors,OnColors");
        foreach (var terrain in new[] { "V1", "V2", "V3" })
        foreach (var seed in Seeds)
        {
            // The shipped V2 recipe is verified for seed 42 only.
            if (terrain == "V2" && seed != 42)
                continue;
            var reference = Activator.CreateInstance(planetType, World, seed, referenceWorld, false)!;
            var planet = terrain == "V1" ? reference :
                Activator.CreateInstance(caveType, Any, null, [World, seed, terrain == "V3", false], CultureInfo.InvariantCulture)!;
            var descriptor = (PlanetDescriptor)planet.GetType().GetProperty("Descriptor", Any)!.GetValue(planet)!;
            var field = planet.GetType().GetProperty("Field", Any)!.GetValue(planet)!;
            Func<LatticeCoordinate, PlanetLandform> landform = field is PlanetDensityField density
                ? density.SampleLandform : ((PlanetGeologyField)field).SampleLandform;
            Func<LatticeCoordinate, ushort> material = ((IPlanetBrickSource)field).SampleMaterial;
            // The caves ship with their geology palette. Passing biomes there only prices the evaluator.
            var biomes = Activator.CreateInstance(biomesType, reference)!;
            var off = new double[pairs];
            var on = new double[pairs];
            (long Bytes, string Geometry, string Colors) offOutput = default, onOutput = default;
            for (var pair = -2; pair < pairs; pair++)
            {
                for (var arm = 0; arm < 2; arm++)
                {
                    var enabled = (arm == 0) == (pair % 2 != 0);
                    var (milliseconds, bytes, result) = Build(enabled ? biomes : null);
                    if (pair < 0)
                        continue;
                    (enabled ? on : off)[pair] = milliseconds;
                    // Output is fixed for a variant. Hash one build of each outside the timed span.
                    if (pair == 0)
                    {
                        var output = Digest(result);
                        if (enabled) onOutput = (bytes, output.Geometry, output.Colors);
                        else offOutput = (bytes, output.Geometry, output.Colors);
                    }
                }
            }
            if (offOutput.Geometry != onOutput.Geometry || offOutput.Colors == onOutput.Colors)
                throw new InvalidOperationException("Biomes must change the globe's colors and never its geometry.");
            var (offP95, onP95) = (Percentile(off, 0.95), Percentile(on, 0.95));
            Console.WriteLine(FormattableString.Invariant(
                $"{terrain},{seed},{pairs},{Percentile(off, 0.5):F2},{offP95:F2},{Percentile(on, 0.5):F2},{onP95:F2},{100 * (onP95 / offP95 - 1):F1},{offOutput.Bytes},{onOutput.Bytes},{offOutput.Geometry},{offOutput.Colors},{onOutput.Colors}"));

            (double Milliseconds, long Bytes, object Result) Build(object? palette)
            {
                object?[] arguments = [descriptor, landform, material, new PlanetVector(21, 4105, 16), palette,
                    CancellationToken.None, false, baseline];
                GC.Collect();
                GC.WaitForPendingFinalizers();
                // Whole-process allocation includes both sampling workers.
                var allocated = GC.GetTotalAllocatedBytes(precise: true);
                var started = Stopwatch.GetTimestamp();
                var result = build.Invoke(null, arguments)!;
                var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                return (elapsed, GC.GetTotalAllocatedBytes(precise: true) - allocated, result);
            }
        }
        Console.WriteLine("Diagnostic only. The first two pairs of each row are discarded.");
    }

    private static (string Geometry, string Colors) Digest(object geometry)
    {
        var meshes = (RenderMeshPair)geometry.GetType().GetProperty("Meshes", Any)!.GetValue(geometry)!;
        using var shape = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var colors = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var instance in new[] { meshes.First, meshes.Second })
        {
            shape.AppendData(MemoryMarshal.AsBytes(instance.Mesh.Positions));
            shape.AppendData(MemoryMarshal.AsBytes(instance.Mesh.Indices));
            colors.AppendData(MemoryMarshal.AsBytes(instance.Mesh.Colors));
        }
        return (Convert.ToHexStringLower(shape.GetHashAndReset())[..16], Convert.ToHexStringLower(colors.GetHashAndReset())[..16]);
    }

    private static double Percentile(double[] samples, double probability)
    {
        var sorted = samples.Order().ToArray();
        return sorted[(int)Math.Ceiling(sorted.Length * probability) - 1];
    }
}
