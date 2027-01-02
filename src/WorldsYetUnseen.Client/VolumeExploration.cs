using System.Reflection;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using Groundwork.Core;
using Groundwork.Platform.Windows;
using Groundwork.Persistence;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed class PlanetLoadException(string message) : InvalidOperationException(message);

internal sealed partial class VolumeExploration(WorldSafetyPorts world, ReferencePlanet? reference, WindowsHostModule window,
    AlphaOverlay? overlay, PrototypeMouseLook? mouse, VolumeWorldSlot? slot, AlphaDiagnostics? diagnostics,
    bool freeTestWorld = false, bool orbitDemo = false, VolumeAuroraOptions? volumeAurora = null)
{
    /// <summary>Admitted mesh payload of one terrain generation on the reference planet.</summary>
    internal const long ReferenceMeshBytes = 10 * 1024 * 1024;
    /// <summary>Loose rocks add collision data to every terrain generation, so their sessions admit less terrain in cave worlds.</summary>
    internal bool LooseBodySession { get; init; }
    private long MeshBytes => volumeAurora is not null ? VolumeAuroraProfile.MeshBudgetBytes : cave is null ? ReferenceMeshBytes :
        LooseBodySession ? LooseBodyMemory.CaveMeshBytes : 32 * 1024 * 1024;
    // Ground to the horizon is part of the same geometry and is packed with a second copy.
    private long DrawnMeshBytes => (reference?.HasHighMountains == true ? 2 : 1) * VolumeAuroraProfile.MeshBudgetBytes;
    private long NativeBytes => volumeAurora is not null ? DrawnMeshBytes : cave is null ? 8 * 1024 * 1024 : 32 * 1024 * 1024;
    private long PackingBytes => volumeAurora is not null ? DrawnMeshBytes : cave is null ? 16 * 1024 * 1024 : 32 * 1024 * 1024;
    private const int RouteSteps = 480;
    // Changed terrain points of one world. This is the engine's limit for a checkpoint. Each point needs 32 bytes in a save.
    private const int OverlayLimit = VolumeStreamingCoordinator.MaximumOverlaySamples;
    private static readonly PlanetVector East = new(1, 0, 0);
    private static readonly Vector4 Sky = new(0.18f, 0.28f, 0.42f, 1);
    private readonly WorldPublicationPorts _ports = world.Publication;
    private ulong _tick = slot?.Resume?.Tick ?? 0;
    private ulong _environmentTick = ReadEnvironmentTick(slot?.Resume);
    private readonly ReferenceWeather? _weather = reference is null ||
        Environment.GetEnvironmentVariable("WYU_PACKAGE_E") == "off" ? null : new(reference);
    // Clouds and ground fog read the weather at a slower clock. Their own 16-entry cache keeps both clocks warm.
    private readonly ReferenceWeather? _opticalWeather = reference is null ||
        Environment.GetEnvironmentVariable("WYU_PACKAGE_E") == "off" ? null : new(reference);
    internal ReferenceProps? Props { get; set; }
    internal CaveProps? CaveProps { get; set; }
    internal string? ConsolePresetDirectory { get; init; }
    internal ProceduralRenderHost? OrbitMaterialHost { get; init; }
    internal string? OrbitMaterialFallbackNotice { get; init; }
    private int _propPeakDraws;
    private int _propPeakInstances;
    private ulong _sequence;
    private float _yaw, _pitch = orbitDemo ? OrbitDemoPreset.Pitch : -0.2f;
    private bool _debug;
    private ConsoleTelemetry? _consoleTelemetry;
    private bool _testMenu;
    private int _testAction;
    private bool? _testFog;
    private static readonly string ClientBuild = typeof(VolumeExploration).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
    private readonly string? _testBuild = freeTestWorld ? ClientBuild : null;
    private VolumeStreamingSelection? _selection;
    private VolumeResources _streamingBudget;
    private VolumePublicationInfo _published;
    private int _transitions, _views, _windows, _fineBricks;

    /// <summary>A cave world without a save slot, for checks that run without Windows storage.</summary>
    private CavePlanet? UnsavedCave { get; init; }
    /// <summary>Proofs build on the planet without a save.</summary>
    private bool UnsavedPlanet { get; init; }
    private CavePlanet? cave => slot?.Cave ?? UnsavedCave;
    private bool Connected => cave?.Connected == true;
    private bool HasOre => cave is not null || planet.HasDeposits;
    private bool HasCoal => cave?.HasCoal ?? planet.HasDeposits;
    private ReferencePlanet planet => reference ?? throw new InvalidOperationException("This world uses cave geology.");
    private PlanetDescriptor Descriptor => cave?.Descriptor ?? planet.Descriptor;
    private IPlanetBrickSource Field => (IPlanetBrickSource?)cave?.Field ?? planet.Field;
    private string PlanetName => orbitDemo ? OrbitDemoPreset.DisplayName : cave?.DisplayName ?? planet.Name;

    internal VolumeStreamingCoordinator CreateTerrain(bool restore = true) => CreateTerrain(restore ? slot?.Resume : null);

    private VolumeStreamingCoordinator CreateTerrain(VolumeCheckpoint? resume)
    {
        var unit = Charge(SelectTerrain(cave is null ? new(16, Descriptor.RadiusMeters, 16) : CavePlanet.SurfaceProbe, East));
        // These six generation credits also bound the memory of loose rocks, see LooseBodyMemory.
        var baseline = unit.Retained + unit.Retained;
        baseline = baseline with { LeaseSlots = baseline.LeaseSlots + 16, CpuBytes = baseline.CpuBytes + 32L * OverlayLimit };
        var movement = diagnostics?.LimitPlanetStreaming == true ? unit with { CpuBytes = unit.CpuBytes - 1 } : unit;
        _streamingBudget = baseline + unit + unit + unit + unit;
        var limits = new VolumeStreamingLimits(_streamingBudget,
            baseline, movement, unit, unit, unit, 12, 12, 256);
        var intervalMode = MeasureR09 ? R09DensityComparison.Mode : DensityIntervalMode.ConservativeProof;
        var terrain = resume is { } checkpoint
            ? checkpoint.RestoreTerrain(world, Field, limits, OverlayLimit,
                cave is null ? planet.SupportsMaterial : CavePlanet.SupportsMaterial)
            : new VolumeStreamingCoordinator(world, Field, limits, OverlayLimit, intervalMode);
        if (MeasureR09)
        {
            try
            {
                R09DensityComparison.RequireAndReport(terrain);
                terrain.EnableEventTiming();
            }
            catch
            {
                terrain.Dispose();
                throw;
            }
        }
        return terrain;
    }

    internal static async Task<ulong?> ChooseSeedAsync(WindowsHostModule window, AlphaOverlay overlay,
        CancellationToken token, string profile = ReferencePlanet.DisplayName, ulong? defaultSeed = null, bool caveMouth = false)
    {
        var seed = "";
        string? error = null;
        while (true)
        {
            overlay.Menu = $"WYU\n\nNew World\n{profile}\n\nSeed\n{(seed.Length == 0 ? defaultSeed?.ToString(CultureInfo.InvariantCulture) ?? "Random" : seed)}\n\nType up to 20 digits\nEnter to explore\nBackspace to edit\nEsc to exit\n\n{error}";
            await Task.Delay(16, token).ConfigureAwait(false);
            var snapshot = window.Capture();
            if (!WorldCatalogueSelection.AcceptsInput(snapshot))
                continue;
            foreach (var item in snapshot.Events)
            {
                if (item.Kind != InputEventKind.Pressed)
                    continue;
                var key = item.Control;
                if (key == InputControl.Escape)
                    return null;
                if (key == InputControl.Backspace && seed.Length != 0)
                    seed = seed[..^1];
                var digit = key is >= InputControl.Digit0 and <= InputControl.Digit9 ? key - InputControl.Digit0 :
                    key is >= InputControl.Numpad0 and <= InputControl.Numpad9 ? key - InputControl.Numpad0 : -1;
                if (digit >= 0 && seed.Length < 20)
                    seed += (char)('0' + digit);
                if (key is not (InputControl.Enter or InputControl.NumpadEnter))
                    continue;
                if (seed.Length == 0)
                    return defaultSeed ?? (caveMouth ? CavePlanet.DrawSeed(RandomSeed) : RandomSeed());
                if (ulong.TryParse(seed, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                    return parsed;
                error = "Seed must be between 0 and 18446744073709551615.";
            }
        }

        static ulong RandomSeed() => BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong)));
    }

    private async Task<PlanetWalkState> OpenTerrainAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        CancellationToken token)
    {
        if (slot?.Resume?.Player is { } saved)
        {
            // Keep both the avatar and the nearby saved landing footprint in the fine support halo.
            var landing = ReadInventory()?.Landing;
            var center = landing is { } landed ? new PlanetVector(
                (saved.Position.X + landed.Foot.X) / 2, (saved.Position.Y + landed.Foot.Y) / 2,
                (saved.Position.Z + landed.Foot.Z) / 2) : (PlanetVector?)null;
            await LoadAsync(terrain, renderer, saved.Position, saved.Heading, PlanetLocalFrame.Create(saved.Position), token,
                coverageCenter: center, supportCells: landing.HasValue ? 12 : 8,
                restoredLandingFoot: volumeAurora is not null && reference is not null && cave is null ? landing?.Foot : null)
                .ConfigureAwait(false);
            if (_ports.Committed.Read().Root is not VolumeWorldRoot root || root.Player != saved)
                throw new InvalidDataException("The saved player pose could not be restored.");
            return saved;
        }

        if (cave is not null)
            return StartAtHome(await OpenCaveTerrainAsync(terrain, renderer, token).ConfigureAwait(false));

        foreach (var candidate in _sceneView?.Starts(planet) ?? planet.FindSpawnCandidates())
        {
            var heading = _sceneView?.StartHeading(planet, candidate) ?? planet.StartHeading(candidate);
            await LoadAsync(terrain, renderer, candidate, heading, PlanetLocalFrame.Create(candidate), token).ConfigureAwait(false);
            if (planet.TryConfirmSpawn(terrain, candidate, out var site, viewpoint: _sceneView?.Spot is not null) && site.Terrain == _published)
                return StartAtHome(new(site.Foot, heading, default));
        }
        throw new InvalidOperationException("The seed has no collision-verified spawn.");
    }

    // The first frames of a world run code that nothing has called before.
    private const int FirstMeasuredSteps = 3;

    internal async Task ExploreAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost, bool scripted,
        CancellationToken token, bool constructionContinue = false, bool constructionMotion = false, bool constructionMeasure = false,
        TerrainEditFeedbackMode terrainEditProof = TerrainEditFeedbackMode.None, bool modularCraft = false, bool looseBodies = false)
    {
        var placementGate = scripted && Props is not null
            ? new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) : null;
        if (placementGate is not null)
            Props!.PlacementGateForSmoke = placementGate.Task;
        var state = await OpenTerrainAsync(terrain, renderHost.Active, token).ConfigureAwait(false);
        ShowLoading(null);
        ObserveOutposts(state.Position);
        if (looseBodies)
        {
            if (placementGate is not null) { Props!.PlacementGateForSmoke = null; placementGate.SetResult(); }
            await RunLooseBodiesAsync(terrain, renderHost, state, scripted, token).ConfigureAwait(false);
            return;
        }
        if (modularCraft)
        {
            await RunCraftAsync(terrain, renderHost, state, scripted, token).ConfigureAwait(false);
            return;
        }
        if (scripted && ReferenceDaylight.PreviewEnabled && Environment.GetEnvironmentVariable("WYU_DAWN_SMOKE") == "1")
        {
            // This presentation-only route does not enter the movement gate test.
            // Release its optional placement so the combined preset can render props.
            if (placementGate is not null)
            {
                Props!.PlacementGateForSmoke = null;
                placementGate.SetResult();
            }
            await VerifyTwilightAsync(terrain, renderHost.Active, state, token).ConfigureAwait(false);
            return;
        }
        if (scripted && Environment.GetEnvironmentVariable("WYU_WP15_PROBE") is "route" or "measure")
        {
            using var composition = FlipProbeClip.ApplyIfRequested();
            await VerifySunlightAsync(terrain, renderHost.Active, state, token).ConfigureAwait(false);
            return;
        }
        if (scripted && Environment.GetEnvironmentVariable("WYU_PACKAGE_E_MEASURE") == "1")
        {
            await MeasureAtmosphereAsync(terrain, renderHost.Active, state, token).ConfigureAwait(false);
            return;
        }
        if (scripted && _weather is not null && Environment.GetEnvironmentVariable("WYU_PACKAGE_E_WALK") == "1")
        {
            await VerifyWeatherBoundaryAsync(terrain, renderHost.Active, state, token).ConfigureAwait(false);
            return;
        }
        diagnostics?.Enter("Exploration");
        var firstSteps = BiomeMeasurements.StartStop();
        var restoredState = ReadInventory();
        diagnostics?.Write(slot?.Resume is null ? "spawn" : slot.ResumesAutosave ? "continue-autosave" : "continue", FormattableString.Invariant(
            $"seed={Descriptor.Seed} generator={Descriptor.GeneratorVersion} revision={_published.TerrainRevision} generation={slot?.Resume?.Generation ?? 0} blocks={restoredState?.Construction.Blocks.Length ?? 0} anchors={restoredState?.Construction.Anchors.Length ?? 0} ore={restoredState?.Ore ?? 0}"));
        if (terrainEditProof != TerrainEditFeedbackMode.None)
        {
            await VerifyTerrainEditFeedbackAsync(terrain, renderHost.Active, state, terrainEditProof, token).ConfigureAwait(false);
            return;
        }
        if (NativeSummitPerformance.Current is not null)
        {
            await RunNativeSummitPerformanceAsync(terrain, renderHost, state, token).ConfigureAwait(false);
            return;
        }
        if (Program.NativeSummitProofRoot is not null)
        {
            await RunNativeSummitMovementAsync(terrain, renderHost, state, token).ConfigureAwait(false);
            return;
        }
        if (constructionContinue)
        {
            while (UpdateConstructionPresentation(terrain, renderHost.Active, state, requireEmpty: true))
            {
                RequireHealthyRenderer(renderHost.Active.Read());
                await Task.Delay(8, token).ConfigureAwait(false);
            }
            diagnostics?.Write("construction-present", $"revision={restoredState?.Construction.Revision ?? 0} sequence={renderHost.Active.Read().LastPresentedSequence}");
            if (Program.CaveFallbackAdapter is not null)
                await RunCaveFallbackProofAsync(terrain, renderHost, state, token).ConfigureAwait(false);
            else if (constructionMotion && Program.R1WalkingProofRequested)
                await RunR1WalkingProofAsync(terrain, renderHost, state, token).ConfigureAwait(false);
            else if (constructionMotion)
                await RunConstructionMotionProofAsync(terrain, renderHost, state, token).ConfigureAwait(false);
            if (constructionMeasure)
                await MeasureConstructionAsync(terrain, renderHost.Active, state, token).ConfigureAwait(false);
            return;
        }
        if (slot?.Resume is { } checkpoint && InventoryCheckpoint.Read(checkpoint, out _, out var landed, out _) == SaveGameValidation.Valid &&
            landed is { } restored)
        {
            ConfirmRestoredLanding(terrain, restored);
            diagnostics?.Write("touchdown-restored", FormattableString.Invariant($"flightTick={restored.FlightTick} revision={restored.Revision}"));
            Notice(slot.ReadOnly ? "Verified touchdown opened read-only.\nEsc for the session menu." : "Continued from a verified touchdown.",
                severity: slot.ReadOnly ? HudSeverity.Warning : HudSeverity.Hint);
        }
        else if (slot?.ReadOnly == true)
            Notice("Recovered checkpoint opened read-only.\nEsc for the session menu.", severity: HudSeverity.Warning);
        else if (cave is not null)
            Notice($"{Keys.MoveNames()} to explore | {Keys.Name(GameKey.Dig)} mine | {Keys.Name(GameKey.Fill)} fill\nEsc session menu | {Keys.Name(GameKey.Save)} save | {Keys.Name(GameKey.SaveAndLeave)} save and leave");
        else if (slot is not null)
            Notice($"{Keys.Name(GameKey.Dig)} remove | {Keys.Name(GameKey.Fill)} add | {Keys.Name(GameKey.FirstMaterial)}/{Keys.Name(GameKey.SecondMaterial)} material\n" +
                $"Esc session menu | {Keys.Name(GameKey.Save)} save | {Keys.Name(GameKey.Flight)} flight | {Keys.Name(GameKey.SaveAndLeave)} save and leave");
        if (freeTestWorld && slot?.ReadOnly != true)
            Notice($"{PlanetName} | {Keys.Name(GameKey.Diagnostics)} diagnostics | {Keys.Name(GameKey.TestActions)} test actions | {Keys.Name(GameKey.Console)} console\n" +
                $"{Keys.Name(GameKey.Dig)} remove | {Keys.Name(GameKey.Fill)} fill | Esc session menu | {Keys.Name(GameKey.Save)} save | {Keys.Name(GameKey.Flight)} flight");
        else if (!scripted && overlay is not null)
        {
            var tools = $"{Keys.Name(GameKey.Diagnostics)} diagnostics · {Keys.Name(GameKey.Console)} console";
            Notice(CurrentNotice is { } controls ? $"{controls}\n{tools}" : tools);
        }
        if (OrbitMaterialFallbackNotice is { } materialNotice)
            Notice(CurrentNotice is { } startupNotice ? $"{materialNotice}\n\n{startupNotice}" : materialNotice);
        if (!scripted && overlay is not null && CurrentNotice is { } initialNotice)
            Notice($"{initialNotice}\n{Keys.Name(GameKey.Inventory)} inventory{(ConstructionRenderer is null ? "" : $" · {Keys.Name(GameKey.Build)} build")}");
        if (slot?.ResumesAutosave == true)
            Notice($"Continued from the autosave. Press {Keys.Name(GameKey.Save)} to keep it as your save.{(CurrentNotice is { } autosaveNotice ? $"\n\n{autosaveNotice}" : "")}");
        var start = state.Position;
        if (placementGate is not null)
            VerifyPropCollisionCuts(start);
        var startBrick = Descriptor.SampleAt(start).Vertex.Locate().Brick;
        var nextBrick = startBrick with { Z = startBrick.Z + 1 };
        if (scripted)
        {
            if (StrideAt(_selection!, startBrick) != 1 || StrideAt(_selection!, nextBrick) != 2 || _transitions == 0)
                throw new InvalidOperationException("The scripted route must start beside a generated 2:1 boundary.");
            WriteCheckpoint("spawn", state);
        }
        var steps = 0;
        var exercisedWindow = false;
        var exactStepPrepared = false;
        var previousFrame = Stopwatch.GetTimestamp();
        using var cadence = new PeriodicTimer(TimeSpan.FromSeconds(1d / 60));
        await using var session = OpenSessionMenu(ExplorationControls, token);
        await using var autosave = StartAutosave(scripted);
        (PlanetWalkState Pose, ulong LiveTick)? comparisonView = null;
        using var profile = !scripted && overlay is not null
            ? new ConsoleFrameProfile(TimeProvider.System,
                () => ReadProfileContext((comparisonView?.Pose ?? state).Position, comparisonView?.LiveTick)) : null;
        var telemetry = _consoleTelemetry = profile is not null
            ? new ConsoleTelemetry(TimeProvider.System, () => ReadTraceContext(state.Position)) : null;
        var pinned = profile is not null && ConsolePresetDirectory is { } directory
            ? new ConsolePinnedPresets(directory, ReadPinnedPresetName) : null;
        var terminal = profile is null || overlay is null ? null : CreateConsole(() => state.Position, profile, overlay.TryCopyText,
            overlay.ReadPresetText, overlay.ReadText, () => InspectWorldAim(terrain, state), () => ReadStreamStatus(terrain), () => ReadStreamWhy(terrain), telemetry!, pinned,
            () => ReadLookDirection(state), point => InspectWorldAt(terrain, point), ExportInspectionFixture,
            (value, blocked) => SetSpectate(value, terrain, state, blocked || _caveExitWaypoint >= 0 ||
                ReadInventory()?.Construction is { } construction && NeedsConstructionPresentation(construction)));
        void ReportConsole(string command, string? result)
        {
            if (result is null || terminal is null)
                return;
            terminal.Report(command, result);
            overlay!.Console = terminal.View;
        }

        void ReportProfile(string? result) => ReportConsole("profile", result);

        // Loads and shows the terrain around the player once the render origin is too far behind.
        async ValueTask<bool> ChangeOriginAsync()
        {
            var origin = terrain.View.Frame;
            if (!origin.TryRebase(state.Position, out var rebased))
                return false;
            SuspendAudio();
            if (profile?.IsComparing == true)
                ReportProfile(profile.Interrupt("Profile render origin changed."));
            var crossingStarted = scripted && orbitDemo && OrbitPbrMeasurements.Enabled
                ? Stopwatch.GetTimestamp() : 0;
            var holdStarted = BiomeMeasurements.Start();
            var walkWindow = TakeWalkSelection(origin.Revision, state.Position) ??
                SelectTerrain(state.Position, state.Heading);
            using (var prebuilt = await TakeWalkTerrainAsync(walkWindow).ConfigureAwait(false))
                await LoadAsync(terrain, renderHost.Active, state.Position, state.Heading, rebased, token,
                    reusePublishedRebase: ReferenceDaylight.PreviewEnabled, prebuilt: prebuilt,
                    predicted: walkWindow).ConfigureAwait(false);
            BiomeMeasurements.Write("walk-hold", holdStarted);
            OrbitPbrMeasurements.WriteCrossing(steps, _published.Generation, crossingStarted);
            return true;
        }

        while (await cadence.WaitForNextTickAsync(token).ConfigureAwait(false))
        {
            using var audioIteration = _audioEvidence?.MeasureIteration();
            var input = window.Capture();
            var renderer = renderHost.Active;
            var windowState = window.Read();
            var focused = windowState.Focused && !input.TransitionLoss;
            // Build mode keeps walking, so it keeps its sound. Only its refund question holds the world.
            if (!focused || session.IsOpen || _testMenu || PanelOpen || Keys.Pressed(input, GameKey.Flight)) PauseAudio();
            else if (_buildRefund is not null || PrototypeMenu.Pressed(input, InputControl.Escape) ||
                Keys.Pressed(input, GameKey.Save) || Keys.Pressed(input, GameKey.SaveAndLeave)) SuspendAudio();
            var consoleInput = !session.IsOpen && !_testMenu && !PanelOpen && !_constructionOpen && terminal?.Handle(input, focused, overlay!.ConsoleFits, overlay.ConsoleRoom) == true;
            if (consoleInput)
            {
                PauseAudio();
                overlay!.Console = terminal!.View;
                input = input with { Events = [], HeldControls = [] };
            }
            if (profile?.IsComparing == true)
            {
                if (terminal?.View is null)
                    ReportProfile(profile.Interrupt("Profile cancelled."));
                else if (ReadInventory()?.Construction is { } construction && NeedsConstructionPresentation(construction))
                    ReportProfile(profile.Interrupt("Profile stopped for building."));
                else
                    comparisonView ??= (state, _environmentTick);
            }
            if (freeTestWorld && !session.IsOpen && !IsSpectating && !PanelOpen && !_constructionOpen &&
                Keys.Pressed(input, GameKey.TestActions))
            {
                SuspendAudio();
                _testMenu = !_testMenu;
                if (!_testMenu && overlay is not null)
                    overlay.Menu = null;
                previousFrame = Stopwatch.GetTimestamp();
            }
            var stopSpectate = IsSpectating && PrototypeMenu.Pressed(input, InputControl.Escape);
            if (stopSpectate)
            {
                StopSpectating();
                input = input with { Events = [], HeldControls = [] };
            }
            var sessionMenu = session.IsOpen || (!scripted && focused && !consoleInput && !stopSpectate &&
                !_testMenu && !PanelOpen && !_constructionOpen && PrototypeMenu.Pressed(input, InputControl.Escape));
            if (!sessionMenu && Keys.Pressed(input, GameKey.Diagnostics))
                _debug = !_debug;
            var rendered = renderer.Read();
            if (!scripted && rendered is { Lifecycle: RendererLifecycle.Stopping or RendererLifecycle.Stopped,
                FirstFault: null, FirstCleanupFault: null } &&
                (token.IsCancellationRequested || window.Read().Phase is HostWindowPhase.Closing or HostWindowPhase.Closed))
                return;
            var drawable = RequireHealthyRenderer(rendered).Surface == RenderSurfaceState.Drawable;
            if (!drawable || IsSpectating) PauseAudio();
            ReportProfile(profile?.Observe(renderer, rendered, drawable && focused && !sessionMenu && !_testMenu && !PanelOpen));
            if (telemetry is { IsActive: true })
            {
                var command = telemetry.IsTracing ? "profile trace" : "stream watch";
                var result = drawable && focused && !sessionMenu && !_testMenu && !PanelOpen && !_constructionOpen
                    ? telemetry.Observe(renderer, terrain.Statistics, rendered)
                    : telemetry.Interrupt();
                ReportConsole(command, result);
            }
            if (profile?.IsComparing != true)
                comparisonView = null;
            mouse?.Update(drawable && focused && !sessionMenu && !_testMenu && !PanelOpen && _buildRefund is null && !consoleInput && !stopSpectate,
                ref _yaw, ref _pitch);
            if (sessionMenu)
            {
                if (await HandleSessionMenuAsync(session, terrain, input, drawable && focused, token).ConfigureAwait(false))
                    return;
                previousFrame = Stopwatch.GetTimestamp();
                continue;
            }
            if (!drawable || (!scripted && !focused))
            {
                InterruptPages();
                continue;
            }
            if (!scripted && HoldClosedTerrain(terrain))
                continue;

            if (_testMenu)
            {
                await HandleTestMenuAsync(terrain, renderer, state, input, token).ConfigureAwait(false);
                continue;
            }

            var now = Stopwatch.GetTimestamp();
            var frameTime = Stopwatch.GetElapsedTime(previousFrame, now);
            previousFrame = now;
            if (!scripted && !IsSpectating && UpdateConstructionPresentation(terrain, renderer, state))
            { SuspendAudio(); continue; }
            if (HasQueuedSaveVerification)
            {
                SuspendAudio();
                ReportConsole("save verify", "Verifying checkpoint…");
                ReportConsole("save verify", await VerifyQueuedSaveAsync(token).ConfigureAwait(false));
                continue;
            }
            if (!scripted && ReadInventory()?.Life.State.IsDead == true)
            {
                StopSpectating();
                _queuedConsoleTeleport = null;
                state = await ReturnToStartAsync(terrain, renderer, state, token).ConfigureAwait(false);
                previousFrame = Stopwatch.GetTimestamp();
                continue;
            }
            if (_queuedConsoleTeleport is { } target)
            {
                PauseAudio();
                _queuedConsoleTeleport = null;
                if (IsSpectating || _caveExitWaypoint >= 0 || ReadInventory()?.Items.Load.MovementHeld == true)
                {
                    ReportConsole("teleport", "Teleport unavailable while movement is held.");
                    continue;
                }
                ReportConsole("teleport", "Teleporting…");
                var departure = state.Position;
                var relocated = await RelocateConsoleAsync(terrain, renderer, state, target, token).ConfigureAwait(false);
                if (relocated.Pose is { } pose)
                {
                    state = pose;
                    _lastTeleportDeparture = departure;
                }
                ReportConsole("teleport", relocated.Result);
                continue;
            }
            if (_queuedConsoleItems is { } given)
            {
                _queuedConsoleItems = null;
                ReportConsole("give", await GiveConsoleItemsAsync(given, token).ConfigureAwait(false));
                continue;
            }
            if (IsSpectating)
            {
                RenderSpectate(terrain, renderer, state, input, frameTime, !consoleInput);
                continue;
            }
            if (!scripted && !PanelOpen && await HandleConstructionAsync(terrain, renderer, state, input, token).ConfigureAwait(false))
                continue;
            if (!scripted && _workbench.Device != 0)
            {
                await HandleWorkbenchAsync(terrain, input, token).ConfigureAwait(false);
                continue;
            }
            if (!scripted && !_constructionOpen && !_waypoints.IsOpen && await HandleInventoryAsync(terrain, state, input, token).ConfigureAwait(false))
                continue;
            if (!scripted && !_constructionOpen && await HandleWaypointsAsync(terrain, state, input, token).ConfigureAwait(false))
                continue;
            if (!scripted && !_constructionOpen && await HandlePowerAsync(terrain, state, input, token).ConfigureAwait(false))
                continue;
            if (!scripted)
                await AdvancePowerAsync(terrain, token).ConfigureAwait(false);
            var load = scripted ? null : ReadInventory()?.Items.Load;
            var loadHeld = load?.MovementHeld == true;
            if (scripted && steps == 120 && !exercisedWindow)
            {
                await VerifyWindowHoldAsync(renderer, token).ConfigureAwait(false);
                exercisedWindow = true;
            }
            // A new tick must capture focus, surface and keys after the potentially long load.
            if (await ChangeOriginAsync().ConfigureAwait(false))
                continue;
            var saveRequested = Keys.Pressed(input, GameKey.Save) || Keys.Pressed(input, GameKey.SaveAndLeave);
            if (!scripted && _caveExitWaypoint >= 0 && !loadHeld && !_constructionOpen && Keys.Pressed(input, GameKey.Scan))
                Notice(ScanClimbNotice, HudTopic.Scan, HudSeverity.Warning);
            if (!scripted && (!_constructionOpen || saveRequested) && (_caveExitWaypoint < 0 || loadHeld) &&
                await HandleWorldCommandsAsync(terrain, renderer, state, input, token).ConfigureAwait(false))
            {
                if (_quitAfterSave)
                    return;
                continue;
            }
            if (!scripted && !_constructionOpen && (Keys.Pressed(input, GameKey.Flight) || TakeSceneTakeoff()) && (cave is null || Connected))
            {
                if (loadHeld)
                {
                    Notice($"Movement held by carried load. Open inventory ({Keys.Name(GameKey.Inventory)}) to recover.", HudTopic.Movement, HudSeverity.Warning);
                    continue;
                }
                mouse?.Update(false, ref _yaw, ref _pitch);
                ReportProfile(profile?.Interrupt("Profile stopped for flight."));
                if (telemetry is { IsActive: true })
                    ReportConsole(telemetry.IsTracing ? "profile trace" : "stream watch", telemetry.Interrupt());
                var result = await FlyAsync(terrain, renderHost, state, null, false, token).ConfigureAwait(false);
                if (result.Quit)
                    return;
                state = result.Player;
                continue;
            }

            if (!loadHeld && cave is not null && _caveExitWaypoint < 0 &&
                Keys.Pressed(input, GameKey.Climb) && (AtCaveExitRope(state) || IsUnderground(state)))
                StartCaveClimb(terrain, state);
            var speed = (load?.SpeedScale ?? 1) * (scripted ? 1 : ReadInventory()?.Life.State.SpeedScale ?? 1);
            var climb = !loadHeld && _caveExitWaypoint >= 0 ? NextCaveClimb(state) : null;
            var forward = scripted ? 0 : Keys.Axis(input, GameKey.MoveForward, GameKey.MoveBack);
            var right = scripted ? 1 : Keys.Axis(input, GameKey.MoveRight, GameKey.MoveLeft);
            var angle = scripted ? 0 : _yaw;
            var x = Math.Cos(angle) * forward - Math.Sin(angle) * right;
            var z = Math.Sin(angle) * forward + Math.Cos(angle) * right;
            var divisor = Math.Max(1, Math.Sqrt(x * x + z * z));
            var nextEnvironmentTick = ClockStands ? _environmentTick : checked(_environmentTick + 1);
            if (climb is null)
                await UpdateAutosaveAsync(terrain, quiet: x == 0 && z == 0, token).ConfigureAwait(false);
            var audioCoreTick = _audioEvidence?.BeginCoreTick(_tick) ?? default;
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            if (!exactStepPrepared)
                exactStepPrepared = ReferenceWalking.TryPrepareExactStep(terrain, state, cave is null ? null : CaveQueries);
            VolumeQueryStatus status;
            VolumeMovementDraft? draft;
            if (climb is { } displacement)
            {
                draft = terrain.TryPlanCaveClimb(state, Scale(displacement, speed), out status, CaveQueries);
                if (draft is not null && Obstacles(ReadInventory()?.Construction) is { } alongRope &&
                    alongRope.Sweep(ConstructionCollision.Body(state), ConstructionCollision.Body(draft.Result.State)).Status != VolumeQueryStatus.Clear)
                {
                    status = VolumeQueryStatus.Contact;
                    draft = null;
                }
            }
            else
            {
                draft = PlanWalkingStep(terrain, state, speed * x / divisor, speed * z / divisor, out status,
                    scripted ? 0 : speed * Keys.Axis(input, GameKey.Climb, GameKey.Second));
            }

            ReportWalkingBudget(status, terrain, state, begin, forward, right, angle, speed, x, z, divisor);
            var priorLife = scripted ? null : ReadInventory();
            var life = scripted || draft is null ? null : PlanLife(terrain, state, draft.Result, falling: climb is null);
            var commit = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = draft is null ? null : terrain.TryPrepareMovement(draft, commit, [], life);
            var outcome = Finish(commit, prepared);
            if (climb is not null && (draft?.Result.Status != PlanetWalkStatus.Moved || outcome.Status != BarrierStatus.Committed))
            {
                _caveExitWaypoint = -1;
                Notice(status == VolumeQueryStatus.Contact ? "Exit rope blocked by terrain or a constructed block." : $"Exit rope unavailable ({status}).", HudTopic.Movement, HudSeverity.Warning);
            }
            if (prepared is not null && outcome.Status == BarrierStatus.Committed)
            {
                ObserveSwimming(draft!.Result);
                ObserveRain(terrain, draft.Result.State.Position);
                ObserveWind(terrain, draft.Result.State.Position);
                ObserveCaveSky(terrain, draft.Result.State.Position);
                if (!consoleInput) ObserveWalkingAudio(terrain, state, draft.Result);
            }
            _audioEvidence?.EndCoreTick(audioCoreTick, _tick, outcome.Status == BarrierStatus.Committed);
            if (prepared is not null && outcome.Status == BarrierStatus.Committed)
            {
                var previousPosition = state.Position;
                state = draft!.Result.State;
                PrepareWalkTerrain(terrain, previousPosition, state, token);
                _environmentTick = nextEnvironmentTick;
                if (_sceneView?.ClockStands != true)
                    _powerSteps++;
                if (!scripted)
                    FinishLife(priorLife, life, draft.Result);
                steps++;
                if (steps == 12 && placementGate is not null)
                {
                    var initialProps = Props!;
                    if (!initialProps.PlacementActive || placementGate.Task.IsCompleted || initialProps.Staged != 0)
                        throw new InvalidOperationException("WP16 placement gate did not hold optional work during movement.");
                    initialProps.PlacementGateForSmoke = null;
                    placementGate.SetResult();
                    Console.WriteLine("WP16 movement committed 12 ticks while prop placement was blocked.");
                    // Finish initial placement in warm-up so its uploads cannot land in the camera sweep.
                    await WaitAsync(renderer, () =>
                    {
                        initialProps.Pump();
                        return !initialProps.PlacementActive;
                    }, token).ConfigureAwait(false);
                    if (initialProps.Staged == 0 || initialProps.Failed != 0)
                        throw new InvalidOperationException("WP16 initial prop placement did not stage successfully.");
                }
            }
            else
            {
                SuspendAudio();
                if (scripted) throw new InvalidOperationException($"Scripted movement held at step {steps} ({status}).");
            }

            // The first image of the new origin shows this step, so the player loses none. The scripted route and
            // R09 keep their measured order, and a dead player returns to the start instead.
            if (!scripted && !MeasureR09 && prepared is not null && outcome.Status == BarrierStatus.Committed &&
                ReadInventory()?.Life.State.IsDead != true && await ChangeOriginAsync().ConfigureAwait(false))
                continue;

            // The scripted look sweep changes the camera independently of the fixed traversal input.
            if (scripted)
                _yaw = steps is >= 60 and <= 80 ? (steps - 60) * (MathF.Tau / 20) : 0;
            var fraction = Math.Clamp(Stopwatch.GetElapsedTime(now).TotalSeconds * 60, 0, 1);
            var cameraPose = comparisonView?.Pose ?? state;
            var camera = Camera(terrain.View, cameraPose.Position, cameraPose.Heading,
                comparisonView is { } fixedView ? (fixedView.LiveTick, 0d)
                : prepared is not null && outcome.Status == BarrierStatus.Committed && !ClockStands
                    ? (_environmentTick - 1, fraction) : null);
            Props?.Pump();
            CaveProps?.Pump();
            if (!scripted && ConstructionRenderer is { } buildVisuals && ReadInventory() is { Construction: var renderConstruction, Power: var renderPower })
                buildVisuals.Update(terrain.WorldIdentity, _published, renderConstruction, _buildPreview?.Box,
                    _buildPreview?.Ready == true ? ConstructionVisuals.ReadyPreviewTint : ConstructionVisuals.RejectedPreviewTint, power: renderPower, outposts: CurrentOutposts());
            var frame = ++_sequence;
            OrbitMaterialHost?.RetryMaterials(renderer, frame);
            var presentStarted = scripted ? BiomeMeasurements.Start() : 0;
            ShowCompass(cameraPose);
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, frame, SkyMeasurements.Submit(camera)));
            BiomeQueryCounters.Current?.Frame("ground", _published.View.RendererEpoch, _published.Generation, globeIdle: true);
            var scriptedProps = scripted ? Props : null;
            if (scriptedProps is not null || presentStarted != 0)
                await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= frame, token).ConfigureAwait(false);
            var orbitReceipt = presentStarted != 0 && orbitDemo && OrbitPbrMeasurements.Enabled
                ? Stopwatch.GetTimestamp() : 0;
            if (scriptedProps is { } props)
            {
                var propsFrame = props.Read();
                _propPeakDraws = Math.Max(_propPeakDraws, propsFrame.Draws);
                _propPeakInstances = Math.Max(_propPeakInstances, propsFrame.Instances);
                if (steps == 59)
                {
                    if (props.PlacementActive || propsFrame.DeferredCells != 0 || propsFrame.PayloadBytes != 0 || propsFrame.Instances == 0)
                        throw new InvalidOperationException("WP16 camera sweep started before initial props were resident and uploads had drained.");
                    Console.WriteLine("WP16 initial props were resident and payload uploads had drained before the camera sweep.");
                }
                if (propsFrame.PayloadBytes > 0 && steps is >= 62 and <= 80)
                    throw new InvalidOperationException("A camera-only turn uploaded prop payload.");
            }
            if (presentStarted != 0)
            {
                BiomeMeasurements.Write("ground", presentStarted);
                if (orbitReceipt != 0)
                    OrbitPbrMeasurements.WriteFrame("surface", steps, frame, _published.Generation,
                        presentStarted, orbitReceipt, renderer);
            }
            if (steps >= FirstMeasuredSteps && firstSteps.Started != 0)
            {
                BiomeMeasurements.WriteStop("first-steps", firstSteps);
                firstSteps = default;
            }
            Drain(terrain);
            if (scripted && steps == 100 && orbitDemo && Environment.GetEnvironmentVariable("WYU_ORBIT_CAPTURE") == "1")
            {
                var propFrame = Props?.Read() ?? default;
                if (propFrame.Instances == 0)
                    throw new InvalidOperationException("Orbit capture reached its checkpoint before props were visible.");
                Console.WriteLine($"ORBIT CAPTURE READY step={steps} sequence={frame} instances={propFrame.Instances}");
                WriteCheckpoint("orbit-capture", state);
                await Task.Delay(TimeSpan.FromSeconds(35), token).ConfigureAwait(false);
                previousFrame = Stopwatch.GetTimestamp();
            }
            if (overlay is not null)
            {
                ShowHud(ReadHud(terrain, state, prepared is null ? status : null));
                var statistics = terrain.Statistics;
                var performance = _debug ? FormattableString.Invariant(
                    $"{(_testBuild is null ? "" : $"Test World | {PlanetName}\nBuild {_testBuild}\n{Keys.Name(GameKey.TestActions)} test actions\n")}Seed {Descriptor.Seed} / gen {Descriptor.GeneratorVersion}\n{_selection!.MeshCount} regions / LOD 1/2 {_fineBricks}/{_selection.Requests.Length - _fineBricks}\nCPU {statistics.Used.CpuBytes / 1048576d:F1} / GPU {statistics.Used.NativeBytes / 1048576d:F1} MiB\nFrame {frameTime.TotalMilliseconds:F1} ms / {status}\nX {state.Position.X:F1} Y {state.Position.Y:F1} Z {state.Position.Z:F1} / origin {_published.View.Frame.Revision}{(WeatherStatus(state.Position) is { } weather ? $"\n{weather}" : "")}{(_airTemperature is { } air ? $"\nAir {Celsius(air)}" : "")}") : null;
                overlay.Performance = AppendAuroraStatus(renderer, performance);
            }
            if (scripted && steps % 240 == 0)
                WriteCheckpoint("route", state);
            if (scripted && steps == RouteSteps)
            {
                await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= frame, token).ConfigureAwait(false);
                if (state.Position.Z - start.Z < 28 || _views < 3 || _windows < 2 || _transitions == 0 ||
                    Descriptor.SampleAt(state.Position).Vertex.Locate().Brick != nextBrick ||
                    StrideAt(_selection!, nextBrick) != 1)
                    throw new InvalidOperationException($"Route did not reach expected coverage ({state.Position.Z - start.Z:F1} m, {_views} views, {_windows} windows, {_transitions} transitions).");
                if (Props is { } propsRoute)
                {
                    if (_propPeakDraws <= 4 || _propPeakInstances == 0 || propsRoute.Retired == 0 || propsRoute.Staged <= propsRoute.CoverageCount)
                        throw new InvalidOperationException($"WP16 route did not exercise streaming and mixed LODs (draws={_propPeakDraws} instances={_propPeakInstances} staged={propsRoute.Staged} retired={propsRoute.Retired}).");
                    Console.WriteLine($"WP16 seed={Descriptor.Seed} peakDraws={_propPeakDraws} peakInstances={_propPeakInstances} staged={propsRoute.Staged} retired={propsRoute.Retired}; camera-only turns reused payload.");
                }
                BiomeQueryCounters.Current?.Write("ground");
                Console.WriteLine($"WP11 route completed: {steps} ticks, {_views} views, {_windows} windows, {_transitions} seam triangles; destination promoted to LOD 1.");
                return;
            }
        }
    }

    private async Task PrepareOrbitPressureMaterialsAsync(D3D12Renderer renderer, VolumeViewIdentity? nearView,
        Func<ulong, RenderSubmissionResult> submit, CancellationToken token)
    {
        var host = OrbitMaterialHost ?? throw new InvalidOperationException("Orbit pressure material host is unavailable.");
        for (var attempt = 0; attempt < OrbitTerrainMaterials.MaximumPreparationFrames; attempt++)
        {
            var ready = host.MaterialsResident(renderer, nearView) &&
                renderer.ReadTextureDiagnostics() is { UploadedBytes: > 0, StagingBytes: 0 };
            var sequence = ++_sequence;
            host.RetryMaterials(renderer, sequence);
            Props?.Pump();
            CaveProps?.Pump();
            RequireFrame(submit(sequence));
            await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence, token).ConfigureAwait(false);
            if (ready && host.MaterialsResident(renderer, nearView))
            {
                await WaitAsync(renderer, () => renderer.TryReadResourceDiagnostics(out var retired) &&
                    retired.FrameSequence == sequence && retired.RetiredPresentSequence == sequence, token).ConfigureAwait(false);
                if (R09TwilightPressure.TryWriteOrbitMaterialFrame(renderer, sequence, nearView.HasValue,
                    nearView.HasValue && Props?.Read() is { Draws: > 0, Instances: > 0 }))
                    return;
            }
        }
        throw new InvalidOperationException("Orbit Combined pressure could not present with all production maps resident.");
    }

    private async Task<TerrainPublicationOutcome> LoadAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer, PlanetVector position,
        PlanetVector heading, PlanetLocalFrame frame, CancellationToken token, VolumeBrushIntent? edit = null,
        PlanetVector? coverageCenter = null, PlanetVector? flightCamera = null, int supportCells = 8,
        Task? rendererReady = null, FlightReturnTerrain? returnTerrain = null, ulong? flightTick = null,
        bool recovery = false, long? operationStarted = null, long handoffStarted = 0,
        R09EarlyPrebuild? earlyPrebuild = null, FlightReturnReadback? warpReturn = null,
        ConsoleRelocationAttempt? relocation = null, bool reusePublishedRebase = false,
        PlanetVector? restoredLandingFoot = null, VolumeStreamingWork? prebuilt = null,
        VolumeStreamingSelection? predicted = null)
    {
        if (prebuilt is null)
            await DropWalkTerrainAsync().ConfigureAwait(false);
        var started = operationStarted ?? Stopwatch.GetTimestamp();
        var timing = returnTerrain?.Timing ?? StartR09(edit is not null ? VolumeWorkClass.FirstEdit :
            recovery ? VolumeWorkClass.Recovery : VolumeWorkClass.Movement, started);
        using var retained = timing is null ? null : terrain.TryRead()
            ?? throw new InvalidOperationException("R09 requires the previous terrain generation.");
        if (timing?.Path is VolumeWorkClass.Movement or VolumeWorkClass.FirstEdit && R09IndependentTexturePressure.OrbitRequested)
        {
            var prior = retained!.Info;
            var heldCamera = Camera(prior.View, position, heading);
            await PrepareOrbitPressureMaterialsAsync(renderer, prior.View,
                next => renderer.TrySubmitVolumeCamera(prior.Generation, next, heldCamera), token).ConfigureAwait(false);
        }
        await using var independentCopy = timing?.Path is VolumeWorkClass.Movement or VolumeWorkClass.FirstEdit &&
            R09RenderHost?.TexturePressure is { } texturePressure
            ? await texturePressure.BeginAsync(renderer, terrain.WorldIdentity, retained!.Info, token).ConfigureAwait(false)
            : null;
        var priorOrigin = terrain.View.Frame.Origin;
        VolumeViewIdentity view;
        if (returnTerrain is { } preparedReturn)
        {
            view = preparedReturn.View;
            if (view != terrain.View || preparedReturn.Revision != _published.TerrainRevision)
                throw new InvalidOperationException("Prepared return terrain no longer matches the flight view.");
        }
        else
        {
            // Spawn search and candidate fallback share the monotonic origin sequence.
            if (frame.Revision <= terrain.View.Frame.Revision)
            {
                var prior = terrain.View.Frame;
                if (!prior.TryRebase(position, out frame))
                    frame = prior;
            }
            view = terrain.ChangeView(frame, terrain.View.RendererEpoch);
        }
        if (relocation is not null && view == relocation.Request.SourceTerrain.View)
            return TerrainPublicationOutcome.Busy;
        bool EditClosed() => edit is not null && terrain.Statistics.Stopped;
        if (EditClosed())
            return TerrainPublicationOutcome.Closed;
        if (!terrain.Statistics.MovementHeld)
            throw new InvalidOperationException("Movement remained open across a terrain view change.");
        var mask = ++_sequence;
        var presentationTick = flightTick ?? _environmentTick;
        var camera = flightCamera is { } craft
            ? ApplyFlightSunlight(FlightCamera(view, craft, heading, presentationTick), presentationTick, 0)
            : Camera(view, position, heading);
        var holdsImage = TerrainImageHold.Allows(rendererReady is not null, MeasureR09 || timing is not null, relocation is not null,
            Length(Subtract(position, priorOrigin)), PlanetLocalFrame.RebaseDistanceMeters) && renderer.TryHoldTerrainImage(view, mask);
        ShowLoading("Shaping the ground");
        if (overlay is not null && !holdsImage)
            ShowHold(ActiveCaveClimbHint is { } climbing ? new(HudHoldKind.Loading, climbing) : new(HudHoldKind.Loading, "Loading planet terrain",
                $"\n{PlanetName}\nSeed {Descriptor.Seed}\nGenerator {Descriptor.GeneratorVersion}\n\nWaiting for safe collision and presentation"));
        if (rendererReady is null && !holdsImage)
        {
            SkyHandoffDiagnostics.Mark("near-mask-submit", mask);
            var masked = renderer.TrySubmitVolumeMask(view, mask, camera.ClearColor, SkyMeasurements.Submit(camera).Sky);
            if (masked is not (RenderSubmissionResult.Accepted or RenderSubmissionResult.Replaced) && EditClosed())
                return TerrainPublicationOutcome.Closed;
            RequireFrame(masked);
        }
        var selection = returnTerrain?.Selection ?? relocation?.Selection ?? predicted ??
            (restoredLandingFoot is { } restoredFoot && volumeAurora is not null && reference is not null && cave is null
                ? VolumeAuroraProfile.SelectRestoredLanding(Descriptor, position, restoredFoot)
                : SelectTerrain(coverageCenter ?? position, heading, edit, supportCells));
        if (_selection is null || selection.Minimum != _selection.Minimum)
            _windows++;
        var revision = _published.TerrainRevision;
        var targetRevision = revision == 0 ? slot?.Resume?.TerrainRevision ?? 1 : revision;
        var work = returnTerrain?.Work;
        if (work is null)
        {
            var path = edit is not null ? VolumeWorkClass.FirstEdit :
                recovery ? VolumeWorkClass.Recovery : VolumeWorkClass.Movement;
            VolumeAdmission result;
            (work, result) = await AdmitTerrainAsync(terrain, new(path, view, revision, targetRevision, selection, edit),
                started, token, timing).ConfigureAwait(false);
            if (result != VolumeAdmission.Accepted || work is null)
            {
                if (edit is not null || relocation is not null)
                    return EditAdmissionOutcome(result);
                throw TerrainAdmissionFailure(result);
            }
        }
        using var ownedWork = returnTerrain is null ? work : null;
        // The timed R09 routes keep the ordinary terrain upload.
        var distantTerrain = timing is null ? PrepareDistantTerrain(selection, supportCells, token) : null;
        using var ownedPressure = timing is not null && returnTerrain is null
            ? await StartR09PressureAsync(token).ConfigureAwait(false) : null;
        var pressure = returnTerrain?.Pressure ?? ownedPressure;
        var generated = returnTerrain?.Generated ?? (pressure is null
            ? ExecuteTerrainAsync(work, token, reusePublishedRebase: reusePublishedRebase,
                reuseCommittedEditBase: edit is not null, prebuilt: prebuilt)
            : pressure.RunProtectedAsync(work, timing!, terrain, selection, revision, token, earlyPrebuild, independentCopy));
        if (edit is not null)
            _editStageForProof?.Invoke(TerrainEditStage.Generating);
        if (rendererReady is not null)
        {
            try
            {
                var startupStarted = BiomeMeasurements.Start();
                await rendererReady.ConfigureAwait(false);
                BiomeMeasurements.Write("near-startup-wait", startupStarted);
                if (timing is not null && handoffStarted != 0)
                    timing.RecoveryMask = (mask, Stopwatch.GetTimestamp());
                // The globe stays in the window until the ground replaces it. The timed R09 routes measure the mask.
                holdsImage = timing is null && renderer.TryHoldOrbitalImage(view, mask);
                if (!holdsImage)
                {
                    SkyHandoffDiagnostics.Mark("near-mask-submit", mask);
                    RequireFrame(renderer.TrySubmitVolumeMask(view, mask, camera.ClearColor, SkyMeasurements.Submit(camera).Sky));
                }
            }
            catch
            {
                await ((Task)generated).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }
        }
        var replaceable = pressure is null && (edit is not null || relocation is not null);
        if (!await (replaceable ? CompletesTerrainAsync(generated) : generated).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            if (edit is not null || relocation is not null)
                return TerrainPublicationOutcome.WorkRejected;
            throw WorldFailure("Terrain generation did not complete.");
        }
        ShowLoading("Drawing the ground");
        if (!holdsImage)
            await WaitForPresentationAsync(renderer, mask,
                pauseWhileMinimized: relocation is null, r09Presentation: timing is null ? null :
                    new(timing.Path, "mask", terrain, view, work.Generation, mask), token: token).ConfigureAwait(false);
        if (independentCopy is not null)
            await independentCopy.ObserveRetirementAsync(timing!.Path, mask, token).ConfigureAwait(false);
        if (timing is null)
        {
            var packSample = BiomeMeasurements.StartBuild();
            var upload = await StageNearTerrainAsync(renderer, work.Generation, position, distantTerrain).ConfigureAwait(false);
            BiomeMeasurements.WriteBuild("near-pack", packSample);
            BiomeQueryCounters.Current?.AddUpload();
            if (upload != MeshReplacementSubmissionResult.Accepted && EditClosed())
                return TerrainPublicationOutcome.Closed;
            if (edit is not null || relocation is not null)
            {
                if (upload == MeshReplacementSubmissionResult.Backpressure)
                    return TerrainPublicationOutcome.Busy;
                if (upload == MeshReplacementSubmissionResult.StaleGeneration)
                    return TerrainPublicationOutcome.Stale;
                if (upload == MeshReplacementSubmissionResult.InvalidRegion)
                    return TerrainPublicationOutcome.InvalidRegion;
            }
            RequireMesh(upload);
            // A closed coordinator never becomes ready. Publication below then refuses the edit.
            await WaitForNativeTerrainAsync(renderer, work.Generation, token, abandoned: EditClosed).ConfigureAwait(false);
            await BeginAsync(token).ConfigureAwait(false);
        }
        else
        {
            await StageR09UploadAsync(timing, pressure!, terrain, renderer, work.Generation, mask, retained!, token)
                .ConfigureAwait(false);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            await BeginAsync(token).ConfigureAwait(false);
        }
        var commit = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        var preparation = MeshReplacementSubmissionResult.Accepted;
        PlanetWalkState? relocated = null;
        PreparedBarrierPublication? prepared;
        if (relocation is null)
            prepared = renderer.TryPrepareVolumePublication(work.Generation, commit, [], out preparation);
        else
        {
            if (token.IsCancellationRequested)
            {
                Finish(commit);
                token.ThrowIfCancellationRequested();
            }
            prepared = PrepareConsoleRelocation(relocation, renderer, work.Generation, commit, out relocated);
        }
        if (prepared is null)
        {
            if (edit is not null || relocation is not null)
            {
                Finish(commit);
                // The renderer can report StaleGeneration for any rejected Core preparation.
                return preparation == MeshReplacementSubmissionResult.Backpressure
                    ? TerrainPublicationOutcome.Busy : TerrainPublicationOutcome.PublicationRejected;
            }
            throw WorldFailure($"Terrain publication was rejected ({preparation}).");
        }
        if (Finish(commit, prepared).Status != BarrierStatus.Committed)
        {
            if (relocation is not null)
                return TerrainPublicationOutcome.Stale;
            throw WorldFailure("Terrain publication did not commit.");
        }
        if (relocation is not null)
        {
            if (relocated is not { } pose ||
                _ports.Committed.Read().Root is not VolumeWorldRoot root || root.Player != pose ||
                root.Terrain.Generation != work.Generation || root.Terrain.View != view)
                throw new InvalidOperationException("Terrain relocation committed without its verified pose.");
            relocation.CommittedPose = pose;
            position = pose.Position;
            heading = pose.Heading;
            camera = Camera(view, position, heading);
        }
        using (var lease = terrain.TryRead() ?? throw WorldFailure("Published terrain unavailable."))
        {
            _published = lease.Info;
            _transitions = CountTransitions(lease);
        }
        // Props that stay valid belong in the first frame of the new origin. Edits and new renderers place theirs afterwards.
        var propsCarried = timing is null && edit is null && Props?.CanCarry(_published) == true;
        if (propsCarried)
            Props!.Refresh(terrain, _published, selection, position, null, token);
        var stonesCarried = timing is null && edit is null && CaveProps?.CanCarry(_published) == true;
        if (stonesCarried)
            CaveProps!.Refresh(terrain, _published, selection, position, null, token);
        var sequence = ++_sequence;
        var submitted = timing is null ? 0 : Stopwatch.GetTimestamp();
        // Later cuts can reuse resident maps without admitting any optional copy ahead of first content.
        OrbitMaterialHost?.PublishSurfaceMaterials(renderer, terrain.WorldIdentity, _published, presented: false);
        warpReturn?.Readback.Arm("near-after-return", sequence);
        SkyHandoffDiagnostics.Mark("near-content-submit", sequence);
        RequireMesh(renderer.TrySubmitVolumeTerrain(work.Generation, sequence, SkyMeasurements.Submit(camera)));
        await WaitForPresentationAsync(renderer, sequence,
            pauseWhileMinimized: true, r09Presentation: timing is null ? null :
                new(timing.Path, "content", terrain, view, work.Generation, sequence), token: token).ConfigureAwait(false);
        if (warpReturn is { } probe)
            await CompleteNearReadbackAsync(probe.Readback, renderer, terrain, camera, probe.Tick, presentationTick, 0,
                probe.Digest, probe.Pad, false, token).ConfigureAwait(false);
        var presented = timing is null ? 0 : Stopwatch.GetTimestamp();
        if (!terrain.Statistics.MovementHeld)
            throw new InvalidOperationException("Movement reopened before the next BeginTick.");
        OrbitMaterialHost?.PublishSurfaceMaterials(renderer, terrain.WorldIdentity, _published, presented: true);
        if (!propsCarried && Props is { } props)
            props.Refresh(terrain, _published, selection, position, edit, token, gradual: flightCamera.HasValue);
        if (!stonesCarried && CaveProps is { } caveProps)
            caveProps.Refresh(terrain, _published, selection, position, edit, token);
        _selection = selection;
        _fineBricks = CountFineBricks(selection);
        _views++;
        if (timing is null)
            Drain(terrain);
        else
            await FinishR09Async(timing, pressure!, terrain, work.Generation, sequence, view, submitted, presented, handoffStarted, token)
                .ConfigureAwait(false);
        return TerrainPublicationOutcome.Presented;
    }

    private void VerifyPropCollisionCuts(PlanetVector position)
    {
        var original = _selection!;
        var same = SelectTerrain(position, East);
        var shifted = VolumeStreamingSelection.Select(Descriptor, Add(position, new(0, 0, 64)), East);
        var lod = VolumeStreamingSelection.Select(Descriptor, position, Scale(East, -1));
        if (!ReferenceProps.SameCollisionCut(original, same) ||
            ReferenceProps.SameCollisionCut(original, shifted) ||
            original.Minimum != lod.Minimum || ReferenceProps.SameCollisionCut(original, lod))
            throw new InvalidOperationException("WP16 collision revalidation did not distinguish a shifted window and a LOD-only change.");
        Console.WriteLine("WP16 edit reuse rejected both a shifted collision window and a LOD-only change.");
    }

    private InvalidOperationException TerrainAdmissionFailure(VolumeAdmission result) =>
        result == VolumeAdmission.Closed && WorldFailure($"Terrain admission failed ({result}).") is RendererClosedException closed ? closed :
        new PlanetLoadException(result == VolumeAdmission.Backpressure
            ? "The terrain streaming budget is full. The planet could not load. Close the game and try again."
            : $"The planet could not load terrain ({result}). Close the game and try again.");

    private static Task<bool> ExecuteTerrainAsync(VolumeStreamingWork work, CancellationToken token,
        string phase = "terrain-build", bool reusePublishedRebase = false, bool reuseCommittedEditBase = false,
        VolumeStreamingWork? prebuilt = null) =>
        Task.Run(() =>
        {
            if (reusePublishedRebase && reuseCommittedEditBase)
                throw new InvalidOperationException("A terrain job cannot combine rebase and committed edit-base reuse.");
            work.MaximumWorkers = Math.Min(4, Environment.ProcessorCount);
            var started = BiomeMeasurements.Start();
            var result = prebuilt is not null ? work.ExecuteReusing(prebuilt, token) :
                reuseCommittedEditBase ? work.ExecuteReusingCommittedEditBase(token) :
                reusePublishedRebase ? work.ExecuteReusingPublishedAtRebase(token) : work.Execute(token);
            BiomeMeasurements.Write(phase, started);
            return result;
        }, token);

    /// <summary>Counts an edit or a new place that the engine cannot build as refused, so the previous terrain returns.</summary>
    /// <remarks>The engine throws when the mesh exceeds its budget or has no valid triangles. It has already released the work then.</remarks>
    private async Task<bool> CompletesTerrainAsync(Task<bool> generated)
    {
        try
        {
            return await generated.ConfigureAwait(false);
        }
        catch (InvalidOperationException error)
        {
            diagnostics?.Write("terrain-refused", error.Message);
            return false;
        }
    }

    private static int CountFineBricks(VolumeStreamingSelection selection)
    {
        var count = 0;
        foreach (var request in selection.Requests)
            if (request.Stride == 1)
                count++;
        return count;
    }

    private static int StrideAt(VolumeStreamingSelection selection, LatticeBrick brick) =>
        LandingFootprint.StrideAt(selection, brick);

    private async Task VerifyWindowHoldAsync(D3D12Renderer renderer, CancellationToken token)
    {
        var before = _ports.Committed.Read().Stamp;
        DesktopSmoke.SetMinimized(true);
        try
        {
            await WaitAsync(renderer, () => window.Read().Phase == HostWindowPhase.Minimized &&
                renderer.Read().Surface != RenderSurfaceState.Drawable, token).ConfigureAwait(false);
            await Task.Delay(120, token).ConfigureAwait(false);
            if (_ports.Committed.Read().Stamp != before)
                throw new InvalidOperationException("Simulation advanced while the smoke window was minimized.");
        }
        finally
        {
            DesktopSmoke.SetMinimized(false);
        }
        await WaitAsync(renderer, () => window.Read().Phase == HostWindowPhase.Open &&
            renderer.Read().Surface == RenderSurfaceState.Drawable, token).ConfigureAwait(false);
        Console.WriteLine("WP11 minimized window held simulation; drawable surface restored.");
    }

    private static int CountTransitions(VolumeStreamingLease lease)
    {
        var count = 0;
        foreach (var mesh in lease.Meshes)
        foreach (var triangle in mesh.Triangles)
            if (triangle.IsTransition)
                count++;
        return count;
    }

    private VolumeResources Charge(VolumeStreamingSelection selection) =>
        new(VolumeStreamingCoordinator.RequiredCpuBytes(selection, MeshBytes) + PackingBytes + 64L * OverlayLimit + 4096,
            NativeBytes, NativeBytes, NativeBytes, 1, 1, 1, selection.Requests.Length, 1);

    private async Task<BarrierStamp> BeginAsync(CancellationToken token)
    {
        _tick++;
        var candidates = await SealAsync(BarrierKind.BeginTick, token).ConfigureAwait(false);
        return Finish(candidates).Stamp ?? throw new InvalidOperationException("Missing BeginTick stamp.");
    }

    private async Task<CandidateSet> SealAsync(BarrierKind kind, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var request = new BarrierRequest(_ports.Committed.Read().Stamp, _tick, kind);
        var drain = await _ports.Borrow.CloseAndDrainAsync(request, world.CreateBorrowedDrainDeadline()).ConfigureAwait(false);
        if (drain != BorrowDrainStatus.Drained)
        {
            token.ThrowIfCancellationRequested();
            throw WorldFailure($"Terrain borrow drain failed ({drain}).");
        }
        return _ports.Candidates.SealCandidates(request).Candidates ??
            throw WorldFailure($"Unable to seal {kind} candidates.");
    }

    private InvalidOperationException WorldFailure(string message) =>
        RendererClosedException.ForWorld(world.State.Read().Conditions, message);

    private BarrierOutcome Finish(CandidateSet candidates, PreparedBarrierPublication? prepared = null)
    {
        var pending = world.State.Read().PendingFaultGeneration;
        prepared ??= _ports.Preparation.TryPrepare(new BarrierPublicationDraft(candidates,
            _ports.Committed.Read().Root, pending, [])).Publication
            ?? throw WorldFailure("Could not prepare the empty terrain barrier.");
        var result = _ports.Finalization.TryFinalize(prepared);
        if (result.Stamp is not { } stamp)
            throw WorldFailure($"Terrain barrier failed ({result.Status}).");
        if (stamp.Kind == BarrierKind.CommitResults &&
            _ports.Observer.TryPublish(new ObserverPublicationDraft(stamp, pending, new ExplorationObserver(stamp.World))) != ObserverPublication.Published)
            throw WorldFailure("Could not publish the terrain observer.");
        return result;
    }

    private VolumeCamera Camera(VolumeViewIdentity view, PlanetVector foot, PlanetVector heading,
        (ulong Tick, double Fraction)? interpolation = null)
    {
        var (direction, up) = WalkingView(foot, heading);
        var eye = WalkingEye(foot);
        var actualClock = interpolation ?? (_environmentTick, 0d);
        var (tick, fraction) = _previewTime is { } preview ? (preview, 0d) : actualClock;
        var camera = ApplyNearEnvironment(new(view, eye, direction, up, _fieldOfView, 0.08f, NearViewFarPlane, Vector4.One, Sky),
            tick, fraction, actualClock);
        return camera with { Rain = VisibleRain(camera, actualClock), Water = VisibleWater(camera, actualClock) };
    }

    private (Vector3 Direction, Vector3 Up) WalkingView(PlanetVector foot, PlanetVector heading)
    {
        var up = Vector3.Normalize(new((float)foot.X, (float)foot.Y, (float)foot.Z));
        var tangent = new Vector3((float)heading.X, (float)heading.Y, (float)heading.Z);
        tangent = Vector3.Normalize(tangent - up * Vector3.Dot(up, tangent));
        var direction = MathF.Cos(_yaw) * tangent + MathF.Sin(_yaw) * Vector3.Cross(tangent, up);
        return (MathF.Cos(_pitch) * direction + MathF.Sin(_pitch) * up, up);
    }

    private PlanetVector ReadLookDirection(PlanetWalkState state)
    {
        var (direction, _) = WalkingView(state.Position, state.Heading);
        return new(direction.X, direction.Y, direction.Z);
    }

    private static PlanetVector WalkingEye(PlanetVector foot) => Add(foot, Scale(Unit(foot), 1.65));

    private static PlanetVector FlightEye(PlanetVector position) => Add(position, Scale(Unit(position), 2.6));

    private ReferenceAtmosphere? Atmosphere(PlanetVector position, ulong tick, double fraction = 0) =>
        _weather is { } regional
            ? ReferenceWeatherStatus.Apply(ReferenceCloudWeather.EvaluateAtmosphere(regional, position, tick, fraction,
                orbitDemo ? OrbitDemoPreset.SunDirection(tick, fraction) : null), _testFog, Length(position) - Descriptor.RadiusMeters,
                _testFog == true ? GroundHeight(position) : 0)
            : null;

    // The landform also varies with height, so it is read at the camera. That is exact on the ground.
    private double GroundHeight(PlanetVector position) => planet.Field.SampleLandform(
        Descriptor.SampleAt(position).Vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;

    private string? WeatherStatus(PlanetVector foot)
    {
        var tick = _previewTime ?? _environmentTick;
        return Atmosphere(WalkingEye(foot), tick) is { } weather
            ? ReferenceWeatherStatus.Describe(weather, _testFog, tick) : null;
    }

    private VolumeCamera ApplyNearEnvironment(VolumeCamera camera, ulong tick, double fraction,
        (ulong Tick, double Fraction)? auroraClock = null)
    {
        var weather = Atmosphere(camera.Position, tick, fraction);
        // Presentation-only sun/night overrides never replace the saved Aurora clock.
        var actualClock = auroraClock ?? (_previewTime.HasValue ? (_environmentTick, 0d) : (tick, fraction));
        return ApplySunlight(ApplySky(ApplyAtmosphere(camera, weather), tick, fraction, weather, actualClock), tick, fraction);
    }

    private readonly CaveSky _caveSky = new();

    /// <summary>Runs once for each committed tick of a cave world.</summary>
    private void ObserveCaveSky(VolumeStreamingCoordinator terrain, PlanetVector foot)
    {
        if (cave is null || !ReferenceSunlight.Enabled)
            return;
        var eye = WalkingEye(foot);
        var depth = cave.Depth(eye);
        using var lease = terrain.TryRead();
        if (lease is null)
            return;
        var buildings = Obstacles(ReadInventory()?.Construction);
        _caveSky.Update(lease, eye, depth, buildings is null ? null :
            (origin, direction, range) => buildings.Raycast(origin, direction, range) is not null);
    }

    private VolumeCamera ApplySunlight(VolumeCamera camera, ulong tick, double fraction) =>
        cave is not null && ReferenceSunlight.Enabled ? CaveLight.Apply(camera, _caveSky.LightDepth(cave.Depth(camera.Position))) :
        _weather is null ? camera : ReferenceSunlight.Enabled
            ? ReferenceSunlight.Apply(camera, tick, fraction, orbitDemo, propShadows: volumeAurora?.PreviewPropShadows == true,
                Descriptor.RadiusMeters)
            : orbitDemo ? camera : VolumeTreeMaterialPreview.ApplyLighting(camera, tick, fraction, volumeAurora);

    private VolumeCamera ApplySky(VolumeCamera camera, ulong tick, double fraction, ReferenceAtmosphere? weather,
        (ulong Tick, double Fraction)? auroraClock = null)
    {
        if (!RenderSkyEnabled) return camera;
        var sky = ReferenceSky.Create(camera.Position, camera.Forward, camera.Up, camera.FieldOfView,
            Descriptor.Seed, tick, fraction, weather?.FogOpacity ?? 0,
            orbitDemo ? OrbitDemoPreset.SunDirection(tick, fraction) : null, orbitDemo, Descriptor.RadiusMeters,
            reference?.AirScale);
        if (volumeAurora is not null)
        {
            sky = VolumeAuroraProfile.SelectBackground(sky, tick, fraction, orbitDemo);
            var actualClock = auroraClock ?? (tick, fraction);
            var weatherPosition = WeatherPosition(camera.Position, _flightPad);
            sky = VolumeAuroraProfile.Apply(sky, Descriptor.Seed, actualClock.Item1, actualClock.Item2, volumeAurora);
            // Reuse the current canonical weather footprint and actual saved clock. The engine alone
            // decides whether this below-layer sky request has current terrain/actor coverage.
            if (volumeAurora.PreviewClouds && _opticalWeather is not null &&
                VolumeCloudProfile.TryNormalizePresentationClock(actualClock.Item1, actualClock.Item2,
                    out var cloudTick, out var cloudFraction) &&
                Math.Abs(camera.Position.X) <= 2d * sky.PlanetRadiusMeters &&
                Math.Abs(camera.Position.Y) <= 2d * sky.PlanetRadiusMeters &&
                Math.Abs(camera.Position.Z) <= 2d * sky.PlanetRadiusMeters &&
                (camera.Position.X != 0 || camera.Position.Y != 0 || camera.Position.Z != 0) &&
                VolumeCloudProfile.TryApply(sky, Descriptor.Seed, cloudTick, cloudFraction,
                    (float)ReferenceCloudWeather.EvaluateCloudiness(_opticalWeather, weatherPosition, cloudTick, cloudFraction),
                    _opticalWeather.EvaluateCloudBiome(weatherPosition),
                    volumeAurora, out var cloudSky))
                sky = cloudSky;
            if (volumeAurora.PreviewGroundFog && _opticalWeather is not null &&
                VolumeGroundFogProfile.TryApply(sky, weatherPosition, actualClock.Item1, actualClock.Item2, _opticalWeather,
                    out var fogSky, fogOverride: _testFog, orbitDemo))
                sky = fogSky;
        }
        return camera with { Sky = sky };
    }

    /// <summary>The place whose weather the sky shows. One recipe covers every visible cloud, and an orbit crosses a weather
    /// region within a few frames. A flight therefore keeps the weather above its landing pad.</summary>
    internal static PlanetVector WeatherPosition(PlanetVector eye, PlanetVector? flightPad) =>
        flightPad is { } pad ? Scale(Unit(pad), Length(eye)) : eye;

    private static VolumeCamera ApplyAtmosphere(VolumeCamera camera, ReferenceAtmosphere? weather)
    {
        if (weather is not { } atmosphere)
            return camera;
        return camera with
        {
            Tint = atmosphere.Tint,
            ClearColor = atmosphere.Sky,
            Fog = new(new(atmosphere.Sky.X, atmosphere.Sky.Y, atmosphere.Sky.Z),
                atmosphere.FogStart, atmosphere.FogEnd, atmosphere.FogOpacity),
        };
    }

    private async Task MeasureAtmosphereAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        PlanetWalkState state, CancellationToken token)
    {
        state = await CommitInitialSmokePoseAsync(terrain, state, token).ConfigureAwait(false);
        var camera = Camera(terrain.View, state.Position, state.Heading) with
        {
            Fog = null, Tint = Vector4.One, ClearColor = Sky, Sky = null,
        };
        var generation = _published.Generation;
        var height = Descriptor.RadiusMeters;
        var timestampPairs = Environment.GetEnvironmentVariable("WYU_PACKAGE_E_TIMESTAMP_PAIRS") == "1";
        foreach (var phase in new[] { "clear", "dense", "boundary" })
        {
            var start = Stopwatch.GetTimestamp();
            var firstSequence = _sequence + 1;
            var count = timestampPairs ? 1056 : 420;
            for (var frame = 0; frame < count; frame++)
            {
                var sample = timestampPairs ? frame / 2 : frame;
                var point = phase switch
                {
                    "clear" => new PlanetVector(0, height + 72, 0),
                    "dense" => new PlanetVector(128, height - 128, -128),
                    _ => new PlanetVector(128 + (sample % 41 - 20) * 0.25, height - 128, -128),
                };
                var tick = phase == "dense" ? 60UL : ReferenceWeather.InitialTick + (ulong)sample;
                // The regional clock itself: at these ticks it is known to be clear or dense.
                var atmosphere = _weather?.Evaluate(point, tick);
                if (timestampPairs && ((frame / 44 + frame % 44) & 1) == 0)
                    atmosphere = null;
                var begin = await BeginAsync(token).ConfigureAwait(false);
                terrain.BeginTick(begin);
                Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
                var sequence = ++_sequence;
                RequireFrame(renderer.TrySubmitVolumeCamera(generation, sequence, ApplyAtmosphere(camera, atmosphere)));
                await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence, token).ConfigureAwait(false);
                Drain(terrain);
            }
            using var published = terrain.TryRead();
            if (published?.Info.Generation != generation || published.Info.TerrainRevision != _published.TerrainRevision)
                throw new InvalidOperationException("Weather-only frames changed the published terrain.");
            Console.WriteLine(FormattableString.Invariant(
                $"PACKAGE E WINDOW {Environment.ProcessId} {phase} {start} {Stopwatch.GetTimestamp()}"));
            if (timestampPairs)
                Console.WriteLine($"PACKAGE E TIMESTAMP PAIRS {phase} {firstSequence} {count}");
        }
    }

    private async Task VerifyWeatherBoundaryAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        PlanetWalkState state, CancellationToken token)
    {
        var point = state.Position with { X = 128 };
        var direction = Unit(point);
        var radius = Descriptor.RadiusMeters;
        var surface = Scale(direction, radius);
        var elevation = 0d;
        for (var pass = 0; pass < 3; pass++)
        {
            elevation = planet.Field.SampleLandform(Descriptor.SampleAt(surface).Vertex).Elevation /
                (double)PlanetDensityField.UnitsPerCell;
            surface = Scale(direction, radius + elevation);
        }
        point = Scale(direction, radius + elevation) with { X = 128 };
        await LoadAsync(terrain, renderer, point, state.Heading, PlanetLocalFrame.Create(point), token).ConfigureAwait(false);
        var publication = _published;
        var start = point with { X = 127.75 };
        var up = Unit(start);
        using (var collision = terrain.TryRead() ?? throw new InvalidOperationException("Missing region walk collision."))
        {
            var hits = new VolumeRayHit[4];
            var ray = collision.Raycast(Add(start, Scale(up, 6)), Add(start, Scale(up, -6)), hits);
            if (ray.Status != VolumeQueryStatus.Contact || ray.Count != 1)
                throw new InvalidOperationException($"Region walk start has no unique surface ({ray.Status}).");
            start = Add(hits[0].Position, Scale(up, 0.35));
        }
        var walker = state with { Position = start, Heading = East, Velocity = default };
        var firstEye = WalkingEye(walker.Position).X;
        var originalTick = _environmentTick;
        for (var step = 0; step < 60 && WalkingEye(walker.Position).X <= 128; step++)
        {
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            var movement = terrain.TryPlanMovement(walker, 1, 0, out var status)
                ?? throw new InvalidOperationException($"Region walk held ({status}).");
            var commit = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = terrain.TryPrepareMovement(movement, commit, [])
                ?? throw new InvalidOperationException("Region walk could not prepare.");
            if (Finish(commit, prepared).Status != BarrierStatus.Committed)
                throw new InvalidOperationException("Region walk could not commit.");
            walker = movement.Result.State;
            _environmentTick = checked(_environmentTick + 1);
            var sequence = ++_sequence;
            RequireFrame(renderer.TrySubmitVolumeCamera(publication.Generation, sequence,
                Camera(terrain.View, walker.Position, walker.Heading)));
            await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence, token).ConfigureAwait(false);
            Drain(terrain);
        }
        if (firstEye >= 128 || WalkingEye(walker.Position).X <= 128)
            throw new InvalidOperationException("The simulated walk did not cross the weather boundary.");
        Console.WriteLine(FormattableString.Invariant(
            $"PACKAGE E WALK seed={Descriptor.Seed} x={firstEye:R}->{WalkingEye(walker.Position).X:R} steps={_environmentTick - originalTick}"));
        var center = Camera(terrain.View, point, state.Heading);
        var eye = center.Position with { X = 128 };
        var expected = Atmosphere(eye, _environmentTick);
        foreach (var offset in new[] { -0.0001, 0, 0.0001 })
        {
            var position = eye with { X = eye.X + offset };
            var weather = Atmosphere(position, _environmentTick);
            if (weather is not { } value || expected is not { } target ||
                Math.Abs(value.FogStart - target.FogStart) > 0.0001 ||
                Math.Abs(value.FogOpacity - target.FogOpacity) > 0.0001)
                throw new InvalidOperationException("Weather jumped at the region boundary.");
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var sequence = ++_sequence;
            RequireFrame(renderer.TrySubmitVolumeCamera(publication.Generation, sequence,
                ApplyNearEnvironment(center with { Position = position }, _environmentTick, 0)));
            await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence, token).ConfigureAwait(false);
            Drain(terrain);
        }
        using (var read = terrain.TryRead())
            if (read?.Info != publication)
                throw new InvalidOperationException("Region weather changed the terrain publication.");
        Console.WriteLine("PASS: Package E region boundary presented continuously at x=128.");
    }

    private static ulong ReadEnvironmentTick(VolumeCheckpoint? checkpoint)
    {
        if (checkpoint is not null && InventoryCheckpoint.Read(checkpoint, out _, out _, out var tick) == SaveGameValidation.Valid)
            return tick;
        return ReferenceWeather.InitialTick;
    }

    private void WriteCheckpoint(string label, PlanetWalkState state) =>
        Console.WriteLine(FormattableString.Invariant(
            $"WP11 {label} seed={Descriptor.Seed} tick={_tick} foot={state.Position.X:F5},{state.Position.Y:F5},{state.Position.Z:F5} revision={_published.TerrainRevision} origin={_published.View.Frame.Revision} environment={_environmentTick}"));

    private int Drain(VolumeStreamingCoordinator terrain)
    {
        var trace = _consoleTelemetry is { IsTracing: true } active ? active : null;
        var count = 0;
        while (terrain.TryReadEvent(out var entry))
        {
            if (_consoleTelemetry is not null && entry.Kind != VolumeEventKind.MovementCommit)
                RecordStreamEvidence(terrain, entry);
            trace?.RecordTerrainEvent(entry.Kind);
            count++;
        }
        return count;
    }

    private static async Task WaitForNativeTerrainAsync(D3D12Renderer renderer, ulong generation,
        CancellationToken token, R09ReadinessObserver? observer = null, Func<bool>? abandoned = null)
    {
        try
        {
            Func<bool> ready = () => renderer.IsVolumeTerrainReady(generation) || abandoned?.Invoke() == true;
            // The notification only wakes this operation. The original generation-bound predicate
            // remains authoritative, and the unchanged health tick/30s budget cover stale wakes.
            await FlightPresentationWait.WaitAsync(
                cancellation => renderer.WaitForVolumeTerrainReadyAsync(generation, cancellation).AsTask(),
                observer is null ? ready : () => observer.Check(ready),
                () => RequireHealthyRenderer(renderer.Read()), static () => false, token,
                observeWait: observer is null ? null : phase => observer.RecordLive(phase switch
                {
                    RendererReadinessWaitPhase.Requested => R09ObserverPhase.ReadinessWaitRequested,
                    RendererReadinessWaitPhase.NotificationResumed => R09ObserverPhase.ReadinessNotificationResumed,
                    RendererReadinessWaitPhase.HealthTickResumed => R09ObserverPhase.ReadinessTickResumed,
                    _ => throw new InvalidOperationException("Unknown renderer readiness wait phase.")
                }), timeoutReady: observer is null ? null : () => observer.Check(ready, timeoutCheck: true))
                .ConfigureAwait(false);
        }
        catch (Exception error)
        {
            observer?.RecordLive(error is OperationCanceledException ? R09ObserverPhase.Cancelled : R09ObserverPhase.Faulted);
            throw;
        }
    }

    private async Task WaitForPresentationAsync(D3D12Renderer renderer, ulong sequence,
        bool pauseWhileMinimized, R09PresentationWait? r09Presentation, CancellationToken token)
    {
        try
        {
            await FlightPresentationWait.WaitForSequenceAsync(sequence,
                (expected, cancellation) => renderer.WaitForPresentedAsync(expected, cancellation).AsTask(),
                expected => renderer.Read().LastPresentedSequence >= expected,
                () =>
                {
                    var state = renderer.Read();
                    if (state.Lifecycle == RendererLifecycle.Stopping &&
                        r09Presentation is { Path: VolumeWorkClass.Movement } stopping)
                        WriteR09PresentationWaitFailure(stopping, renderer, state);
                    RequireHealthyRenderer(state);
                }, () => window.Read().Phase == HostWindowPhase.Minimized, pauseWhileMinimized, token)
                .ConfigureAwait(false);
        }
        catch (Exception error) when (error is OperationCanceledException or TimeoutException)
        {
            if (r09Presentation is { } presentation)
                WriteR09PresentationWaitFailure(presentation, renderer);
            throw;
        }
    }

    private async Task WaitAsync(D3D12Renderer renderer, Func<bool> ready, CancellationToken token,
        bool pauseWhileMinimized = false, R09PresentationWait? r09Presentation = null,
        R09ReadinessObserver? observer = null)
    {
        try
        {
            var remaining = TimeSpan.FromSeconds(30);
            while (!(observer is null ? ready() : observer.Check(ready)))
            {
                var state = renderer.Read();
                if (state.Lifecycle == RendererLifecycle.Stopping &&
                    r09Presentation is { Path: VolumeWorkClass.Movement } stopping)
                    WriteR09PresentationWaitFailure(stopping, renderer, state);
                RequireHealthyRenderer(state);
                var started = Stopwatch.GetTimestamp();
                var paused = pauseWhileMinimized && window.Read().Phase == HostWindowPhase.Minimized;
                observer?.RecordLive(R09ObserverPhase.DelayRequested);
                await Task.Delay(8, token).ConfigureAwait(false);
                observer?.RecordLive(R09ObserverPhase.DelayResumed);
                if (!paused)
                    remaining -= Stopwatch.GetElapsedTime(started);
                if (remaining <= TimeSpan.Zero && !(observer is null ? ready() : observer.Check(ready, timeoutCheck: true)))
                    throw new TimeoutException("Timed out waiting for terrain presentation or GPU preparation.");
            }
        }
        catch (Exception error)
        {
            observer?.RecordLive(error is OperationCanceledException ? R09ObserverPhase.Cancelled : R09ObserverPhase.Faulted);
            if (r09Presentation is { } presentation && error is (OperationCanceledException or TimeoutException))
                WriteR09PresentationWaitFailure(presentation, renderer);
            throw;
        }
    }

    private static RendererSnapshot ReadHealthyRenderer(D3D12Renderer renderer) => RequireHealthyRenderer(renderer.Read());

    internal static RendererSnapshot RequireHealthyRenderer(RendererSnapshot state)
    {
        if (state is { FirstFault: null, FirstCleanupFault: null, Lifecycle: RendererLifecycle.Stopping or RendererLifecycle.Stopped })
            throw new RendererClosedException($"Terrain renderer closed ({state}).");
        if (state.FirstFault is not null || state.Lifecycle != RendererLifecycle.Running)
            throw new InvalidOperationException($"Terrain renderer failed ({state}).");
        return state;
    }

    private static void RequireFrame(RenderSubmissionResult result)
    {
        if (result == RenderSubmissionResult.Closed)
            throw new RendererClosedException("Terrain frame rejected (Closed).");
        if (result is not (RenderSubmissionResult.Accepted or RenderSubmissionResult.Replaced))
            throw new InvalidOperationException($"Terrain frame rejected ({result}).");
    }

    private void RequireMesh(MeshReplacementSubmissionResult result)
    {
        if (result == MeshReplacementSubmissionResult.Closed)
            throw new RendererClosedException("Terrain mesh rejected (Closed).");
        if (result != MeshReplacementSubmissionResult.Accepted)
            throw WorldFailure($"Terrain mesh rejected ({result}).");
    }

    private sealed record ExplorationObserver(WorldId World) : IWorldObserverState;

    // The first sunrise after a new world starts, on the face where walking begins.
    private const ulong SunriseTick = 36_000;
    private static readonly string[] WeatherTestActions =
        ["Daylight", "Night", "Clear weather", "Dense fog", "Regional weather", "Dawn"];
    private static readonly string[] OrbitTestActions =
        ["Sunset", "Night", "Clear weather", "Dense fog", "Regional weather"];
    private static readonly string[] CaveTestActions = ["Grant 16 Ember ore"];

    private async Task HandleTestMenuAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer, PlanetWalkState state,
        InputSnapshot input, CancellationToken token)
    {
        if (PrototypeMenu.Pressed(input, InputControl.Escape))
        {
            _testMenu = false;
            if (overlay is not null)
                overlay.Menu = null;
            return;
        }

        // Build the list only while the menu is open. Profiles expose the features their live paths support.
        var actions = (_weather is not null, cave is not null) switch
        {
            (true, _) => orbitDemo ? OrbitTestActions : WeatherTestActions,
            (_, true) => CaveTestActions,
            _ => Array.Empty<string>(),
        };
        if (actions.Length > 0)
        {
            if (PrototypeMenu.Pressed(input, InputControl.Up))
                _testAction = (_testAction + actions.Length - 1) % actions.Length;
            if (PrototypeMenu.Pressed(input, InputControl.Down))
                _testAction = (_testAction + 1) % actions.Length;
            if (PrototypeMenu.Pressed(input, InputControl.Enter))
            {
                await ApplyTestActionAsync(token).ConfigureAwait(false);
                // The world stands still behind the menu. One new frame shows the chosen light and weather.
                if (_weather is not null)
                    RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, ++_sequence,
                        Camera(terrain.View, state.Position, state.Heading)));
            }
        }

        if (overlay is not null)
        {
            var profileHelp = cave is not null
                ? "Choose Far Horizon for time, weather, vegetation and lighting."
                : HasOre ? "This world has ore and coal in the ground." : "Choose an Ember world for cave mining and ore.";
            var selection = actions.Length == 0 ? "No setup actions available." : $"> {actions[_testAction]}";
            var active = WeatherStatus(state.Position) is { } weather ? $"Now: {weather}" : CurrentNotice;
            overlay.Menu = $"Free Test World | {PlanetName}\n{selection}\n{active}\n{profileHelp}\nUp / Down / Enter | {Keys.Name(GameKey.TestActions)} or Esc to resume";
        }
    }

    private async Task ApplyTestActionAsync(CancellationToken token)
    {
        if (_weather is not null)
        {
            switch (_testAction)
            {
                case 0: _environmentTick = ReferenceWeather.InitialTick; break;
                case 1: _environmentTick = ReferenceWeather.InitialTick + 18_000; break;
                case 2: _testFog = false; break;
                case 3: _testFog = true; break;
                case 4: _testFog = null; break;
                case 5: _environmentTick = SunriseTick; break;
            }
            // A light preview from the console would hide the chosen time of day.
            if (_testAction is 0 or 1 or 5)
                _previewTime = null;
            return;
        }

        if (slot?.ReadOnly != false || ReadInventory() is not { } inventory ||
            InventoryOperations.AcquireOre(inventory.Items, 16) is not { Status: InventoryChangeStatus.Applied } grant)
        {
            Notice("Ore grant unavailable.", severity: HudSeverity.Warning);
            return;
        }

        if (await PublishInventoryAsync(inventory, grant.State, token).ConfigureAwait(false))
            Notice($"Inventory: {CaveOre} ore");
        else
            Notice("Ore grant held.", severity: HudSeverity.Warning);
    }
}
