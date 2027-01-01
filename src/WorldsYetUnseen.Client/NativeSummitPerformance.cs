using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Persistence;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed class NativeSummitPerformance(string scene, string fixture, string evidence)
{
    internal const int Warmup = 4, Samples = 24;
    internal static NativeSummitPerformance? Current { get; private set; }
    internal string Scene { get; } = scene;
    internal string Fixture { get; } = fixture;
    internal string Evidence { get; } = evidence;
    internal SummitPassMeasurements? Measurements { get; private set; }
    internal sealed record Gate(string Name, double MedianUs, double LimitUs, string Result);
    private sealed record WorldFileIdentity(string Path, string Sha256);
    internal Gate[]? Gates { get; set; }
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, IncludeFields = true };
    private static readonly string[] ConflictingModes = ["WYU_R09_LATENCY", "WYU_ORBIT_NATIVE_CAPTURE", "WYU_ORBIT_FULL_FRAME_TIMING",
        "WYU_ORBIT_NATIVE_TIMING", "WYU_ORBIT_DEMO_SMOKE", "WYU_PACKAGE_B_MEASURE", "WYU_PACKAGE_E_MEASURE", "WYU_WP15_PROBE", "WYU_HOST_RETRY_SMOKE"];
    private static readonly string[] ProfileOverrides = ["WYU_SCENE_COLOR", "WYU_SCENE_EXPOSURE", "WYU_SCENE_SMOOTH_EDGES",
        "GROUNDWORK_TWILIGHT_PREVIEW"];
    // A run states these picture choices in its identity, so runs with different ones stay apart.
    private static readonly string[] AdmittedOptions = [ImageEffects.Option];
    private static readonly Dictionary<string, string> EngineHashes = new(StringComparer.Ordinal)
    {
        ["Groundwork.Audio"] = "2FA7C8837273FFB24A02E9DA184987137C4AB09D7150CF880FAD982B6D534538",
        ["Groundwork.Core"] = "6AD8535916ED29A53824BB572B6218D62F652721EAA09829C6E1261504D1CB44",
        ["Groundwork.Diagnostics"] = "384C34589D0E0F0666EF62AD8315D7FABA103F0A36CB1823C3EA17C87E3CDD11",
        ["Groundwork.Ecs"] = "6042487BF2C3C39C23786137DE29B2A2E97BB59A84F25A6AED805572A5ADF8F2",
        ["Groundwork.Jobs"] = "2909F1516E1BFCD683D77AA40ED2C493D1C76AEF80E75F99B5283E506C93596C",
        ["Groundwork.Persistence"] = "35F58820D93067093137E72ADC97429AC8409B4DE7A60044A6B09FB590E40E34",
        ["Groundwork.Physics.Bepu"] = "BCA2758B4DDCCBC3ABE722C6E53D390F53540D3B8E7106113068B348FA2E5579",
        ["Groundwork.Platform.Windows"] = "ABB3846CF2DA3FAE1FADB075447966F3E0DD900E87A8A0FCD788B573B76D570D",
        ["Groundwork.Rendering"] = "BEE0BCEA34A74A04680E0891E4E8C8736C08E95A02CE74BAB9FE66D8617704DB",
        ["Groundwork.Rendering.D3D12"] = "58FEE014A0E3C237978394947FCCEEFEE1BC82558B0CA02C612FB846E37A5196",
        ["Groundwork.Simulation"] = "7A8775D251914BF7AD6A9574DB530BEF9A7B131741109CDEE22BA9E4F30C36AD",
        ["Groundwork.Voxels"] = "06BB010F554164F51BDFAB7C34706483F9C66E4572D9DE3A1CC8F3D3B0B1397D"
    };

    internal void Attach(D3D12Renderer renderer)
    {
        if (Measurements is not null) throw new InvalidOperationException("The stationary Summit observation permits exactly one graphics owner.");
        Measurements = SummitPassMeasurements.Attach(renderer);
    }

    internal void Write(string name, object value)
    {
        using var output = new FileStream(Path.Combine(Evidence, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        JsonSerializer.Serialize(output, value, Json);
    }

    internal static int SettleFixture(string scene, string fixtureDirectory, string outputDirectory)
    {
        if (scene is not ("coast" or "snow") || Current is not null) throw new InvalidOperationException("Invalid CPU fixture settlement request.");
        var fixture = scene == "coast" ? NativeSummitFixture.RequireRoot(fixtureDirectory, existing: true) :
            NativeSnowPreview.RequireRoot(fixtureDirectory, existing: true);
        var output = NativeSummitFixture.RequireRoot(outputDirectory, existing: false);
        if (output.Equals(fixture, StringComparison.OrdinalIgnoreCase) ||
            output.StartsWith(fixture + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            fixture.StartsWith(output + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("CPU settlement evidence must be outside the isolated fixture.");
        RequirePinnedEngine();
        var worlds = NativeSummitFixture.WorldRoot(fixture);
        var id = VolumeWorldSlot.List(worlds).Single();
        var memberPath = Path.Combine(worlds, id.ToString("N"), "volume.a");
        var originalMember = File.ReadAllBytes(memberPath);
        var before = WorldFiles(worlds);
        Directory.CreateDirectory(output);
        var report = new NativeSummitPerformance(scene, fixture, output);
        report.Write("fixture-before.json", before);
        object? cut = null;
        Exception? failure = null;
        try
        {
            // Exactly one ordinary Continue open; the persistence loader alone settles a valid intent.
            using var slot = VolumeWorldSlot.Open(worlds, id, out var status);
            if (status != VolumeSlotStatus.Loaded || slot is not
                { ReadOnly: false, NeedsInventoryImport: false, Planet: { HasSea: true, Descriptor.Seed: 42 },
                    Resume: { Generation: 1, Player: not null } checkpoint } || slot.Checkpoint != checkpoint)
                throw new InvalidOperationException("The CPU settlement requires its normal writable generation1 seed42 Summit checkpoint.");
            var decoded = VolumeCheckpointCodec.Decode(originalMember, id, checkpoint.Lineage, checkpoint.Planet);
            if (decoded.Status != VolumeCheckpointStatus.Valid || decoded.Checkpoint is not { } prior ||
                InventoryCheckpoint.Validate(prior) != SaveGameValidation.Valid || prior.Generation != checkpoint.Generation ||
                prior.Tick != checkpoint.Tick || prior.Player != checkpoint.Player ||
                !originalMember.AsSpan().SequenceEqual(VolumeCheckpointCodec.Encode(checkpoint)))
                throw new InvalidOperationException("Ordinary Continue did not preserve the exact pre-open checkpoint bytes and cut.");
            cut = new { checkpoint.Operation, checkpoint.Lineage, checkpoint.Planet, checkpoint.Generation, checkpoint.Tick, checkpoint.Player };
        }
        catch (Exception error) { failure = error; }
        var after = WorldFiles(worlds);
        report.Write("fixture-after.json", after);
        var intent = Path.Combine(id.ToString("N"), "volume.intent");
        var removed = before.Where(file => !after.Any(current => current.Path == file.Path)).ToArray();
        var added = after.Where(file => !before.Any(previous => previous.Path == file.Path)).ToArray();
        var changed = after.Where(file => before.Any(previous => previous.Path == file.Path && previous.Sha256 != file.Sha256)).ToArray();
        var valid = failure is null && cut is not null && added.Length == 0 && changed.Length == 0 &&
            removed.All(file => file.Path == intent) && !after.Any(file => file.Path == intent) &&
            originalMember.AsSpan().SequenceEqual(File.ReadAllBytes(memberPath));
        report.Write("settlement.json", new { result = valid ? "CPU_FIXTURE_SETTLED" : "INVALID", process = Environment.ProcessId,
            scene, fixture, cut, added, removed, changed, error = failure is null ? null : new { type = failure.GetType().Name, failure.Message },
            allowedChange = "only normal loader removal of this slot's volume.intent; no manual deletion or file exclusion",
            scope = "CPU ordinary Continue preparation only; prior native attempt remains INVALID; no timing or GPU qualification" });
        if (!valid) throw new InvalidOperationException("CPU fixture settlement failed its exact file/cut controls.", failure);
        Console.WriteLine("PASS: CPU fixture ordinary Continue settled; native measurement NOT RUN.");
        return 0;
    }

    internal static async Task<int> RunAsync(string scene, string fixtureDirectory, string outputDirectory)
    {
        if (scene is not ("coast" or "snow") || Current is not null) throw new InvalidOperationException("Invalid Summit observation request.");
        var fixture = scene == "coast" ? NativeSummitFixture.RequireRoot(fixtureDirectory, existing: true)
            : NativeSnowPreview.RequireRoot(fixtureDirectory, existing: true);
        var output = NativeSummitFixture.RequireRoot(outputDirectory, existing: false);
        if (output.Equals(fixture, StringComparison.OrdinalIgnoreCase) ||
            output.StartsWith(fixture + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            fixture.StartsWith(output + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Observation evidence must be outside the isolated fixture.");
        if (SkyMeasurements.Enabled || SunlightMeasurements.Enabled ||
            ConflictingModes.Any(name => Environment.GetEnvironmentVariable(name) is not (null or "" or "0" or "off")) ||
            ProfileOverrides.Any(name => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))) ||
            Environment.GetEnvironmentVariable("WYU_PACKAGE_G") == "off" ||
            Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(name =>
                (name.StartsWith("WYU_", StringComparison.Ordinal) && !AdmittedOptions.Contains(name) || name.StartsWith("GROUNDWORK_SKY_", StringComparison.Ordinal) &&
                    name != "GROUNDWORK_SKY_REQUIRE_DEBUG") && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))))
            throw new InvalidOperationException("Summit pass observations cannot inherit other measurement/backend modes.");
        if (scene == "snow")
        {
            using var saved = JsonDocument.Parse(File.ReadAllText(Path.Combine(fixture, "snow-fixture.json")));
            if (!saved.RootElement.GetProperty("transition").GetBoolean())
                throw new InvalidOperationException("Use the existing transition snow fixture, with partial static cover.");
            var settings = new AlphaSettingsStore(NativeSnowPreview.Settings(fixture)).Load();
            if (settings.Notice is not null || settings.Value != (AlphaSettings.Defaults with { Sky = new(Clouds: CloudEffect.Layers, Rain: true) }))
                throw new InvalidOperationException("The isolated snow fixture must retain Layers+Rain settings.");
        }
        var worlds = NativeSummitFixture.WorldRoot(fixture);
        RequirePinnedEngine();
        var clientHash = Hash(typeof(Program).Assembly.Location);
        var gameplayHash = Hash(typeof(ReferencePlanet).Assembly.Location);
        var before = WorldFiles(worlds);
        Directory.CreateDirectory(output);
        var request = Current = new(scene, fixture, output);
        try
        {
            request.Write("fixture-before.json", before);
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            await GameHost.RunExplorationAsync(null, false, new AlphaDiagnostics(output, null), deadline.Token,
                settingsDirectory: scene == "snow" ? NativeSnowPreview.Settings(fixture) : null,
                saveRoot: worlds, freeTestWorld: true).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            RequirePinnedEngine();
            var after = WorldFiles(worlds);
            request.Write("fixture-after.json", after);
            var reasons = new List<string>();
            if (request.Gates is null) reasons.Add("MISSING_GATES");
            if (!File.Exists(Path.Combine(output, "samples.json"))) reasons.Add("MISSING_SAMPLES");
            var unchanged = before.SequenceEqual(after);
            if (!unchanged) reasons.Add("FIXTURE_FILES_CHANGED");
            if (clientHash != Hash(typeof(Program).Assembly.Location) || gameplayHash != Hash(typeof(ReferencePlanet).Assembly.Location))
                reasons.Add("CONSUMER_BINARIES_CHANGED");
            var beforePaths = before.ToDictionary(file => file.Path, StringComparer.Ordinal);
            var afterPaths = after.ToDictionary(file => file.Path, StringComparer.Ordinal);
            request.Write("controls.json", new { result = reasons.Count == 0 ? "VALID" : "INVALID", process = Environment.ProcessId,
                reasons, fixtureUnchanged = unchanged,
                added = after.Where(file => !beforePaths.ContainsKey(file.Path)).ToArray(),
                removed = before.Where(file => !afterPaths.ContainsKey(file.Path)).ToArray(),
                changed = after.Where(file => beforePaths.TryGetValue(file.Path, out var previous) && previous.Sha256 != file.Sha256)
                    .Select(file => new { file.Path, beforeSha256 = beforePaths[file.Path].Sha256, afterSha256 = file.Sha256 }).ToArray() });
            if (reasons.Count != 0)
                throw new InvalidOperationException("Stationary observation INVALID: " + string.Join(", ", reasons));
            // Written only after the normal host's native/resource settlement checks returned successfully.
            request.Write("completed.json", new { result = "OBSERVATION_COMPLETE", shutdown = "PASSED", process = Environment.ProcessId,
                scene, gates = request.Gates, fixtureUnchanged = true,
                samplesSha256 = Hash(Path.Combine(output, "samples.json")), identitySha256 = Hash(Path.Combine(output, "identity.json")),
                scope = "serialized isolated GPU pass observation; not normal throughput, installed, display or full V3 qualification",
                visualAdmission = "coast visibility requires the separately retained native picture and review",
                series = "one attempt; budget endpoint is the worst median of three fresh processes; disclose all p95/raw samples; never retry misses" });
            return request.Gates!.All(gate => gate.Result == "WITHIN_LIMIT") ? 0 : 1;
        }
        finally { Current = null; }
    }

    internal static object Identity(D3D12AdapterInfo adapter)
    {
        if (adapter.IsSoftware || adapter.VendorId != 0x10de)
            throw new InvalidOperationException("Summit pass observation requires the coordinated NVIDIA hardware adapter.");
        var assemblies = AppDomain.CurrentDomain.GetAssemblies().Where(assembly => !assembly.IsDynamic &&
            assembly.GetName().Name is { } name && (name.StartsWith("Groundwork.", StringComparison.Ordinal) ||
                name.StartsWith("WorldsYetUnseen.", StringComparison.Ordinal))).OrderBy(assembly => assembly.GetName().Name, StringComparer.Ordinal)
            .Select(assembly => new { name = assembly.GetName().Name!, path = assembly.Location,
                version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                sha256 = Hash(assembly.Location) }).ToArray();
        if (assemblies.Where(assembly => assembly.name.StartsWith("Groundwork.", StringComparison.Ordinal))
            .Any(assembly => !EngineHashes.TryGetValue(assembly.name, out var expected) || assembly.sha256 != expected))
            throw new InvalidOperationException("The original 53176899773.1 engine binaries do not match.");
        var packages = RequirePinnedCohort();
        return new { process = Environment.ProcessId, adapter, assemblies, packages,
            options = AdmittedOptions.ToDictionary(static name => name, Environment.GetEnvironmentVariable),
            scope = "scripted fixed production cameras; diagnostic serialized pass timer; no installed or physical-input claim" };
    }

    private static WorldFileIdentity[] WorldFiles(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal).Select(path => new WorldFileIdentity(Path.GetRelativePath(root, path), Hash(path))).ToArray();
    /// <summary>Checks the admitted engine files and package versions. Needs no graphics adapter, so CI can run it.</summary>
    internal static string[] RequirePinnedCohort()
    {
        RequirePinnedEngine();
        using var deps = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(typeof(Program).Assembly.Location, ".deps.json")));
        var packages = deps.RootElement.GetProperty("libraries").EnumerateObject().Select(item => item.Name)
            .Where(name => name.StartsWith("Groundwork.", StringComparison.Ordinal)).ToArray();
        if (!packages.Order(StringComparer.Ordinal).SequenceEqual(EngineHashes.Keys.Select(name => name + "/0.1.0-dev.53176899773.1")
            .Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidOperationException("The consumer dependency identities must retain package 53176899773.1.");
        return packages;
    }

    private static void RequirePinnedEngine()
    {
        var directory = Path.GetDirectoryName(typeof(Program).Assembly.Location)!;
        foreach (var item in EngineHashes)
            if (Hash(Path.Combine(directory, item.Key + ".dll")) != item.Value)
                throw new InvalidOperationException("The original 53176899773.1 engine binaries do not match.");
    }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}

internal sealed partial class VolumeExploration
{
    private async Task RunNativeSummitPerformanceAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost host,
        PlanetWalkState state, CancellationToken token)
    {
        var request = NativeSummitPerformance.Current ?? throw new InvalidOperationException("Missing stationary Summit request.");
        Check(reference is { HasSea: true, Descriptor.Seed: 42 } &&
            slot is { ReadOnly: false, NeedsInventoryImport: false, Resume: { Generation: 1, Player: var savedPlayer } } &&
            savedPlayer == state && _published.TerrainRevision == 1,
            "The observation requires its exact unedited generation1 seed42 Summit checkpoint.");
        var renderer = host.Active;
        var observer = request.Measurements ?? throw new InvalidOperationException("Missing prestart pass observer.");
        request.Write("identity.json", NativeSummitPerformance.Identity(renderer.ReadDiagnostics().Adapter ??
            throw new InvalidOperationException("Missing native adapter identity.")));
        if (!AlphaWindowSize.TryApplyPixels((1920, 1080)))
            throw new InvalidOperationException("The observation requires an exact visible 1920x1080 client area.");
        using (var settling = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            settling.CancelAfter(TimeSpan.FromSeconds(15));
            do
            {
                settling.Token.ThrowIfCancellationRequested();
                Props?.Pump();
                await PresentR1WalkingPoseAsync(terrain, host, state, settling.Token).ConfigureAwait(false);
            }
            while (Props is { PlacementActive: true });
            settling.Token.ThrowIfCancellationRequested();
            Check(Props is not { Failed: > 0 }, "The normal stationary prop placement failed.");
        }
        if (request.Scene == "snow") for (var index = 0; index < 90; index++) ObserveRain(terrain, state.Position);
        var camera = Camera(terrain.View, state.Position, state.Heading, (_environmentTick, 0));
        var optical = camera.Sky?.Optical;
        var expectedOptical = optical is null ? D3D12OpticalStatus.Disabled :
            optical is { VolumeForeground: true, VolumeSky: true } ? D3D12OpticalStatus.ReadyRasterForeground :
            throw new InvalidOperationException("The stationary scene requests an unsupported optical measurement route.");
        Check(request.Scene != "snow" || expectedOptical == D3D12OpticalStatus.ReadyRasterForeground && camera.Sky?.CloudLayers is not null,
            "The snow observation must request its production Layers foreground route.");
        var root = _ports.Committed.Read();
        var publication = _published;
        var weatherTick = _environmentTick;
        (string Name, VolumeCamera Camera, string Scope)[] arms;
        if (request.Scene == "coast")
        {
            var coast = NativeSummitFixture.Coast(reference!);
            Check(FlightVector.Length(FlightVector.Subtract(FlightVector.Unit(state.Position), FlightVector.Unit(coast.Deep))) < .00001 &&
                camera.Water is not null, "The loaded checkpoint is not the bounded actual coast camera.");
            arms = [("water-off", camera with { Water = null }, "actual coast, water omitted"),
                ("water-on", camera, "same actual coast, production water")];
        }
        else
        {
            var rain = camera.Rain ?? throw new InvalidOperationException("The actual cold scene has no precipitation.");
            Check(rain.Snow == 1 && rain.Strength > .6f && rain.GroundSnow == 1,
                "The actual snow scene must admit real snowfall and positive GroundSnow=1.");
            arms = [("ground-off", camera with { Rain = rain with { GroundSnow = 0 } }, "actual weather, GroundSnow omitted"),
                ("ground-on", camera, "same actual weather and production GroundSnow=1"),
                ("ordinary-snow", camera with { Rain = rain with { Strength = .5f } }, "synthetic strength .5 only, same snow/pose/clock/terrain"),
                ("full-snow", camera with { Rain = rain with { Strength = 1 } }, "synthetic strength 1 only; no fullscreen qualification")];
        }
        var rows = new List<object>(arms.Length * (NativeSummitPerformance.Warmup + NativeSummitPerformance.Samples));
        var measured = arms.Select(_ => new List<SummitPassMeasurements.Sample>(NativeSummitPerformance.Samples)).ToArray();
        var propControls = new (int Draws, int Instances)?[arms.Length];
        var initial = ReadHealthyRenderer(renderer);
        for (var frame = 0; frame < NativeSummitPerformance.Warmup + NativeSummitPerformance.Samples; frame++)
            for (var ordinal = 0; ordinal < arms.Length; ordinal++)
            {
                var arm = frame % 2 == 0 ? ordinal : arms.Length - 1 - ordinal;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                var sequence = ++_sequence;
                observer.Arm(renderer, sequence, expectedOptical);
                RequireFrame(renderer.TrySubmitVolumeCamera(publication.Generation, sequence, arms[arm].Camera));
                var presented = RequireHealthyRenderer(await renderer.WaitForPresentedAsync(sequence, deadline.Token).ConfigureAwait(false));
                if (presented.LastPresentedSequence != sequence || presented.Surface != RenderSurfaceState.Drawable ||
                    presented.AppliedWidth != 1920 || presented.AppliedHeight != 1080 ||
                    window.Read() is not { ClientWidth: 1920, ClientHeight: 1080 } ||
                    presented.SkippedFrames != initial.SkippedFrames || presented.ReplacedFrames != initial.ReplacedFrames)
                    throw new InvalidOperationException("A stationary sample lost its exact native extent or acknowledged sequence.");
                SummitPassMeasurements.Sample sample;
                while (!observer.TryRead(renderer, sequence, out sample))
                {
                    RequireHealthyRenderer(renderer.Read());
                    await Task.Delay(1, deadline.Token).ConfigureAwait(false);
                }
                if (request.Scene == "coast" ? arm == 0 ? sample.WaterUs != 0 : sample.WaterUs <= 0 : sample.RainUs <= 0)
                    throw new InvalidOperationException("The measured pass does not match the declared arm.");
                if (!ReferenceEquals(root.Root, _ports.Committed.Read().Root) || root.Stamp != _ports.Committed.Read().Stamp ||
                    _published != publication || terrain.View != publication.View || _environmentTick != weatherTick)
                    throw new InvalidOperationException("A stationary arm changed committed authority, terrain or weather clock.");
                var warmup = frame < NativeSummitPerformance.Warmup;
                var props = Props?.Read() ?? default;
                if (!warmup)
                {
                    var currentProps = (props.Draws, props.Instances);
                    if (propControls[arm] is { } priorProps && priorProps != currentProps)
                        throw new InvalidOperationException("Prop draws or instances changed within one stationary measured arm.");
                    propControls[arm] = currentProps;
                }
                rows.Add(new { arm = arms[arm].Name, frame, warmup, sample, requestedPresent = sequence,
                    observedPresent = presented.LastPresentedSequence, width = presented.AppliedWidth, height = presented.AppliedHeight,
                    propDraws = props.Draws, propInstances = props.Instances });
                if (!warmup) measured[arm].Add(sample);
                Drain(terrain);
                if (frame == 0 && arm < 2)
                {
                    Console.WriteLine($"SUMMIT-PASS VISUAL scene={request.Scene} arm={arms[arm].Name} sequence={sequence}; fixed clock, 8 second warmup observation window.");
                    await Task.Delay(TimeSpan.FromSeconds(8), deadline.Token).ConfigureAwait(false);
                }
            }
        var summaries = arms.Select((arm, index) => new { arm = arm.Name, arm.Scope,
            count = measured[index].Count, waterUs = Median(index, sample => sample.WaterUs), rainUs = Median(index, sample => sample.RainUs),
            terrainUs = Median(index, sample => sample.TerrainUs), frameUs = Median(index, sample => sample.FrameUs),
            p95WaterUs = Percentile(index, .95, sample => sample.WaterUs), p95RainUs = Percentile(index, .95, sample => sample.RainUs),
            p95TerrainUs = Percentile(index, .95, sample => sample.TerrainUs), p95FrameUs = Percentile(index, .95, sample => sample.FrameUs) }).ToArray();
        request.Gates = request.Scene == "coast" ? [Gate("actual-coast-water", summaries[1].waterUs, 200)] :
            [Gate("declared-ordinary-snow", summaries[2].rainUs, 300), Gate("declared-full-snow", summaries[3].rainUs, 500)];
        request.Write("samples.json", new { scene = request.Scene, process = Environment.ProcessId,
            owner = host.RetentionIdentity, fixture = request.Fixture, planet = Descriptor, state, weatherTick, publication,
            unrequestedCallbacks = observer.UnrequestedCallbacks,
            profile = new { settings = request.Scene == "snow" ? "isolated saved Layers+Rain" : "AlphaSettings.Defaults",
                sceneColor = "exposure1, smoothEdges=true, maximumScenePixels=2073600", sea = true },
            fixedCamera = new { camera.Position, camera.Forward, camera.Up, yaw = _yaw, pitch = _pitch },
            skyProfile = new { intendedStatus = expectedOptical.ToString(), optical, quality = optical?.Quality.ToString(),
                cloudLayers = camera.Sky?.CloudLayers, coastDisabledScope = request.Scene == "coast" && expectedOptical == D3D12OpticalStatus.Disabled },
            actualRain = camera.Rain is { } actual ? new { actual.Strength, actual.Snow, actual.GroundSnow, actual.Seconds } : null,
            warmupPerArm = NativeSummitPerformance.Warmup, samplesPerArm = NativeSummitPerformance.Samples,
            summaries, gates = request.Gates, groundSnowTerrainDeltaUs = request.Scene == "snow" ? summaries[1].terrainUs - summaries[0].terrainUs : (double?)null,
            decisionEndpoint = "worst median of three fresh processes, each 24 samples after 4 warmup; all per-process p95/raw disclosed; no retries after misses",
            statistics = "median is the mean of sorted values 12 and 13 of 24; p95 is nearest rank ceil(.95*n)",
            limitations = "serialized timer; FrameUs is not normal throughput; TerrainUs is the last terrain pass; GroundSnow delta has no invented limit; no installed/fullscreen/display qualification", rows });

        double Median(int index, Func<SummitPassMeasurements.Sample, double> select)
        {
            Check(measured[index].Count == NativeSummitPerformance.Samples, "The measured denominator is incomplete.");
            var values = measured[index].Select(select).Order().ToArray();
            return (values[NativeSummitPerformance.Samples / 2 - 1] + values[NativeSummitPerformance.Samples / 2]) / 2;
        }
        double Percentile(int index, double fraction, Func<SummitPassMeasurements.Sample, double> select) =>
            measured[index].Select(select).Order().ElementAt((int)Math.Ceiling(fraction * measured[index].Count) - 1);
        static NativeSummitPerformance.Gate Gate(string name, double value, double limit) =>
            new(name, value, limit, value <= limit ? "WITHIN_LIMIT" : "LIMIT_MISS_KEEP_OPT_IN");
    }
}
