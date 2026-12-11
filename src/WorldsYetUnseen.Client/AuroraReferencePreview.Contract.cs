using System.Globalization;
using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Optics;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class AuroraReferencePreview
{
    private static void AdvanceClock(Options options, bool paused, ref ulong tick, ref double seconds)
    {
        if (paused) return;
        if (options.Tick.HasValue)
        {
            // An exhausted diagnostic clock holds rather than wrapping into a different event day.
            if (tick != ulong.MaxValue) tick++;
        }
        else seconds = (seconds + FixedStep) % AuroraSchedule.AnimationPeriodSeconds;
    }

    private static bool IsReady(in D3D12ResourceSnapshot snapshot) =>
        snapshot.OpticalStatus == D3D12OpticalStatus.Ready && snapshot.FrameSequence != 0 && snapshot.DrawFence != 0;

    private static RenderSky CreateSky(Options options, AuroraVisualState visual, Vector3 eye,
        Vector3 forward, Vector3 up, float fieldOfView)
    {
        var radial = Vector3.Normalize(eye);
        var east = Vector3.Normalize(Vector3.Cross(radial, Vector3.UnitZ));
        var sine = options.SolarAltitudeSine;
        var sun = Vector3.Normalize(radial * sine + east * MathF.Sqrt(MathF.Max(0, 1 - sine * sine)));
        return new(eye, forward, up, fieldOfView, PlanetRadius, PlanetRadius + 344,
            64, 32, Vector3.Zero, Vector3.Zero,
            new Vector3(.00025f, .0005f, .001f), new Vector3(.0001f), sun, 0, .01f, visual.Seed)
        {
            Celestial = new(Quaternion.Identity, 2, .3f),
            Aurora = new(Quaternion.Identity, visual.SimulationTimeSeconds, visual.Seed, visual.Activity, 64, 96, 4),
            // This renderer owns only the complete fixed reference geometry built here.
            // It is never a coverage assertion for a loaded Volume/planet/session world.
            Optical = new(1, options.Quality) { ReferenceBody = true, SceneOrigin = new PropPoint(0, 0, 0) },
        };
    }

    private sealed record Options(ulong Seed, double Time, float Activity, RenderOpticalQuality Quality,
        double Seconds, bool Paused, bool Warp, bool Orbit, bool Help, ulong? Tick, float SolarAltitudeSine, float? LatitudeSine)
    {
        internal AuroraVisualState CreateVisual(ulong tick, double seconds, float? explicitActivity = null) =>
            Tick.HasValue ? AuroraSchedule.Evaluate(Seed, tick, 0, SolarAltitudeSine) :
                AuroraSchedule.CreatePreview(Seed, seconds, explicitActivity ?? Activity);

        internal static Options Parse(string[] args)
        {
            ulong seed = 7;
            double time = 0, seconds = 0;
            float activity = 1, solarAltitude = -1;
            float? latitude = null;
            ulong? tick = null;
            var quality = RenderOpticalQuality.FullResolution128;
            var paused = false;
            var warp = false;
            var help = false;
            var orbit = false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < args.Length; index++)
            {
                var option = args[index];
                if (!seen.Add(option)) throw new ArgumentException($"Duplicate argument {option}.");
                if (option == "--paused") { paused = true; continue; }
                if (option == "--warp") { warp = true; continue; }
                if (option == "--orbit") { orbit = true; continue; }
                if (option == "--help") { help = true; continue; }
                if (++index >= args.Length) throw new ArgumentException($"Missing value for {option}.");
                var value = args[index];
                switch (option)
                {
                    case "--seed": seed = ulong.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture); break;
                    case "--time": time = double.Parse(value, CultureInfo.InvariantCulture); break;
                    case "--tick": tick = ulong.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture); break;
                    case "--activity": activity = float.Parse(value, CultureInfo.InvariantCulture); break;
                    case "--solar-altitude-sine": solarAltitude = float.Parse(value, CultureInfo.InvariantCulture); break;
                    case "--latitude-sine": latitude = float.Parse(value, CultureInfo.InvariantCulture); break;
                    case "--seconds": seconds = double.Parse(value, CultureInfo.InvariantCulture); break;
                    case "--quality": quality = value switch
                        { "64" => RenderOpticalQuality.FullResolution64, "128" => RenderOpticalQuality.FullResolution128,
                          _ => throw new ArgumentException("Quality must be 64 or 128.") }; break;
                    default: throw new ArgumentException($"Unknown argument {option}.");
                }
            }
            if (!double.IsFinite(time) || time is < 0 or > 1e12 || activity is not (>= 0 and <= 1) ||
                !double.IsFinite(seconds) || seen.Contains("--seconds") && seconds is not (>= 1 and <= 3600) ||
                solarAltitude is not (>= -1 and <= 1) || latitude is { } location && location is not (>= -.95f and <= .95f))
                throw new ArgumentException("Finite time [0,1e12], activity [0,1], duration [1,3600], solar sine [-1,1] and latitude sine [-.95,.95] are required.");
            if (tick.HasValue && (seen.Contains("--time") || seen.Contains("--activity")))
                throw new ArgumentException("Choose scheduled --tick or explicit --time/--activity, not both.");
            return new(seed, time, activity, quality, seconds, paused, warp, orbit, help, tick, solarAltitude, latitude);
        }
    }

    /// <summary>Actual consumer option/schedule/recipe checks, without constructing a window, renderer or world.</summary>
    internal static int VerifyContract()
    {
        try
        {
            var explicitInput = Options.Parse(["--seed", "42", "--time", "4097.25", "--activity", ".8", "--paused", "--quality", "64", "--seconds", "2"]);
            var visual = explicitInput.CreateVisual(0, explicitInput.Time);
            Require(visual == explicitInput.CreateVisual(0, explicitInput.Time), "Pause must retain the identical presentation state.");
            Require(visual.SimulationTimeSeconds == 1.25 && visual.Activity == .8f && visual.Phase == AuroraVisualPhase.Preview,
                "Explicit preview must use the shared modular recipe without a storm event.");
            ulong pausedTick = 0;
            var pausedSeconds = visual.SimulationTimeSeconds;
            AdvanceClock(explicitInput, true, ref pausedTick, ref pausedSeconds);
            Require(pausedSeconds == visual.SimulationTimeSeconds && pausedTick == 0,
                "The actual fixed-step clock must not advance while paused.");
            AdvanceClock(explicitInput, false, ref pausedTick, ref pausedSeconds);
            Require(pausedSeconds > visual.SimulationTimeSeconds && pausedTick == 0,
                "The actual resumed explicit clock must advance without a scheduled tick.");
            var camera = new PreviewCamera(explicitInput);
            camera.GetView(out var eye, out var forward, out var up, out var fov);
            var sky = CreateSky(explicitInput, visual, eye, forward, up, fov);
            Require(sky.Aurora is { } aurora && aurora.Seed == visual.Seed && aurora.Activity == .8f &&
                aurora.SimulationTimeSeconds == 1.25 && aurora.BaseAltitudeMeters == 64 && aurora.ThicknessMeters == 96 &&
                sky.Celestial.HasValue && sky.Optical is { ReferenceBody: true, Quality: RenderOpticalQuality.FullResolution64 },
                "The actual native input builder must preserve the recipe, stars and bounded fixed-reference optical profile.");
            var meshes = BuildReferenceGeometry();
            Require(meshes.First.Mesh.Positions.Length > 0 && meshes.Second.Mesh.Positions.Length == 8,
                "The reference scene must contain its planet and foreground column.");
            foreach (var day in new ulong[] { 28, 29, 30, 60, 90, 91 })
            {
                var options = Options.Parse(["--seed", "42", "--tick", (day * AuroraSchedule.TicksPerDay).ToString(CultureInfo.InvariantCulture)]);
                var state = options.CreateVisual(options.Tick!.Value, 0);
                Require(state == AuroraSchedule.Evaluate(42, day * AuroraSchedule.TicksPerDay, 0, -1),
                    "The consumer must use the existing schedule at the exact saved tick.");
                Require(state.ElapsedDay == day && state.Activity > 0, "Night phase is visible at the declared day.");
            }
            var large = Options.Parse(["--seed", ulong.MaxValue.ToString(CultureInfo.InvariantCulture), "--tick", ulong.MaxValue.ToString(CultureInfo.InvariantCulture)]);
            var exhaustedTick = large.Tick!.Value;
            double exhaustedSeconds = 0;
            AdvanceClock(large, false, ref exhaustedTick, ref exhaustedSeconds);
            Require(exhaustedTick == ulong.MaxValue && exhaustedSeconds == 0,
                "An exhausted scheduled clock must hold instead of wrapping.");
            var largeState = large.CreateVisual(exhaustedTick, 0);
            Require(double.IsFinite(largeState.SimulationTimeSeconds) && largeState.SimulationTimeSeconds < 4096,
                "Large clocks must retain bounded animation time without converting the full tick to float.");
            var daytime = Options.Parse(["--tick", (28 * AuroraSchedule.TicksPerDay).ToString(CultureInfo.InvariantCulture), "--solar-altitude-sine", "1"]);
            Require(daytime.CreateVisual(daytime.Tick!.Value, 0).Activity == 0, "Daylight gates activity without changing event phase.");
            var location = Options.Parse(["--latitude-sine", "-.7"]);
            var located = new PreviewCamera(location);
            located.GetView(out var locatedEye, out _, out _, out _);
            Require(Math.Abs(Vector3.Normalize(locatedEye).Y + .7f) < .00001f, "Explicit reference location must be preserved.");
            foreach (var invalid in new string[][]
            {
                ["--time", "NaN"], ["--time", "Infinity"], ["--time", "-1"], ["--activity", "NaN"],
                ["--activity", "1.1"], ["--seconds", "0"], ["--seconds", "3601"], ["--quality", "32"],
                ["--solar-altitude-sine", "NaN"], ["--latitude-sine", "Infinity"], ["--latitude-sine", "1"],
                ["--tick", "-1"], ["--tick", "1", "--time", "0"], ["--tick", "1", "--activity", "1"],
                ["--paused", "--paused"], ["--seed"], ["--unknown"], ["--unknown", "0"],
            })
            {
                var rejected = false;
                try { _ = Options.Parse(invalid); }
                catch (Exception error) when (error is ArgumentException or FormatException or OverflowException) { rejected = true; }
                Require(rejected, "Malformed or contradictory preview arguments must fail before native creation.");
            }
            Console.WriteLine("PASS: packaged WYU Aurora fixed-reference inputs, exact schedule/seed/time/pause, finite bounds, stars and CLI rejection; no native world or GPU created.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Aurora reference contract failed: {error.Message}");
            return 1;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
