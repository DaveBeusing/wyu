using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;

// Windowless CPU preparation only. No Present, globe, GPU, installed or frame-time qualification.
internal static class ClimatePreparationBenchmark
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const int WarmupPairs = 2, MeasuredPairs = 20, WarmQueries = 1_000_000;
    private static readonly string[] PaletteFields = ["_climate", "_palette", "_x", "_y", "_z"];
    private static readonly string[] EngineNames = ["Groundwork.Audio.dll", "Groundwork.Core.dll", "Groundwork.Diagnostics.dll",
        "Groundwork.Ecs.dll", "Groundwork.Jobs.dll", "Groundwork.Persistence.dll", "Groundwork.Physics.Bepu.dll",
        "Groundwork.Platform.Windows.dll", "Groundwork.Rendering.dll", "Groundwork.Rendering.D3D12.dll",
        "Groundwork.Simulation.dll", "Groundwork.Voxels.dll"];
    private static readonly Guid World = new("7dbb35f8-0042-42de-a8c0-07d6c0000042");
    private delegate RenderMeshRegion? Pack(ReadOnlySpan<PlanetVolumeMesh> meshes, PlanetLocalFrame origin,
        long nativeLimit, long packingBytes, VolumeTerrainSurfaceEvaluator evaluator, out bool rejected, bool appearance);
    private delegate uint Color(PlanetVector position, Vector3 normal, ushort material);
    private sealed record Observation(bool Climate, double ExecuteMs, double PackMs, double PreparationMs,
        long AllocatedBytes, int Gen0Collections, string GeometrySha256, string ColorsSha256,
        int Meshes, int Triangles, string TerrainInputSha256, VolumeResources Credits, long PackingBytes, long NativeLimit,
        VolumeStreamingStatistics Settlement);

    internal static void Run(string clientPath)
    {
        if (!OperatingSystem.IsWindows()) throw new InvalidOperationException("Use the Windows reference workstation.");
        var path = Path.GetFullPath(clientPath);
        var directory = Path.GetDirectoryName(path)!;
        var client = Assembly.LoadFrom(path);
        var gameplay = Assembly.LoadFrom(Path.Combine(directory, "WorldsYetUnseen.Gameplay.dll"));
        var planetType = gameplay.GetType("WorldsYetUnseen.Gameplay.ReferencePlanet", true)!;
        var planet = Activator.CreateInstance(planetType, World, 42UL,
            Enum.Parse(gameplay.GetType("WorldsYetUnseen.Gameplay.ReferenceWorld", true)!, "SummitSea"))!;
        var descriptor = (PlanetDescriptor)Property(planet, "Descriptor");
        var field = (IPlanetBrickSource)Property(planet, "Field");
        var position = (PlanetVector)(planetType.GetMethod("PredictSpawn", Any)!.Invoke(planet, null)
            ?? throw new InvalidOperationException("Summit Sea seed42 has no predicted spawn."));
        Require(descriptor.RadiusMeters == 8192, "Unexpected Summit Sea radius.");
        var biomes = gameplay.GetType("WorldsYetUnseen.Gameplay.ReferenceBiomes", true)!;
        var on = Activator.CreateInstance(biomes, planet)!;
        var off = Activator.CreateInstance(biomes, planet)!;
        var climate = biomes.GetField("_climate", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The reviewed diagnostic baseline schema changed.");
        var expectedClimate = planetType.GetProperty("Climate", Any)!.GetValue(planet)
            ?? throw new InvalidOperationException("The Summit Sea climate is absent.");
        Require(climate.IsInitOnly && !climate.IsStatic && climate.FieldType == expectedClimate.GetType() &&
            ReferenceEquals(climate.GetValue(on), expectedClimate) && ReferenceEquals(climate.GetValue(off), expectedClimate),
            "The reviewed private climate field schema changed.");
        var fields = biomes.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Require(fields.Length == 5 && fields.Select(member => member.Name).Order().SequenceEqual(PaletteFields) && fields.All(member => member.IsInitOnly && !member.IsStatic),
            "The reviewed five-field immutable palette schema changed.");
        var originalValues = fields.Select(member => member.GetValue(on)).ToArray();
        var paletteField = fields.Single(member => member.Name == "_palette");
        Require(paletteField.FieldType.IsArray && paletteField.FieldType.GetElementType()!.IsValueType,
            "The reviewed value palette schema changed.");
        var palette = (Array)paletteField.GetValue(on)!;
        var paletteValues = palette.Cast<object>().ToArray();
        foreach (var member in fields) Require(Equals(member.GetValue(on), member.GetValue(off)), "Baseline palette differs before isolation.");
        // Only this unpublished diagnostic palette takes the actual existing legacy branch.
        climate.SetValue(off, null);
        VerifyPalette();
        var colorMethod = biomes.GetMethods(Any).Single(method => method.Name == "Color" &&
            method.GetParameters() is var parameters && parameters.Length == 3 && parameters[1].ParameterType == typeof(Vector3));
        var onColor = colorMethod.CreateDelegate<Color>(on);
        var offColor = colorMethod.CreateDelegate<Color>(off);
        VolumeTerrainSurfaceEvaluator onSurface = (p, n, m) => onColor(p, n, m);
        VolumeTerrainSurfaceEvaluator offSurface = (p, n, m) => offColor(p, n, m);
        var pack = typeof(D3D12Renderer).GetMethods(Any).Single(method => method.Name == "PackVolumeTerrain" &&
            method.GetParameters().Length == 7).CreateDelegate<Pack>();
        var nativeLimit = typeof(D3D12Renderer).GetMethod("NativeLimit", Any)!.CreateDelegate<Func<VolumeResources, long>>();
        var explorationType = client.GetType("WorldsYetUnseen.Client.VolumeExploration", true)!;
        var optionsType = client.GetType("WorldsYetUnseen.Client.VolumeAuroraOptions", true)!;
        var optionsConstructor = optionsType.GetConstructors(Any).OrderByDescending(constructor => constructor.GetParameters().Length).First();
        Require(optionsConstructor.GetParameters().All(parameter => parameter.HasDefaultValue), "Preview options schema changed.");
        var options = optionsConstructor.Invoke(optionsConstructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
        var fixture = client.GetType("WorldsYetUnseen.Client.GameHost", true)!.GetMethods(Any)
            .Single(method => method.Name == "RunEditProofWorld" && method.IsGenericMethodDefinition)
            .MakeGenericMethod(typeof(Observation));
        var createTerrain = explorationType.GetMethods(Any).Single(method => method.Name == "CreateTerrain" &&
            method.GetParameters() is var parameters && parameters.Length == 1 && parameters[0].ParameterType == typeof(bool));
        var select = explorationType.GetMethod("SelectTerrain", Any)!;
        var charge = explorationType.GetMethod("Charge", Any)!;
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schema = "climate-terrain-preparation.v1", seed = 42, radiusMeters = descriptor.RadiusMeters,
            warmupPairs = WarmupPairs, measuredPairs = MeasuredPairs, world = World, position,
            baseline = "CounterfactualLegacyPolicy: ReferenceBiomes(same SummitSea planet), unpublished instance _climate=null; no historical baseline qualification",
            treatment = "Unmodified ReferenceBiomes(same SummitSea planet).Color(position,normal,material)",
            preparation = "fresh ordinary movement work.Execute(no reuse) plus prepared lease and production near PackVolumeTerrain; admission/setup/hash excluded",
            workers = Math.Min(4, Environment.ProcessorCount), rendererPackingWorkers = "unchanged engine Parallel.For without degree override",
            includesDistantOrGlobe = false, referenceMachine = Environment.MachineName, processorCount = Environment.ProcessorCount,
            framework = RuntimeInformation.FrameworkDescription, runtimeHost = Environment.ProcessPath,
            sdk = SdkVersion(), probe = Identity(typeof(ClimatePreparationBenchmark).Assembly.Location), process = Environment.ProcessId,
            client = Identity(path), gameplay = Identity(gameplay.Location),
            engines = EngineIdentities(directory),
        }));
        var samples = new List<(Observation Off, Observation On)>();
        string? geometry = null;
        for (var pair = -WarmupPairs; pair < MeasuredPairs; pair++)
        {
            cancel.Token.ThrowIfCancellationRequested();
            var onFirst = (pair & 1) != 0;
            var first = Measure(onFirst);
            var second = Measure(!onFirst);
            var plain = onFirst ? second : first;
            var colored = onFirst ? first : second;
            Require(plain.GeometrySha256 == colored.GeometrySha256 && plain.ColorsSha256 != colored.ColorsSha256,
                "Climate must change colors and never terrain geometry.");
            Require(plain.TerrainInputSha256 == colored.TerrainInputSha256, "Terrain positions, normals or materials differ between arms.");
            Require(plain.Credits == colored.Credits && plain.NativeLimit == colored.NativeLimit &&
                plain.PackingBytes == colored.PackingBytes && plain.Meshes == colored.Meshes && plain.Triangles == colored.Triangles,
                "Arm budgets or prepared mesh counts differ.");
            geometry ??= plain.GeometrySha256;
            Require(plain.GeometrySha256 == geometry, "Geometry changed between fixed-input preparations.");
            Console.WriteLine(JsonSerializer.Serialize(new { kind = "pair", pair, warmup = pair < 0,
                firstArm = onFirst ? "climate" : "legacy", off = plain, on = colored }));
            if (pair >= 0) samples.Add((plain, colored));
        }
        var queryBytes = WarmQueryBytes(onColor, position);
        VerifyPalette();
        var offP95 = Percentile(samples.Select(sample => sample.Off.PreparationMs), .95);
        var onP95 = Percentile(samples.Select(sample => sample.On.PreparationMs), .95);
        Require(double.IsFinite(offP95) && offP95 > 0 && double.IsFinite(onP95) && onP95 > 0,
            "Invalid preparation percentile denominator or treatment.");
        var passed = onP95 <= offP95 * 1.10 && queryBytes == 0;
        Console.WriteLine(JsonSerializer.Serialize(new { kind = "result", status = passed ? "PASSED" : "NO_GO",
            scope = "seed42 warm CPU terrain preparation only; no native, installed, globe or frame-time qualification",
            pairs = samples.Count, offP95Ms = offP95, onP95Ms = onP95, limitPercent = 10,
            deltaPercent = 100 * (onP95 / offP95 - 1),
            offPackP95Ms = Percentile(samples.Select(sample => sample.Off.PackMs), .95),
            onPackP95Ms = Percentile(samples.Select(sample => sample.On.PackMs), .95),
            warmQueries = WarmQueries, warmQueryAllocatedBytes = queryBytes, geometrySha256 = geometry }));
        if (!passed) Environment.ExitCode = 1;

        Observation Measure(bool enabled)
        {
            Func<WorldSafetyPorts, Task<Observation>> run = world => Task.FromResult(Prepare(world, enabled));
            return (Observation)fixture.Invoke(null, [run, 0UL, null])!;
        }

        Observation Prepare(WorldSafetyPorts world, bool enabled)
        {
            cancel.Token.ThrowIfCancellationRequested();
            using var exploration = (IDisposable)Activator.CreateInstance(explorationType, Any, null,
                [world, planet, null, null, null, null, null, false, false, options], CultureInfo.InvariantCulture)!;
            Require((long)Property(exploration, "MeshBytes") == 32L * 1024 * 1024 &&
                (long)Property(exploration, "NativeBytes") == 32L * 1024 * 1024 &&
                (long)Property(exploration, "PackingBytes") == 32L * 1024 * 1024, "Production Summit Sea budgets changed.");
            using var terrain = (VolumeStreamingCoordinator)createTerrain.Invoke(exploration, [false])!;
            var selection = (VolumeStreamingSelection)select.Invoke(exploration, [position, new PlanetVector(1, 0, 0), null, 8])!;
            Require(selection.Requests.Length == 64 && selection.Requests.ToArray().All(request => request.Stride == 1),
                "Production Summit Sea selection changed.");
            var resources = (VolumeResources)charge.Invoke(exploration, [selection])!;
            var prior = terrain.View;
            // Match the production spawn/rebase path: retain its origin or advance its existing revision.
            if (!prior.Frame.TryRebase(position, out var frame)) frame = prior.Frame;
            var view = terrain.ChangeView(frame, prior.RendererEpoch);
            Require(view.Frame == frame && view.RendererEpoch == prior.RendererEpoch && view.View > prior.View,
                "Monotonic CPU preparation view change refused.");
            var authority = terrain.TryBindRenderer(view.RendererEpoch)
                ?? throw new InvalidOperationException("Renderer CPU preparation authority refused.");
            Require(terrain.ConfirmMask(view, authority, 1), "CPU-only preparation mask refused.");
            Require(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1,
                (long)Property(exploration, "MeshBytes"), resources, field, out var work) == VolumeAdmission.Accepted && work is not null,
                "Ordinary terrain admission refused.");
            using var ownedWork = work!;
            ownedWork.MaximumWorkers = Math.Min(4, Environment.ProcessorCount);
            var bytes = GC.GetTotalAllocatedBytes(precise: true);
            var gen0 = GC.CollectionCount(0);
            var start = Stopwatch.GetTimestamp();
            Require(ownedWork.Execute(cancel.Token), "Ordinary terrain execution refused.");
            var executed = Stopwatch.GetTimestamp();
            using var lease = terrain.TryAcquirePreparedGeometry(authority, ownedWork.Generation, out var credits, out var packing)
                ?? throw new InvalidOperationException("Completed geometry preparation lease refused.");
            var limit = nativeLimit(credits);
            var packingStart = Stopwatch.GetTimestamp();
            var region = pack(lease.Meshes, lease.Info.View.Frame, limit, packing,
                enabled ? onSurface : offSurface, out var rejected, false);
            var end = Stopwatch.GetTimestamp();
            var allocated = GC.GetTotalAllocatedBytes(precise: true) - bytes;
            var collections = GC.CollectionCount(0) - gen0;
            Require(!rejected && region is not null, "Production renderer packing refused.");
            var digest = Digest(region!);
            var triangles = 0;
            using var inputDigest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var mesh in lease.Meshes)
            {
                triangles += mesh.Triangles.Length;
                var origin = mesh.Origin;
                inputDigest.AppendData(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in origin, 1)));
                foreach (ref readonly var triangle in mesh.Triangles)
                {
                    Vertex(triangle.A); Vertex(triangle.B); Vertex(triangle.C);
                }
            }
            var terrainInput = Convert.ToHexString(inputDigest.GetHashAndReset());
            void Vertex(VolumeVertex vertex)
            {
                var point = vertex.Position;
                var normal = vertex.Normal;
                var material = vertex.Material;
                inputDigest.AppendData(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in point, 1)));
                inputDigest.AppendData(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in normal, 1)));
                inputDigest.AppendData(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in material, 1)));
            }
            var observation = new Observation(enabled, Stopwatch.GetElapsedTime(start, executed).TotalMilliseconds,
                Stopwatch.GetElapsedTime(packingStart, end).TotalMilliseconds, Stopwatch.GetElapsedTime(start, end).TotalMilliseconds,
                allocated, collections, digest.Geometry, digest.Colors, lease.Meshes.Length, triangles, terrainInput, credits, packing, limit, default);
            // All measurements and input digests are retained before releasing geometry. Settlement is outside the timed span.
            lease.Dispose();
            ownedWork.Dispose();
            terrain.Stop();
            var settled = terrain.Statistics;
            Require(settled.Readers == 0 && settled.Generations == 0 && settled.Used == default,
                "Terrain preparation did not return every reader, generation and resource credit.");
            return observation with { Settlement = settled };
        }

        void VerifyPalette()
        {
            Require(climate.GetValue(off) is null && ReferenceEquals(climate.GetValue(on), expectedClimate) &&
                ReferenceEquals(planetType.GetProperty("Climate", Any)!.GetValue(planet), expectedClimate), "Diagnostic baseline isolation failed.");
            Require(palette.Length == paletteValues.Length, "The shared palette length changed.");
            for (var index = 0; index < paletteValues.Length; index++)
                Require(Equals(palette.GetValue(index), paletteValues[index]), "The shared palette contents changed.");
            for (var index = 0; index < fields.Length; index++)
            {
                Require(Equals(fields[index].GetValue(on), originalValues[index]), "Original on palette field changed.");
                if (fields[index] != climate)
                    Require(Equals(fields[index].GetValue(off), originalValues[index]), "Non-climate off palette field changed.");
            }
        }
    }

    private static long WarmQueryBytes(Color color, PlanetVector place)
    {
        for (var i = 0; i < 10_000; i++) _ = Query(i);
        var before = GC.GetAllocatedBytesForCurrentThread();
        uint checksum = 0;
        for (var i = 0; i < WarmQueries; i++) checksum ^= Query(i);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(checksum);
        return bytes;
        uint Query(int i) => color(new(place.X + (i & 63) * .125, place.Y, place.Z + (i & 7) * .125), Vector3.UnitY, 1);
    }

    private static (string Geometry, string Colors) Digest(RenderMeshRegion region)
    {
        using var geometry = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var colors = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var instance in region.Instances)
        {
            var translation = instance.Translation;
            geometry.AppendData(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in translation, 1)));
            geometry.AppendData(MemoryMarshal.AsBytes(instance.Mesh.Positions));
            geometry.AppendData(MemoryMarshal.AsBytes(instance.Mesh.Indices));
            colors.AppendData(MemoryMarshal.AsBytes(instance.Mesh.Colors));
        }
        return (Convert.ToHexString(geometry.GetHashAndReset()), Convert.ToHexString(colors.GetHashAndReset()));
    }

    private static object Property(object target, string name) => target.GetType().GetProperty(name, Any)!.GetValue(target)!;
    private static double Percentile(IEnumerable<double> values, double probability)
    {
        var sorted = values.Order().ToArray();
        return sorted[(int)Math.Ceiling(sorted.Length * probability) - 1];
    }
    private static object[] EngineIdentities(string directory)
    {
        Require(Directory.EnumerateFiles(directory, "Groundwork.*.dll").Select(Path.GetFileName).Order().SequenceEqual(EngineNames.Order()),
            "The twelve engine identities changed.");
        return EngineNames.Select(name => BoundIdentity(Assembly.LoadFrom(Path.Combine(directory, name)), directory)).ToArray();
    }
    private static object BoundIdentity(Assembly assembly, string clientDirectory)
    {
        var expected = Path.Combine(clientDirectory, Path.GetFileName(assembly.Location));
        Require(File.Exists(expected) && SHA256.HashData(File.ReadAllBytes(expected)).SequenceEqual(
            SHA256.HashData(File.ReadAllBytes(assembly.Location))), "Probe engine bytes differ from measured client engine bytes.");
        return Identity(assembly.Location);
    }
    private static object Identity(string path)
    {
        var assembly = Assembly.LoadFrom(path);
        return new { path = Path.GetFullPath(path), sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
            assemblyName = assembly.FullName, mvid = assembly.ManifestModule.ModuleVersionId,
            informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion };
    }
    private static string SdkVersion()
    {
        var start = new ProcessStartInfo("dotnet", "--version") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("SDK identity process refused.");
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(10_000))
        {
            process.Kill(entireProcessTree: true);
            throw new InvalidOperationException("SDK identity exceeded ten seconds.");
        }
        var value = output.GetAwaiter().GetResult().Trim();
        Require(process.ExitCode == 0 && value == "10.0.403", "The reviewed SDK10.0.403 is required.");
        return value;
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("INVALID: " + message);
    }
}
