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
    // With 20 pairs the p95 is the second slowest sample, and two arms with the same colors differ by more than the limit in
    // about every tenth run. 250 pairs keep that below one run in a hundred.
    private const int WarmupPairs = 2, MeasuredPairs = 250, WarmQueries = 1_000_000;
    private const double Limit = 1.10;
    private const string RuntimeSettings = "System.Runtime.TieredCompilation";
    private static readonly string[] PaletteFields = ["_climate", "_palette", "_planet", "_x", "_y", "_z"];
    private static readonly string[] EngineNames = ["Groundwork.Audio.dll", "Groundwork.Core.dll", "Groundwork.Diagnostics.dll",
        "Groundwork.Ecs.dll", "Groundwork.Jobs.dll", "Groundwork.Persistence.dll", "Groundwork.Physics.Bepu.dll",
        "Groundwork.Platform.Windows.dll", "Groundwork.Rendering.dll", "Groundwork.Rendering.D3D12.dll",
        "Groundwork.Simulation.dll", "Groundwork.Voxels.dll"];
    private static readonly Guid World = new("7dbb35f8-0042-42de-a8c0-07d6c0000042");
    private delegate RenderMeshRegion? Pack(ReadOnlySpan<PlanetVolumeMesh> meshes, PlanetLocalFrame origin,
        long nativeLimit, long packingBytes, VolumeTerrainSurfaceEvaluator evaluator, out bool rejected, bool appearance);
    private delegate uint Color(PlanetVector position, Vector3 normal, ushort material);
    // Export only scalar DTOs: VolumeResources.Retained is a computed self-type property.
    private readonly record struct ResourceData(long CpuBytes, long NativeBytes, long UploadBytes, long RetirementBytes,
        int DensityJobs, int MeshJobs, int QueueSlots, int LeaseSlots, int RetirementSlots)
    {
        internal static ResourceData From(VolumeResources value) => new(value.CpuBytes, value.NativeBytes, value.UploadBytes,
            value.RetirementBytes, value.DensityJobs, value.MeshJobs, value.QueueSlots, value.LeaseSlots, value.RetirementSlots);
    }
    private readonly record struct SettlementData(ResourceData Used, ResourceData Peak, int Generations, int Readers,
        bool MovementHeld, bool Stopped)
    {
        internal static SettlementData From(VolumeStreamingStatistics value) => new(ResourceData.From(value.Used),
            ResourceData.From(value.Peak), value.Generations, value.Readers, value.MovementHeld, value.Stopped);
    }
    private sealed record Observation(bool Climate, double ExecuteMs, double PackMs, double PreparationMs,
        long AllocatedBytes, int Gen0Collections, string GeometrySha256, string ColorsSha256,
        int Meshes, int Triangles, string TerrainInputSha256, ResourceData Credits, long PackingBytes, long NativeLimit,
        SettlementData Settlement);

    private readonly record struct CompletedPair(int Index, bool OnFirst, Observation Off, Observation On);
    private sealed class PairBuffer
    {
        private readonly CompletedPair[] _pairs = new CompletedPair[WarmupPairs + MeasuredPairs];
        private int _count;
        private string? _geometry;
        internal string Geometry => _geometry ?? throw new InvalidOperationException("INVALID: no completed climate pair.");
        internal void Add(int index, bool onFirst, Observation off, Observation on)
        {
            Require(_count < _pairs.Length && index == _count - WarmupPairs, "Pair buffer order or capacity changed.");
            ValidatePair(index, off, on);
            Require(_geometry is null || off.GeometrySha256 == _geometry, "Geometry changed between fixed-input preparations.");
            _geometry ??= off.GeometrySha256;
            _pairs[_count++] = new(index, onFirst, off, on);
        }
        internal void Flush(Action<string> write)
        {
            for (var index = 0; index < _count; index++)
            {
                var pair = _pairs[index];
                write(SerializePair(pair.Index, pair.OnFirst, pair.Off, pair.On));
            }
        }
    }

    internal static void Run(string clientPath, bool diagnostic = false)
    {
        VerifyOutputContract(writeMessage: false);
        if (diagnostic) ClimatePreparationDiagnostics.RequireRunningAttachEnvironment();
        if (!OperatingSystem.IsWindows()) throw new InvalidOperationException("Use the Windows reference workstation.");
        var path = Path.GetFullPath(clientPath);
        var directory = Path.GetDirectoryName(path)!;
        VerifyRuntimeSettings(path);
        var client = Assembly.LoadFrom(path);
        var gameplay = Assembly.LoadFrom(Path.Combine(directory, "WorldsYetUnseen.Gameplay.dll"));
        var planetType = gameplay.GetType("WorldsYetUnseen.Gameplay.ReferencePlanet", true)!;
        var planet = Activator.CreateInstance(planetType, World, 42UL,
            Enum.Parse(gameplay.GetType("WorldsYetUnseen.Gameplay.ReferenceWorld", true)!, "SummitSea"), false)!;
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
        Require(fields.Length == PaletteFields.Length && fields.Select(member => member.Name).Order().SequenceEqual(PaletteFields) && fields.All(member => member.IsInitOnly && !member.IsStatic),
            "The reviewed immutable palette schema changed.");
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
        Console.WriteLine(Header(position, descriptor.RadiusMeters, SdkVersion(),
            Identity(typeof(ClimatePreparationBenchmark).Assembly.Location), Identity(path), Identity(gameplay.Location), EngineIdentities(directory)));
        using var diagnostics = diagnostic ? new ClimatePreparationDiagnostics() : null;
        diagnostics?.WaitForCollector();
        var samples = new List<(Observation Off, Observation On)>(MeasuredPairs);
        var completed = new PairBuffer();
        try
        {
            for (var pair = -WarmupPairs; pair < MeasuredPairs; pair++)
            {
                cancel.Token.ThrowIfCancellationRequested();
                var onFirst = (pair & 1) != 0;
                var first = Measure(onFirst, pair);
                var second = Measure(!onFirst, pair);
                var plain = onFirst ? second : first;
                var colored = onFirst ? first : second;
                // Validate all controls immediately; defer only formatting and output until no measurement remains.
                completed.Add(pair, onFirst, plain, colored);
                if (pair >= 0) samples.Add((plain, colored));
            }
        }
        finally
        {
            // An interrupted arm/pair is never published. The original failure continues without a result.
            completed.Flush(Console.WriteLine);
        }
        var queryBytes = WarmQueryBytes(onColor, position);
        VerifyPalette();
        if (diagnostic)
            Console.WriteLine(DiagnosticResult(samples, queryBytes, completed.Geometry));
        else
        {
            var result = Result(samples, queryBytes, completed.Geometry);
            Console.WriteLine(result.Json);
            if (!result.Passed) Environment.ExitCode = 1;
        }

        Observation Measure(bool enabled, int pair)
        {
            var windowId = (pair + WarmupPairs) * 2 + (enabled ? 1 : 0);
            Func<WorldSafetyPorts, Task<Observation>> run = world => Task.FromResult(Prepare(world, enabled, windowId));
            return (Observation)fixture.Invoke(null, [run, 0UL, null])!;
        }

        Observation Prepare(WorldSafetyPorts world, bool enabled, int windowId)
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
            diagnostics?.WindowStart(windowId, start, executed);
            diagnostics?.WindowEnd(windowId, packingStart, end);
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
                allocated, collections, digest.Geometry, digest.Colors, lease.Meshes.Length, triangles, terrainInput, ResourceData.From(credits), packing, limit, default);
            // All measurements and input digests are retained before releasing geometry. Settlement is outside the timed span.
            lease.Dispose();
            ownedWork.Dispose();
            terrain.Stop();
            var settled = terrain.Statistics;
            Require(settled.Readers == 0 && settled.Generations == 0 && settled.Used == default,
                "Terrain preparation did not return every reader, generation and resource credit.");
            return observation with { Settlement = SettlementData.From(settled) };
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

    // The runtime reads these settings from the started program, which is this one and not the client.
    private static void VerifyRuntimeSettings(string clientPath)
    {
        using var config = JsonDocument.Parse(File.ReadAllBytes(Path.ChangeExtension(clientPath, ".runtimeconfig.json")));
        var settings = config.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties").EnumerateObject()
            .Where(setting => setting.Name.StartsWith(RuntimeSettings, StringComparison.Ordinal)).ToArray();
        Require(settings.Length > 0 && settings.All(setting => string.Equals(AppContext.GetData(setting.Name) as string,
            setting.Value.ToString(), StringComparison.OrdinalIgnoreCase)), "The compilation settings of the client and the probe differ.");
    }

    private static string Header(PlanetVector position, double radiusMeters, string sdk, object probe,
        object client, object gameplay, object[] engines)
    {
        Require(double.IsFinite(position.X) && double.IsFinite(position.Y) && double.IsFinite(position.Z) &&
            double.IsFinite(radiusMeters) && radiusMeters > 0 && engines.Length == EngineNames.Length,
            "Invalid header coordinates, radius or engine identity count.");
        return JsonSerializer.Serialize(new
        {
            schema = "climate-terrain-preparation.v1", seed = 42, radiusMeters,
            warmupPairs = WarmupPairs, measuredPairs = MeasuredPairs, world = World, position,
            baseline = "CounterfactualLegacyPolicy: ReferenceBiomes(same SummitSea planet), unpublished instance _climate=null; no historical baseline qualification",
            treatment = "Unmodified ReferenceBiomes(same SummitSea planet).Color(position,normal,material)",
            preparation = "fresh ordinary movement work.Execute(no reuse) plus prepared lease and production near PackVolumeTerrain; admission/setup/hash excluded",
            workers = Math.Min(4, Environment.ProcessorCount), rendererPackingWorkers = "unchanged engine Parallel.For without degree override",
            includesDistantOrGlobe = false, referenceMachine = Environment.MachineName, processorCount = Environment.ProcessorCount,
            framework = RuntimeInformation.FrameworkDescription, runtimeHost = Environment.ProcessPath,
            sdk, probe, process = Environment.ProcessId, client, gameplay, engines,
        });
    }

    private static void ValidatePair(int pair, Observation off, Observation on)
    {
        Require(pair >= -WarmupPairs && pair < MeasuredPairs && !off.Climate && on.Climate, "Invalid pair index or arm labels.");
        Validate(off); Validate(on);
        Require(off.GeometrySha256 == on.GeometrySha256 && off.TerrainInputSha256 == on.TerrainInputSha256 &&
            off.ColorsSha256 != on.ColorsSha256 && off.Credits == on.Credits && off.PackingBytes == on.PackingBytes &&
            off.NativeLimit == on.NativeLimit && off.Meshes == on.Meshes && off.Triangles == on.Triangles,
            "Invalid pair geometry, treatment colors or budgets.");
    }

    private static string SerializePair(int pair, bool onFirst, Observation off, Observation on) =>
        JsonSerializer.Serialize(new { kind = "pair", pair, warmup = pair < 0,
            firstArm = onFirst ? "climate" : "legacy", off, on });

    private static (string Json, bool Passed) Result(List<(Observation Off, Observation On)> samples, long queryBytes, string geometry)
    {
        Require(samples.Count == MeasuredPairs && queryBytes >= 0 && Hash(geometry), "Invalid result count, allocations or geometry identity.");
        foreach (var sample in samples)
        {
            Require(sample.Off.GeometrySha256 == geometry && sample.On.GeometrySha256 == geometry, "Result geometry does not match every pair.");
            ValidatePair(0, sample.Off, sample.On);
        }
        var offP95 = Percentile(samples.Select(sample => sample.Off.PreparationMs), .95);
        var onP95 = Percentile(samples.Select(sample => sample.On.PreparationMs), .95);
        Require(double.IsFinite(offP95) && offP95 > 0 && double.IsFinite(onP95) && onP95 > 0,
            "Invalid preparation percentile denominator or treatment.");
        // Both halves have the same colors. If they differ by more than the limit, the machine was too busy for a decision.
        double even = Half(0), odd = Half(1);
        var steady = Math.Max(even, odd) <= Math.Min(even, odd) * Limit;
        var passed = steady && onP95 <= offP95 * Limit && queryBytes == 0;
        var json = JsonSerializer.Serialize(new { kind = "result", status = passed ? "PASSED" : steady || queryBytes != 0 ? "NO_GO" : "INCONCLUSIVE",
            scope = "seed42 warm CPU terrain preparation only; no native, installed, globe or frame-time qualification",
            pairs = samples.Count, offP95Ms = offP95, onP95Ms = onP95, limitPercent = 10,
            deltaPercent = 100 * (onP95 / offP95 - 1), controlDeltaPercent = 100 * (even / odd - 1),
            offPackP95Ms = Percentile(samples.Select(sample => sample.Off.PackMs), .95),
            onPackP95Ms = Percentile(samples.Select(sample => sample.On.PackMs), .95),
            warmQueries = WarmQueries, warmQueryAllocatedBytes = queryBytes, geometrySha256 = geometry });
        return (json, passed);

        double Half(int first) => Percentile(samples.Where((_, index) => (index & 1) == first).Select(sample => sample.Off.PreparationMs), .95);
    }

    private static string DiagnosticResult(List<(Observation Off, Observation On)> samples, long queryBytes, string geometry)
    {
        Require(samples.Count == MeasuredPairs && queryBytes >= 0 && Hash(geometry), "Invalid diagnostic result count, allocations or geometry.");
        foreach (var sample in samples)
        {
            Require(sample.Off.GeometrySha256 == geometry && sample.On.GeometrySha256 == geometry, "Diagnostic geometry differs between pairs.");
            ValidatePair(0, sample.Off, sample.On);
        }
        return JsonSerializer.Serialize(new { kind = "diagnostic-result", status = "DIAGNOSTIC_ONLY",
            scope = "Profiled phase correlation only; no gate or qualification decision",
            pairs = samples.Count, expectedWindows = (WarmupPairs + MeasuredPairs) * 2,
            offP95Ms = Percentile(samples.Select(sample => sample.Off.PreparationMs), .95),
            onP95Ms = Percentile(samples.Select(sample => sample.On.PreparationMs), .95),
            offPackP95Ms = Percentile(samples.Select(sample => sample.Off.PackMs), .95),
            onPackP95Ms = Percentile(samples.Select(sample => sample.On.PackMs), .95),
            warmQueries = WarmQueries, warmQueryAllocatedBytes = queryBytes, geometrySha256 = geometry });
    }

    private static bool Hash(string value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
    private static void Validate(Observation value)
    {
        Require(double.IsFinite(value.ExecuteMs) && value.ExecuteMs >= 0 && double.IsFinite(value.PackMs) && value.PackMs >= 0 &&
            double.IsFinite(value.PreparationMs) && value.PreparationMs > 0 && value.AllocatedBytes >= 0 && value.Gen0Collections >= 0 &&
            value.Meshes > 0 && value.Triangles > 0 && value.PackingBytes > 0 && value.NativeLimit > 0 &&
            Hash(value.GeometrySha256) && Hash(value.ColorsSha256) && Hash(value.TerrainInputSha256), "Invalid observation numbers or identities.");
        Validate(value.Credits); Validate(value.Settlement.Used); Validate(value.Settlement.Peak);
        Require(value.Settlement.Readers == 0 && value.Settlement.Generations == 0 && value.Settlement.Used == default && value.Settlement.Stopped,
            "Invalid observation resource settlement.");
    }
    private static void Validate(ResourceData value) => Require(value.CpuBytes >= 0 && value.NativeBytes >= 0 && value.UploadBytes >= 0 &&
        value.RetirementBytes >= 0 && value.DensityJobs >= 0 && value.MeshJobs >= 0 && value.QueueSlots >= 0 &&
        value.LeaseSlots >= 0 && value.RetirementSlots >= 0, "Negative resource count.");

    internal static void VerifyOutputContract(bool writeMessage = true)
    {
        // These are synthetic serialization controls only; they execute no world/terrain/benchmark work.
        var identity = new { path = "synthetic-contract.dll", sha256 = new string('A', 64), assemblyName = "synthetic",
            mvid = Guid.Empty, informationalVersion = "synthetic" };
        using var header = JsonDocument.Parse(Header(default, 8192, "10.0.403", identity, identity, identity,
            Enumerable.Repeat<object>(identity, EngineNames.Length).ToArray()));
        Require(header.RootElement.GetProperty("engines").GetArrayLength() == EngineNames.Length, "Header serialization lost engine identities.");
        var resources = ResourceData.From(new VolumeResources(32, 32, 32, 32, 1, 1, 1, 64, 1));
        var settled = new SettlementData(default, resources, 0, 0, true, true);
        var off = new Observation(false, 80, 20, 100, 1000, 0, new string('A', 64), new string('B', 64),
            8, 100, new string('C', 64), resources, 32, 32, settled);
        var on = off with { Climate = true, PreparationMs = 110, PackMs = 30, ColorsSha256 = new string('D', 64) };
        ValidatePair(-2, off, on);
        using var pair = JsonDocument.Parse(SerializePair(-2, false, off, on));
        var credits = pair.RootElement.GetProperty("off").GetProperty("Credits");
        Require(credits.EnumerateObject().Count() == 9 && !credits.TryGetProperty("Retained", out _) &&
            pair.RootElement.GetProperty("off").GetProperty("Settlement").GetProperty("Used").EnumerateObject().Count() == 9,
            "Pair resource DTO is not the reviewed flat scalar schema.");
        var samples = Enumerable.Repeat((Off: off, On: on), MeasuredPairs).ToList();
        using var passed = JsonDocument.Parse(Result(samples, 0, off.GeometrySha256).Json);
        Require(passed.RootElement.GetProperty("status").GetString() == "PASSED", "Exact ten-percent result boundary changed.");
        using var noGo = JsonDocument.Parse(Result(samples.Select(sample => (sample.Off, sample.On with { PreparationMs = 111 })).ToList(),
            0, off.GeometrySha256).Json);
        Require(noGo.RootElement.GetProperty("status").GetString() == "NO_GO", "Exceeded time budget was accepted.");
        Require(!Result(samples, 1, off.GeometrySha256).Passed, "Warm query allocation was accepted.");
        using var busy = JsonDocument.Parse(Result(samples.Select((sample, index) =>
            (sample.Off with { PreparationMs = (index & 1) == 0 ? 100 : 111 }, sample.On)).ToList(), 0, off.GeometrySha256).Json);
        Require(busy.RootElement.GetProperty("status").GetString() == "INCONCLUSIVE", "A decision was made although equal colors differ by more than the limit.");
        using var diagnosticOutput = JsonDocument.Parse(DiagnosticResult(samples, 1, off.GeometrySha256));
        Require(diagnosticOutput.RootElement.GetProperty("kind").GetString() == "diagnostic-result" &&
            diagnosticOutput.RootElement.GetProperty("status").GetString() == "DIAGNOSTIC_ONLY" &&
            !diagnosticOutput.RootElement.GetRawText().Contains("PASSED", StringComparison.Ordinal) &&
            !diagnosticOutput.RootElement.GetRawText().Contains("NO_GO", StringComparison.Ordinal), "Diagnostic output leaked a gate decision.");
        // Exercise the full output-buffer contract only in the explicit offline proof, never as extra premeasurement work.
        if (writeMessage)
        {
            var buffered = new PairBuffer();
            var output = new List<string>(WarmupPairs + MeasuredPairs);
            for (var index = -WarmupPairs; index < MeasuredPairs; index++)
                buffered.Add(index, (index & 1) != 0, off, on);
            Require(output.Count == 0, "Pair buffering emitted output before measurements ended.");
            buffered.Flush(output.Add);
            Require(output.Count == WarmupPairs + MeasuredPairs && buffered.Geometry == off.GeometrySha256,
                "Completed pair buffering lost observations or geometry identity.");
            for (var index = 0; index < output.Count; index++)
                Require(output[index] == SerializePair(index - WarmupPairs, ((index - WarmupPairs) & 1) != 0, off, on),
                    "Buffered pair order, labels or JSON changed.");
            var interrupted = new PairBuffer();
            output.Clear();
            var reachedResult = false;
            try
            {
                try
                {
                    interrupted.Add(-WarmupPairs, false, off, on);
                    // The next pair is incomplete/invalid and must never enter the evidence buffer.
                    interrupted.Add(-WarmupPairs + 1, true, off, on with { PackMs = double.NaN });
                }
                finally { interrupted.Flush(output.Add); }
                reachedResult = true;
            }
            catch (InvalidOperationException failure) when (failure.Message.StartsWith("INVALID:", StringComparison.Ordinal)) { }
            Require(!reachedResult && output.Count == 1 && output[0] == SerializePair(-WarmupPairs, false, off, on),
                "Failure output included an incomplete pair or continued toward a result.");
            Reject(() => buffered.Add(MeasuredPairs, false, off, on));
            Reject(() => interrupted.Add(0, false, off, on));
            Reject(() => interrupted.Add(-WarmupPairs + 1, true, off with { GeometrySha256 = new string('E', 64) },
                on with { GeometrySha256 = new string('E', 64) }));
        }
        Reject(() => ValidatePair(MeasuredPairs, off, on));
        Reject(() => ValidatePair(0, off with { Meshes = -1 }, on));
        Reject(() => ValidatePair(0, off with { Credits = resources with { LeaseSlots = -1 } }, on));
        Reject(() => ValidatePair(0, off with { Settlement = settled with { Readers = 1 } }, on));
        Reject(() => ValidatePair(0, off with { PreparationMs = double.NaN }, on));
        Reject(() => ValidatePair(0, off with { PackMs = double.PositiveInfinity }, on));
        Reject(() => ValidatePair(0, off with { AllocatedBytes = -1 }, on));
        Reject(() => ValidatePair(0, off with { ColorsSha256 = on.ColorsSha256 }, on));
        Reject(() => Result(samples.Take(MeasuredPairs - 1).ToList(), 0, off.GeometrySha256));
        Reject(() => Result(samples, -1, off.GeometrySha256));
        Reject(() => Result(samples, 0, on.ColorsSha256));
        Reject(() => Header(new(double.NaN, 0, 0), 8192, "10.0.403", identity, identity, identity,
            Enumerable.Repeat<object>(identity, EngineNames.Length).ToArray()));
        if (writeMessage) Console.WriteLine("PASS: climate preparation header/pair/result flat serialization, deferred ordered pair output and failure controls; synthetic only, no terrain, timing or qualification.");
        static void Reject(Action operation)
        {
            try { operation(); }
            catch (InvalidOperationException failure) when (failure.Message.StartsWith("INVALID:", StringComparison.Ordinal)) { return; }
            throw new InvalidOperationException("INVALID: malformed climate output control was accepted.");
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
