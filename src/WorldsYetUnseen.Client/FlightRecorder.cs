using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Writes one fixed flight to a new directory, so two builds can be compared step by step.</summary>
/// <remarks>
/// With pictures, every frame waits until it is on the screen. Its times say nothing about the game, so a timed
/// recording takes none. Both fly the same steps, and the change between ground and globe is drawn twice at the same
/// step: once by each renderer with the same camera.
/// </remarks>
internal sealed class FlightRecorder : IDisposable
{
    internal const string FramesFile = "frames.csv", SummaryFile = "flight.json", ErrorFile = "error.txt";
    internal const string Header = "index,tick,phase,view,change,height,ms," +
        "r0,g0,b0,r1,g1,b1,r2,g2,b2";
    private const int Width = 1920, Height = 1080;
    /// <summary>Every fifth frame, one second of flight, is kept as a small picture.</summary>
    private const int PictureInterval = 5, PictureScale = 4;
    private static readonly string[] Look = ["--preview-clouds", "--preview-ground-fog", "--preview-tree-cutouts",
        "--preview-prop-mips", "--preview-distant-terrain"];

    // A flight takes 17,000 to 21,000 steps and a day 36,000. Every route passes the night side in orbit.
    internal static readonly SceneView[] Routes =
    [
        new("noon", "Takeoff under the high sun, landing at night", 486, 9_000, 0, 0, Look),
        new("evening", "Takeoff in the last light, landing in the morning sun", 18, 17_000, 0, 0, Look),
        // From one coast of Summit Sea to another, 50 and 53 degrees of the planet away, by day at both.
        new("coast-morning", "Takeoff at a morning coast, landing at another coast", 14, 0, 0, 0, Look)
            { World = VolumeWorldSlot.WorldProfile.SummitSea, Landing = new(-3079.64, 6212.59, -4392.83) },
        new("coast-evening", "Takeoff at an afternoon coast, landing at another coast", 31, 16_500, 0, 0, Look)
            { World = VolumeWorldSlot.WorldProfile.SummitSea, Landing = new(-2919.94, 5998.43, 4761.09) },
    ];

    private readonly SceneView _route;
    private readonly bool _pictures;
    private readonly StreamWriter _frames;
    private SkyPixels.CaptureWindow? _window;
    private SkyPixels? _last;
    private string? _change;
    private long _presented;
    private int _count;

    internal FlightRecorder(SceneView route, string directory, bool pictures)
    {
        (_route, Root, _pictures) = (route, directory, pictures);
        Directory.CreateDirectory(Root);
        _frames = new(Path.Combine(Root, FramesFile)) { AutoFlush = true };
        _frames.WriteLine(Header);
    }

    internal string Root { get; }
    internal string WorldRoot => Path.Combine(Root, "worlds", "v2");
    internal int DrawnTick { get; private set; } = -1;

    internal static string Usage => "Usage: WorldsYetUnseen.Client --flight-recording <route> <new absolute directory> [timed]\n" +
        string.Join('\n', Routes.Select(route => $"  {route.Name,-14} {route.Shows}"));

    /// <summary>Returns the view that starts the recording, or null for wrong arguments.</summary>
    internal static SceneView? Parse(string[] args)
    {
        if (args is not (["--flight-recording", _, _] or ["--flight-recording", _, _, "timed"]) ||
            Array.Find(Routes, route => route.Name == args[1]) is not { } route ||
            !Path.IsPathFullyQualified(args[2]) || Path.Exists(args[2]))
            return null;
        return route with { Recorder = new(route, args[2], pictures: args.Length == 3) };
    }

    /// <summary>Sizes the window. The overlay stays empty, because the comparison is about the world.</summary>
    internal void Begin(AlphaOverlay? overlay)
    {
        if (overlay is not null)
            overlay.Silent = true;
        if (!AlphaWindowSize.TryApplyPixels((Width, Height)))
            throw new InvalidOperationException($"The flight recording needs room for a window of {Width}x{Height} pixels.");
        if (_pictures)
            _window = new();
    }

    /// <summary>The next frame is the first one of the other renderer, at the step that was drawn last.</summary>
    internal void Change(string name) => _change = name;

