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

internal static class NativeSummitFixture
{
    internal const string Marker = "wyu-native-summit.fixture";
    private const string MarkerValue = "Summit Sea seed42; isolated scripted native fixture v1\n";
    internal static string WorldRoot(string root) => Path.Combine(root, "worlds", "v2");

    internal static string RequireRoot(string directory, bool existing)
    {
        if (!Path.IsPathFullyQualified(directory) || directory.Length < 3 || !char.IsAsciiLetter(directory[0]) ||
            directory[1] != ':' || directory[2] is not ('\\' or '/'))
            throw new InvalidOperationException("The native Summit Sea proof needs an absolute local fixture; UNC/device paths are refused.");
        var root = Path.GetFullPath(directory);
        for (var cursor = new DirectoryInfo(root); cursor is not null; cursor = cursor.Parent)
            if (cursor.Exists && (cursor.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("A reparse fixture is refused.");
        if (existing ? !File.Exists(Path.Combine(root, Marker)) : Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
            throw new InvalidOperationException(existing ? "The isolated native Summit Sea fixture marker is missing." : "A new or empty fixture directory is required.");
        if (existing)
        {
            var pending = new Stack<string>();
            pending.Push(root);
            var count = 0;
            while (pending.TryPop(out var folder))
                foreach (var child in Directory.EnumerateFileSystemEntries(folder))
                {
                    var attributes = File.GetAttributes(child);
                    if (++count > 512 || (attributes & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidOperationException("The bounded isolated fixture contains a reparse point or too many files.");
                    if ((attributes & FileAttributes.Directory) != 0) pending.Push(child);
                }
            if (File.ReadAllText(Path.Combine(root, Marker)) != MarkerValue)
                throw new InvalidOperationException("The native Summit Sea fixture marker is invalid.");
        }
        return root;
    }

    internal static void Mark(string root) => File.WriteAllText(Path.Combine(root, Marker), MarkerValue);

    // One deterministic coast only. This is diagnostic setup, not another seed study or a spawn guarantee.
    internal static (PlanetVector Deep, PlanetVector Shore) Coast(ReferencePlanet planet)
    {
        var start = planet.FindSpawnCandidates().First();
        var heading = planet.StartHeading(start);
        PlanetVector? shore = null;
        for (var meters = 0; meters < 600; meters++)
        {
            var place = Scale(Unit(Add(start, Scale(heading, meters))), planet.Descriptor.RadiusMeters);
            var ground = planet.GroundHeight(place);
            if (ground > .6) shore = place;
            if (ground < -2.6 && shore is { } land)
                return (place, land);
        }
        throw new InvalidOperationException("The bounded seed42 coast fixture was not found.");
    }
}

internal static partial class GameHost
{
    internal static int CreateNativeSummitFixture(string directory)
    {
        var root = NativeSummitFixture.RequireRoot(directory, existing: false);
        Directory.CreateDirectory(root);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        using (var slot = VolumeWorldSlot.Create(NativeSummitFixture.WorldRoot(root), 42, VolumeWorldSlot.WorldProfile.SummitSea))
            RunEditProofWorld(world => VolumeExploration.SaveNativeSummitFixtureAsync(world, slot, cancel.Token));
        NativeSummitFixture.Mark(root);
        Console.WriteLine($"PASS: isolated Summit Sea fixture saved in {root}; native execution NOT RUN.");
        return 0;
    }

    internal static async Task RunNativeSummitProofAsync(string root, bool continued)
    {
        var evidence = Path.Combine(root, continued ? "continue" : "first");
        if (Directory.Exists(evidence)) throw new InvalidOperationException("Proof evidence already exists; preserve it and use a new fixture.");
        if (continued && (!File.Exists(Path.Combine(root, "first", "completed.json")) ||
            !File.Exists(Path.Combine(root, "first", "checkpoint.json"))))
            throw new InvalidOperationException("Continue requires the completed first process and its underwater checkpoint evidence.");
        Directory.CreateDirectory(evidence);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var diagnostics = new AlphaDiagnostics(evidence, null);
        await RunExplorationAsync(null, false, diagnostics, cancel.Token, saveRoot: NativeSummitFixture.WorldRoot(root),
            freeTestWorld: true, constructionContinue: true).ConfigureAwait(false);
        cancel.Token.ThrowIfCancellationRequested();
        var movement = Path.Combine(evidence, "movement.json");
        if (!File.Exists(movement))
            throw new InvalidOperationException("The native proof ended before its acknowledged checkpoints completed.");
        using var completed = new FileStream(Path.Combine(evidence, "completed.json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        JsonSerializer.Serialize(completed, new { result = "PASSED", process = Environment.ProcessId, shutdown = "PASSED",
            movementSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(movement))) });
    }
}

internal sealed partial class VolumeExploration
{
    private static readonly JsonSerializerOptions NativeSummitJson = new() { WriteIndented = true };

    internal static async Task<int> SaveNativeSummitFixtureAsync(WorldSafetyPorts world, VolumeWorldSlot slot, CancellationToken token)
    {
        var planet = slot.Planet ?? throw new InvalidOperationException("The fixture has no planet.");
        using var exploration = new VolumeExploration(world, planet, null!, null, null, slot, null);
        using var terrain = exploration.CreateTerrain();
        var (deep, shore) = NativeSummitFixture.Coast(planet);
        _ = await exploration.PublishScanTerrainAsync(terrain, deep, token).ConfigureAwait(false);
        var up = Unit(deep);
        var heading = Unit(Subtract(shore, Scale(up, Dot(shore, up))));
        var pose = new PlanetWalkState(Scale(up, planet.Descriptor.RadiusMeters + 3), heading, default);
        var draft = exploration.PlanWalkingStep(terrain, pose, 0, 0, out var status)
            ?? throw new InvalidOperationException($"The coastal fixture could not plan its initial pose ({status}).");
        var state = (await exploration.CommitConstructionMotionAsync(terrain, draft, token).ConfigureAwait(false)).State;
        var saved = await exploration.SaveAsync(terrain, token).ConfigureAwait(false);
        Check(saved.Status == VolumeSlotStatus.Committed && saved.Checkpoint?.Player == state, "The coastal fixture did not save its exact pose.");
        return 0;
    }

    private async Task RunNativeSummitMovementAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        PlanetWalkState state, CancellationToken token)
    {
        var root = Program.NativeSummitProofRoot ?? throw new InvalidOperationException("Missing isolated native proof.");
        var continued = Program.NativeSummitContinue;
        var evidence = Path.Combine(root, continued ? "continue" : "first");
        Check(reference is { HasSea: true, Descriptor.Seed: 42 } && slot is { ReadOnly: false, NeedsInventoryImport: false } &&
            slot.Resume?.Player == state, "The native proof requires its exact writable seed42 Summit Sea checkpoint.");
        var adapter = renderHost.Active.ReadDiagnostics().Adapter ?? throw new InvalidOperationException("Missing adapter identity.");
        Check(!adapter.IsSoftware && adapter.VendorId == 0x10de, "The native Summit Sea proof requires the coordinated NVIDIA hardware adapter.");
        var binaries = AppDomain.CurrentDomain.GetAssemblies().Where(assembly => !assembly.IsDynamic &&
                (assembly.GetName().Name!.StartsWith("Groundwork.", StringComparison.Ordinal) ||
                 assembly.GetName().Name!.StartsWith("WorldsYetUnseen.", StringComparison.Ordinal)))
            .OrderBy(assembly => assembly.GetName().Name, StringComparer.Ordinal)
            .Select(assembly => new { name = assembly.GetName().Name, path = assembly.Location,
                version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))) }).ToArray();
        WriteFile("identity.json", new { adapter, binaries, planet = Descriptor, process = Environment.ProcessId,
            input = "scripted production planner; no physical keyboard or installed qualification" });
        if (continued)
        {
            using var priorIdentity = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "first", "identity.json")));
            var prior = priorIdentity.RootElement;
            Check(prior.GetProperty("process").GetInt32() != Environment.ProcessId,
                "Continue must run in another process.");
            Check(prior.GetProperty("binaries").EnumerateArray().Select(binary =>
                    (binary.GetProperty("name").GetString(), binary.GetProperty("sha256").GetString()))
                .SequenceEqual(binaries.Select(binary => (binary.name, (string?)binary.sha256))),
                "Continue must use the exact same loaded binaries as the first process.");
            using var savedEvidence = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "first", "checkpoint.json")));
            var checkpoint = savedEvidence.RootElement;
            var restored = slot!.Checkpoint ?? throw new InvalidOperationException("Continue has no checkpoint.");
            Check(JsonSerializer.Deserialize<PlanetWalkState>(checkpoint.GetProperty("player").GetRawText()) == state &&
                restored.Generation == checkpoint.GetProperty("Generation").GetUInt64() &&
                restored.Tick == checkpoint.GetProperty("Tick").GetUInt64(),
                "Continue did not load the exact underwater checkpoint from the first process.");
        }
        var samples = new List<object>();
        object? underwaterTools = null;
        var steps = 0;
        var coverage = state.Position;
        await Present("continued-pose").ConfigureAwait(false);
        if (!continued)
        {
            for (var settle = 0; settle < 600; settle++) await Move(0, 0).ConfigureAwait(false);
            Check(Math.Abs(WaterDepth(state.Position) - ReferenceSwimming.FloatMeters) < .03 && _breath.Used == 0,
                "The actual committed swimmer did not settle with its eyes above water.");
            await Present("surface-rest").ConfigureAwait(false);
            var pausedRoot = _ports.Committed.Read();
            var pausedTick = _environmentTick;
            var pausedWater = Camera(terrain.View, state.Position, state.Heading).Water;
            await Task.Delay(250, token).ConfigureAwait(false);
            await Present("paused-water").ConfigureAwait(false);
            Check(_ports.Committed.Read().Stamp == pausedRoot.Stamp && ReferenceEquals(pausedRoot.Root, _ports.Committed.Read().Root) &&
                _environmentTick == pausedTick && Camera(terrain.View, state.Position, state.Heading).Water == pausedWater,
                "Presenting paused water changed the committed world or water clock.");
            for (var dive = 0; !_breath.IsEmpty; dive++)
            {
                Check(dive < 70 * 60, "The bounded dive did not use its air.");
                await Move(0, -1).ConfigureAwait(false);
            }
            Check(IsUnderWater(state.Position), "The dive did not reach submerged collision.");
            var oldYaw = _yaw; var oldPitch = _pitch; var oldSnap = _constructionSnap;
            try
            {
                _yaw += MathF.PI / 2; _pitch = -.25f;
                var beforeDig = _ports.Committed.Read().Root;
                var revision = _published.TerrainRevision;
                _notices.Clear();
                Check(await HandleWorldCommandsAsync(terrain, renderHost.Active, state, Press(GameKey.Dig), token).ConfigureAwait(false),
                    "The actual underwater dig command was not handled.");
                var digReason = CurrentNotice ?? throw new InvalidOperationException("The underwater dig had no actual feedback.");
                var dug = _published.TerrainRevision > revision;
                Check(dug ? _published.TerrainRevision == revision + 1 &&
                    _ports.Committed.Read().Root is VolumeWorldRoot dugRoot && dugRoot.Player == state :
                    ReferenceEquals(beforeDig, _ports.Committed.Read().Root), "The dig outcome did not match committed authority.");
                if (overlay is not null) overlay.Menu = digReason;
                await Present("underwater-dig-command").ConfigureAwait(false);
                await Move(0, 0).ConfigureAwait(false);
                Check(IsUnderWater(state.Position), "The settled underwater tool step reached the surface.");
                var beforeBuild = _ports.Committed.Read().Root;
                var constructionRevision = ReadInventory()!.Construction.Revision;
                _notices.Clear();
                _ = await HandleConstructionAsync(terrain, renderHost.Active, state, Press(GameKey.Build, GameKey.Snap), token).ConfigureAwait(false);
                _ = await HandleConstructionAsync(terrain, renderHost.Active, state, Press(GameKey.Place), token).ConfigureAwait(false);
                var buildReason = CurrentNotice ?? _buildPreview?.Reason ?? throw new InvalidOperationException("The underwater placement had no actual feedback.");
                var built = ReadInventory()!.Construction.Revision > constructionRevision;
                Check(built ? _ports.Committed.Read().Root is VolumeWorldRoot builtRoot && builtRoot.Player == state :
                    ReferenceEquals(beforeBuild, _ports.Committed.Read().Root), "The placement outcome did not preserve the authoritative player.");
                if (overlay is not null) overlay.Menu = buildReason;
                await Present("underwater-build-command").ConfigureAwait(false);
                underwaterTools = new { diggingAccepted = dug, digReason, buildingAccepted = built, buildReason,
                    input = "scripted production command handlers; no physical keyboard claim" };
                Console.WriteLine("NATIVE-SUMMIT-TOOLS " + JsonSerializer.Serialize(underwaterTools));
                if (_constructionOpen)
                    _ = await HandleConstructionAsync(terrain, renderHost.Active, state, Press(GameKey.Build), token).ConfigureAwait(false);
            }
            finally
            {
                _yaw = oldYaw; _pitch = oldPitch; _constructionSnap = oldSnap;
            }
            var authority = _ports.Committed.Read();
            var landed = TryFlightPad(terrain, state.Position, out _, out _, out var refusal, out var refusedStatus);
            Check(!landed && refusal.Length > 0 && _ports.Committed.Read().Stamp == authority.Stamp,
                "The underwater flight-pad query must refuse with a reason and preserve authority.");
            Console.WriteLine($"NATIVE-SUMMIT refusal={refusedStatus} reason={refusal}");
            await Present("air-exhausted-underwater").ConfigureAwait(false);
            var exhaustedDepth = WaterDepth(state.Position);
            for (var rise = 0; rise < 30; rise++) await Move(0, -1).ConfigureAwait(false);
            Check(WaterDepth(state.Position) < exhaustedDepth - .1 && IsUnderWater(state.Position),
                "The diver without air did not rise against held dive input while remaining submerged for the save.");
            await Present("automatic-rise-against-dive").ConfigureAwait(false);
            var saved = await SaveAsync(terrain, token).ConfigureAwait(false);
            Check(saved.Status == VolumeSlotStatus.Committed && saved.Checkpoint?.Player == state && IsUnderWater(state.Position),
                "The native underwater checkpoint did not commit the presented pose.");
            var checkpoint = saved.Checkpoint ?? throw new InvalidOperationException("Missing committed underwater checkpoint.");
            WriteFile("checkpoint.json", new { saved.Status, checkpoint.Generation, checkpoint.Tick,
                player = state, breath = _breath.Used, worldTick = _environmentTick });
        }
        else
        {
            Check(IsUnderWater(state.Position) && _breath.Used == 0, "Continue must restore the underwater pose; breath follows the documented transient reset.");
            var initial = state.Position;
            for (var rise = 0; IsUnderWater(state.Position); rise++)
            {
                Check(rise < 20 * 60, "The continued diver did not rise within its bound.");
                await Move(0, 1).ConfigureAwait(false);
            }
            await Present("continued-rise").ConfigureAwait(false);
            for (var swim = 0; WaterDepth(state.Position) > -.05 || !_footing; swim++)
            {
                Check(swim < 90 * 60, "The scripted swimmer did not walk out over the beach.");
                await Move(1, 0).ConfigureAwait(false);
            }
            Check(Length(Subtract(initial, state.Position)) > 1, "The beach route had no travel.");
            await Present("dry-beach").ConfigureAwait(false);
        }
        WriteFile("movement.json", new { result = "PASSED", continued, steps, samples, physicalInput = "NOT RUN", installed = "NOT RUN",
            visualApproval = "NOT RUN", performanceQualification = "NOT RUN", underwaterTools,
            underwaterToolScope = continued ? "see first-process movement.json" : "one dig and one placement command at the submerged fixture",
            breathPersistence = "transient reset on Continue" });

        InputSnapshot Press(params GameKey[] keys) => new(++_nativeSummitInput,
            [.. keys.Select(key => new InputEvent(InputEventKind.Pressed, InputDevice.Keyboard, Keys[key], _nativeSummitInput, 0, default, 0))], [], null, false);

        async Task Move(double forward, double vertical)
        {
            token.ThrowIfCancellationRequested();
            if (Length(Subtract(coverage, state.Position)) > 16)
            {
                Check(await LoadAsync(terrain, renderHost.Active, state.Position, state.Heading, PlanetLocalFrame.Create(state.Position), token)
                    .ConfigureAwait(false) == TerrainPublicationOutcome.Presented, "The beach route terrain did not become visible.");
                coverage = state.Position;
            }
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            _ = ReferenceWalking.TryPrepareExactStep(terrain, state);
            var draft = PlanWalkingStep(terrain, state, forward, 0, out var status, vertical)
                ?? throw new InvalidOperationException($"Native Summit Sea movement refused ({status}) at step {steps}.");
            var before = ReadInventory();
            var life = PlanLife(terrain, state, draft.Result, falling: true);
            var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = terrain.TryPrepareMovement(draft, cut, [], life);
            Check(prepared is not null && Finish(cut, prepared).Status == BarrierStatus.Committed &&
                _ports.Committed.Read().Root is VolumeWorldRoot owned && owned.Player == draft.Result.State,
                "The native water step did not commit its exact production pose.");
            FinishLife(before, life, draft.Result);
            ObserveSwimming(draft.Result);
            state = draft.Result.State;
            _environmentTick++;
            Drain(terrain);
            Check(ReadInventory()?.Life.State.IsDead == false, "The bounded native route killed the player.");
            if (++steps % 60 == 0) await Present("movement").ConfigureAwait(false);
        }

        async Task Present(string stage)
        {
            Check(Camera(terrain.View, state.Position, state.Heading).Water is not null,
                "The native proof requires the ordinary scene-color sea surface to be requested.");
            var requested = await PresentR1WalkingPoseAsync(terrain, renderHost, state, token).ConfigureAwait(false);
            var observed = ReadHealthyRenderer(renderHost.Active).LastPresentedSequence;
            var sample = new { stage, steps, requestedPresent = requested, observedPresent = observed, state,
                depth = WaterDepth(state.Position), breath = _breath.Used, worldTick = _environmentTick,
                terrain = _published, waterSeconds = Camera(terrain.View, state.Position, state.Heading).Water?.Seconds };
            samples.Add(sample);
            Console.WriteLine("NATIVE-SUMMIT " + JsonSerializer.Serialize(sample));
            if (stage != "movement")
                await Task.Delay(TimeSpan.FromSeconds(2), token).ConfigureAwait(false);
        }

        void WriteFile(string name, object value)
        {
            using var stream = new FileStream(Path.Combine(evidence, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(stream, value, NativeSummitJson);
        }
    }

    private ulong _nativeSummitInput;
}
