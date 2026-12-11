using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Platform.Windows;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Optics;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class AuroraReferencePreview
{
    private const float PlanetRadius = 4096;
    private const double FixedStep = 1.0 / 60;

    internal static async Task<int> RunAsync(string[] args)
    {
        try
        {
            var options = Options.Parse(args);
            if (options.Help)
            {
                PrintHelp();
                return 0;
            }
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("This isolated WYU reference preview requires Windows x64 and D3D12.");
            return await RunCoreAsync(options);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Aurora preview failed: {error.Message}");
            return 1;
        }
    }

    private static async Task<int> RunCoreAsync(Options options)
    {
        // Process-local opt-in, set before the render owner constructs its device.
        Environment.SetEnvironmentVariable("GROUNDWORK_OPTICAL_PREVIEW", "1");
        Environment.SetEnvironmentVariable("GROUNDWORK_TWILIGHT_PREVIEW", "1");
        var timing = new RuntimeTimingLimits(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        var quota = new ResourceQuota(1, 8,
            new JobQuota(2, 1, 2, 2, 2, 2, 2, 4096, 4096, 4096),
            new DiagnosticQuota(4, 8192, 12, 32768, 4, 4, 64, 1024));
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, quota));
        using var reservation = budget.TryReserveRuntime(quota)
            ?? throw new InvalidOperationException("The preview runtime reservation was denied.");
        var runtime = RuntimeSafetyAuthority.Create(TimeProvider.System, timing, reservation);
        var context = new EngineModuleContext(TimeProvider.System, timing, runtime.Reporter, runtime.StopControl);
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, input) => { input.Cancel = true; cancellation.Cancel(); };
        await using var window = new WindowsHostModule(
            new WindowsHostOptions("WYU Aurora Fixed Reference (Unqualified) — Space pause / F1 surface / F2 orbit", 960, 540, 128),
            runtime.UiWake, runtime.RuntimeOwnership);
        // The fixed geometry is created/uploaded once. Camera, activity and time never rebuild it.
        var meshes = BuildReferenceGeometry();
        await using var renderer = D3D12Renderer.CreateWithMeshes(window, runtime.RuntimeOwnership, meshes,
            new D3D12DiagnosticsOptions(true, true) { EnableResourceSnapshots = true },
            options.Warp, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(10));
        var camera = new PreviewCamera(options);
        var observedReady = false;
        var simulationTick = options.Tick ?? 0;
        var visual = options.CreateVisual(simulationTick, options.Time);
        var simulationSeconds = visual.SimulationTimeSeconds;
        var paused = options.Paused;
        var activity = visual.Activity;
        var exitCode = 0;
        Console.CancelKeyPress += cancel;
        try
        {
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
            startup.CancelAfter(TimeSpan.FromSeconds(40));
            await window.InitializeAsync(context, startup.Token);
            await window.StartAsync(startup.Token);
            await renderer.InitializeAsync(context, startup.Token);
            await renderer.StartAsync(startup.Token);
            var diagnostics = renderer.ReadDiagnostics();
            Console.WriteLine("WYU packaged Aurora reference preview — fixed fixture, not a loaded Volume world or installed qualification.");
            PrintHelp();
            Console.WriteLine($"Adapter: {diagnostics.Adapter?.Description}; debug={diagnostics.DebugLayerEnabled}; DRED={diagnostics.DredEnabled}.");
            Console.WriteLine($"Seed={options.Seed}; initial simulation seconds={options.Time.ToString("R", CultureInfo.InvariantCulture)}; activity={activity}; quality={options.Quality}.");
            var started = Stopwatch.GetTimestamp();
            var previous = started;
            var lastStatus = started;
            double accumulator = 0;
            ulong sequence = 0;
            ulong droppedCatchupTicks = 0;
            var stop = false;
            using var heartbeat = new PeriodicTimer(TimeSpan.FromSeconds(FixedStep));
            while (!stop && !cancellation.IsCancellationRequested)
            {
                var host = window.Read();
                var renderState = renderer.Read();
                if (host.Phase is HostWindowPhase.Closing or HostWindowPhase.Closed ||
                    renderState.Lifecycle is RendererLifecycle.Stopping or RendererLifecycle.Stopped ||
                    (runtime.State.Read().Conditions & SafetyCondition.TerminalStop) != 0)
                    break;
                if (options.Seconds > 0 && Stopwatch.GetElapsedTime(started).TotalSeconds >= options.Seconds)
                    break;
                var input = window.Capture();
                foreach (var transition in input.Events)
                {
                    if (transition.Kind != InputEventKind.Pressed) continue;
                    switch (transition.Control)
                    {
                        case InputControl.Escape: stop = true; break;
                        case InputControl.Space: paused = !paused; break;
                        case InputControl.R:
                            simulationTick = options.Tick ?? 0;
                            visual = options.CreateVisual(simulationTick, options.Time);
                            simulationSeconds = visual.SimulationTimeSeconds;
                            activity = visual.Activity;
                            break;
                        case InputControl.F1: camera.Surface(visual.Seed, simulationSeconds, activity, options.LatitudeSine); break;
                        case InputControl.F2: camera.Orbit(); break;
                        case InputControl.LeftBracket when options.Tick is null: activity = Math.Clamp(activity - .05f, 0, 1); break;
                        case InputControl.RightBracket when options.Tick is null: activity = Math.Clamp(activity + .05f, 0, 1); break;
                    }
                }
                if (stop) break;
                var now = Stopwatch.GetTimestamp();
                accumulator += Math.Min(Stopwatch.GetElapsedTime(previous, now).TotalSeconds, .25);
                previous = now;
                var steps = 0;
                while (accumulator >= FixedStep && steps < 8)
                {
                    AdvanceClock(options, paused, ref simulationTick, ref simulationSeconds);
                    camera.Step(input, (float)FixedStep);
                    accumulator -= FixedStep;
                    steps++;
                }
                // Bound catch-up work. This source preview slows rather than inventing elapsed simulation ticks.
                if (accumulator >= FixedStep)
                {
                    droppedCatchupTicks += (ulong)(accumulator / FixedStep);
                    accumulator %= FixedStep;
                }
                visual = options.CreateVisual(simulationTick, simulationSeconds, options.Tick is null ? activity : null);
                activity = visual.Activity;
                simulationSeconds = visual.SimulationTimeSeconds;
                if (renderState.Surface == RenderSurfaceState.Drawable)
                {
                    camera.GetView(out var eye, out var forward, out var up, out var fieldOfView);
                    var scene = new RenderScene(Matrix4x4.Identity, Vector4.One,
                        Matrix4x4.CreateLookTo(eye, forward, up), fieldOfView, .5f, PlanetRadius * 32);
                    var sky = CreateSky(options, visual, eye, forward, up, fieldOfView);
                    var result = renderer.TrySubmit(new RenderFrame(++sequence, new(0, 0, 0, 1), scene) { Sky = sky });
                    if (renderer.TryReadResourceDiagnostics(out var submitted)) observedReady |= IsReady(submitted);
                    if (result is RenderSubmissionResult.InvalidFrame or RenderSubmissionResult.StaleSequence)
                        throw new InvalidOperationException($"The preview generated an invalid submission: {result}.");
                }
                if (Stopwatch.GetElapsedTime(lastStatus).TotalSeconds >= 1)
                {
                    lastStatus = Stopwatch.GetTimestamp();
                    var actual = "actual status not yet published";
                    if (renderer.TryReadResourceDiagnostics(out var snapshot))
                    {
                        observedReady |= IsReady(snapshot);
                        actual = $"actual={snapshot.OpticalStatus}, submitted frame={snapshot.FrameSequence}, fence={snapshot.DrawFence}";
                    }
                    Console.WriteLine($"t={simulationSeconds:F3}s paused={paused} view={camera.Mode} altitude={camera.Altitude:F1}m activity={activity:F2} recipe={AuroraSchedule.RecipeId} phase={visual.Phase} tick={simulationTick}; {actual}; presented={renderer.Read().LastPresentedSequence}; dropped catch-up ticks={droppedCatchupTicks}.");
                }
                if (!await heartbeat.WaitForNextTickAsync(cancellation.Token)) break;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Ctrl+C still follows the same ordered stop and native cleanup.
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
            if (renderer.TryReadResourceDiagnostics(out var finalSnapshot)) observedReady |= IsReady(finalSnapshot);
            runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try { await renderer.StopAsync(cleanup.Token); }
            catch (Exception error) { Console.Error.WriteLine($"Renderer stop failed: {error.Message}"); exitCode = 1; }
            try { await window.StopAsync(cleanup.Token); }
            catch (Exception error) { Console.Error.WriteLine($"Window stop failed: {error.Message}"); exitCode = 1; }
            var settlement = runtime.SettleStop();
            var state = renderer.Read();
            var diagnostics = renderer.ReadDiagnostics();
            Console.WriteLine($"Stop: settlement={settlement}; fault={state.FirstFault}; incomplete={state.IncompleteCleanup}; device removal={diagnostics.DeviceRemoval}.");
            if (diagnostics.DebugMessages is { } messages)
            {
                Console.WriteLine($"Debug: warnings={messages.Warnings}, errors={messages.Errors}, corruption={messages.Corruption}, live child objects={messages.LiveChildObjects}, report HRESULT={messages.LiveObjectReportResult}.");
                foreach (var detail in messages.Details) Console.WriteLine($"Debug detail: {detail}");
                if (messages.Warnings != 0 || messages.Errors != 0 || messages.Corruption != 0 || messages.LiveChildObjects is > 0)
                    exitCode = 1;
            }
            if (settlement != ShutdownSettlement.Released || state.FirstFault is not null ||
                state.IncompleteCleanup || diagnostics.DeviceRemoval is not null || window.Failure is not null)
                exitCode = 1;
        }
        if (!observedReady || renderer.Read().LastPresentedSequence == 0)
        {
            Console.Error.WriteLine("The reference preview did not observe actual optical Ready; no optical success is credited.");
            exitCode = 1;
        }
        return exitCode;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Space pause/resume; F1 surface; F2 orbit; arrows turn; PageUp/PageDown continuous altitude; [/] activity; R reset time; Esc close.");
        Console.WriteLine("Arguments: --seed <ulong> --time <seconds> --activity <0..1> OR --tick <ulong> [--solar-altitude-sine <-1..1>]; --latitude-sine <-.95...95>; --quality <64|128> --seconds <1..3600> --paused --orbit --warp --help.");
        Console.WriteLine("This WYU reference fixture consumes the pinned engine package. It does not open/save a Volume world or authorize storms, hazards, current-world coverage or installed qualification.");
    }

    private static RenderMeshPair BuildReferenceGeometry()
    {
        const int latitudeBands = 64, longitudeBands = 128;
        var positions = new Vector3[(latitudeBands + 1) * (longitudeBands + 1)];
        var colours = new uint[positions.Length];
        var indices = new uint[latitudeBands * longitudeBands * 6];
        for (var latitude = 0; latitude <= latitudeBands; latitude++)
        for (var longitude = 0; longitude <= longitudeBands; longitude++)
        {
            var angle = -MathF.PI / 2 + MathF.PI * latitude / latitudeBands;
            var around = MathF.Tau * longitude / longitudeBands;
            var index = latitude * (longitudeBands + 1) + longitude;
            positions[index] = PlanetRadius * new Vector3(MathF.Cos(angle) * MathF.Cos(around),
                MathF.Sin(angle), MathF.Cos(angle) * MathF.Sin(around));
            var land = MathF.Sin(around * 5 + MathF.Sin(angle * 7)) + .5f * MathF.Sin(around * 11 - angle * 9) > .3f;
            colours[index] = land ? 0xff0a140cu : 0xff140c08u;
        }
        var next = 0;
        for (var latitude = 0; latitude < latitudeBands; latitude++)
        for (var longitude = 0; longitude < longitudeBands; longitude++)
        {
            var first = (uint)(latitude * (longitudeBands + 1) + longitude);
            var second = first + longitudeBands + 1u;
            indices[next++] = first; indices[next++] = second; indices[next++] = first + 1;
            indices[next++] = first + 1; indices[next++] = second; indices[next++] = second + 1;
        }
        var planet = RenderMesh.Create(positions, indices, colours);
        // A fixed near-surface opaque column makes foreground clipping visible without streaming.
        var observer = new Vector3(MathF.Sqrt(1 - .7326f * .7326f), .7326f, 0);
        var north = Vector3.Normalize(Vector3.UnitY - observer * observer.Y);
        var east = Vector3.Normalize(Vector3.Cross(observer, north));
        Vector3[] column = [-north * 8 - observer * 40 - east * 8, north * 8 - observer * 40 - east * 8,
            north * 8 + observer * 40 - east * 8, -north * 8 + observer * 40 - east * 8,
            -north * 8 - observer * 40 + east * 8, north * 8 - observer * 40 + east * 8,
            north * 8 + observer * 40 + east * 8, -north * 8 + observer * 40 + east * 8];
        uint[] faces = [0, 1, 2, 0, 2, 3, 5, 4, 7, 5, 7, 6, 4, 0, 3, 4, 3, 7,
            1, 5, 6, 1, 6, 2, 3, 2, 6, 3, 6, 7, 4, 5, 1, 4, 1, 0];
        var occluder = RenderMesh.Create(column, faces,
            [0xff252525u, 0xff252525u, 0xff252525u, 0xff252525u, 0xff252525u, 0xff252525u, 0xff252525u, 0xff252525u]);
        var point = Vector3.Normalize(observer * PlanetRadius + north * 90 + east * 25) * (PlanetRadius + 40);
        return new(new(planet, Vector3.Zero), new(occluder, point));
    }

    private sealed class PreviewCamera
    {
        private float _latitude;
        private float _yaw;
        private float _pitch;
        internal float Altitude { get; private set; }
        internal string Mode { get; private set; } = "surface";

        internal PreviewCamera(Options options)
        {
            var visual = options.CreateVisual(options.Tick ?? 0, options.Time);
            Surface(visual.Seed, visual.SimulationTimeSeconds, visual.Activity, options.LatitudeSine);
            if (options.Orbit) Orbit();
        }

        internal void Surface(uint seed, double time, float activity, float? latitudeSine)
        {
            // One bounded CPU reference query at preset selection locates this recipe's actual seeded oval.
            var recipe = new RenderAurora(Quaternion.Identity, time, seed, MathF.Max(activity, .1f), 64, 96, 4);
            var maximum = -1f;
            var selected = .77f;
            for (var sample = 0; sample <= 512; sample++)
            {
                var latitude = .6f + .3f * sample / 512;
                var point = new Vector3(MathF.Sqrt(1 - latitude * latitude), latitude, 0) * (PlanetRadius + 100);
                if (AuroraField.TrySample(recipe, PlanetRadius, point, out var medium) && medium.SourceRadiancePerMeter.Y > maximum)
                { maximum = medium.SourceRadiancePerMeter.Y; selected = latitude; }
            }
            _latitude = latitudeSine ?? selected - .035f;
            _yaw = 0;
            _pitch = .38f;
            Altitude = 8;
            Mode = "surface";
        }

        internal void Orbit()
        {
            Altitude = PlanetRadius * 1.35f;
            _yaw = 0;
            _pitch = -1.5f;
            Mode = "orbit";
        }

        internal void Step(InputSnapshot input, float seconds)
        {
            if (input.HeldControls.Contains(InputControl.Left)) _yaw -= seconds * .7f;
            if (input.HeldControls.Contains(InputControl.Right)) _yaw += seconds * .7f;
            if (input.HeldControls.Contains(InputControl.Up)) _pitch += seconds * .6f;
            if (input.HeldControls.Contains(InputControl.Down)) _pitch -= seconds * .6f;
            _yaw = MathF.IEEERemainder(_yaw, MathF.Tau);
            _pitch = Math.Clamp(_pitch, -1.55f, 1.55f);
            var speed = MathF.Max(60, 120 + Altitude * .7f);
            if (input.HeldControls.Contains(InputControl.PageUp)) Altitude += speed * seconds;
            if (input.HeldControls.Contains(InputControl.PageDown)) Altitude -= speed * seconds;
            Altitude = Math.Clamp(Altitude, 8, PlanetRadius * 8);
        }

        internal void GetView(out Vector3 eye, out Vector3 forward, out Vector3 up, out float fieldOfView)
        {
            var radial = new Vector3(MathF.Sqrt(1 - _latitude * _latitude), _latitude, 0);
            var north = Vector3.Normalize(Vector3.UnitY - radial * _latitude);
            var east = Vector3.Normalize(Vector3.Cross(radial, north));
            var horizontal = north * MathF.Cos(_yaw) + east * MathF.Sin(_yaw);
            eye = radial * (PlanetRadius + Altitude);
            forward = Vector3.Normalize(horizontal * MathF.Cos(_pitch) + radial * MathF.Sin(_pitch));
            up = Vector3.Normalize(radial - forward * Vector3.Dot(radial, forward));
            fieldOfView = Mode == "orbit" ? 1.25f : 1;
        }
    }

}
