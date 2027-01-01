using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static class NativeSnowPreview
{
    internal const string Marker = "wyu-native-snow-preview.fixture";
    internal static string Worlds(string root) => Path.Combine(root, "worlds", "v2");
    internal static string Settings(string root) => Path.Combine(root, "settings");

    internal static string RequireRoot(string directory, bool existing)
    {
        if (!Path.IsPathFullyQualified(directory) || directory.Length < 3 || !char.IsAsciiLetter(directory[0]) ||
            directory[1] != ':' || directory[2] is not ('\\' or '/'))
            throw new InvalidOperationException("Snow preview requires an absolute local fixture; UNC/device paths are refused.");
        var root = Path.GetFullPath(directory);
        for (var cursor = new DirectoryInfo(root); cursor is not null; cursor = cursor.Parent)
            if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("A reparse fixture is refused.");
        if (!existing)
        {
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new InvalidOperationException("Snow fixture preparation requires a new or empty directory.");
            return root;
        }
        var pending = new Stack<string>();
        pending.Push(root);
        var count = 0;
        while (pending.TryPop(out var folder))
            foreach (var child in Directory.EnumerateFileSystemEntries(folder))
            {
                var attributes = File.GetAttributes(child);
                if (++count > 512 || (attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("The bounded snow fixture contains a reparse point or too many files.");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(child);
            }
        if (!File.Exists(Path.Combine(root, Marker)) || File.ReadAllText(Path.Combine(root, Marker)) != "isolated seed42 cold shower v1\n")
            throw new InvalidOperationException("The isolated snow fixture marker is missing or invalid.");
        return root;
    }
}

internal static partial class GameHost
{
    internal static int CreateNativeSnowFixture(string directory, bool transition = false)
    {
        var root = NativeSnowPreview.RequireRoot(directory, existing: false);
        Directory.CreateDirectory(root);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        object evidence;
        using (var slot = VolumeWorldSlot.Create(NativeSnowPreview.Worlds(root), 42, VolumeWorldSlot.WorldProfile.SummitSea))
            evidence = RunEditProofWorld(world => VolumeExploration.SaveNativeSnowFixtureAsync(world, slot, cancel.Token, transition));
        var settings = AlphaSettings.Defaults with { Sky = new(Clouds: CloudEffect.Layers, Rain: true) };
        var store = new AlphaSettingsStore(NativeSnowPreview.Settings(root));
        store.Publish(settings);
        Check(store.Load() is { Notice: null, Value: var loaded } && loaded == settings,
            "The isolated Layers+Rain settings did not round-trip.");
        using (var stream = new FileStream(Path.Combine(root, "snow-fixture.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            JsonSerializer.Serialize(stream, evidence);
        File.WriteAllText(Path.Combine(root, NativeSnowPreview.Marker), "isolated seed42 cold shower v1\n");
        Console.WriteLine($"PASS: cold shower checkpoint and isolated Layers+Rain settings prepared in {root}; native preview NOT RUN.");
        return 0;
    }

    internal static async Task<int> RunNativeSnowPreviewAsync(string directory)
    {
        var root = NativeSnowPreview.RequireRoot(directory, existing: true);
        var logs = Path.Combine(root, "preview-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        if (Directory.Exists(logs)) throw new InvalidOperationException("Preview log directory already exists.");
        Directory.CreateDirectory(logs);
        var client = typeof(Program).Assembly;
        using (var stream = new FileStream(Path.Combine(logs, "identity.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            JsonSerializer.Serialize(stream, new { process = Environment.ProcessId, client = client.Location,
                version = client.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                clientSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(client.Location))),
                qualification = "interactive preview only; select the saved cold-shower world in the normal catalogue" });
        Console.WriteLine("Select the existing Summit Sea world (Down once, Enter). Normal controls remain active; F10 saves and leaves. Preview deadline: 10 minutes.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        await RunExplorationAsync(null, false, new AlphaDiagnostics(logs, null), deadline.Token,
            settingsDirectory: NativeSnowPreview.Settings(root), saveRoot: NativeSnowPreview.Worlds(root),
            freeTestWorld: true, constructionContinue: false, volumeAurora: null).ConfigureAwait(false);
        if (deadline.IsCancellationRequested) throw new TimeoutException("The interactive snow preview reached its ten-minute safeguard.");
        Console.WriteLine("Snow preview closed. Owner visual approval and performance qualification were not inferred.");
        return 0;
    }
}

internal sealed partial class VolumeExploration
{
    // Same bounded cold shower search as the existing snow proof: one seed, no changed weather or recipes.
    internal static async Task<object> SaveNativeSnowFixtureAsync(WorldSafetyPorts world, VolumeWorldSlot slot, CancellationToken token,
        bool transition = false)
    {
        var planet = slot.Planet ?? throw new InvalidOperationException("The snow fixture has no planet.");
        using var exploration = new VolumeExploration(world, planet, null!, null, null, slot, null,
            volumeAurora: new(FreeTestWorld: true, PreviewClouds: true, PreviewCloudLayers: true, PreviewRain: true));
        using var terrain = exploration.CreateTerrain();
        var (foot, weatherTick) = Shower();
        _ = await exploration.PublishScanTerrainAsync(terrain, foot, token).ConfigureAwait(false);
        var state = new PlanetWalkState(foot, planet.StartHeading(foot), default);
        var grounded = false;
        for (var step = 0; step < 120; step++)
        {
            if (step > 0)
            {
                var begin = await exploration.BeginAsync(token).ConfigureAwait(false);
                terrain.BeginTick(begin);
            }
            _ = ReferenceWalking.TryPrepareExactStep(terrain, state);
            var draft = exploration.PlanWalkingStep(terrain, state, 0, 0, out var status)
                ?? throw new InvalidOperationException($"The cold-shower fixture could not plan its collision-checked pose ({status}).");
            var movement = await exploration.CommitConstructionMotionAsync(terrain, draft, token).ConfigureAwait(false);
            state = movement.State;
            if (grounded = movement.Grounded) break;
        }
        Check(grounded, "The bounded cold-shower pose did not reach confirmed ground.");
        var strength = ReferenceRain.Strength(exploration._opticalWeather!, exploration.Descriptor, state.Position, weatherTick, 0);
        Check(strength > .6f && SuitableGround(state.Position) &&
            ReferenceSnowfall.Share(planet, state.Position, weatherTick, strength) == 1, "The confirmed pose is not in the actual cold shower.");
        exploration._environmentTick = weatherTick;
        for (var pass = 0; pass < 90; pass++) exploration.ObserveRain(terrain, state.Position);
        var precipitation = exploration.Camera(terrain.View, state.Position, state.Heading, (weatherTick, 0)).Rain;
        var result = await exploration.SaveAsync(terrain, token).ConfigureAwait(false);
        var saved = result.Checkpoint ?? throw new InvalidOperationException("The cold-shower checkpoint is missing.");
        Check(result.Status == VolumeSlotStatus.Committed && saved.Player == state &&
            InventoryCheckpoint.Read(saved, out _, out _, out var restoredTick) == SaveGameValidation.Valid && restoredTick == weatherTick,
            "The cold-shower save did not preserve the exact pose and real weather clock.");
        return new { source = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            planet = planet.Descriptor, player = state, weatherTick, precipitationStrength = strength, transition,
            snowShare = ReferenceSnowfall.Share(planet, state.Position, weatherTick, strength),
            groundSnow = precipitation?.GroundSnow,
            climate = planet.Climate!.Evaluate(state.Position).Temperature, staticSnow = planet.Climate.Evaluate(state.Position).Snow,
            saved.Generation, saved.Tick,
            input = "diagnostic collision-checked checkpoint setup; native preview and visual approval NOT RUN" };

        bool SuitableGround(PlanetVector position) => transition
            ? planet.Climate!.Evaluate(position).Snow is > .05 and < .5 &&
                Length(position) > planet.Descriptor.RadiusMeters + planet.Climate.WaterLevel(position) + 1.6
            : ReferenceSnowfall.Covers(planet, position);

        (PlanetVector Foot, ulong Tick) Shower()
        {
            for (var index = 0; index < 4_000; index++)
            {
                token.ThrowIfCancellationRequested();
                var x = 1 - (2 * index + 1) / 4_000d;
                var (sine, cosine) = Math.SinCos(index * 2.399963229728653);
                var side = Math.Sqrt(1 - x * x);
                var direction = new PlanetVector(x, side * cosine, side * sine);
                var position = Scale(direction, planet.Descriptor.RadiusMeters + planet.GroundHeight(Scale(direction, planet.Descriptor.RadiusMeters)) + .1);
                if (Length(position) < planet.Descriptor.RadiusMeters + 6 || !SuitableGround(position)) continue;
                for (var tick = ReferenceWeather.InitialTick; tick < 36_000; tick += 300)
                    if (ReferenceRain.Strength(exploration._opticalWeather!, exploration.Descriptor, position, tick, 0) is var rain and > .6f &&
                        ReferenceSnowfall.Share(planet, position, tick, rain) == 1)
                        return (position, tick);
            }
            throw new InvalidOperationException(transition ? "The bounded seed42 partial-cover snow shower was not found." :
                "The bounded seed42 cold shower was not found.");
        }
    }
}