    /// <summary>Records a frame that was just presented.</summary>
    internal async Task FrameAsync(D3D12Renderer renderer, ProceduralFlight flight, bool far, CancellationToken token)
    {
        var now = Stopwatch.GetTimestamp();
        var elapsed = _presented == 0 ? 0 : Stopwatch.GetElapsedTime(_presented, now).TotalMilliseconds;
        SkyPixels? picture = null;
        if (_pictures)
        {
            // The desktop shows a presented frame a little later.
            await Task.Delay(100, token).ConfigureAwait(false);
            var surface = renderer.Read();
            _window!.RequireUnobstructed(surface.AppliedWidth, surface.AppliedHeight);
            picture = SkyPixels.Capture(surface.AppliedWidth, surface.AppliedHeight, clientSurface: true);
        }
        Add(flight.Tick, flight.Phase, far, flight.Height, elapsed, picture);
        _presented = Stopwatch.GetTimestamp();
    }

    internal void Add(int tick, ProceduralFlightPhase phase, bool far, double height, double milliseconds, SkyPixels? picture)
    {
        var colors = picture is null ? ",,,,,,,," : string.Join(',', picture.MeanBands().Select(static mean => mean.ToString("F3", CultureInfo.InvariantCulture)));
        _frames.WriteLine(FormattableString.Invariant(
            $"{_count},{tick},{phase},{(far ? "globe" : "ground")},{_change},{height:F2},{milliseconds:F3},{colors}"));
        if (picture is not null)
        {
            if (_change is { } change)
            {
                if (_last is null || tick != DrawnTick)
                    throw new InvalidOperationException("The change of view has no picture of the same step before it.");
                _last.SaveBmp(Path.Combine(Root, $"{change}-before.bmp"));
                picture.SaveBmp(Path.Combine(Root, $"{change}-after.bmp"));
            }
            if (_count % PictureInterval == 0)
                picture.Shrink(PictureScale).SaveBmp(Path.Combine(Root, FormattableString.Invariant($"tick-{tick:D5}.bmp")));
        }
        (_last, _change, DrawnTick) = (picture, null, tick);
        _count++;
    }

    /// <summary>Only a flight that landed has a summary.</summary>
    internal void Complete(int landedTick) => File.WriteAllText(Path.Combine(Root, SummaryFile), JsonSerializer.Serialize(new
    { Route = _route.Name, _route.Seed, StartTick = _route.Tick, Pictures = _pictures, Frames = _count, LandedTick = landedTick }));

    internal void Fail(Exception error) => File.WriteAllText(Path.Combine(Root, ErrorFile), error.ToString());

    public void Dispose()
    {
        _window?.Dispose();
        _frames.Dispose();
    }
}

internal sealed partial class VolumeExploration
{
    private FlightRecorder? Recorder => _sceneView?.Recorder;

    /// <summary>Waits until plants and distant hills are in place, flies once and returns. The game then closes.</summary>
    private async Task RecordFlightAsync(FlightRecorder recorder, VolumeStreamingCoordinator terrain,
        ProceduralRenderHost renderHost, PlanetWalkState state, CancellationToken token)
    {
        using var ending = recorder;
        try
        {
            recorder.Begin(overlay);
            for (var (frames, settled) = (0, 0); settled < 60; frames++)
            {
                if (frames > 3_600)
                    throw new InvalidOperationException("The start of the recorded flight did not settle.");
                var renderer = renderHost.Active;
                PumpNearFlight(terrain);
                var sequence = ++_sequence;
                OrbitMaterialHost?.RetryMaterials(renderer, sequence);
                RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence,
                    Camera(_published.View, state.Position, state.Heading)));
                await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence, token).ConfigureAwait(false);
                settled = Props is { PlacementActive: true } || Props?.DistantReady.IsCompleted == false ? 0 : settled + 1;
            }
            // The pad lies five metres ahead and the camera looks ahead, so both follow the way to the landing place.
            if (_sceneView?.Landing is { } landing)
                state = state with { Heading = LevelHeading(landing, FlightVector.Unit(state.Position)) };
            var (_, quit) = await FlyAsync(terrain, renderHost, state, null, scripted: false, token).ConfigureAwait(false);
            if (quit)
                throw new InvalidOperationException("The recorded flight was stopped with Esc.");
            if (recorder.DrawnTick < 0)
                throw new InvalidOperationException($"The recorded flight did not start: {CurrentNotice}");
            recorder.Complete(recorder.DrawnTick);
            Console.WriteLine($"Flight recorded: {recorder.Root}");
        }
        catch (Exception error)
        {
            recorder.Fail(error);
            throw;
        }
    }
}
